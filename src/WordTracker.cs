using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

// Remembers the keys typed since the last click, navigation key or window switch, so the hotkey can
// convert the last word by the keys actually pressed: converting back always gives the original.
// Memory only, never saved; capped at 300 keys.
class WordTracker : IDisposable
{
    // One key press: what it typed, and which US key it was (by position, so any layout works).
    public class Stroke { public string Text; public char Key; }

    // Our own injected keys (backspaces, Ctrl+C/V) carry this marker and are ignored.
    public static readonly IntPtr Marker = (IntPtr)0x48574C4E;

    delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);
    [StructLayout(LayoutKind.Sequential)] struct KBDLLHOOKSTRUCT { public int vkCode, scanCode, flags, time; public IntPtr extra; }

    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, HookProc fn, IntPtr mod, int thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int n, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string name);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr hWnd, IntPtr pid);
    [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(int thread);
    [DllImport("user32.dll")] static extern IntPtr LoadKeyboardLayout(string id, int flags);
    [DllImport("user32.dll")] static extern int MapVirtualKeyEx(int code, int mapType, IntPtr hkl);
    [DllImport("user32.dll")] static extern short GetKeyState(int vk);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ToUnicodeEx(int vk, int scan, byte[] state, StringBuilder buf, int size, int flags, IntPtr hkl);

    const int WH_KEYBOARD_LL = 13, WH_MOUSE_LL = 14, WM_KEYDOWN = 0x100, WM_SYSKEYDOWN = 0x104;
    const int WM_LBUTTONDOWN = 0x201, WM_RBUTTONDOWN = 0x204, WM_MBUTTONDOWN = 0x207;

    readonly HookProc keyProc, mouseProc; // kept as fields so the GC doesn't collect the callbacks
    readonly IntPtr keyHook, mouseHook;
    readonly IntPtr usLayout = LoadKeyboardLayout("00000409", 0x80); // KLF_NOTELLSHELL; used only to name keys
    readonly List<Stroke> strokes = new List<Stroke>();
    IntPtr window;
    public int HotkeyVk, HotkeyMods; // MOD_ALT=1, MOD_CONTROL=2, MOD_SHIFT=4
    public Action<string, string> WordDone; // (word as typed, same keys on the other layout), fired when a space ends a word

    public WordTracker()
    {
        keyProc = OnKey;
        mouseProc = OnMouse;
        IntPtr mod = GetModuleHandle(Process.GetCurrentProcess().MainModule.ModuleName);
        keyHook = SetWindowsHookEx(WH_KEYBOARD_LL, keyProc, mod, 0);
        mouseHook = SetWindowsHookEx(WH_MOUSE_LL, mouseProc, mod, 0);
    }

    // Converts the last typed word in place. erase = characters to delete before the caret, text = what to put there.
    public bool ConvertLastWord(out int erase, out string text)
    {
        window = GetForegroundWindow();
        return ConvertLastWord(strokes, out erase, out text);
    }

    public static bool ConvertLastWord(List<Stroke> s, out int erase, out string text)
    {
        int end = s.Count;
        while (end > 0 && s[end - 1].Text == " ") end--;
        int start = end;
        while (start > 0 && s[start - 1].Text != " ") start--;
        erase = 0; text = "";
        if (start == end) return false;

        var word = new StringBuilder();
        for (int i = start; i < end; i++) word.Append(s[i].Text);
        bool toEnglish = Converter.HasArabic(word.ToString());

        var result = new StringBuilder();
        for (int i = start; i < s.Count; i++)
        {
            erase += s[i].Text.Length;
            if (i < end && s[i].Key != '\0')
                s[i].Text = toEnglish ? s[i].Key.ToString() : Converter.Convert(s[i].Key.ToString());
            result.Append(s[i].Text);
        }
        text = result.ToString();
        return true;
    }

    public static void Add(List<Stroke> s, string text, char key)
    {
        s.Add(new Stroke { Text = text, Key = key });
        if (s.Count > 300) s.RemoveRange(0, s.Count - 300);
    }

    // Backspace deletes one character; لا is two characters from one key, so it leaves ل (the g key).
    public static void Backspace(List<Stroke> s)
    {
        if (s.Count == 0) return;
        Stroke last = s[s.Count - 1];
        if (last.Text.Length <= 1) { s.RemoveAt(s.Count - 1); return; }
        last.Text = last.Text.Substring(0, last.Text.Length - 1);
        last.Key = Converter.HasArabic(last.Text) ? Converter.Convert(last.Text)[0] : last.Text[0];
    }

    IntPtr OnMouse(int n, IntPtr w, IntPtr l)
    {
        int msg = w.ToInt32();
        if (n >= 0 && (msg == WM_LBUTTONDOWN || msg == WM_RBUTTONDOWN || msg == WM_MBUTTONDOWN)) strokes.Clear(); // caret moved
        return CallNextHookEx(mouseHook, n, w, l);
    }

    IntPtr OnKey(int n, IntPtr w, IntPtr l)
    {
        int msg = w.ToInt32();
        if (n >= 0 && (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN))
        {
            var k = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(l, typeof(KBDLLHOOKSTRUCT));
            if (k.extra != Marker) Record(k.vkCode, k.scanCode);
        }
        return CallNextHookEx(keyHook, n, w, l);
    }

    static bool Down(int vk) { return (GetAsyncKeyState(vk) & 0x8000) != 0; } // live state; GetKeyState is stale inside a low-level hook

    void Record(int vk, int scan)
    {
        // A different window means a different text field: forget what was typed. Checked first so even the hotkey sees it.
        IntPtr fg = GetForegroundWindow();
        if (fg != window) { strokes.Clear(); window = fg; }

        int mods = (Down(0x12) ? 1 : 0) | (Down(0x11) ? 2 : 0) | (Down(0x10) ? 4 : 0);
        if (vk == HotkeyVk && mods == HotkeyMods) return; // the hotkey itself must not clear what we are about to convert
        if (vk >= 0x10 && vk <= 0x12 || vk >= 0xA0 && vk <= 0xA5 || vk == 0x14 || vk == 0x5B || vk == 0x5C) return; // modifiers, caps lock

        if (vk == 0x08) { Backspace(strokes); return; }
        if (Down(0x11) || Down(0x12) || Down(0x5B) || Down(0x5C)) { strokes.Clear(); return; } // shortcuts like Ctrl+V, Alt+Tab

        var state = new byte[256];
        if (Down(0x10)) state[0x10] = 0x80;
        if ((GetKeyState(0x14) & 1) != 0) state[0x14] = 1; // shortcut: caps lock toggle can lag inside the hook; fine for letters typed after it settles
        IntPtr hkl = (GetKeyboardLayout(GetWindowThreadProcessId(fg, IntPtr.Zero)));
        string typed = KeyText(vk, scan, state, hkl);
        if (typed == null) { strokes.Clear(); return; } // Enter, Tab, arrows, Home, Delete... the caret moved or the line ended

        if (scan == 0) scan = MapVirtualKeyEx(vk, 0, hkl); // synthetic keys may carry no scan code: derive the position
        int usVk = scan == 0 ? 0 : MapVirtualKeyEx(scan, 3, usLayout); // MAPVK_VSC_TO_VK_EX: same physical key on the US layout
        string us = usVk == 0 ? null : KeyText(usVk, scan, state, usLayout);
        Add(strokes, typed, us != null && us.Length == 1 ? us[0] : '\0');

        string word, other;
        if (typed == " " && WordDone != null && LastWord(strokes, out word, out other)) WordDone(word, other);
    }

    // The last word before trailing spaces, as typed and as its keys give on the other layout. Changes nothing.
    public static bool LastWord(List<Stroke> s, out string typed, out string other)
    {
        int end = s.Count;
        while (end > 0 && s[end - 1].Text == " ") end--;
        int start = end;
        while (start > 0 && s[start - 1].Text != " ") start--;
        var t = new StringBuilder();
        var o = new StringBuilder();
        for (int i = start; i < end; i++) t.Append(s[i].Text);
        bool toEnglish = Converter.HasArabic(t.ToString());
        for (int i = start; i < end; i++)
            o.Append(s[i].Key == '\0' ? s[i].Text : toEnglish ? s[i].Key.ToString() : Converter.Convert(s[i].Key.ToString()));
        typed = t.ToString();
        other = o.ToString();
        return start < end;
    }

    static string KeyText(int vk, int scan, byte[] state, IntPtr hkl)
    {
        var buf = new StringBuilder(8);
        int count = ToUnicodeEx(vk, scan, state, buf, buf.Capacity, 4, hkl); // flag 4: don't disturb dead-key state
        return count > 0 && buf[0] >= ' ' ? buf.ToString(0, count) : null;
    }

    public void Dispose()
    {
        UnhookWindowsHookEx(keyHook);
        UnhookWindowsHookEx(mouseHook);
    }
}
