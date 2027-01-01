using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Win32;

namespace Undock.Win;

/// <summary>Keeps one copy of the app in the person's own programs folder, so starting with Windows cannot break when a download is moved.</summary>
static class Install
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Undock");
    public static readonly string Target = Path.Combine(Folder, "Undock.exe");
    static string Shortcut => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Undock.lnk");
    public static bool Installed => string.Equals(Environment.ProcessPath, Target, StringComparison.OrdinalIgnoreCase);

    static Version VersionOf(string file)
    {
        try { var v = FileVersionInfo.GetVersionInfo(file); return new(v.FileMajorPart, v.FileMinorPart, v.FileBuildPart); } catch (Exception) { return new(0, 0, 0); }
    }

    /// <summary>When the installed Undock is this version or newer, opens that one. An old download must never replace it.</summary>
    public static bool OpenInstalled(string[] args)
    {
        if (Installed || Environment.ProcessPath is not { } me || !File.Exists(Target) || VersionOf(Target) < VersionOf(me)) return false;
        try { Process.Start(new ProcessStartInfo(Target, string.Join(' ', args)) { UseShellExecute = false }); return true; }
        catch (Win32Exception) { return false; }
    }

    /// <summary>Versions before 1.4 do replace a newer one when opened, so an old Undock.exe left on the desktop is brought up to date.</summary>
    public static void RefreshDesktopCopy()
    {
        var old = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Undock.exe");
        if (!Installed || !File.Exists(old) || VersionOf(old) >= VersionOf(Target)) return;
        for (int i = 0; i < 20; i++)
            try { File.Copy(Target, old, true); Log.Write("Updated the old Undock.exe on the desktop"); return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(500); }
        Log.Write("Could not update the old Undock.exe on the desktop");
    }

    /// <summary>Copies this exe into place and starts that copy. False means carry on from here.</summary>
    public static bool CopyAndStart()
    {
        if (Installed || Environment.ProcessPath is not { } me) return false;
        try
        {
            Directory.CreateDirectory(Folder);
            for (int i = 0; ; i++)
                try { File.Copy(me, Target, true); break; }
                catch (IOException) when (i < 20) { Thread.Sleep(250); } // the old copy is still closing
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
                dynamic link = shell.CreateShortcut(Shortcut); link.TargetPath = Target; link.Save();
            }
            catch (Exception e) { Log.Write("No Start menu shortcut: " + e.Message); }
            Process.Start(new ProcessStartInfo(Target) { UseShellExecute = false });
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception) { Log.Write("Could not install, running from here: " + e.Message); return false; }
    }

    public static void StartWithWindows(bool on)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (on) k.SetValue("Undock", $"\"{Environment.ProcessPath}\" --tray"); else k.DeleteValue("Undock", false);
        }
        catch (Exception e) { Log.Write("Start with Windows failed: " + e.Message); }
    }

    public static void Remove()
    {
        StartWithWindows(false);
        try { File.Delete(Shortcut); } catch (IOException) { }
        // A running exe cannot delete itself, so a short command does it once this one has closed.
        var del = Installed ? $"rmdir /s /q \"{Folder}\" & " : "";
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping -n 4 127.0.0.1 >nul & {del}rmdir /s /q \"{Log.Folder}\"") { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
    }

    public static void EnableHibernate()
    {
        try { Process.Start(new ProcessStartInfo("powercfg.exe", "/hibernate on") { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden }); }
        catch (Win32Exception e) { Log.Write("Hibernate not turned on: " + e.Message); }
    }

    public static void OpenUrl(string u) { try { Process.Start(new ProcessStartInfo(u) { UseShellExecute = true }); } catch (Win32Exception e) { Log.Write(e.Message); } }

    public static void OpenFolder(string path) { Directory.CreateDirectory(path); Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
}
