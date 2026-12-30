using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Microsoft.Win32;

internal sealed class TrayMenu : ContextMenuStrip
{
    private readonly ToolStripMenuItem header;
    private readonly ToolStripMenuItem toggle;
    private readonly ToolStripMenuItem details;
    private readonly ToolStripMenuItem startup;
    private readonly MenuRenderer painter;
    private readonly Font menuFont = new Font("Segoe UI", 9f);
    private readonly Font titleFont = new Font("Segoe UI Semibold", 9f);

    internal TrayMenu(Action onToggle, Action onDetails, Action onQuit)
    {
        SuspendLayout();
        Font = menuFont;
        ShowImageMargin = false;
        ShowCheckMargin = false;
        DropShadowEnabled = true;
        painter = new MenuRenderer(MenuColors.Current());
        Renderer = painter;

        using (Graphics screen = Graphics.FromHwnd(IntPtr.Zero))
        {
            float scale = screen.DpiX / 96f;
            int verticalPadding = (int)Math.Round(4 * scale);
            header = new ToolStripMenuItem("smalllab") {
                Enabled = false, Font = titleFont, AutoSize = false,
                Size = new Size((int)Math.Round(164 * scale), (int)Math.Round(29 * scale))
            };
            toggle = CreateAction("开启隧道", onToggle, verticalPadding);
            details = CreateAction("查看错误", onDetails, verticalPadding);
            startup = CreateAction("开机自启：未开启", ToggleStartup, verticalPadding);
            Items.AddRange(new ToolStripItem[] {
                header, new ToolStripSeparator(), toggle, details, new ToolStripSeparator(), startup,
                CreateAction("退出", onQuit, verticalPadding)
            });
        }

        Opening += (sender, args) => { RefreshStartup(); RefreshTheme(); };
        SizeChanged += (sender, args) => RoundBounds();
        ResumeLayout();
        RefreshTheme();
    }

    internal void UpdateState(string status, string action, bool showError)
    {
        header.Text = "smalllab · " + status;
        toggle.Text = action;
        details.Available = showError;
    }

    private void RefreshStartup()
    {
        try
        {
            startup.Checked = StartupRegistration.IsEnabled();
            startup.Text = startup.Checked ? "开机自启：已开启" : "开机自启：未开启";
            startup.Enabled = true;
        }
        catch (Exception)
        {
            startup.Text = "开机自启：无法读取";
            startup.Enabled = false;
        }
    }

    private void ToggleStartup()
    {
        try
        {
            StartupRegistration.SetEnabled(!StartupRegistration.IsEnabled());
        }
        catch (Exception exception)
        {
            MessageBox.Show("无法修改开机自启设置：\n\n" + exception.Message, "smalllab 隧道",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        RefreshStartup();
    }

    private static ToolStripMenuItem CreateAction(string title, Action click, int verticalPadding)
    {
        return new ToolStripMenuItem(title, null, (sender, args) => click()) {
            Padding = new Padding(0, verticalPadding, 0, verticalPadding)
        };
    }

    private void RefreshTheme()
    {
        painter.Colors = MenuColors.Current();
        BackColor = painter.Colors.Surface;
        RoundBounds();
        Invalidate();
    }

    private void RoundBounds()
    {
        Region previous = Region;
        if (Width > 2 && Height > 2 && !SystemInformation.HighContrast)
        {
            using (var path = MenuRenderer.RoundRectangle(ClientRectangle, Font.Height / 2f))
                Region = new Region(path);
        }
        else
        {
            Region = null;
        }
        if (previous != null)
            previous.Dispose();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            menuFont.Dispose();
            titleFont.Dispose();
        }
    }
}

internal sealed class MenuRenderer : ToolStripRenderer
{
    internal MenuColors Colors;

    internal MenuRenderer(MenuColors colors) { Colors = colors; }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        using (var fill = new SolidBrush(Colors.Surface))
            e.Graphics.FillRectangle(fill, e.AffectedBounds);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        var bounds = new RectangleF(0.5f, 0.5f, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        float radius = SystemInformation.HighContrast ? 0 : e.ToolStrip.Font.Height / 2f;
        using (var border = new Pen(Colors.Border))
        using (var path = RoundRectangle(bounds, radius))
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.DrawPath(border, path);
        }
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Enabled || (!e.Item.Selected && !e.Item.Pressed))
            return;

        float inset = Math.Max(3, e.Item.Font.Height / 4);
        var bounds = new RectangleF(inset, 1, e.Item.Width - inset * 2, e.Item.Height - 2);
        using (var fill = new SolidBrush(Colors.Hover))
        using (var path = RoundRectangle(bounds, e.Item.Font.Height / 3f))
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.FillPath(fill, path);
        }
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        int left = e.TextFont.Height;
        Color text = !e.Item.Enabled ? Colors.Secondary : e.Item.Selected ? Colors.SelectedText : Colors.Text;
        TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont,
            new Rectangle(left, 0, e.Item.Width - left * 2, e.Item.Height), text,
            TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        int inset = e.ToolStrip.Font.Height / 2;
        int center = e.Item.Height / 2;
        using (var pen = new Pen(Colors.Divider))
            e.Graphics.DrawLine(pen, inset, center, e.Item.Width - inset, center);
    }

    internal static GraphicsPath RoundRectangle(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        float diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        if (diameter <= 0)
        {
            path.AddRectangle(bounds);
            return path;
        }
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }
}

internal sealed class MenuColors
{
    internal Color Surface, Border, Divider, Text, Secondary, Hover, SelectedText;

    internal static MenuColors Current()
    {
        if (SystemInformation.HighContrast)
            return new MenuColors {
                Surface = SystemColors.Menu, Border = SystemColors.MenuText, Divider = SystemColors.MenuText,
                Text = SystemColors.MenuText, Secondary = SystemColors.MenuText,
                Hover = SystemColors.Highlight, SelectedText = SystemColors.HighlightText
            };
        const string personalization = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        return ForTheme(!Object.Equals(Registry.GetValue(personalization, "AppsUseLightTheme", 1), 0));
    }

    internal static MenuColors ForTheme(bool light)
    {
        if (light)
            return new MenuColors {
                Surface = Color.White, Border = Color.FromArgb(218, 221, 226), Divider = Color.FromArgb(224, 227, 231),
                Text = Color.FromArgb(32, 35, 40), Secondary = Color.FromArgb(98, 105, 115),
                Hover = Color.FromArgb(240, 242, 245), SelectedText = Color.FromArgb(32, 35, 40)
            };
        return new MenuColors {
            Surface = Color.FromArgb(31, 32, 35), Border = Color.FromArgb(73, 76, 82), Divider = Color.FromArgb(62, 65, 71),
            Text = Color.FromArgb(239, 240, 242), Secondary = Color.FromArgb(175, 179, 186),
            Hover = Color.FromArgb(52, 55, 61), SelectedText = Color.FromArgb(239, 240, 242)
        };
    }
}
