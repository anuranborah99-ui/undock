namespace Undock.Core;

public enum Phase { Starting, Settling, Learning, Restoring, Ready, Paused }

public sealed record Status(Phase Phase, string Key, string? SetupName, IReadOnlyList<Monitor> Connected,
    IReadOnlyList<ScreenMode> Screens, bool? LidClosed, bool External, LidAction IfClosed, bool CanHibernate,
    bool LidWriteFailed, string? Problem, bool Changed, IReadOnlyList<PowerValue> Power);

/// <summary>Decides what to restore and when. Everything runs on one thread and time is passed in.</summary>
public sealed class Engine
{
    static readonly TimeSpan Settle = TimeSpan.FromSeconds(0.8), Learn = TimeSpan.FromSeconds(6), IconEvery = TimeSpan.FromSeconds(5);

    readonly IDisplays displays; readonly IDesktop desktop; readonly IPower power; readonly IStore store; readonly Action<string> log;
    readonly LidGuard guard;
    string? key; bool shut; DateTime keySince, lastPoll, lastPower, lastIcons, lastWidgets;
    HashSet<string> seenWidgets = new();
    DesktopState? baseline, lastRead; bool disturbed, lateCheck;
    Phase phase = Phase.Starting;
    List<Monitor> connected = new();
    List<ScreenMode> screens = new();
    readonly Queue<(DateTime at, Action run)> steps = new();
    string? problem; bool changed; bool trusted; bool announce;
    DateTime lastTick; DateTime? blindSince;

    public Settings Settings { get; }
    public bool? LidClosed { get; private set; }
    public Status Status { get; private set; }
    public event Action<Status>? StatusChanged;
    public event Action<string, string>? Notify;

    public Engine(IDisplays displays, IDesktop desktop, IPower power, IStore store, Action<string> log)
    {
        this.displays = displays; this.desktop = desktop; this.power = power; this.store = store; this.log = log;
        Settings = store.Load();
        guard = new LidGuard(power, log);
        guard.SettingsChanged += () => store.Save(Settings);
        if (LidView.MergeOld(Settings.Setups)) { store.Save(Settings); log("Merged the lid open and lid shut setups"); }
        if (Settings.GuardLid && Settings.OriginalPower is null) { Settings.OriginalPower = power.ReadOriginals(); store.Save(Settings); }
        Status = Build();
    }

    /// <summary>True while a switch is under way, when ticks should come quickly.</summary>
    public bool Busy => steps.Count > 0 || phase is Phase.Starting or Phase.Settling || lastPoll == default;

    LidView View(Setup s) => new(s, LidClosed == true, screens);
    bool External => connected.Any(m => !m.Internal);
    Setup? Find(string? k) => Settings.Setups.FirstOrDefault(s => s.Key == k);

    public void SetLid(bool closed) { if (LidClosed != closed) { log(closed ? "Lid shut" : "Lid opened"); LidClosed = closed; lastPoll = default; } }

    /// <summary>Windows says something about the screens changed, so look again on the next tick.</summary>
    public void Poke() => lastPoll = default;

    public void Tick(DateTime now)
    {
        // After sleep, check the setup again in case Windows woke up with something else.
        if (lastTick != default && now - lastTick > TimeSpan.FromSeconds(30)) { lastPoll = default; steps.Clear(); if (phase is not (Phase.Paused or Phase.Starting)) { phase = Phase.Settling; keySince = now; } }
        lastTick = now;
        if (now - lastPoll >= TimeSpan.FromSeconds(phase == Phase.Settling ? 0.2 : phase == Phase.Ready && LidClosed != true ? 4 : 1)) Poll(now);
        // The guard always runs, even while profiles are paused or a restore is under way.
        guard.Tick(now, Settings, LidClosed, External);

        if (Settings.Paused) { steps.Clear(); phase = Phase.Paused; }
        else if (phase == Phase.Paused) { phase = Phase.Settling; keySince = now; }
        else if (phase == Phase.Settling && now - keySince >= Settle) Arrive(now);
        else if (steps.Count > 0 && now >= steps.Peek().at) Run(steps.Dequeue().run);
        else if (phase == Phase.Ready && steps.Count == 0 && now - lastIcons >= IconEvery) { lastIcons = now; try { TrackIcons(); } catch (Exception e) { log("Icons not read: " + e.Message); } }

        if (phase == Phase.Ready && steps.Count == 0 && now - lastWidgets >= TimeSpan.FromSeconds(5)) { lastWidgets = now; PlaceNewWidgets(); }
        Publish();
    }

    /// <summary>
    /// A widget program that starts after Undock opens its widgets where they last were, perhaps on another screen.
    /// Each widget that has just appeared goes to its saved place instead of being learned where it landed.
    /// </summary>
    void PlaceNewWidgets()
    {
        var now = desktop.Widgets().Select(w => w.Key).ToHashSet();
        var saved = (Find(key) is { } s ? View(s).Desktop : null)?.Widgets.Where(w => now.Contains(w.Key) && !seenWidgets.Contains(w.Key)).ToList();
        if (trusted && saved is { Count: > 0 }) desktop.PlaceWidgets(saved);
        seenWidgets = now;
    }

    IReadOnlyList<PowerValue> options = Array.Empty<PowerValue>();
    void ReadPower() { try { options = power.ReadOptions(); } catch (Exception e) { log("Could not read the power options: " + e.Message); } }

    /// <summary>Changes one of Windows' own power options and reads it back, so the window always shows what Windows has.</summary>
    public void SetPower(PowerOption option, bool battery, uint value)
    {
        log($"{option} on {(battery ? "battery" : "mains")} set to {value}, ok={power.SetOption(option, battery, value)}");
        ReadPower(); Publish();
    }

    void Poll(DateTime now)
    {
        lastPoll = now;
        if (now - lastPower >= TimeSpan.FromSeconds(4)) { lastPower = now; ReadPower(); }
        List<Monitor> seen;
        try { seen = displays.Connected(); blindSince = null; }
        catch (Exception e)
        {
            if (blindSince is null) { blindSince = now; log("Could not read the screens: " + e.Message); }
            // Shut and unable to see a monitor: assume there is none, so the laptop does not stay on.
            if (LidClosed == true && now - blindSince.Value > TimeSpan.FromSeconds(15)) connected = new();
            return;
        }
        // Windows reports no screens for a moment while it switches. With the lid open that is never real.
        if (seen.Count == 0 && LidClosed != true) return;
        connected = seen;
        var k = SetupKey.For(connected, LidClosed == true);
        bool isShut = LidClosed == true;
        if (k != key || isShut != shut)
        {
            log($"Screens in use: {(k == "" ? "none" : k)}");
            announce = phase != Phase.Starting && k != key;
            key = k; shut = isShut; keySince = now; steps.Clear(); trusted = false; problem = null;
            phase = Phase.Settling;
        }
        try { screens = displays.Capture(); } catch (Exception e) { log("Could not read the modes: " + e.Message); }
        var s = Find(key);
        if (s is not null && s.Name == SetupKey.DefaultName(connected.Select(m => m.Model == "" ? m : m with { Name = m.Model }))
            && SetupKey.DefaultName(connected) is var better && better != s.Name) { s.Name = better; store.Save(Settings); }
        changed = phase == Phase.Ready && s is not null && !(Layouts.SameModes(View(s).Screens, screens) && Layouts.SameLook(View(s).Screens, screens));
    }

    void Arrive(DateTime now)
    {
        if (string.IsNullOrEmpty(key)) { phase = Phase.Ready; lastIcons = now; return; }
        var s = Find(key);
        if (s is null)
        {
            phase = Phase.Learning;
            After(now, Learn.TotalSeconds, () =>
            {
                var made = new Setup { Key = key!, Name = SetupKey.DefaultName(connected) };
                if (!Fill(made)) { phase = Phase.Settling; keySince = now.AddSeconds(Learn.TotalSeconds); return; }
                Settings.Setups.Add(made); store.Save(Settings); Done(now);
                Say("New setup saved", $"{made.Name}. Arrange it the way you like, then press Save in Undock.");
            });
        }
        else Restore(now, s);
    }

    void Restore(DateTime now, Setup s)
    {
        phase = Phase.Restoring; problem = null; trusted = false; steps.Clear();
        bool moved = false, told = false; var began = now;
        void Desk() { if (View(s).Desktop is { } d) desktop.Apply(d, Settings.RestoreWallpaper); }
        bool Check()
        {
            screens = displays.Capture();
            bool ok = Layouts.SameModes(View(s).Screens, screens);
            if (!ok) { moved |= Modes(s); screens = displays.Capture(); ok = Layouts.SameModes(View(s).Screens, screens); }
            if (!Layouts.SameLook(View(s).Screens, screens)) displays.ApplyLook(View(s).Screens);
            return ok;
        }
        void Tell()
        {
            if (told || !(moved || announce)) return;
            told = true; announce = false; Say(s.Name, "Your setup is back.");
        }
        // As fast as Windows allows, then looked over again: Windows and Explorer shuffle things themselves for a few seconds.
        After(now, 0, () => { moved |= Modes(s); screens = displays.Capture(); displays.ApplyLook(View(s).Screens); });
        After(now, 0.5, () => { Desk(); log($"Switched to {s.Name}"); });
        After(now, 1.5, () => { bool ok = Check(); Desk(); if (ok) { problem = null; Tell(); } });
        After(now, 3, () => { Check(); Desk(); });
        int tries = 0;
        void Finish()
        {
            bool ok = Check();
            if (!ok && ++tries < 3) { After(began, 4 + tries * 2, () => { Check(); Desk(); Finish(); }); return; }
            if (ok) problem = null; else problem ??= "Windows did not accept every display setting for this setup.";
            Done(began.AddSeconds(4 + tries * 2)); trusted = ok;
            log($"Restored {s.Name}, match={ok}");
            if (ok) Tell(); else Say("Check your display", problem!);
            announce = false;
        }
        After(now, 4, Finish);
    }

    bool Modes(Setup s)
    {
        screens = displays.Capture(); var want = View(s).Screens;
        if (Layouts.SameModes(want, screens)) return false;
        var err = displays.ApplyModes(want);
        if (err is not null) { problem = err; log("Apply failed: " + err); }
        return true;
    }

    void Done(DateTime now) { phase = Phase.Ready; lastIcons = now; lastWidgets = default; changed = false; baseline = lastRead = null; disturbed = false; lateCheck = true; if (problem is null) trusted = true; }

    bool Fill(Setup s)
    {
        var before = SetupKey.For(displays.Connected(), LidClosed == true);
        var modes = displays.Capture(); var desk = desktop.Capture();
        var after = SetupKey.For(displays.Connected(), LidClosed == true);
        if (before != s.Key || after != s.Key || modes.Count == 0) { log("Screens changed while saving, not saved"); return false; }
        if (LidClosed == true) LidView.SaveShut(s, modes, desk);
        else { s.Screens = modes; s.Desktop = desk ?? s.Desktop; s.LaptopScreenOff = !modes.Any(m => m.Internal) && connected.Any(m => m.Internal); }
        s.SavedAt = DateTime.Now; screens = modes;
        return true;
    }

    /// <summary>
    /// Learns what the person moves, and only that. Each read is compared with the one before it, so an icon that did not
    /// land where it should keeps its saved place instead of its wrong one being learned.
    /// </summary>
    void TrackIcons()
    {
        if (!trusted || Find(key) is not { } s) return;
        screens = displays.Capture();
        bool asSaved = Layouts.SameModes(View(s).Screens, screens);
        // First time open for a setup that was saved shut: now the laptop's own screen is known too.
        if (asSaved && LidClosed != true && !s.LaptopScreenOff && !s.Screens.Any(x => x.Internal) && screens.Any(x => x.Internal)) { LidView.SetScreens(s, View(s).Screens); store.Save(Settings); }
        var d = asSaved ? desktop.Capture() : null;
        // A game at another resolution, or Explorer restarting, shoves icons around. Put them back when it is over.
        if (d is null) { if (baseline is not null) disturbed = true; baseline = lastRead = null; return; }
        if (SetupKey.For(displays.Connected(), LidClosed == true) != s.Key) return;
        if (View(s).Desktop is { } saved && (disturbed || lateCheck))
        {
            bool off = Misplaced(saved.Icons, d.Icons) || Misplaced(saved.Widgets, d.Widgets);
            disturbed = lateCheck = false;
            if (off) { log("Something moved by itself, putting it back"); desktop.Apply(saved, Settings.RestoreWallpaper); return; }
        }
        if (baseline is null) { baseline = lastRead = d; Remember(s, d, d); return; }
        bool still = Same(lastRead!, d); lastRead = d;
        if (!still || !Settings.TrackIcons) return; // still being dragged
        Remember(s, baseline, d); baseline = d;
    }

    static bool Same(DesktopState a, DesktopState b) => a.Icons.ToHashSet().SetEquals(b.Icons) && a.Widgets.ToHashSet().SetEquals(b.Widgets) && a.IconSize == b.IconSize && a.ViewMode == b.ViewMode && a.Flags == b.Flags;
    static bool Misplaced(List<IconSpot> saved, List<IconSpot> now) => saved.Any(s => now.Any(n => n.Key == s.Key && !n.Near(s)));

    /// <summary>Undock 1.1 saved a file's name without its folder. Once the full name is known the short one goes.</summary>
    static bool IsOldNameOf(string old, string full) => !old.Contains('\\') && full.EndsWith("\\" + old, StringComparison.OrdinalIgnoreCase);

    void Remember(Setup s, DesktopState before, DesktopState now)
    {
        if (s.Desktop is not { } old || !Settings.TrackIcons) return;
        var view = View(s); var away = view.Away;
        before = view.ToSaved(before); now = view.ToSaved(now);
        // Another icon size moves every icon, so then all of them count.
        bool resized = before.IconSize != now.IconSize || before.ViewMode != now.ViewMode || before.Flags != now.Flags;
        List<IconSpot> Merge(List<IconSpot> saved, List<IconSpot> was, List<IconSpot> cur, bool all)
        {
            var moved = cur.Where(c => all && !away.Contains(c.Key) || !was.Any(w => w.Key == c.Key && w.Near(c)) || saved.All(x => x.Key != c.Key)).ToList();
            return moved.Count == 0 ? saved : moved.Concat(saved.Where(x => moved.All(m => m.Key != x.Key && !IsOldNameOf(x.Key, m.Key)))).ToList();
        }
        var icons = Merge(old.Icons, before.Icons, now.Icons, resized);
        var widgets = Merge(old.Widgets, before.Widgets, now.Widgets.Where(w => seenWidgets.Contains(w.Key)).ToList(), false);
        if (icons == old.Icons && widgets == old.Widgets && !resized) return;
        s.Desktop = old with { Icons = icons, Widgets = widgets, IconSize = resized ? now.IconSize : old.IconSize, ViewMode = resized ? now.ViewMode : old.ViewMode, Flags = resized ? now.Flags : old.Flags };
        store.Save(Settings);
    }

    void After(DateTime now, double seconds, Action a) => steps.Enqueue((now.AddSeconds(seconds), a));
    void Run(Action a) { try { a(); } catch (Exception e) { log("Step failed: " + e); problem = "Something went wrong while restoring. The log has details."; if (steps.Count == 0) phase = Phase.Ready; } }
    void Say(string t, string m) { if (Settings.Notify) Notify?.Invoke(t, m); }

    // Commands from the window and the tray.

    public bool SaveCurrent()
    {
        if (string.IsNullOrEmpty(key) || phase is Phase.Settling or Phase.Restoring or Phase.Starting) return false;
        var s = Find(key); bool isNew = s is null;
        s ??= new Setup { Key = key!, Name = SetupKey.DefaultName(connected) };
        if (!Fill(s)) return false;
        if (isNew) Settings.Setups.Add(s);
        steps.Clear(); problem = null; changed = false; trusted = true; baseline = lastRead = null; disturbed = lateCheck = false; seenWidgets = desktop.Widgets().Select(w => w.Key).ToHashSet();
        if (phase != Phase.Paused) phase = Phase.Ready;
        store.Save(Settings); log("Saved " + s.Name); Publish();
        return true;
    }

    public void RestoreCurrent(DateTime now) { if (!Settings.Paused && Find(key) is { } s) { announce = true; Restore(now, s); Publish(); } }

    public void Rename(string k, string name) { if (Find(k) is { } s && name.Trim() != "") { s.Name = name.Trim(); store.Save(Settings); Publish(); } }

    public void Delete(string k) { if (k != key && Settings.Setups.RemoveAll(s => s.Key == k) > 0) { store.Save(Settings); Publish(); } }

    public void Change(Action<Settings> edit)
    {
        bool was = Settings.GuardLid;
        edit(Settings);
        if (was && !Settings.GuardLid) { if (Settings.OriginalPower is { } o) power.Restore(o); Settings.OriginalPower = null; guard.Forget(); }
        if (!was && Settings.GuardLid) { Settings.OriginalPower = power.ReadOriginals(); guard.Forget(); }
        store.Save(Settings); Publish();
    }

    /// <summary>Before quitting or shutting down: leave Windows so a shut lid is never ignored.</summary>
    public void LeaveSafe()
    {
        if (!Settings.GuardLid) return;
        var a = LidGuard.Alone(Settings, power);
        power.SetLid(a, a); guard.Forget();
        log("Left Windows set to " + a + " when the lid shuts");
    }

    Status Build() => new(phase, key ?? "", Find(key)?.Name, connected, screens, LidClosed, External,
        LidGuard.IfClosedNow(Settings, power, External), power.CanHibernate, guard?.LidWriteFailed ?? false, problem, changed, options);

    public void Publish() { Status = Build(); StatusChanged?.Invoke(Status); }
}
