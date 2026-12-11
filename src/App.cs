using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class Program
{
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern int RegisterWindowMessage(string name);
    public static readonly int WM_SHOWME = RegisterWindowMessage("Hawwilni.Show");

    [STAThread]
    static void Main(string[] args)
    {
        if (Array.IndexOf(args, "/uninstall") >= 0)
        {
            if (MessageBox.Show("تبي تحذف حوّلني من الجهاز؟", Installer.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign) == DialogResult.Yes)
            {
                Installer.Uninstall();
                MessageBox.Show("تم حذف حوّلني ✓", Installer.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information,
                    MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
            }
            return;
        }
        bool trayOnly = Array.IndexOf(args, "/tray") >= 0;
        bool isNew;
        using (var mutex = new Mutex(true, "Hawwilni", out isNew))
        {
            if (!isNew && Array.IndexOf(args, "/installed") >= 0)
            {
                // Started by Install(): wait for the old copy to exit.
                try { isNew = mutex.WaitOne(5000); } catch (AbandonedMutexException) { isNew = true; }
            }
            if (!isNew)
            {
                PostMessage((IntPtr)0xFFFF, WM_SHOWME, IntPtr.Zero, IntPtr.Zero); // HWND_BROADCAST: ask the running copy to open its window
                return;
            }
            Application.EnableVisualStyles();
            Application.Run(new TrayApp(!trayOnly));
        }
    }
}

class TrayApp : Form
{
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, int mods, int vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern int GetKeyboardLayoutList(int count, IntPtr[] list);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr w, IntPtr l);

    // After a conversion, switch the window's keyboard to the language just produced, so typing continues in it.
    // Does nothing if that language isn't installed.
    static void SwitchLayout(bool arabic)
    {
        var list = new IntPtr[GetKeyboardLayoutList(0, null)];
        GetKeyboardLayoutList(list.Length, list);
        int wanted = arabic ? 0x01 : 0x09; // primary language: LANG_ARABIC / LANG_ENGLISH
        foreach (IntPtr hkl in list)
            if (((long)hkl & 0x3FF) == wanted)
            {
                PostMessage(GetForegroundWindow(), 0x0050, IntPtr.Zero, hkl); // WM_INPUTLANGCHANGEREQUEST
                return;
            }
    }
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, int flags, IntPtr extra);

    // SendKeys drops Ctrl right after a hotkey, so press Ctrl+<key> directly.
    static void SendCtrl(Keys key)
    {
        Press(0x11, false);
        Press((byte)key, true);
        Press(0x11, true, true);
    }

    // Marked so WordTracker ignores our own keys. up=true sends key-down+up unless onlyUp.
    static void Press(byte key, bool up, bool onlyUp = false)
    {
        const int KEYUP = 2;
        if (!onlyUp) keybd_event(key, 0, 0, WordTracker.Marker);
        if (up) keybd_event(key, 0, KEYUP, WordTracker.Marker);
    }

    public const int MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_NOREPEAT = 0x4000;
    const int WM_HOTKEY = 0x0312, HOTKEY_ID = 1;

    static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Hawwilni", "settings.txt");

    int mods = MOD_CONTROL | MOD_SHIFT, vk = (int)Keys.Q;
    bool enabled = true, busy, showOnStart;
    readonly NotifyIcon tray = new NotifyIcon();
    MainWindow window;
    readonly WordTracker tracker = new WordTracker();
    string lastInput, lastOutput; // last selection conversion, for an exact round trip

    public bool HotkeyOn { get { return enabled; } }
    public string HotkeyLabel { get { return HotkeyText(mods, vk); } }
    public bool IsInstalled { get { return string.Equals(Path.GetFullPath(Application.ExecutablePath), Installer.ExePath, StringComparison.OrdinalIgnoreCase); } }

    public TrayApp(bool showWindow)
    {
        showOnStart = showWindow;
        // No ShowInTaskbar=false: it gives the form a hidden owner, and owned windows miss the broadcasts below.
        // The form is never shown (SetVisibleCore), so it never reaches the taskbar anyway.
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        LoadSettings();
        tracker.HotkeyVk = vk;
        tracker.HotkeyMods = mods;
        // Called from the keyboard hook: defer so the hook returns at once.
        tracker.WordDone = (typed, other) => { if (IsHandleCreated) BeginInvoke((Action)(() => ShowHint(LayoutGuess.LooksWrong(typed, other)))); };

        var menu = new ContextMenuStrip { RightToLeft = RightToLeft.Yes };
        menu.Items.Add("فتح", null, delegate { ShowWindow(); });
        menu.Items.Add("خروج", null, delegate { Close(); });

        tray.Icon = AppIcon;
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += delegate { ShowWindow(); };
        tray.Visible = true;
    }

    protected override void SetVisibleCore(bool value)
    {
        if (!IsHandleCreated)
        {
            CreateHandle();
            if (showOnStart) BeginInvoke((Action)ShowWindow);
        }
        base.SetVisibleCore(false); // this form only receives the hotkey; it is never shown
    }

    public void ShowWindow()
    {
        if (window == null || window.IsDisposed) window = new MainWindow(this);
        window.Show();
        if (window.WindowState == FormWindowState.Minimized) window.WindowState = FormWindowState.Normal;
        window.Activate();
    }

    // WinForms can recreate the window handle; the hotkey is bound to the handle, so re-register each time.
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (enabled && !RegisterHotKey(Handle, HOTKEY_ID, mods | MOD_NOREPEAT, vk))
            BeginInvoke((Action)delegate { MessageBox.Show("الاختصار " + HotkeyLabel + " مستخدم من برنامج ثاني، غيّره من نافذة حوّلني.", "حوّلني"); });
        UpdateTooltip();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        UnregisterHotKey(Handle, HOTKEY_ID);
        base.OnHandleDestroyed(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        tray.Visible = false;
        tracker.Dispose();
        base.OnFormClosed(e);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Program.WM_SHOWME) { ShowWindow(); return; }
        if (m.Msg == Installer.WM_EXIT) { Close(); return; } // Setup is replacing us: exit cleanly so the tray icon goes too
        if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_ID)
        {
            if (!busy) // DoEvents inside ConvertSelection can deliver a second hotkey
            {
                busy = true;
                try { ConvertSelection(); }
                finally { busy = false; }
            }
        }
        base.WndProc(ref m);
    }

    void ConvertSelection()
    {
        // Held Shift/Alt would turn our Ctrl+C into e.g. Ctrl+Shift+C (DevTools in browsers).
        int[] held = { 0x10, 0x11, 0x12, 0x5B, 0x5C, vk };
        var deadline = DateTime.Now.AddSeconds(1);
        while (DateTime.Now < deadline && Array.Exists(held, k => (GetAsyncKeyState(k) & 0x8000) != 0))
        {
            Application.DoEvents(); // keep pumping: our keyboard hook lives on this thread
            Thread.Sleep(5);
        }

        string saved = null;
        try
        {
            // shortcut: only text clipboard content is restored; images/files on the clipboard are lost after a conversion.
            if (Clipboard.ContainsText()) saved = Clipboard.GetText();

            int erase; string replacement;
            if (tracker.ConvertLastWord(out erase, out replacement))
            {
                // Erase the last word (and spaces after it) as typed, then paste it converted.
                for (int i = 0; i < erase; i++) Press(0x08, true);
                Clipboard.SetText(replacement);
                SendCtrl(Keys.V);
                SwitchLayout(Converter.HasArabic(replacement));
                RestoreLater(saved);
                ShowHint(false);
                return;
            }

            // Don't clear the clipboard or block the thread: the clipboard owner must keep pumping messages
            // or the other app's copy stalls. Watch the sequence number instead.
            uint seq = GetClipboardSequenceNumber();
            SendCtrl(Keys.C);
            var until = DateTime.Now.AddMilliseconds(1000);
            while (GetClipboardSequenceNumber() == seq && DateTime.Now < until)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }
            if (GetClipboardSequenceNumber() == seq) return; // nothing selected, clipboard untouched

            string selected = Clipboard.ContainsText() ? Clipboard.GetText() : null;
            if (string.IsNullOrEmpty(selected)) { Restore(saved); return; }

            // Converting back the text we just produced returns the exact original (letters like لا are ambiguous).
            string result = selected == lastOutput && lastInput != null ? lastInput : Converter.Convert(selected);
            lastInput = selected;
            lastOutput = result;
            Clipboard.SetText(result);
            SendCtrl(Keys.V);
            SwitchLayout(Converter.HasArabic(result));
            RestoreLater(saved);
        }
        catch (ExternalException)
        {
            Restore(saved); // clipboard locked by another app; give up this time
        }
    }

    static void RestoreLater(string saved)
    {
        var t = new System.Windows.Forms.Timer { Interval = 800 }; // long text: give slow apps time to read the paste
        t.Tick += delegate { t.Dispose(); Restore(saved); };
        t.Start();
    }

    static void Restore(string saved)
    {
        try
        {
            if (saved != null) Clipboard.SetText(saved);
            else Clipboard.Clear();
        }
        catch (ExternalException) { }
    }

    public void SetEnabled(bool on)
    {
        if (on == enabled) return;
        if (on && !RegisterHotKey(Handle, HOTKEY_ID, mods | MOD_NOREPEAT, vk))
        {
            MessageBox.Show("الاختصار " + HotkeyLabel + " مستخدم من برنامج ثاني، اختر غيره", "حوّلني");
            return;
        }
        if (!on) UnregisterHotKey(Handle, HOTKEY_ID);
        enabled = on;
        SaveSettings();
        UpdateTooltip();
    }

    public void ChangeHotkey()
    {
        using (var dlg = new HotkeyDialog(mods, vk))
        {
            if (dlg.ShowDialog() != DialogResult.OK) return;
            if (enabled)
            {
                UnregisterHotKey(Handle, HOTKEY_ID);
                if (!RegisterHotKey(Handle, HOTKEY_ID, dlg.Mods | MOD_NOREPEAT, dlg.Vk))
                {
                    RegisterHotKey(Handle, HOTKEY_ID, mods | MOD_NOREPEAT, vk);
                    MessageBox.Show("الاختصار مستخدم من برنامج ثاني، اختر غيره", "حوّلني");
                    return;
                }
            }
            mods = tracker.HotkeyMods = dlg.Mods;
            vk = tracker.HotkeyVk = dlg.Vk;
            SaveSettings();
            UpdateTooltip();
        }
    }

    // Install this copy (same as Setup.exe does), then hand over to the installed copy.
    public void Install()
    {
        try
        {
            string problems = Installer.Install(File.ReadAllBytes(Application.ExecutablePath));
            if (problems != null) MessageBox.Show("تم التثبيت، بس ما قدرت أسوي الاختصار:\n" + problems, Installer.AppName);
        }
        catch (Exception ex)
        {
            MessageBox.Show("ما قدرت أثبّت البرنامج:\n" + ex.GetBaseException().Message, Installer.AppName);
            return;
        }
        Process.Start(Installer.ExePath, "/installed");
        Close();
    }

    // The exe's own icon (the Ruqaa ح), with a fallback for safety.
    public static readonly Icon AppIcon = LoadAppIcon();
    static Icon LoadAppIcon()
    {
        try { return Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application; }
        catch (Exception) { return SystemIcons.Application; }
    }

    // The only "smart" behaviour: an orange dot on the tray icon when a finished word looks typed on the wrong layout.
    bool hinting;
    static readonly Icon HintIcon = MakeHintIcon();
    void ShowHint(bool on)
    {
        if (on == hinting) return;
        hinting = on;
        tray.Icon = on ? HintIcon : AppIcon;
        UpdateTooltip();
    }

    static Icon MakeHintIcon()
    {
        using (var bmp = new Bitmap(32, 32))
        {
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.DrawIcon(AppIcon, new Rectangle(0, 0, 32, 32));
                g.FillEllipse(Brushes.DarkOrange, 17, 17, 14, 14);
                g.DrawEllipse(new Pen(Color.White, 2), 17, 17, 14, 14);
            }
            return Icon.FromHandle(bmp.GetHicon()); // shortcut: handle never destroyed; one icon for the app's lifetime
        }
    }

    void UpdateTooltip() { tray.Text = hinting ? "يمكن تكتب بلغة غلط؟ اضغط " + HotkeyLabel : "حوّلني: " + (enabled ? HotkeyLabel : "موقوف"); }

    public static string HotkeyText(int m, int k)
    {
        string s = "";
        if ((m & MOD_CONTROL) != 0) s += "Ctrl+";
        if ((m & MOD_ALT) != 0) s += "Alt+";
        if ((m & MOD_SHIFT) != 0) s += "Shift+";
        return s + (Keys)k;
    }

    // Settings line: <modifiers>,<virtualKey>,<enabled 1|0>
    void LoadSettings()
    {
        try
        {
            string[] p = File.ReadAllText(SettingsPath).Trim().Split(',');
            int m = int.Parse(p[0]), k = int.Parse(p[1]);
            if ((m & (MOD_ALT | MOD_CONTROL | MOD_SHIFT)) != 0 && k > 0) { mods = m; vk = k; }
            if (p.Length > 2) enabled = p[2] != "0";
        }
        catch (Exception) { } // missing or invalid: keep the defaults
    }

    void SaveSettings()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
        File.WriteAllText(SettingsPath, mods + "," + vk + "," + (enabled ? "1" : "0"));
    }

}

class HotkeyDialog : Form
{
    public int Mods, Vk;
    readonly TextBox box = new TextBox { ReadOnly = true, Width = 220, Left = 20, Top = 40, TextAlign = HorizontalAlignment.Center };
    readonly Button ok = new Button { Text = "حفظ", DialogResult = DialogResult.OK, Left = 20, Top = 80, FlatStyle = FlatStyle.Flat };

    public HotkeyDialog(int mods, int vk)
    {
        Mods = mods; Vk = vk;
        Text = "تخصيص الاختصار";
        RightToLeft = RightToLeft.Yes;
        BackColor = Color.FromArgb(43, 43, 43);
        ForeColor = Color.FromArgb(235, 235, 235);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(260, 120);
        KeyPreview = true;

        Controls.Add(new Label { Text = "اضغط الاختصار الجديد:", Left = 20, Top = 12, Width = 220 });
        box.Text = TrayApp.HotkeyText(mods, vk);
        Controls.Add(box);
        Controls.Add(ok);
        var cancel = new Button { Text = "إلغاء", DialogResult = DialogResult.Cancel, Left = 140, Top = 80, FlatStyle = FlatStyle.Flat };
        Controls.Add(cancel);
        CancelButton = cancel;
        KeyDown += OnKey;
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        e.SuppressKeyPress = true;
        e.Handled = true;
        Keys k = e.KeyCode;
        if (k == Keys.ShiftKey || k == Keys.ControlKey || k == Keys.Menu || k == Keys.LWin || k == Keys.RWin) return;
        int m = (e.Control ? TrayApp.MOD_CONTROL : 0) | (e.Alt ? TrayApp.MOD_ALT : 0) | (e.Shift ? TrayApp.MOD_SHIFT : 0);
        if (m == 0) { box.Text = "لازم Ctrl أو Alt أو Shift مع زر"; ok.Enabled = false; return; }
        Mods = m; Vk = (int)k;
        box.Text = TrayApp.HotkeyText(m, Vk);
        ok.Enabled = true;
    }
}
