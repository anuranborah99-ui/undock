namespace Undock.Core;

/// <summary>A screen that is plugged in right now, whether or not Windows is using it.</summary>
public sealed record Monitor(string Id, string Name, bool Internal)
{
    /// <summary>The maker's name for it. Version 1.0 used this as the setup name.</summary>
    public string Model { get; init; } = "";
}

/// <summary>How one active screen is set up. Screens that share a Group are mirrored.</summary>
public sealed record ScreenMode
{
    public string MonitorId { get; init; } = "";
    public string Name { get; init; } = "";
    public bool Internal { get; init; }
    public int X { get; init; }
    public int Y { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
    public uint RefreshNum { get; init; }
    public uint RefreshDen { get; init; } = 1;
    public uint Rotation { get; init; } = 1;
    public uint Scaling { get; init; } = 128;
    public uint ScanLine { get; init; }
    public uint PixelFormat { get; init; } = 4;
    public int Group { get; init; }
    public int? Dpi { get; init; }
    public bool? Hdr { get; init; }
    /// <summary>Exact signal timing as Windows reported it, so the same mode comes back.</summary>
    public string? Signal { get; init; }

    public double Hz => RefreshDen == 0 ? 0 : (double)RefreshNum / RefreshDen;
    public bool Primary => X == 0 && Y == 0;

    public bool SameMode(ScreenMode o) =>
        MonitorId == o.MonitorId && X == o.X && Y == o.Y && Width == o.Width && Height == o.Height
        && Rotation == o.Rotation && Math.Abs(Hz - o.Hz) < 0.6
        && (Scaling == o.Scaling || Scaling is 0 or 128 || o.Scaling is 0 or 128);
}

public static class Layouts
{
    public static bool SameModes(IReadOnlyList<ScreenMode> a, IReadOnlyList<ScreenMode> b) =>
        a.Count == b.Count && a.All(s => b.Any(s.SameMode)) && SameMirroring(a, b);

    public static bool SameLook(IReadOnlyList<ScreenMode> want, IReadOnlyList<ScreenMode> now) =>
        want.All(w => now.FirstOrDefault(n => n.MonitorId == w.MonitorId) is { } n
            && (w.Dpi is null || n.Dpi is null || w.Dpi == n.Dpi) && (w.Hdr is null || n.Hdr is null || w.Hdr == n.Hdr));

    static bool SameMirroring(IReadOnlyList<ScreenMode> a, IReadOnlyList<ScreenMode> b) =>
        a.Select(s => s.Group).Distinct().Count() == b.Select(s => s.Group).Distinct().Count();

    /// <summary>"16:10", "21:9" and so on, as printed on the box.</summary>
    public static string Aspect(int w, int h)
    {
        if (w <= 0 || h <= 0) return "";
        bool tall = h > w; if (tall) (w, h) = (h, w);
        (double r, string n)[] known = { (4 / 3.0, "4:3"), (5 / 4.0, "5:4"), (3 / 2.0, "3:2"), (1.6, "16:10"), (16 / 9.0, "16:9"), (64 / 27.0, "21:9"), (43 / 18.0, "21:9"), (2.4, "21:9"), (32 / 9.0, "32:9"), (3.2, "32:10") };
        var best = known.MinBy(k => Math.Abs(k.r - (double)w / h));
        if (Math.Abs(best.r - (double)w / h) > 0.04) return "";
        return tall ? string.Join(":", best.n.Split(':').Reverse()) : best.n;
    }
}

public sealed record IconSpot(string Key, int X, int Y)
{
    /// <summary>The same place, give or take the rounding that display scaling causes.</summary>
    public bool Near(IconSpot o) => Math.Abs(X - o.X) <= 2 && Math.Abs(Y - o.Y) <= 2;
}

public sealed record DesktopState
{
    public List<IconSpot> Icons { get; init; } = new();
    /// <summary>Desktop widgets such as Rainmeter skins, by screen position.</summary>
    public List<IconSpot> Widgets { get; init; } = new();
    public int ViewMode { get; init; }
    public int IconSize { get; init; }
    public uint Flags { get; init; }
    /// <summary>Monitor id to picture path. Empty when Windows picks the picture (Spotlight, slideshow).</summary>
    public Dictionary<string, string> Wallpapers { get; init; } = new();
    public int WallpaperFit { get; init; } = -1;
    public bool? TaskbarAutoHide { get; init; }
}

public sealed class Setup
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public List<ScreenMode> Screens { get; set; } = new();
    public DesktopState? Desktop { get; set; }
    public DateTime SavedAt { get; set; }

    public bool LaptopOnly => Key == SetupKey.Laptop;
    /// <summary>Saved with the lid open and the laptop's own screen switched off on purpose.</summary>
    public bool LaptopScreenOff { get; set; }
}

public static class SetupKey
{
    public const string Laptop = "laptop";

    /// <summary>Names the monitors in use. The lid makes no difference, except that shut with no monitor there is nothing to set up.</summary>
    public static string For(IEnumerable<Monitor> connected, bool lidClosed)
    {
        var outside = connected.Where(m => !m.Internal).Select(m => m.Id).OrderBy(s => s, StringComparer.Ordinal).ToList();
        return outside.Count > 0 ? string.Join("+", outside) : connected.Any() && !lidClosed ? Laptop : "";
    }

    public static string DefaultName(IEnumerable<Monitor> connected)
    {
        var ext = connected.Where(m => !m.Internal).Select(m => m.Name).ToList();
        return ext.Count == 0 ? "Laptop on its own" : string.Join(" + ", ext);
    }
}

/// <summary>Windows' own power options that Undock shows. Times are in seconds, 0 is never. The button uses LidAction, and 4 for screen off.</summary>
public enum PowerOption { ScreenOff, SleepAfter, HibernateAfter, PowerButton }
public sealed record PowerValue(PowerOption Option, uint PluggedIn, uint Battery);

public enum LidAction { Nothing = 0, Sleep = 1, Hibernate = 2, ShutDown = 3 }

public sealed class Settings
{
    public bool Paused { get; set; }
    public bool GuardLid { get; set; } = true;
    /// <summary>What closing the lid does when no monitor is connected.</summary>
    public LidAction AloneAction { get; set; } = LidAction.Hibernate;
    public bool StayOnOnBattery { get; set; } = true;
    public int GraceSeconds { get; set; } = 20;
    /// <summary>Undock sets "hibernate after 15 minutes on battery" once. After that the choice is the person's.</summary>
    public bool SafetyTimerSet { get; set; }
    public bool TrackIcons { get; set; } = true;
    public bool RestoreWallpaper { get; set; } = true;
    public bool Notify { get; set; } = true;
    public bool StartWithWindows { get; set; } = true;
    /// <summary>Also open the window then. Otherwise Undock starts by the clock.</summary>
    public bool OpenAtStart { get; set; }
    /// <summary>The person's own Windows lid and sleep values, kept so they can be put back.</summary>
    public Dictionary<string, uint[]>? OriginalPower { get; set; }
    public List<Setup> Setups { get; set; } = new();
}
