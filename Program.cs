using System.Windows.Forms;
using CineBalance.Audio;

namespace CineBalance;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        // 看门狗子进程模式：CineBalance.exe --guard <父进程号> <状态文件路径>
        if (args.Length >= 3 && args[0] == "--guard" && int.TryParse(args[1], out int parentPid))
        {
            try
            {
                Environment.ExitCode = BridgeManager.GuardLoop(parentPid, args[2]);
            }
            catch (Exception ex)
            {
                AppLog.Error("看门狗进程异常", ex);
                Environment.ExitCode = 0;
            }
            return;
        }

        // 界面采用固定像素布局：声明 DPI 不感知，由 Windows 统一缩放，保证 125%/150% 下布局不裁切
        Application.SetHighDpiMode(HighDpiMode.DpiUnaware);
        try
        {
            Application.EnableVisualStyles();
        }
        catch (Exception ex)
        {
            // 极少数情况下（例如部分单文件发布环境）系统视觉样式初始化会失败；
            // 界面主体均为自绘控件，继续以兼容外观启动，功能不受影响。
            try { AppLog.Write("提示：系统视觉样式初始化失败，已使用兼容外观继续启动：" + ex.Message); } catch { }
        }
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (s, e) =>
        {
            AppLog.Error("界面线程未处理异常", e.Exception);
            try
            {
                MessageBox.Show("发生意外错误：" + e.Exception.Message + "\n\n详情已写入日志。",
                    "CineBalance 观影音量平衡", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch { }
        };
        AppDomain.CurrentDomain.UnhandledException += (s, e) =>
        {
            try { AppLog.Write("未处理异常：" + e.ExceptionObject); } catch { }
        };

        using var mutex = new Mutex(false, "Local\\CineBalance.SingleInstance");
        bool hasHandle = false;
        try
        {
            hasHandle = mutex.WaitOne(0, false);
        }
        catch (AbandonedMutexException)
        {
            hasHandle = true;
        }
        if (!hasHandle)
        {
            MessageBox.Show("CineBalance 已经在运行，请切换到已打开的窗口。", "CineBalance 观影音量平衡",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            try
            {
                bool recovered = BridgeManager.RecoverLeftover();
                if (recovered) AppLog.Write("启动时已恢复上次残留的音频设置");
                if (!recovered && File.Exists(AppPaths.BridgeStatePath))
                {
                    MessageBox.Show(
                        "检测到上次异常退出后残留的音频设置，但自动恢复未完全成功。\n请打开 Windows“声音设置”，确认默认播放设备已改回你正在使用的扬声器或耳机。",
                        "CineBalance 观影音量平衡", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            catch (Exception ex)
            {
                AppLog.Error("启动时恢复残留音频设置失败", ex);
            }

            Application.Run(new MainForm());
        }
        finally
        {
            try { mutex.ReleaseMutex(); } catch { }
        }
    }
}
