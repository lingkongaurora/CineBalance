using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CineBalance.Controls;

internal static class Theme
{
    public static readonly Color Background = Color.FromArgb(11, 18, 32);
    public static readonly Color Surface = Color.FromArgb(17, 26, 43);
    public static readonly Color Card = Color.FromArgb(19, 29, 46);
    public static readonly Color CardHover = Color.FromArgb(25, 39, 61);
    public static readonly Color Field = Color.FromArgb(13, 22, 37);
    public static readonly Color Border = Color.FromArgb(34, 49, 73);
    public static readonly Color BorderBright = Color.FromArgb(58, 82, 116);
    public static readonly Color TextPrimary = Color.FromArgb(241, 245, 249);
    public static readonly Color TextSecondary = Color.FromArgb(148, 163, 184);
    public static readonly Color TextMuted = Color.FromArgb(104, 121, 145);
    public static readonly Color Accent = Color.FromArgb(79, 209, 197);
    public static readonly Color AccentHover = Color.FromArgb(94, 234, 212);
    public static readonly Color AccentBlue = Color.FromArgb(56, 189, 248);
    public static readonly Color AccentDark = Color.FromArgb(42, 132, 133);
    public static readonly Color Amber = Color.FromArgb(251, 191, 36);
    public static readonly Color Danger = Color.FromArgb(248, 113, 113);
    public static readonly Color Success = Color.FromArgb(52, 211, 153);
    public static readonly Color Track = Color.FromArgb(31, 46, 69);

    public const string FontName = "Microsoft YaHei UI";

    public static readonly Font FontH1 = new(FontName, 19F, FontStyle.Bold);
    public static readonly Font FontH2 = new(FontName, 11.5F, FontStyle.Bold);
    public static readonly Font FontBody = new(FontName, 9.5F, FontStyle.Regular);
    public static readonly Font FontBodyBold = new(FontName, 9.5F, FontStyle.Bold);
    public static readonly Font FontSmall = new(FontName, 8.2F, FontStyle.Regular);
    public static readonly Font FontSmallBold = new(FontName, 8.2F, FontStyle.Bold);
    public static readonly Font FontTiny = new(FontName, 7.5F, FontStyle.Regular);
    public static readonly Font FontValue = new(FontName, 10F, FontStyle.Bold);
    public static readonly Font FontPresetTitle = new(FontName, 10F, FontStyle.Bold);
    public static readonly Font FontButtonBig = new(FontName, 11F, FontStyle.Bold);

    public static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = radius * 2f;
        if (d > r.Width) d = r.Width;
        if (d > r.Height) d = r.Height;
        if (d <= 0.5f)
        {
            p.AddRectangle(r);
            return p;
        }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void ApplyDarkTitleBar(Form form)
    {
        try
        {
            if (!form.IsHandleCreated) return;
            int use = 1;
            // 20: Win10 2004+ / Win11；19: 更早的 Win10
            if (DwmSetWindowAttribute(form.Handle, 20, ref use, sizeof(int)) != 0)
                DwmSetWindowAttribute(form.Handle, 19, ref use, sizeof(int));
        }
        catch
        {
            // 旧系统不支持时忽略
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
