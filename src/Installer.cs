using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Runtime.InteropServices;
using Microsoft.Win32;

// Per-user install (no admin prompt): %LOCALAPPDATA%\Programs\Hawwilni, Start menu + Desktop shortcuts,
// start with Windows, and an entry in Settings > Apps so it can be uninstalled from there.
public static class Installer
{
    public const string AppName = "حوّلني";
    public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Hawwilni");
    public static readonly string ExePath = Path.Combine(Dir, "Hawwilni.exe");
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "Hawwilni";
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Hawwilni";

    static string StartMenuLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk"); } }
    static string DesktopLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk"); } }

    // Returns what could not be done (shortcuts), or null when everything worked.
    public static string Install(byte[] exe)
    {
        StopRunningCopies();
        Directory.CreateDirectory(Dir);
        File.WriteAllBytes(ExePath, exe);

        SetStartup(true, ExePath);
        string problems = null;
        // A shortcut is a convenience: a blocked Desktop (antivirus folder protection) must not stop the install.
        foreach (var lnk in new[] { DesktopLink, StartMenuLink })
            try { CreateShortcut(lnk, ExePath, Dir); }
            catch (Exception ex) { problems += Path.GetFileName(Path.GetDirectoryName(lnk)) + ": " + ex.GetBaseException().Message + "\n"; }

        using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
        {
            k.SetValue("DisplayName", AppName);
            k.SetValue("DisplayIcon", ExePath);
            k.SetValue("DisplayVersion", "1.1");
            k.SetValue("InstallLocation", Dir);
            k.SetValue("UninstallString", "\"" + ExePath + "\" /uninstall");
            k.SetValue("EstimatedSize", exe.Length / 1024, RegistryValueKind.DWord);
            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }
        return problems;
    }

    public static void Uninstall()
    {
        StopRunningCopies();
        File.Delete(StartMenuLink);
        File.Delete(DesktopLink);
        SetStartup(false, null);
        Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
        string settings = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Hawwilni");
        if (Directory.Exists(settings)) Directory.Delete(settings, true);
        // The running exe can't delete itself: let a hidden cmd remove the folder after we exit.
        Process.Start(new ProcessStartInfo("cmd.exe", "/c timeout /t 2 /nobreak >nul & rmdir /s /q \"" + Dir + "\"")
        { CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden, UseShellExecute = false });
    }

    public static bool IsStartupEnabled()
    {
        using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
            return key != null && key.GetValue(RunName) != null;
    }

    public static void SetStartup(bool on, string exe)
    {
        using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
        {
            if (on) key.SetValue(RunName, "\"" + exe + "\" /tray"); // start hidden in the tray
            else key.DeleteValue(RunName, false);
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr w, IntPtr l);
    public static readonly int WM_EXIT = RegisterWindowMessage("Hawwilni.Exit");

    // Other running Hawwilni copies hold the exe open; stop them so the file can be replaced or removed.
    // Ask first: a killed copy leaves its tray icon behind until the mouse passes over it.
    static void StopRunningCopies()
    {
        int me = Process.GetCurrentProcess().Id;
        PostMessage((IntPtr)0xFFFF, WM_EXIT, IntPtr.Zero, IntPtr.Zero); // HWND_BROADCAST
        foreach (var p in Process.GetProcessesByName("Hawwilni"))
        {
            if (p.Id == me) continue;
            try { if (!p.WaitForExit(3000)) { p.Kill(); p.WaitForExit(3000); } } catch (Exception) { }
        }
    }

    // Through the shell's own IShellLink, not WScript.Shell: antivirus and company policies often turn
    // Windows Script Host off, which made Setup fail on some machines.
    public static void CreateShortcut(string lnkPath, string target, string workDir)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(lnkPath)); // a redirected Desktop (OneDrive) may not exist yet
        var link = (IShellLinkW)new ShellLink();
        link.SetPath(target);
        link.SetWorkingDirectory(workDir);
        link.SetIconLocation(target, 0);
        ((IPersistFile)link).Save(lnkPath, true);
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int cch, IntPtr findData, int flags);
        void GetIDList(out IntPtr pidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int cch);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int cch);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int cch);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int showCmd);
        void SetShowCmd(int showCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int cch, out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, int reserved);
        void Resolve(IntPtr hwnd, int flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }
}
