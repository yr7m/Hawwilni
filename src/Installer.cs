using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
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

    public static void Install(byte[] exe)
    {
        StopRunningCopies();
        Directory.CreateDirectory(Dir);
        File.WriteAllBytes(ExePath, exe);

        CreateShortcut(StartMenuLink);
        CreateShortcut(DesktopLink);
        SetStartup(true, ExePath);

        using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
        {
            k.SetValue("DisplayName", AppName);
            k.SetValue("DisplayIcon", ExePath);
            k.SetValue("DisplayVersion", "1.0");
            k.SetValue("InstallLocation", Dir);
            k.SetValue("UninstallString", "\"" + ExePath + "\" /uninstall");
            k.SetValue("EstimatedSize", exe.Length / 1024, RegistryValueKind.DWord);
            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }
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

    static void CreateShortcut(string lnkPath)
    {
        Type shellType = Type.GetTypeFromProgID("WScript.Shell");
        object shell = Activator.CreateInstance(shellType);
        object lnk = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
        Type t = lnk.GetType();
        t.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { ExePath });
        t.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { Dir });
        t.InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { ExePath + ",0" });
        t.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
    }
}
