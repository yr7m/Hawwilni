using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

class MainWindow : Form
{
    static readonly Color Bg = Color.FromArgb(43, 43, 43), Fg = Color.FromArgb(235, 235, 235), Muted = Color.FromArgb(150, 150, 150);
    static PrivateFontCollection fonts; // kept alive for the process: GDI+ reads the font memory lazily

    readonly TrayApp app;
    const int Top0 = 0; // offset of everything below the title
    readonly Font titleFont;
    readonly Button hotkeyButton;

    public MainWindow(TrayApp app)
    {
        this.app = app;
        Text = "حوّلني";
        Icon = TrayApp.AppIcon;
        RightToLeft = RightToLeft.Yes;
        BackColor = Bg;
        ForeColor = Fg;
        Font = new Font("Segoe UI", 10f);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(340, Top0 + (app.IsInstalled ? 300 : 350) + 30);
        DoubleBuffered = true;
        titleFont = LoadRuqaa(44f);

        Controls.Add(new Label { Text = "حدد النص في أي برنامج واضغط الاختصار", ForeColor = Muted, AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, Bounds = new Rectangle(20, Top0 + 110, 300, 22) });

        var enabled = MakeCheck("تفعيل الاختصار", Top0 + 150, app.HotkeyOn);
        enabled.CheckedChanged += delegate { app.SetEnabled(enabled.Checked); enabled.Checked = app.HotkeyOn; };

        hotkeyButton = MakeButton("", Top0 + 190);
        hotkeyButton.Click += delegate { app.ChangeHotkey(); UpdateHotkeyText(); };
        UpdateHotkeyText();

        var startup = MakeCheck("يشتغل مع الويندوز", Top0 + 240, Installer.IsStartupEnabled());
        startup.CheckedChanged += delegate { Installer.SetStartup(startup.Checked, Application.ExecutablePath); };

        if (!app.IsInstalled)
        {
            var install = MakeButton("تثبيت في الجهاز", Top0 + 290);
            install.BackColor = Color.FromArgb(70, 110, 90);
            install.Click += delegate { app.Install(); };
        }

        Controls.Add(new Label { Text = "صنع من قبل عوبد", ForeColor = Color.FromArgb(120, 120, 120), Font = LoadRuqaa(14f), UseCompatibleTextRendering = true /* GDI+: the embedded font is invisible to GDI */, AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, Bounds = new Rectangle(0, ClientSize.Height - 36, ClientSize.Width, 32) });
    }

    void UpdateHotkeyText() { hotkeyButton.Text = "تخصيص الاختصار:  " + app.HotkeyLabel; }

    CheckBox MakeCheck(string text, int top, bool value)
    {
        var c = new CheckBox { Text = text, Checked = value, FlatStyle = FlatStyle.Flat, ForeColor = Fg, Bounds = new Rectangle(40, top, 260, 28) };
        Controls.Add(c);
        return c;
    }

    Button MakeButton(string text, int top)
    {
        var b = new Button { Text = text, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(60, 60, 60), ForeColor = Fg, Bounds = new Rectangle(40, top, 260, 36), Cursor = Cursors.Hand };
        b.FlatAppearance.BorderColor = Color.FromArgb(85, 85, 85);
        Controls.Add(b);
        return b;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var brush = new SolidBrush(Fg))
        using (var fmt = new StringFormat(StringFormatFlags.DirectionRightToLeft) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            e.Graphics.DrawString("حوّلني", titleFont, brush, new RectangleF(0, Top0 + 5, ClientSize.Width, 95), fmt);
    }

    // Paint the Windows 11 title bar the same gray as the page so they look like one surface.
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int dark = 1, caption = Bg.B << 16 | Bg.G << 8 | Bg.R, text = Fg.B << 16 | Fg.G << 8 | Fg.R; // COLORREF is 0x00BBGGRR
        DwmSetWindowAttribute(Handle, 20, ref dark, 4);    // DWMWA_USE_IMMERSIVE_DARK_MODE
        DwmSetWindowAttribute(Handle, 35, ref caption, 4); // DWMWA_CAPTION_COLOR (Windows 11)
        DwmSetWindowAttribute(Handle, 34, ref caption, 4); // DWMWA_BORDER_COLOR
        DwmSetWindowAttribute(Handle, 36, ref text, 4);    // DWMWA_TEXT_COLOR
    }

    // The font is embedded in the exe so nothing needs installing.
    static Font LoadRuqaa(float size)
    {
        try
        {
            if (fonts == null)
            {
                byte[] data;
                using (var s = typeof(MainWindow).Assembly.GetManifestResourceStream("Ruqaa.ttf"))
                {
                    data = new byte[s.Length];
                    s.Read(data, 0, data.Length);
                }
                IntPtr mem = Marshal.AllocCoTaskMem(data.Length); // never freed: the font lives as long as the app
                Marshal.Copy(data, 0, mem, data.Length);
                fonts = new PrivateFontCollection();
                fonts.AddMemoryFont(mem, data.Length);
            }
            return new Font(fonts.Families[0], size);
        }
        catch (Exception)
        {
            return new Font("Segoe UI", size * 0.6f, FontStyle.Bold); // fallback if the resource is missing
        }
    }
}
