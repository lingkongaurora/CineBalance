using System.Text;

namespace CineBalance;

internal static class AppPaths
{
    public static string DataDirectory
    {
        get
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CineBalance");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static string SettingsPath => Path.Combine(DataDirectory, "settings.json");
    public static string BridgeStatePath => Path.Combine(DataDirectory, "bridge-state.json");
    public static string LogPath => Path.Combine(DataDirectory, "cinebalance.log");
}

internal static class AppLog
{
    private static readonly object Gate = new();

    public static void Write(string message)
    {
        try
        {
            lock (Gate)
            {
                string path = AppPaths.LogPath;
                try
                {
                    var info = new FileInfo(path);
                    if (info.Exists && info.Length > 512 * 1024)
                    {
                        File.Move(path, path + ".old", overwrite: true);
                    }
                }
                catch
                {
                    // 日志轮转失败不影响主流程
                }
                File.AppendAllText(path,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {message}{Environment.NewLine}",
                    new UTF8Encoding(false));
            }
        }
        catch
        {
            // 日志失败必须静默，绝不能影响音频或界面线程
        }
    }

    public static void Error(string context, Exception ex) => Write($"[ERROR] {context}: {ex}");
}
