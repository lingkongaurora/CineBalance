using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace CineBalance.Audio;

public sealed class BridgeState
{
    public string BridgeId { get; set; } = "";
    public string BridgeName { get; set; } = "";
    public string OutputId { get; set; } = "";
    public string OutputName { get; set; } = "";
    public Dictionary<string, string> OriginalDefaults { get; set; } = new();
    public float OriginalBridgeVolume { get; set; } = 0.5f;
    public bool OriginalBridgeMute { get; set; }
    public int OwnerPid { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}

public sealed class BridgeException : Exception
{
    public BridgeException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>一次“桥接”会话：持有设备对象，停止时恢复默认播放设备、桥端点音量/静音并删除状态文件。</summary>
public sealed class BridgeSession : IDisposable
{
    public required BridgeState State { get; init; }
    public required MMDeviceEnumerator Enumerator { get; init; }
    public required MMDevice BridgeDevice { get; init; }
    public required MMDevice OutputDevice { get; init; }
    public Process? GuardProcess { get; set; }

    public string BridgeId => State.BridgeId;
    public string BridgeName => State.BridgeName;
    public string OutputName => State.OutputName;

    public void Dispose()
    {
        try { OutputDevice.Dispose(); } catch { }
        try { BridgeDevice.Dispose(); } catch { }
        try { Enumerator.Dispose(); } catch { }
    }
}

/// <summary>
/// 负责：保存/切换/恢复默认播放设备；把采集桥端点设置到 100% 并解静音；
/// 启动看门狗进程与异常退出后的恢复。
/// </summary>
public static class BridgeManager
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static BridgeSession Enter(string? preferredOutputId, string? preferredBridgeId, bool startGuard = true)
    {
        RecoverLeftover();

        var en = new MMDeviceEnumerator();
        bool keepEnumerator = false;
        try
        {
            var active = SafeActive(en);
            if (active.Count == 0)
                throw new BridgeException("没有找到可用的播放设备，请检查扬声器或耳机是否已连接。");

            MMDevice? output = null;
            if (!string.IsNullOrEmpty(preferredOutputId))
                output = active.FirstOrDefault(d => d.ID == preferredOutputId);
            if (output == null)
            {
                try { output = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia); } catch { }
            }
            if (output == null)
                throw new BridgeException("没有找到当前默认播放设备，请先在 Windows 声音设置里选择一个输出设备。");

            MMDevice? bridge = null;
            if (!string.IsNullOrEmpty(preferredBridgeId) && preferredBridgeId != output.ID)
                bridge = active.FirstOrDefault(d => d.ID == preferredBridgeId);
            if (bridge == null || bridge.ID == output.ID)
                bridge = PickAutoBridge(active, output.ID);

            if (bridge == null)
                throw new BridgeException(
                    "没有找到可用的“桥接”播放设备。Windows 需要第二个播放端点作为中转。\n" +
                    "请接上显示器/HDMI/数字输出，或在“高级设置”里手动指定另一个播放设备。");
            if (bridge.ID == output.ID)
                throw new BridgeException("桥接设备和最终播放设备不能是同一个，请在“高级设置”里重新选择。");

            var state = new BridgeState
            {
                BridgeId = bridge.ID,
                BridgeName = bridge.FriendlyName ?? "未知设备",
                OutputId = output.ID,
                OutputName = output.FriendlyName ?? "未知设备",
                OwnerPid = Environment.ProcessId,
                CreatedUtc = DateTime.UtcNow
            };

            for (int r = 0; r < 3; r++)
            {
                var role = (Role)r;
                string currentId = en.GetDefaultAudioEndpoint(DataFlow.Render, role).ID;
                // 如果上一步恢复不彻底导致默认设备仍指向桥，这里兜底存成输出设备
                state.OriginalDefaults[role.ToString()] =
                    string.IsNullOrEmpty(currentId) || currentId == bridge.ID ? output.ID : currentId;
            }

            try
            {
                state.OriginalBridgeVolume = bridge.AudioEndpointVolume.MasterVolumeLevelScalar;
                state.OriginalBridgeMute = bridge.AudioEndpointVolume.Mute;
            }
            catch (Exception ex)
            {
                AppLog.Error("读取桥接设备音量失败", ex);
            }

            SaveState(state);

            try
            {
                bridge.AudioEndpointVolume.Mute = false;
                bridge.AudioEndpointVolume.MasterVolumeLevelScalar = 1.0f;

                var policy = (IPolicyConfig)new PolicyConfigClient();
                for (int r = 0; r < 3; r++)
                {
                    int hr = policy.SetDefaultEndpoint(bridge.ID, r);
                    if (hr != 0)
                        throw new COMException($"切换系统默认播放设备失败 (0x{hr:X8})", hr);
                }
            }
            catch (Exception ex)
            {
                AppLog.Error("切换默认设备失败，正在回滚", ex);
                try { RestoreState(state, AppPaths.BridgeStatePath, deleteStateOnSuccess: true); }
                catch (Exception rex) { AppLog.Error("切换失败后的回滚也失败", rex); }
                throw new BridgeException("无法切换系统默认播放设备：" + ex.Message, ex);
            }

            var session = new BridgeSession
            {
                State = state,
                Enumerator = en,
                BridgeDevice = bridge,
                OutputDevice = output
            };
            keepEnumerator = true;

            if (startGuard)
            {
                try { session.GuardProcess = StartGuard(); }
                catch (Exception ex) { AppLog.Error("启动看门狗进程失败（不影响本次运行）", ex); }
            }

            AppLog.Write($"桥接已启用：桥={state.BridgeName} → 输出={state.OutputName}，桥原音量={state.OriginalBridgeVolume:0.00} 原静音={state.OriginalBridgeMute}");
            return session;
        }
        finally
        {
            if (!keepEnumerator)
            {
                try { en.Dispose(); } catch { }
            }
        }
    }

    /// <summary>正常停止：恢复所有被我们切到桥的默认角色，恢复桥端点音量/静音，删除状态。返回是否完全恢复成功。</summary>
    public static bool ExitBridge(BridgeSession session)
    {
        bool ok = false;
        try
        {
            ok = RestoreState(session.State, AppPaths.BridgeStatePath, deleteStateOnSuccess: true);
        }
        catch (Exception ex)
        {
            AppLog.Error("恢复默认播放设备失败", ex);
        }
        try { session.GuardProcess?.Dispose(); } catch { }
        try { session.Dispose(); } catch { }
        AppLog.Write($"桥接已退出：恢复{(ok ? "成功" : "未完全成功，状态文件保留以便下次恢复")}");
        return ok;
    }

    /// <summary>启动时/停止前调用：如果存在上次异常退出留下的状态文件，按其中记录恢复。</summary>
    public static bool RecoverLeftover()
    {
        string path = AppPaths.BridgeStatePath;
        if (!File.Exists(path)) return false;
        try
        {
            var state = JsonSerializer.Deserialize<BridgeState>(File.ReadAllText(path));
            if (state == null || string.IsNullOrEmpty(state.BridgeId))
            {
                File.Delete(path);
                return false;
            }
            AppLog.Write($"发现上次未清理的桥接状态（桥={state.BridgeName}），正在恢复默认播放设备");
            return RestoreState(state, path, deleteStateOnSuccess: true);
        }
        catch (Exception ex)
        {
            AppLog.Error("恢复残留桥接状态失败", ex);
            return false;
        }
    }

    /// <summary>看门狗进程主循环：父进程退出后若状态文件仍在，则恢复系统默认播放设备。</summary>
    public static int GuardLoop(int parentPid, string statePath)
    {
        while (true)
        {
            bool alive;
            try
            {
                using var p = Process.GetProcessById(parentPid);
                alive = !p.HasExited;
            }
            catch
            {
                alive = false;
            }
            if (!alive) break;
            if (!File.Exists(statePath)) return 0;
            Thread.Sleep(350);
        }

        try
        {
            if (!File.Exists(statePath)) return 0;
            var state = JsonSerializer.Deserialize<BridgeState>(File.ReadAllText(statePath));
            if (state == null || string.IsNullOrEmpty(state.BridgeId))
            {
                File.Delete(statePath);
                return 0;
            }
            AppLog.Write($"看门狗：主程序已退出，恢复系统默认播放设备（桥={state.BridgeName}）");
            RestoreState(state, statePath, deleteStateOnSuccess: true);
        }
        catch (Exception ex)
        {
            AppLog.Error("看门狗恢复失败", ex);
        }
        return 0;
    }

    private static bool RestoreState(BridgeState state, string statePath, bool deleteStateOnSuccess)
    {
        bool ok = true;
        using var en = new MMDeviceEnumerator();
        string bridgeId = state.BridgeId;

        // 1) 恢复桥端点原来的音量与静音状态
        try
        {
            var bridgeDevice = en.GetDevice(bridgeId);
            try
            {
                bridgeDevice.AudioEndpointVolume.MasterVolumeLevelScalar =
                    Math.Clamp(state.OriginalBridgeVolume, 0f, 1f);
                bridgeDevice.AudioEndpointVolume.Mute = state.OriginalBridgeMute;
            }
            finally
            {
                bridgeDevice.Dispose();
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("恢复桥接设备音量/静音失败", ex);
            ok = false;
        }

        // 2) 仅恢复当前仍指向桥的默认角色；用户在运行期间手动换过的角色不覆盖
        var active = SafeActive(en);
        var activeIds = active.Select(d => d.ID).ToHashSet();
        string fallback = active
            .Where(d => d.ID != bridgeId)
            .OrderByDescending(FallbackScore)
            .Select(d => d.ID)
            .FirstOrDefault() ?? "";

        IPolicyConfig? policy = null;
        try { policy = (IPolicyConfig)new PolicyConfigClient(); }
        catch (Exception ex) { AppLog.Error("创建 PolicyConfigClient 失败", ex); ok = false; }

        if (policy != null)
        {
            for (int r = 0; r < 3; r++)
            {
                var role = (Role)r;
                string key = role.ToString();
                try
                {
                    string currentId = en.GetDefaultAudioEndpoint(DataFlow.Render, role).ID;
                    if (currentId != bridgeId) continue;

                    string target = state.OriginalDefaults.TryGetValue(key, out var original) ? original : "";
                    if (string.IsNullOrEmpty(target) || target == bridgeId || !activeIds.Contains(target))
                        target = fallback;
                    if (string.IsNullOrEmpty(target))
                    {
                        ok = false;
                        AppLog.Write($"恢复默认设备失败：角色 {role} 找不到可用的回退设备");
                        continue;
                    }

                    int hr = policy.SetDefaultEndpoint(target, r);
                    if (hr != 0)
                    {
                        ok = false;
                        AppLog.Write($"恢复默认设备失败：角色 {role} hr=0x{hr:X8}");
                    }
                }
                catch (Exception ex)
                {
                    ok = false;
                    AppLog.Error($"恢复默认设备失败：角色 {role}", ex);
                }
            }
        }

        if (ok && deleteStateOnSuccess)
        {
            try { File.Delete(statePath); }
            catch (Exception ex) { AppLog.Error("删除桥接状态文件失败", ex); }
        }
        return ok;
    }

    private static MMDevice? PickAutoBridge(List<MMDevice> devices, string outputId)
    {
        MMDevice? best = null;
        int bestScore = int.MinValue;
        foreach (var d in devices)
        {
            if (d.ID == outputId) continue;
            int score = 0;
            try
            {
                int activeSessions = 0;
                var sessions = d.AudioSessionManager.Sessions;
                for (int i = 0; i < sessions.Count; i++)
                {
                    if (sessions[i].State == AudioSessionState.AudioSessionStateActive) activeSessions++;
                }
                score += activeSessions == 0 ? 6 : -2 * activeSessions;
            }
            catch
            {
                // 某些虚拟设备不支持会话枚举，忽略
            }

            string n = (d.FriendlyName ?? "").ToLowerInvariant();
            if (n.Contains("digital") || n.Contains("spdif") || n.Contains("optical") || n.Contains("数字")) score += 5;
            if (n.Contains("realtek")) score += 2;
            if (n.Contains("nvidia") || n.Contains("hdmi") || n.Contains("display") || n.Contains("显示器")) score -= 3;
            try { if (d.AudioEndpointVolume.MasterVolumeLevelScalar > 0) score += 1; } catch { }

            if (score > bestScore)
            {
                bestScore = score;
                best = d;
            }
        }
        return best;
    }

    private static int FallbackScore(MMDevice d)
    {
        string n = (d.FriendlyName ?? "").ToLowerInvariant();
        int score = 0;
        if (n.Contains("speaker") || n.Contains("扬声器")) score += 10;
        if (n.Contains("headphone") || n.Contains("耳机")) score += 6;
        if (n.Contains("digital") || n.Contains("spdif") || n.Contains("数字")) score -= 4;
        if (n.Contains("nvidia") || n.Contains("hdmi")) score -= 2;
        return score;
    }

    private static List<MMDevice> SafeActive(MMDeviceEnumerator en)
    {
        var list = new List<MMDevice>();
        try
        {
            using var collection = en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
            for (int i = 0; i < collection.Count; i++)
            {
                try
                {
                    var d = collection[i];
                    if (d.State == DeviceState.Active) list.Add(d);
                    else d.Dispose();
                }
                catch
                {
                    // 跳过不可用设备
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("枚举播放设备失败", ex);
        }
        return list;
    }

    private static void SaveState(BridgeState state)
    {
        string path = AppPaths.BridgeStatePath;
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(state, JsonOptions), new UTF8Encoding(false));
        File.Move(tmp, path, overwrite: true);
    }

    private static Process? StartGuard()
    {
        string? exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe)) return null;
        var psi = new ProcessStartInfo
        {
            FileName = exe,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = AppContext.BaseDirectory
        };
        string name = Path.GetFileNameWithoutExtension(exe);
        if (name.Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            // 仅当程序由 dotnet 主机启动（例如 dotnet CineBalance.dll）时才会走这里；
            // 单文件发布版的可执行文件名是 CineBalance.exe，不会读取 Assembly.Location。
#pragma warning disable IL3000
            psi.ArgumentList.Add(typeof(BridgeManager).Assembly.Location);
#pragma warning restore IL3000
        }
        psi.ArgumentList.Add("--guard");
        psi.ArgumentList.Add(Environment.ProcessId.ToString());
        psi.ArgumentList.Add(AppPaths.BridgeStatePath);
        return Process.Start(psi);
    }
}
