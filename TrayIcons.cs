using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class TrayIcons : IDisposable
{
    internal readonly Icon Connected;
    internal readonly Icon Disconnected;
    internal readonly Icon Connecting;
    internal readonly Icon Failed;

    internal TrayIcons() : this(GetTrayIconSize()) { }

    private TrayIcons(Size size)
    {
        Connected = Create(size, Color.FromArgb(16, 116, 71), DrawConnected);
        Disconnected = Create(size, Color.FromArgb(72, 82, 96), DrawDisconnected);
        Connecting = Create(size, Color.FromArgb(139, 86, 5), DrawConnecting);
        Failed = Create(size, Color.FromArgb(158, 40, 56), DrawFailed);
    }

    private static Size GetTrayIconSize()
    {
        const int SmallIconWidth = 49;
        const int SmallIconHeight = 50;
        IntPtr tray = FindWindow("Shell_TrayWnd", null);
        if (tray != IntPtr.Zero)
        {
            uint dpi = GetDpiForWindow(tray);
            if (dpi > 0)
            {
                int width = GetSystemMetricsForDpi(SmallIconWidth, dpi);
                int height = GetSystemMetricsForDpi(SmallIconHeight, dpi);
                if (width > 0 && height > 0)
                    return new Size(width, height);
            }
        }
        return SystemInformation.SmallIconSize;
    }

    private static Icon Create(Size size, Color background, Action<Graphics, Pen> draw)
    {
        using (var bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb))
        using (var graphics = Graphics.FromImage(bitmap))
        using (var fill = new SolidBrush(background))
        using (var edge = new Pen(Color.FromArgb(220, 255, 255, 255), 1.4f))
        using (var stroke = new Pen(Color.White, 2.8f))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.ScaleTransform(size.Width / 32f, size.Height / 32f);
            graphics.FillEllipse(fill, 1.5f, 1.5f, 29, 29);
            graphics.DrawEllipse(edge, 1.5f, 1.5f, 29, 29);
            graphics.TranslateTransform(16, 16);
            stroke.StartCap = LineCap.Round;
            stroke.EndCap = LineCap.Round;
            stroke.LineJoin = LineJoin.Round;
            draw(graphics, stroke);

            IntPtr handle = bitmap.GetHicon();
            try
            {
                using (var borrowed = Icon.FromHandle(handle))
                    return (Icon)borrowed.Clone();
            }
            finally
            {
                DestroyIcon(handle);
            }
        }
    }

    private static void DrawConnected(Graphics graphics, Pen stroke)
    {
        graphics.RotateTransform(-45);
        DrawLinkEnds(graphics, stroke, 2);
        graphics.DrawLine(stroke, -5, 0, 5, 0);
    }

    private static void DrawDisconnected(Graphics graphics, Pen stroke)
    {
        graphics.RotateTransform(-45);
        DrawLinkEnds(graphics, stroke, 5);
        graphics.DrawLine(stroke, 0, -6, 0, 6);
    }

    private static void DrawLinkEnds(Graphics graphics, Pen stroke, int insideEdge)
    {
        using (var left = new GraphicsPath())
        using (var right = new GraphicsPath())
        {
            left.AddLine(-insideEdge, 4, -7, 4);
            left.AddArc(-11, -4, 8, 8, 90, 180);
            left.AddLine(-7, -4, -insideEdge, -4);
            right.AddLine(insideEdge, -4, 7, -4);
            right.AddArc(3, -4, 8, 8, 270, 180);
            right.AddLine(7, 4, insideEdge, 4);
            graphics.DrawPath(stroke, left);
            graphics.DrawPath(stroke, right);
        }
    }

    private static void DrawConnecting(Graphics graphics, Pen stroke)
    {
        graphics.DrawArc(stroke, -8, -8, 16, 16, -52, 286);
        graphics.DrawLines(stroke, new[] { new Point(0, -4), Point.Empty, new Point(4, 2) });
    }

    private static void DrawFailed(Graphics graphics, Pen stroke)
    {
        graphics.DrawLine(stroke, 0, -7, 0, 2);
        graphics.FillEllipse(Brushes.White, -1.6f, 5, 3.2f, 3.2f);
    }

    public void Dispose()
    {
        Connected.Dispose();
        Disconnected.Dispose();
        Connecting.Dispose();
        Failed.Dispose();
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string className, string windowName);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetricsForDpi(int index, uint dpi);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);
}
