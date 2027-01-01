using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using CineBalance.Audio;
using CineBalance.Controls;

namespace CineBalance;

/// <summary>
/// 置顶、鼠标穿透的逐像素透明覆盖层。UpdateLayeredWindow 绘制玻璃底与 3D 声场；不抢焦点、不进入任务栏/Alt+Tab。
/// 注意：Windows 不允许普通窗口盖住真正独占全屏（Exclusive Fullscreen），无边框/窗口化全屏可正常覆盖。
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
    private const int SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOACTIVATE = 0x0010, SWP_SHOWWINDOW = 0x0040;
    private static readonly IntPtr HWND_TOPMOST = new(-1);

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int cx, cy; }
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

    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 33 };
    private readonly AppSettings _settings;
    private Bitmap? _bitmap;
    private int _tick;
    private string _lastDrawError = "";

    public Func<List<SoundEvent>>? EventsProvider { get; set; }
    public Func<bool>? IsListeningProvider { get; set; }
    public string Diagnostic => _lastDrawError;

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
        if (!Visible) Show();
        _timer.Start();
        ReassertTopMost();
        OnTick();
    }

    public void HideOverlay()
    {
        _timer.Stop();
        if (Visible) Hide();
    }

    public void RefreshNow() { if (Visible) OnTick(); }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _timer.Start();
        ReassertTopMost();
        OnTick();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ReassertTopMost();
    }

    private void ReassertTopMost()
    {
        if (!IsHandleCreated) return;
        try { SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW); }
        catch { }
    }

    private void OnTick()
    {
        if (!Visible || !IsHandleCreated || IsDisposed) return;
        try
        {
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
        _timer.Stop();
        _bitmap?.Dispose(); _bitmap = null;
        base.OnFormClosed(e);
    }
}
