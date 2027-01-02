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
        SafeLoad.Start();
        if (args is ["--guard", var id]) return Guard(int.Parse(id));
        if (args is ["--check", ..]) return Check(args.Length > 1 ? args[1] : null);
        if (args is ["--selftest", var report]) return SelfTest(report);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write("Crash: " + e.ExceptionObject);

        if (Install.OpenInstalled(args)) return 0;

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
        App.Controller = controller.Inner; App.StartHidden = args.Contains("--tray") && !engine.Settings.OpenAtStart; App.SayHello = args.Contains("--tray");
        Task.Run(Install.RefreshDesktopCopy);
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

    /// <summary>For the build machine: changes each thing Undock restores, then checks that it comes back.</summary>
    static int SelfTest(string file)
    {
        var lines = new List<string>(); int bad = 0;
        void Test(string what, Func<bool> f)
        {
            bool ok = false;
            try { ok = f(); } catch (Exception e) { lines.Add(e.ToString()); }
            lines.Add($"{(ok ? "PASS" : "FAIL")}  {what}"); if (!ok) bad++;
            Thread.Sleep(500);
        }
        var screens = new WinDisplays(lines.Add); var desk = new WinDesktop(lines.Add); var power = new WinPower(lines.Add);
        var modes = screens.Capture(); var before = desk.Capture()!; var plans = power.ReadOriginals();
        bool Icons(DesktopState want) => desk.Capture()!.Icons.ToHashSet().SetEquals(want.Icons);

        var moved = before with { Icons = before.Icons.Select((x, i) => x with { X = x.X + 76 * 4, Y = x.Y }).ToList(), Flags = 0 };
        Test("icons move", () => { desk.Apply(moved, false); return Icons(moved); });
        Test("icons come back", () => { desk.Apply(before, false); return Icons(before); });
        var turned = before with { Icons = before.Icons.Select((x, i) => x with { X = before.Icons[(i + 1) % before.Icons.Count].X, Y = before.Icons[(i + 1) % before.Icons.Count].Y }).ToList() };
        Test("icons swap places", () => { desk.Apply(turned, false); return Icons(turned); });
        Test("swapped icons come back", () => { desk.Apply(before, false); return Icons(before); });
        Test("icons land where an unknown icon sits", () =>
        {
            var some = before with { Icons = before.Icons.Skip(1).Select((x, i) => before.Icons[i] with { Key = x.Key }).ToList() };
            desk.Apply(some, false); var now = desk.Capture()!.Icons; return some.Icons.All(now.Contains) && now.Select(x => (x.X, x.Y)).Distinct().Count() == now.Count;
        });
        Test("setups saved by 1.1 still work", () => { List<IconSpot> Short(DesktopState d) => d.Icons.Select(x => x with { Key = x.Key[(x.Key.LastIndexOf('\\') + 1)..] }).ToList(); desk.Apply(before with { Icons = Short(before) }, false); return Short(desk.Capture()!).ToHashSet().SetEquals(Short(before)); });
        Test("icons are back", () => { desk.Apply(before, false); return Icons(before); });
        Test("icon size changes", () => { desk.Apply(before with { IconSize = 96 }, false); return desk.Capture()!.IconSize == 96; });
        Test("icon size and places come back", () => { desk.Apply(before, false); return desk.Capture()!.IconSize == before.IconSize && Icons(before); });

        if (Process.GetProcessesByName("Rainmeter").FirstOrDefault() is { } rain)
        {
            var exe = rain.MainModule!.FileName; var skins = desk.Widgets(); lines.Add($"{skins.Count} Rainmeter widgets");
            var away = skins.Select((w, i) => new IconSpot(w.Key, 40 + i * 30, 300 + i * 20)).ToList();
            bool Skins(List<IconSpot> want) { var now = desk.Widgets(); lines.Add(string.Join(" ", now.Select(w => $"{w.X},{w.Y}"))); return now.Count > 0 && now.Count == want.Count && want.All(w => now.Any(n => n.Key == w.Key && n.Near(w))); }
            Test("widgets move", () => { desk.PlaceWidgets(away); return Skins(away); });
            Test("widgets stay there after Rainmeter restarts", () => { Widgets.Bang("!Quit"); rain.WaitForExit(10000); Process.Start(exe); Thread.Sleep(6000); return Skins(away); });
            Test("widgets come back", () => { desk.Apply(before, false); return Skins(skins); });
            Test("widgets at 125% scaling stay put after Rainmeter restarts", () =>
            {
                screens.ApplyLook(modes.Select(m => m with { Dpi = 125 }).ToList()); Thread.Sleep(2500);
                var spots = desk.Widgets().Where(w => w.Key.EndsWith(".ini")).Select((w, i) => new IconSpot(w.Key, 50 + i * 35, 250 + i * 25)).ToList();
                bool At() { var now = desk.Widgets(); lines.Add(string.Join(" ", now.Select(w => $"{w.X},{w.Y}"))); return spots.Count > 0 && spots.All(s => now.Any(n => n.Key == s.Key && n.Near(s))); }
                var clock = Stopwatch.StartNew(); desk.PlaceWidgets(spots); lines.Add($"took {clock.ElapsedMilliseconds} ms"); bool first = At();
                var r = Process.GetProcessesByName("Rainmeter").First(p => !p.HasExited); Widgets.Bang("!Quit"); r.WaitForExit(10000); Process.Start(exe); Thread.Sleep(6000);
                bool second = At(); lines.Add($"before restart {first}, after {second}");
                screens.ApplyLook(modes); Thread.Sleep(2500); desk.Apply(before, false); return first && second;
            });
            Test("widgets come back after a resolution change", () =>
            {
                screens.ApplyModes(modes.Select(m => m with { Width = 800, Height = 600, Signal = null }).ToList()); Thread.Sleep(3000); desk.PlaceWidgets(away); Thread.Sleep(1000);
                screens.ApplyModes(modes); Thread.Sleep(3000); desk.Apply(before, false); return Skins(skins);
            });
        }
        else lines.Add("Rainmeter is not running, widgets not tested");

        if (Native.FindWindowW("SillWidget", null) is var sill && sill != 0)
        {
            bool Inside() { Native.GetWindowRect(sill, out var r); lines.Add($"Sill {r.L},{r.T} to {r.R},{r.B}"); return r.L >= 0 && r.T >= 0 && r.R <= modes[0].Width && r.B <= modes[0].Height; }
            Test("Sill moves", () => { var s = new IconSpot("SillWidget0", 100, 90); desk.PlaceWidgets(new[] { s }); return desk.Widgets().Contains(s); });
            Test("Sill stays on the screen when scaling grows", () =>
            {
                desk.PlaceWidgets(new[] { new IconSpot("SillWidget0", 5000, 30) }); bool a = Inside();
                screens.ApplyLook(modes.Select(m => m with { Dpi = 125 }).ToList()); Thread.Sleep(2500); Inside(); desk.PlaceWidgets(Array.Empty<IconSpot>()); bool b = Inside();
                screens.ApplyLook(modes); Thread.Sleep(2500); return a && b;
            });
        }
        else lines.Add("Sill is not running, not tested");

        var picture = Directory.GetFiles(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Web", "Wallpaper"), "*.jpg", SearchOption.AllDirectories)
            .First(p => !before.Wallpapers.ContainsValue(p) && !p.EndsWith("img0.jpg"));
        var other = before with { Wallpapers = before.Wallpapers.ToDictionary(x => x.Key, _ => picture) };
        bool Picture(DesktopState want) => desk.Capture()!.Wallpapers.All(x => string.Equals(x.Value, want.Wallpapers[x.Key], StringComparison.OrdinalIgnoreCase));
        Test("wallpaper changes", () => { desk.Apply(other, true); return Picture(other); });
        Test("wallpaper comes back", () => { desk.Apply(before, true); return Picture(before); });
        Test("taskbar hides", () => { desk.Apply(before with { TaskbarAutoHide = true }, false); return desk.Capture()!.TaskbarAutoHide == true; });
        Test("taskbar comes back", () => { desk.Apply(before, false); return desk.Capture()!.TaskbarAutoHide == false; });

        var small = modes.Select(m => m with { Width = 800, Height = 600, Signal = null }).ToList();
        Test("resolution changes", () => { var e = screens.ApplyModes(small); if (e is not null) lines.Add(e); return screens.Capture()[0].Width == 800; });
        Test("resolution comes back", () => { var e = screens.ApplyModes(modes); if (e is not null) lines.Add(e); return Layouts.SameModes(modes, screens.Capture()); });
        Test("icons come back after a resolution change", () => { Thread.Sleep(3000); desk.Apply(before, false); return Icons(before); });
        var large = modes.Select(m => m with { Dpi = 125 }).ToList();
        Test("scaling changes", () => { screens.ApplyLook(large); return screens.Capture()[0].Dpi == 125; });
        Test("scaling comes back", () => { screens.ApplyLook(modes); return screens.Capture()[0].Dpi == modes[0].Dpi; });

        bool Lid(uint ac, uint dc) => power.ReadOriginals().Values.All(v => v[0] == ac && v[1] == dc);
        Test("lid stays on with a monitor", () => power.SetLid(LidAction.Nothing, LidAction.Nothing) && Lid(0, 0));
        Test("lid hibernates without one", () => power.SetLid(LidAction.Hibernate, LidAction.Hibernate) && Lid(2, 2));
        Test("original power settings come back", () => { power.SetOption(PowerOption.HibernateAfter, true, 900); power.Restore(plans); return JsonSerializer.Serialize(power.ReadOriginals()) == JsonSerializer.Serialize(plans); });
        // Asks Windows' own powercfg tool, so this does not only trust Undock's reading.
        uint Ask(string sub, string setting, bool battery)
        {
            using var q = Process.Start(new ProcessStartInfo("powercfg.exe", $"/qh SCHEME_CURRENT {sub} {setting}") { RedirectStandardOutput = true, CreateNoWindow = true })!;
            var hex = q.StandardOutput.ReadToEnd().Split('\n').Where(l => l.Contains("0x")).Select(l => Convert.ToUInt32(l[(l.IndexOf("0x") + 2)..].Trim(), 16)).ToArray();
            return battery ? hex[^1] : hex[^2];
        }
        var options = power.ReadOptions(); lines.Add(string.Join("  ", options));
        foreach (var (o, sub, setting, value) in new[] { (PowerOption.ScreenOff, "SUB_VIDEO", "VIDEOIDLE", 420u), (PowerOption.SleepAfter, "SUB_SLEEP", "STANDBYIDLE", 660u), (PowerOption.HibernateAfter, "SUB_SLEEP", "HIBERNATEIDLE", 1260u), (PowerOption.PowerButton, "SUB_BUTTONS", "PBUTTONACTION", 3u) })
            foreach (bool battery in new[] { true, false })
                Test($"Windows agrees: {o} {(battery ? "on battery" : "plugged in")}", () => power.SetOption(o, battery, value) && Ask(sub, setting, battery) == value
                    && options.FirstOrDefault(x => x.Option == o) is { } was && power.SetOption(o, battery, battery ? was.Battery : was.PluggedIn) && Ask(sub, setting, battery) == (battery ? was.Battery : was.PluggedIn));
        File.WriteAllLines(file, lines);
        return bad;
    }

    /// <summary>Adds removal to the normal controller: power settings go back before the app closes.</summary>
    sealed class Ctl
    {
        public bool Removing;
        public readonly IController Inner;
        public Ctl(Engine e, EngineHost h) => Inner = new Controller(e, h) { OnUninstall = () => { Removing = true; h.Post(x => x.Change(s => { s.GuardLid = false; s.StartWithWindows = false; })); App.Quit?.Invoke(); } };
    }
}
