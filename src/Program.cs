using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Undock.Core;
using Undock.UI;
using Undock.Win;

namespace Undock;

static class Program
{
    static string SettingsFile => Path.Combine(Log.Folder, "settings.json");
    static string StopName(int pid) => $@"Local\Undock.Stopped.{pid}";

    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["--guard", var id]) return Guard(int.Parse(id));
        if (args is ["--check", ..]) return Check(args.Length > 1 ? args[1] : null);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write("Crash: " + e.ExceptionObject);

        using var exit = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Undock.Exit");
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Undock.Show");
        var one = new Mutex(true, @"Local\Undock.One", out bool first);
        if (!first)
        {
            // Same copy again: show its window. A different copy is an update: ask the old one to close.
            if (Install.Installed) { if (!args.Contains("--tray")) show.Set(); return 0; }
            exit.Set();
            try { if (!one.WaitOne(10000)) return 1; } catch (AbandonedMutexException) { }
            exit.Reset();
        }
        if (!Install.Installed) { one.ReleaseMutex(); one.Dispose(); if (Install.CopyAndStart()) return 0; one = new Mutex(true, @"Local\Undock.One"); }

        Log.Write($"Undock {typeof(Program).Assembly.GetName().Version?.ToString(3)} on {Environment.OSVersion.Version}, hibernate={new WinPower(Log.Write).CanHibernate}");
        var store = new JsonStore(SettingsFile, Log.Write);
        var engine = new Engine(new WinDisplays(Log.Write), new WinDesktop(Log.Write), new WinPower(Log.Write), store, Log.Write);
        var host = new EngineHost(engine);
        var controller = new Ctl(engine, host);
        bool auto = engine.Settings.StartWithWindows; Install.StartWithWindows(auto);
        engine.StatusChanged += _ => { if (engine.Settings.StartWithWindows != auto) { auto = engine.Settings.StartWithWindows; Install.StartWithWindows(auto); } };

        using var stopped = new EventWaitHandle(false, EventResetMode.ManualReset, StopName(Environment.ProcessId));
        StartGuard();
        App.Controller = controller.Inner; App.StartHidden = args.Contains("--tray");
        bool closing = false;
        void Quit()
        {
            if (closing) return; closing = true;
            host.StopSafely(); stopped.Set();
            (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
        }
        App.Quit = Quit;
        var waiter = new Thread(() =>
        {
            while (WaitHandle.WaitAny(new WaitHandle[] { exit, show }) == 1) Dispatcher.UIThread.Post(() => (Application.Current as App)?.Open());
            Dispatcher.UIThread.Post(Quit);
        }) { IsBackground = true };
        waiter.Start();
        host.Start();
        int code = Build().StartWithClassicDesktopLifetime(Array.Empty<string>());
        if (!closing) { closing = true; host.StopSafely(); stopped.Set(); }
        if (controller.Removing) Install.Remove();
        one.ReleaseMutex();
        return code;
    }

    public static AppBuilder Build() => AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont();

    static void StartGuard()
    {
        try { Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"--guard {Environment.ProcessId}") { UseShellExecute = false })?.Dispose(); }
        catch (Exception e) { Log.Write("No guard: " + e.Message); }
    }

    /// <summary>
    /// A second tiny process. If Undock dies while a monitor is connected, Windows would be left ignoring the lid,
    /// so this puts the safe lid setting back and starts Undock again.
    /// </summary>
    static int Guard(int pid)
    {
        using var stopped = new EventWaitHandle(false, EventResetMode.ManualReset, StopName(pid));
        DateTime began;
        try { using var p = Process.GetProcessById(pid); began = p.StartTime; p.WaitForExit(); } catch (ArgumentException) { began = DateTime.Now; }
        if (stopped.WaitOne(0)) return 0;
        var s = new JsonStore(SettingsFile, Log.Write).Load();
        if (s.GuardLid) { var w = new WinPower(Log.Write); var a = LidGuard.Alone(s, w); w.SetLid(a, a); }
        Log.Write("Undock stopped unexpectedly. The safe lid setting is back on.");
        // Not straight after a start, so a crash at launch cannot loop.
        if (DateTime.Now - began > TimeSpan.FromMinutes(1)) Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--tray") { UseShellExecute = false });
        return 0;
    }

    /// <summary>Writes what Undock can see to a file without changing anything.</summary>
    static int Check(string? file)
    {
        var lines = new List<string>();
        void Say(string what, Func<object?> f) { try { lines.Add($"{what}: {JsonSerializer.Serialize(f(), JsonStore.Options)}"); } catch (Exception e) { lines.Add($"{what}: FAILED {e}"); } }
        var d = new WinDisplays(lines.Add); var p = new WinPower(lines.Add);
        Say("connected", () => d.Connected()); Say("screens", () => d.Capture());
        Say("desktop", () => new WinDesktop(lines.Add).Capture());
        Say("lid", () => WinPower.HasLid); Say("hibernate", () => p.CanHibernate); Say("battery", () => p.OnBattery);
        Say("power plans", () => p.ReadOriginals());
        File.WriteAllLines(file ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "undock-check.txt"), lines);
        return 0;
    }

    /// <summary>Adds removal to the normal controller: power settings go back before the app closes.</summary>
    sealed class Ctl
    {
        public bool Removing;
        public readonly IController Inner;
        public Ctl(Engine e, EngineHost h) => Inner = new Controller(e, h) { OnUninstall = () => { Removing = true; h.Post(x => x.Change(s => { s.GuardLid = false; s.StartWithWindows = false; })); App.Quit?.Invoke(); } };
    }
}
