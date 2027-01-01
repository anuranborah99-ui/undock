using System.ComponentModel;
using Microsoft.Win32;
using Undock.Core;
using Monitor = Undock.Core.Monitor;

namespace Undock.Win;

/// <summary>Reads and sets screens through the Windows display configuration API.</summary>
sealed unsafe class WinDisplays : IDisplays
{
    const uint AllPaths = 1, ActivePaths = 2, PathActive = 1, NoMode = 0xFFFFFFFF;
    const uint Supplied = 0x20, Apply = 0x80, SaveDb = 0x200, AllowChanges = 0x400;
    static readonly int[] Steps = { 100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500 };
    readonly Action<string> log;
    public WinDisplays(Action<string> log) => this.log = log;

    static (PathInfo[] paths, ModeInfo[] modes) Query(uint flags)
    {
        for (int i = 0; ; i++)
        {
            int e = Native.GetDisplayConfigBufferSizes(flags, out uint np, out uint nm);
            if (e != 0) throw new Win32Exception(e);
            var p = new PathInfo[np]; var m = new ModeInfo[nm];
            e = Native.QueryDisplayConfig(flags, ref np, p, ref nm, m, IntPtr.Zero);
            if (e == 0) { Array.Resize(ref p, (int)np); Array.Resize(ref m, (int)nm); return (p, m); }
            if (e != 122 || i > 4) throw new Win32Exception(e); // 122: the screens changed between the two calls
        }
    }

    // LVDS, embedded DisplayPort, embedded UDI and "internal"
    static bool IsInternal(uint tech) => tech is 6 or 11 or 13 or 0x80000000;
    // Wireless and software-only screens must not keep a shut laptop running.
    static bool IsVirtual(uint tech) => tech is 15 or 17;

    sealed record Found(Monitor Monitor, Luid Adapter, uint Target, string Path);

    static List<Found> Find(PathInfo[] paths)
    {
        var raw = new List<(bool inside, string id, string name, Luid a, uint t, string path, bool active)>();
        foreach (var g in paths.Where(p => p.Target.Available != 0 && !IsVirtual(p.Target.Tech)).GroupBy(p => (p.Target.Adapter.Low, p.Target.Adapter.High, p.Target.Id)))
        {
            var t = g.First().Target;
            var n = new TargetName { H = { Type = 2, Size = (uint)sizeof(TargetName), Adapter = t.Adapter, Id = t.Id } };
            if (Native.DisplayConfigGetDeviceInfo(&n) != 0) n.Path[0] = '\0';
            string path = new(n.Path), name = new(n.Friendly);
            bool inside = IsInternal(t.Tech);
            string id = inside ? SetupKey.Laptop : (n.Flags & 4) != 0 || n.Mfg != 0 ? $"{Maker(n.Mfg)}{n.Product:X4}" : $"screen{t.Id}";
            raw.Add((inside, id, name != "" ? name : inside ? "Laptop screen" : "Monitor", t.Adapter, t.Id, path, g.Any(p => (p.Flags & PathActive) != 0)));
        }
        var result = new List<Found>();
        foreach (var g in raw.GroupBy(r => r.id))
        {
            int i = 0;
            // A laptop with switchable graphics can list its own screen once per graphics chip: keep the live one.
            var items = g.Key == SetupKey.Laptop ? g.OrderByDescending(r => r.active).Take(1) : g.OrderBy(r => r.path, StringComparer.Ordinal);
            foreach (var r in items) { i++; result.Add(new(new Monitor(i == 1 ? r.id : $"{r.id}#{i}", r.inside ? "Laptop screen" : Edid.Describe(Panel(r.path), r.name), r.inside) { Model = r.inside ? "" : r.name }, r.a, r.t, r.path)); }
        }
        return result;
    }

    static readonly Dictionary<string, Edid.Panel?> panels = new();

    /// <summary>Windows keeps each monitor's own data block in the registry under the same path it uses for the device.</summary>
    static Edid.Panel? Panel(string path)
    {
        lock (panels)
        {
            if (panels.TryGetValue(path, out var known)) return known;
            var parts = path.Split('#'); // \\?\DISPLAY#GSM7714#5&1a2b&0&UID4352#{...}
            Edid.Panel? p = null;
            try { if (parts.Length >= 3) { using var k = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Enum\DISPLAY\{parts[1]}\{parts[2]}\Device Parameters"); p = Edid.Read(k?.GetValue("EDID") as byte[]); } }
            catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
            // A new monitor can be listed a moment before its data is: look again next time.
            return p is null ? null : panels[path] = p;
        }
    }

    static string Maker(ushort m)
    {
        int v = (m >> 8 | m << 8) & 0xFFFF;
        return string.Concat((char)('@' + (v >> 10 & 31)), (char)('@' + (v >> 5 & 31)), (char)('@' + (v & 31)));
    }

    public List<Monitor> Connected() => Find(Query(AllPaths).paths).Select(f => f.Monitor).ToList();

    /// <summary>Monitor id to the device path other parts of Windows use for it.</summary>
    public static Dictionary<string, string> DevicePaths() => Find(Query(AllPaths).paths).ToDictionary(f => f.Monitor.Id, f => f.Path);

    static bool Same(Luid a, Luid b) => a.Low == b.Low && a.High == b.High;

    public List<ScreenMode> Capture()
    {
        var found = Find(Query(AllPaths).paths);
        var (paths, modes) = Query(ActivePaths);
        var list = new List<ScreenMode>();
        var groups = new List<(Luid, uint)>();
        foreach (var p in paths)
        {
            var f = found.FirstOrDefault(x => Same(x.Adapter, p.Target.Adapter) && x.Target == p.Target.Id);
            if (f is null || p.Source.ModeIdx >= modes.Length) continue;
            var s = modes[p.Source.ModeIdx].Source;
            int g = groups.FindIndex(x => Same(x.Item1, p.Source.Adapter) && x.Item2 == p.Source.Id);
            if (g < 0) { g = groups.Count; groups.Add((p.Source.Adapter, p.Source.Id)); }
            string? sig = null;
            if (p.Target.ModeIdx < modes.Length) { var t = modes[p.Target.ModeIdx].Target; sig = Convert.ToBase64String(new ReadOnlySpan<byte>(t.Raw, 48)); }
            list.Add(new ScreenMode
            {
                MonitorId = f.Monitor.Id, Name = f.Monitor.Name, Internal = f.Monitor.Internal,
                X = s.X, Y = s.Y, Width = (int)s.Width, Height = (int)s.Height, PixelFormat = s.PixelFormat,
                RefreshNum = p.Target.Refresh.Num, RefreshDen = p.Target.Refresh.Den, Rotation = p.Target.Rotation,
                Scaling = p.Target.Scaling, ScanLine = p.Target.ScanLine, Group = g, Signal = sig,
                Dpi = ReadDpi(p.Source, out _), Hdr = ReadHdr(p.Target)
            });
        }
        return list;
    }

    public string? ApplyModes(IReadOnlyList<ScreenMode> screens)
    {
        var all = Query(AllPaths).paths;
        var found = Find(all);
        int last = 0;
        foreach (bool exact in new[] { true, false })
        {
            var paths = new List<PathInfo>(); var modes = new List<ModeInfo>();
            var sources = new Dictionary<int, (Luid a, uint id, uint idx)>();
            foreach (var s in screens.OrderBy(s => s.Group))
            {
                var f = found.FirstOrDefault(x => x.Monitor.Id == s.MonitorId);
                if (f is null) return $"{s.Name} is not connected.";
                bool mirrored = sources.TryGetValue(s.Group, out var src);
                var options = all.Where(p => Same(p.Target.Adapter, f.Adapter) && p.Target.Id == f.Target)
                    .Where(p => mirrored ? Same(p.Source.Adapter, src.a) && p.Source.Id == src.id
                        : !sources.Values.Any(u => Same(u.a, p.Source.Adapter) && u.id == p.Source.Id))
                    .OrderByDescending(p => p.Flags & PathActive).ToList();
                if (options.Count == 0) return $"No free graphics output for {s.Name}.";
                var path = options[0];
                if (!mirrored)
                {
                    src = (path.Source.Adapter, path.Source.Id, (uint)modes.Count);
                    sources[s.Group] = src;
                    modes.Add(new ModeInfo { Type = 1, Id = src.id, Adapter = src.a, Source = new SourceMode { Width = (uint)s.Width, Height = (uint)s.Height, PixelFormat = s.PixelFormat, X = s.X, Y = s.Y } });
                }
                path.Flags = PathActive;
                path.Source.ModeIdx = src.idx; path.Source.Status = 0;
                path.Target.ModeIdx = NoMode; path.Target.Status = 0;
                path.Target.Rotation = s.Rotation; path.Target.Scaling = s.Scaling;
                path.Target.Refresh = new Rational { Num = s.RefreshNum, Den = s.RefreshDen };
                path.Target.ScanLine = s.ScanLine;
                if (exact && s.Signal is not null && Convert.FromBase64String(s.Signal) is { Length: 48 } raw)
                {
                    var m = new ModeInfo { Type = 2, Id = path.Target.Id, Adapter = path.Target.Adapter };
                    for (int i = 0; i < 48; i++) m.Target.Raw[i] = raw[i];
                    path.Target.ModeIdx = (uint)modes.Count; modes.Add(m);
                }
                paths.Add(path);
            }
            uint flags = Supplied | Apply | SaveDb | (exact ? 0 : AllowChanges);
            last = Native.SetDisplayConfig((uint)paths.Count, paths.ToArray(), (uint)modes.Count, modes.ToArray(), flags);
            log($"SetDisplayConfig exact={exact} screens={paths.Count} result={last}");
            if (last == 0) return null;
        }
        return $"Windows refused the display settings (code {last}).";
    }

    public void ApplyLook(IReadOnlyList<ScreenMode> screens)
    {
        var all = Query(AllPaths).paths; var found = Find(all);
        foreach (var s in screens)
        {
            var f = found.FirstOrDefault(x => x.Monitor.Id == s.MonitorId);
            if (f is null) continue;
            foreach (var p in all.Where(p => (p.Flags & PathActive) != 0 && Same(p.Target.Adapter, f.Adapter) && p.Target.Id == f.Target).Take(1))
            {
                if (s.Hdr is { } hdr && ReadHdr(p.Target) is { } hnow && hnow != hdr)
                {
                    var v = new SetValue { H = Header(10, sizeof(SetValue), p.Target.Adapter, p.Target.Id), Value = hdr ? 1 : 0 };
                    log($"{s.Name}: HDR {hdr}, result={Native.DisplayConfigSetDeviceInfo(&v)}");
                }
                if (s.Dpi is { } dpi && ReadDpi(p.Source, out int recommended) is { } now && now != dpi)
                {
                    int rel = Array.IndexOf(Steps, dpi) - recommended;
                    var v = new SetValue { H = Header(-4, sizeof(SetValue), p.Source.Adapter, p.Source.Id), Value = rel };
                    log($"{s.Name}: scaling {now}% to {dpi}%, result={Native.DisplayConfigSetDeviceInfo(&v)}");
                }
            }
        }
    }

    static InfoHeader Header(int type, int size, Luid a, uint id) => new() { Type = type, Size = (uint)size, Adapter = a, Id = id };

    /// <summary>Scaling in percent. Windows counts in steps from the size it recommends for the screen.</summary>
    static int? ReadDpi(PathSource s, out int recommended)
    {
        var d = new DpiInfo { H = Header(-3, sizeof(DpiInfo), s.Adapter, s.Id) };
        recommended = 0;
        if (Native.DisplayConfigGetDeviceInfo(&d) != 0) return null;
        recommended = Math.Abs(d.Min);
        int i = recommended + Math.Clamp(d.Cur, d.Min, Math.Max(d.Min, d.Max));
        return i >= 0 && i < Steps.Length ? Steps[i] : null;
    }

    static bool? ReadHdr(PathTarget t)
    {
        var c = new ColorInfo { H = Header(9, sizeof(ColorInfo), t.Adapter, t.Id) };
        if (Native.DisplayConfigGetDeviceInfo(&c) != 0 || (c.Value & 1) == 0) return null;
        return (c.Value & 2) != 0 && (c.Value & 4) == 0;
    }
}
