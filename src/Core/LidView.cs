namespace Undock.Core;

/// <summary>
/// One setup covers a monitor with the lid open and shut. This works out what the setup looks like in the current lid position.
/// Windows counts widget places from the main screen's corner, but icon places from the corner of all screens together, so both
/// can shift when the laptop's screen comes or goes.
/// </summary>
public sealed class LidView
{
    public List<ScreenMode> Screens { get; }
    readonly Setup setup; readonly ScreenMode? hidden; readonly (int x, int y) icon, widget, savedCorner;

    public LidView(Setup s, bool shut, IReadOnlyList<ScreenMode> current)
    {
        setup = s;
        var inside = s.Screens.FirstOrDefault(x => x.Internal);
        var outside = s.Screens.Where(x => !x.Internal).ToList();
        (int x, int y) main = (0, 0);
        if (outside.Count == 0 || !shut && inside is not null) Screens = s.Screens;
        else
        {
            hidden = inside;
            main = Main(outside);
            Screens = outside.Select(x => x with { X = x.X - main.x, Y = x.Y - main.y }).ToList();
            // Saved with the lid shut, now open: leave the laptop's screen as Windows has it until it is learned.
            if (!shut && !s.LaptopScreenOff && current.FirstOrDefault(x => x.Internal) is { } now) { Screens.Add(now with { Group = Screens.Max(x => x.Group) + 1 }); hidden = null; }
        }
        savedCorner = Corner(s.Screens); var corner = Corner(Screens);
        widget = (-main.x, -main.y);
        icon = (savedCorner.x - main.x - corner.x, savedCorner.y - main.y - corner.y);
    }

    static (int x, int y) Main(List<ScreenMode> outside) { var m = outside.FirstOrDefault(x => x.Primary) ?? outside.OrderBy(x => x.X).ThenBy(x => x.Y).First(); return (m.X, m.Y); }
    static (int x, int y) Corner(IReadOnlyList<ScreenMode> s) => s.Count == 0 ? (0, 0) : (s.Min(x => x.X), s.Min(x => x.Y));
    static List<IconSpot> Shift(IEnumerable<IconSpot> l, int x, int y) => l.Select(i => i with { X = i.X + x, Y = i.Y + y }).ToList();

    bool OnHidden(int x, int y) => hidden is { } h && x >= h.X && y >= h.Y && x < h.X + h.Width && y < h.Y + h.Height;
    bool IconAway(IconSpot i) => OnHidden(i.X + savedCorner.x, i.Y + savedCorner.y);
    bool WidgetAway(IconSpot w) => OnHidden(w.X, w.Y);

    /// <summary>What lives on the laptop's own screen while that is shut. It keeps its saved place.</summary>
    public HashSet<string> Away => (setup.Desktop?.Icons.Where(IconAway) ?? Enumerable.Empty<IconSpot>()).Concat(setup.Desktop?.Widgets.Where(WidgetAway) ?? Enumerable.Empty<IconSpot>()).Select(i => i.Key).ToHashSet();

    public DesktopState? Desktop => setup.Desktop is not { } d ? null : d with
    {
        Icons = Shift(d.Icons.Where(i => !IconAway(i)), icon.x, icon.y), Widgets = Shift(d.Widgets.Where(w => !WidgetAway(w)), widget.x, widget.y)
    };

    /// <summary>Turns places read from the desktop now into the setup's own way of counting.</summary>
    public DesktopState ToSaved(DesktopState now) => now with { Icons = Shift(now.Icons, -icon.x, -icon.y), Widgets = Shift(now.Widgets, -widget.x, -widget.y) };

    /// <summary>Changes a setup's screens and keeps every icon on the same spot of the same screen.</summary>
    public static void SetScreens(Setup s, List<ScreenMode> screens)
    {
        var (a, b) = (Corner(s.Screens), Corner(screens));
        s.Screens = screens;
        if (s.Desktop is { } d && a != b) s.Desktop = d with { Icons = Shift(d.Icons, a.x - b.x, a.y - b.y) };
    }

    /// <summary>Saves what is on show with the lid shut, and keeps what the setup knows about the laptop's own screen.</summary>
    public static void SaveShut(Setup s, List<ScreenMode> modes, DesktopState? desk)
    {
        var inside = s.Screens.FirstOrDefault(x => x.Internal);
        var view = new LidView(s, true, modes);
        bool mirrored = inside is not null && s.Screens.Any(x => !x.Internal && x.Group == inside.Group);
        if (inside is null || mirrored && !Layouts.SameModes(view.Screens, modes)) { s.Screens = modes; s.Desktop = desk ?? s.Desktop; return; }
        if (!Layouts.SameModes(view.Screens, modes))
        {
            var main = Main(s.Screens.Where(x => !x.Internal).ToList());
            var outside = modes.Select(m => m with { X = m.X + main.x, Y = m.Y + main.y }).ToList();
            if (outside.Any(o => o.X < inside.X + inside.Width && inside.X < o.X + o.Width && o.Y < inside.Y + inside.Height && inside.Y < o.Y + o.Height))
                inside = inside with { X = outside.Max(o => o.X + o.Width) };
            SetScreens(s, outside.Append(inside with { Group = outside.Max(o => o.Group) + 1 }).ToList());
            view = new LidView(s, true, modes);
        }
        else
        {
            // Same places: still take over scaling and HDR.
            var old = s.Screens;
            s.Screens = old.Select(o => modes.FirstOrDefault(m => m.MonitorId == o.MonitorId) is { } m ? o with { Dpi = m.Dpi ?? o.Dpi, Hdr = m.Hdr ?? o.Hdr } : o).ToList();
        }
        if (desk is null) return;
        var away = view.Away; var d = s.Desktop; var now = view.ToSaved(desk);
        List<IconSpot> Keep(List<IconSpot> fresh, List<IconSpot>? had) => fresh.Where(i => !away.Contains(i.Key)).Concat((had ?? new()).Where(i => away.Contains(i.Key))).ToList();
        var pictures = new Dictionary<string, string>(d?.Wallpapers ?? new()); foreach (var (k, v) in now.Wallpapers) pictures[k] = v;
        s.Desktop = now with { Icons = Keep(now.Icons, d?.Icons), Widgets = Keep(now.Widgets, d?.Widgets), Wallpapers = now.Wallpapers.Count == 0 ? now.Wallpapers : pictures };
    }

    /// <summary>Up to 1.2 a monitor had one setup with the lid open and another with it shut. This makes them one.</summary>
    public static bool MergeOld(List<Setup> setups)
    {
        bool any = false;
        static string Plain(string n) { foreach (var e in new[] { " + laptop", ", lid closed" }) if (n.EndsWith(e)) return n[..^e.Length]; return n; }
        foreach (var s in setups.ToList())
        {
            var parts = s.Key.Split('+');
            if (parts.Length < 2 || !parts.Contains(SetupKey.Laptop)) continue;
            var k = string.Join("+", parts.Where(p => p != SetupKey.Laptop));
            s.LaptopScreenOff = !s.Screens.Any(x => x.Internal);
            if (setups.FirstOrDefault(x => x.Key == k) is { } shut)
            {
                if (shut.SavedAt > s.SavedAt) { SaveShut(s, shut.Screens, shut.Desktop); s.SavedAt = shut.SavedAt; }
                if (Plain(s.Name) != s.Name && Plain(shut.Name) == shut.Name) s.Name = shut.Name;
                setups.Remove(shut);
            }
            s.Key = k; any = true;
        }
        foreach (var s in setups.Where(s => s.Key != SetupKey.Laptop && Plain(s.Name) != s.Name)) { s.Name = Plain(s.Name); any = true; }
        return any;
    }
}
