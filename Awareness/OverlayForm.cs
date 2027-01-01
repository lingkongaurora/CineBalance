using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using CineBalance.Audio;
using CineBalance.Controls;

namespace CineBalance;

/// <summary>
/// 置顶、鼠标穿透的逐像素透明覆盖层。UpdateLayeredWindow 绘制玻璃底与 3D 声场；不抢焦点、不进入任务栏/Alt+Tab。
/// 检测到全屏游戏/视频时主动暂停并隐藏，不再用周期性强制置顶去和游戏争抢或把游戏挤出全屏；
/// 退出全屏后自动恢复。真正独占全屏（Exclusive Fullscreen）本就不允许普通窗口覆盖。
/// </summary>
internal sealed class OverlayForm : Form
{
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int WS_EX_TOPMOST = 0x00000008;
    private const int WM_MOUSEACTIVATE = 0x0021;
    private const int MA_NOACTIVATE = 3;
    private const int ULW_ALPHA = 0x02;
    private const byte AC_SRC_ALPHA = 1;
    private const int SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOACTIVATE = 0x0010;
    private const int GWL_STYLE = -16;
    private const int WS_POPUP = unchecked((int)0x80000000);
    private const int WS_CAPTION = 0x00C00000;
    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const int QUNS_RUNNING_D3D_FULL_SCREEN = 3;
    private static readonly IntPtr HWND_TOPMOST = new(-1);

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public int dwFlags; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hDC);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr hObject);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder buffer, int maxCount);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);

    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 33 };
    private readonly AppSettings _settings;
    private Bitmap? _bitmap;
    private int _tick;
    private int _framesSinceCheck;
    private string _lastDrawError = "";
    private bool _requested;
    private bool _suspended;
    private string _suspendReason = "";
    private bool _inTick;

    public Func<List<SoundEvent>>? EventsProvider { get; set; }
    public Func<bool>? IsListeningProvider { get; set; }
    public string Diagnostic => _lastDrawError;
    public bool Suspended => _suspended;
    public string SuspendReason => _suspendReason;

    public OverlayForm(AppSettings settings)
    {
        _settings = settings;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        BackColor = Color.Black;
        Text = "FPS 态势感知 · 声场覆盖层";
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        _timer.Tick += (s, e) => OnTick();
        ApplySettings();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST;
            cp.ExStyle &= ~0x00040000; // WS_EX_APPWINDOW
            return cp;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_MOUSEACTIVATE) { m.Result = (IntPtr)MA_NOACTIVATE; return; }
        base.WndProc(ref m);
    }

    public void ApplySettings()
    {
        int size = Math.Clamp(_settings.OverlaySize, 280, 560);
        var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
        int margin = _settings.OverlayMargin;
        int x = _settings.OverlayCorner switch { 1 or 3 => wa.Left + margin, _ => wa.Right - size - margin };
        int y = _settings.OverlayCorner switch { 2 or 3 => wa.Bottom - size - margin, _ => wa.Top + margin };
        Bounds = new Rectangle(x, y, size, size);
        if (_bitmap != null && (_bitmap.Width != size || _bitmap.Height != size))
        {
            _bitmap.Dispose(); _bitmap = null;
        }
    }

    public void ShowOverlay()
    {
        _requested = true;
        _timer.Start();
        UpdateSuspension();
        if (_suspended) return;
        if (!Visible) Show();
        ReassertTopMost();
        OnTick();
    }

    public void HideOverlay()
    {
        _requested = false;
        _timer.Stop();
        _suspended = false;
        _suspendReason = "";
        if (Visible) Hide();
    }

    public void RefreshNow() { if (_requested && !_suspended && Visible) OnTick(); }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!_requested || _suspended) return;
        _timer.Start();
        ReassertTopMost();
        OnTick();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (_requested && !_suspended) ReassertTopMost();
    }

    private void ReassertTopMost()
    {
        // 只在用户处于窗口化游戏/桌面时置顶；不碰 SWP_SHOWWINDOW，也不在检测到全屏时与游戏争抢。
        if (!_requested || _suspended || !IsHandleCreated || !Visible) return;
        try { SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE); }
        catch { }
    }

    private void OnTick()
    {
        if (_inTick) return;
        _inTick = true;
        try
        {
            if (!_requested || !IsHandleCreated || IsDisposed) return;
            if (_framesSinceCheck++ % 6 == 0) UpdateSuspension();
            if (_suspended || !Visible) return;
            _tick++;
            if (_tick % 15 == 0) ReassertTopMost();
            if (_bitmap == null || _bitmap.Width != Width || _bitmap.Height != Height)
            {
                _bitmap?.Dispose();
                _bitmap = new Bitmap(Math.Max(1, Width), Math.Max(1, Height), PixelFormat.Format32bppArgb);
            }
            using (var g = Graphics.FromImage(_bitmap))
            {
                var events = EventsProvider?.Invoke() ?? new List<SoundEvent>();
                bool listening = IsListeningProvider?.Invoke() ?? false;
                RadarRenderer.Draw(g, new RectangleF(0, 0, Width, Height), events, Environment.TickCount64,
                    Math.Clamp(_settings.OverlayOpacityPercent / 100f, 0.35f, 1f), true, listening);
            }
            PushBitmap(_bitmap);
            _lastDrawError = "";
        }
        catch (Exception ex) { _lastDrawError = ex.Message; }
        finally { _inTick = false; }
    }

    /// <summary>检测到全屏游戏/视频时隐藏并暂停；否则恢复显示。定时器在暂停期间继续轮询以便退出全屏后自动恢复。</summary>
    private void UpdateSuspension()
    {
        bool shouldSuspend = DetectFullscreenConflict(out string reason);
        if (shouldSuspend)
        {
            if (!_suspended)
            {
                _suspended = true;
                _suspendReason = reason;
                if (Visible) Hide();
            }
            return;
        }
        if (_suspended)
        {
            _suspended = false;
            _suspendReason = "";
            if (_requested && !Visible)
            {
                Show();
                ReassertTopMost();
            }
        }
    }

    private bool DetectFullscreenConflict(out string reason)
    {
        reason = "";
        try
        {
            // 微软提供的可靠信号：当前有 Direct3D 独占全屏进程。此时任何普通置顶窗口都不该去打扰。
            if (SHQueryUserNotificationState(out int quns) == 0 && quns == QUNS_RUNNING_D3D_FULL_SCREEN)
            {
                reason = "检测到独占全屏游戏，覆盖层已自动暂停；切回窗口化后自动恢复";
                return true;
            }

            IntPtr foreground = GetForegroundWindow();
            if (foreground == IntPtr.Zero) return false;
            GetWindowThreadProcessId(foreground, out uint pid);
            if (pid == (uint)Environment.ProcessId) return false; // 用户正在操作本软件，不暂停
            if (IsIconic(foreground) || !IsWindowVisible(foreground)) return false;

            var sb = new StringBuilder(256);
            GetClassName(foreground, sb, sb.Capacity);
            string cls = sb.ToString();
            if (cls is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return false;

            if (!GetWindowRect(foreground, out RECT wr)) return false;
            IntPtr monitor = MonitorFromWindow(foreground, MONITOR_DEFAULTTONEAREST);
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref mi)) return false;

            var windowBounds = Rectangle.FromLTRB(wr.Left, wr.Top, wr.Right, wr.Bottom);
            var monitorBounds = Rectangle.FromLTRB(mi.rcMonitor.Left, mi.rcMonitor.Top, mi.rcMonitor.Right, mi.rcMonitor.Bottom);
            if (!CoversMonitor(windowBounds, monitorBounds)) return false;

            // 独占/无边框全屏或游戏自带的置顶窗口：普通 WS_EX_TOPMOST 无法可靠压过它，强抢会把游戏挤出全屏或闪烁。
            long style = GetWindowLongPtr(foreground, GWL_STYLE).ToInt64();
            bool borderlessOrFullscreen = (style & WS_POPUP) != 0 || (style & WS_CAPTION) != WS_CAPTION;
            if (!borderlessOrFullscreen) return false;

            reason = "检测到全屏游戏或视频，覆盖层已自动暂停；切回窗口化后自动恢复";
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>纯几何判断：窗口是否覆盖了所在显示器的整个区域（允许几像素的边框误差）。</summary>
    internal static bool CoversMonitor(Rectangle windowBounds, Rectangle monitorBounds)
    {
        const int tolerance = 4;
        return windowBounds.Width > 0 && windowBounds.Height > 0
               && windowBounds.Left <= monitorBounds.Left + tolerance
               && windowBounds.Top <= monitorBounds.Top + tolerance
               && windowBounds.Right >= monitorBounds.Right - tolerance
               && windowBounds.Bottom >= monitorBounds.Bottom - tolerance;
    }

    private void PushBitmap(Bitmap bmp)
    {
        IntPtr screenDc = GetDC(IntPtr.Zero);
        IntPtr memDc = CreateCompatibleDC(screenDc);
        IntPtr hBitmap = IntPtr.Zero, oldBitmap = IntPtr.Zero;
        try
        {
            hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
            oldBitmap = SelectObject(memDc, hBitmap);
            var size = new SIZE { cx = bmp.Width, cy = bmp.Height };
            var src = new POINT { X = 0, Y = 0 };
            var dst = new POINT { X = Left, Y = Top };
            var blend = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = AC_SRC_ALPHA };
            UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, ULW_ALPHA);
        }
        finally
        {
            if (hBitmap != IntPtr.Zero) { SelectObject(memDc, oldBitmap); DeleteObject(hBitmap); }
            DeleteDC(memDc);
            ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _requested = false;
        _timer.Stop();
        _bitmap?.Dispose(); _bitmap = null;
        base.OnFormClosed(e);
    }
}
