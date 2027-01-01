using Undock.Core;
using Monitor = Undock.Core.Monitor;

class Rig : IDisplays, IDesktop, IPower, IStore
{
    public static readonly Monitor Lap = new("laptop", "Laptop screen", true), Uw = new("GSM7714", "34\" ultrawide", false) { Model = "LG ULTRAWIDE" };
    public List<Monitor> Plugged = new() { Lap };
    public List<ScreenMode> Modes = new() { LapMode };
    public DesktopState Desk = Icons(10, 20);
    public bool Hib = true, Battery, RefuseSuspend, FailDisplays;
    public (LidAction ac, LidAction dc) Lid = (LidAction.Nothing, LidAction.Nothing);
    public List<LidAction> Suspends = new(); public List<string> Notes = new(), LogLines = new();
    public Settings Saved = new(); public int Applied; public bool Restored;
    public DateTime Now = new(2027, 1, 1);
    public Engine E;

    public static ScreenMode LapMode => new() { MonitorId = "laptop", Name = "Laptop screen", Internal = true, Width = 2560, Height = 1600, RefreshNum = 120, Dpi = 150 };
    public static ScreenMode UwMode => new() { MonitorId = "GSM7714", Name = "34\" ultrawide", Width = 3440, Height = 1440, RefreshNum = 100, Dpi = 100 };
    public static DesktopState Icons(int x, int y) => new() { Icons = new() { new("bin", x, y), new("game", x, y + 90) }, IconSize = 48 };

    public Rig() { E = new Engine(this, this, this, this, LogLines.Add); E.Notify += (t, m) => Notes.Add(t); E.SetLid(false); }

    public Rig Wait(int seconds) { for (int i = 0; i < seconds; i++) { Now = Now.AddSeconds(1); E.Tick(Now); } return this; }
    public void Plug() { Plugged = new() { Lap, Uw }; Scramble(); }
    public void Unplug() { Plugged = new() { Lap }; Scramble(); }
    /// <summary>What Windows does by itself: wrong resolution and icons all over.</summary>
    public void Scramble()
    {
        Modes = Plugged.Where(p => !(p.Internal && E.LidClosed == true)).Select((p, i) => (p.Internal ? LapMode : UwMode) with { Width = 1920, Height = 1080, X = i * 1920, Dpi = 125, RefreshNum = 60 }).ToList();
        Desk = Icons(999, 999);
    }
    public void Shut(bool v) { E.SetLid(v); }

    public List<Monitor> Connected() => FailDisplays ? throw new Exception("no") : Plugged.ToList();
    List<ScreenMode> IDisplays.Capture() => Modes.ToList();
    public string? ApplyModes(IReadOnlyList<ScreenMode> s) { Applied++; Modes = s.Select(x => x with { Dpi = Modes.FirstOrDefault(m => m.MonitorId == x.MonitorId)?.Dpi }).ToList(); Desk = Icons(555, 555); return null; }
    public void ApplyLook(IReadOnlyList<ScreenMode> s) => Modes = Modes.Select(m => m with { Dpi = s.First(x => x.MonitorId == m.MonitorId).Dpi }).ToList();
    public Func<DesktopState, DesktopState> Mishap = d => d;
    DesktopState? IDesktop.Capture() => Desk with { Widgets = Open.ToList() };
    public List<IconSpot> Open = new();
    public List<IconSpot> Widgets() => Open.ToList();
    public void PlaceWidgets(IReadOnlyList<IconSpot> s) => Open = Open.Select(o => s.FirstOrDefault(x => x.Key == o.Key) ?? o).ToList();
    public void Apply(DesktopState s, bool w) { Desk = Mishap(s); PlaceWidgets(s.Widgets); }
    public bool CanHibernate => Hib; public bool OnBattery => Battery;
    public bool SetLid(LidAction a, LidAction b) { Lid = (a, b); return true; }
    public Dictionary<PowerOption, PowerValue> Opt = new() { [PowerOption.ScreenOff] = new(PowerOption.ScreenOff, 600, 300), [PowerOption.SleepAfter] = new(PowerOption.SleepAfter, 1800, 900), [PowerOption.HibernateAfter] = new(PowerOption.HibernateAfter, 0, 10800), [PowerOption.PowerButton] = new(PowerOption.PowerButton, 1, 1) };
    public IReadOnlyList<PowerValue> ReadOptions() => Opt.Values.ToList();
    public bool SetOption(PowerOption o, bool battery, uint v) { Opt[o] = battery ? Opt[o] with { Battery = v } : Opt[o] with { PluggedIn = v }; return true; }
    public Dictionary<string, uint[]> ReadOriginals() => new() { ["p"] = new uint[] { 0, 0 } };
    public void Restore(Dictionary<string, uint[]> o) { Restored = true; Lid = ((LidAction)o["p"][0], (LidAction)o["p"][1]); }
    public bool Suspend(LidAction h) { Suspends.Add(h); return !RefuseSuspend; }
    public Settings Load() => Saved; public void Save(Settings s) => Saved = s;
}
