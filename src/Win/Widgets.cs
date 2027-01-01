using System.Runtime.InteropServices;
using System.Text;
using Undock.Core;

namespace Undock.Win;

/// <summary>Reads and moves desktop widgets: every Rainmeter skin, and Sill.</summary>
public sealed unsafe class Widgets
{
    const string Skin = "RainmeterMeterWindow", Sill = "SillWidget";
    readonly Action<string> log;
    public Widgets(Action<string> log) => this.log = log;

    sealed record Found(IntPtr Hwnd, string Class, IconSpot Spot, Box Box);

    static List<Found> Find()
    {
        var list = new List<Found>();
        foreach (var cls in new[] { Skin, Sill })
        {
            IntPtr h = 0; int sills = 0;
            while ((h = Native.FindWindowExW(0, h, cls, null)) != 0)
            {
                if (!Native.IsWindowVisible(h) || !Native.GetWindowRect(h, out var r)) continue;
                var b = new StringBuilder(1024); Native.GetWindowTextW(h, b, b.Capacity); // a skin's title is the path of its file
                var key = cls == Skin ? b.ToString() : $"{Sill}{sills++}";
                if (key != "" && list.All(x => x.Spot.Key != key)) list.Add(new(h, cls, new(key, r.L, r.T), r));
            }
        }
        return list;
    }

    public List<IconSpot> Read() => Find().Select(f => f.Spot).ToList();

    public void Place(IReadOnlyList<IconSpot> spots)
    {
        var want = spots.GroupBy(s => s.Key).ToDictionary(g => g.Key, g => g.First());
        List<Found> Wrong() => Find().Where(f => want.TryGetValue(f.Spot.Key, out var w) && !w.Near(f.Spot)).ToList();
        var wrong = Wrong();
        foreach (var f in wrong) Put(f.Hwnd, want[f.Spot.Key].X, want[f.Spot.Key].Y);
        if (wrong.Count > 0)
        {
            // Rainmeter is on the right spot now. Tell it so as well, or it goes back to its own after a restart.
            // It may count in unscaled pixels, so ask in the units its window uses, then in the screen's.
            var folder = SkinFolder();
            var skins = wrong.Where(f => f.Class == Skin && Config(f.Spot.Key, folder) is not null).ToList();
            void Ask(IEnumerable<Found> who, Func<Found, IconSpot, (int x, int y)> units)
            {
                foreach (var f in who) { var (x, y) = units(f, want[f.Spot.Key]); Bang($"!Move \"{x}\" \"{y}\" \"{Config(f.Spot.Key, folder)}\""); }
            }
            bool Settled() { for (int i = 0; i < 6; i++) { Thread.Sleep(40); if (i > 0 && Wrong().Count == 0) return true; } return false; }
            Settled();
            if (skins.Count > 0)
            {
                Ask(skins, (f, w) => { var p = new Pt { X = w.X, Y = w.Y }; return Native.PhysicalToLogicalPointForPerMonitorDPI(f.Hwnd, ref p) ? (p.X, p.Y) : (w.X, w.Y); });
                if (!Settled())
                {
                    var off = Wrong().Select(f => f.Hwnd).ToHashSet();
                    Ask(skins.Where(f => off.Contains(f.Hwnd)), (f, w) => { double k = ScreenOf(f.Hwnd).scale; return ((int)Math.Round(w.X / k), (int)Math.Round(w.Y / k)); });
                    Settled();
                }
            }
            foreach (var f in Wrong()) Put(f.Hwnd, want[f.Spot.Key].X, want[f.Spot.Key].Y);
            Settled();
            int left = Wrong().Count;
            log($"Moved {wrong.Count} widgets back{(left > 0 ? $", {left} would not stay" : "")}");
        }
        // Sill and widgets without a saved place can grow past the edge when the scaling changes.
        foreach (var f in Find().Where(f => f.Class == Sill || !want.ContainsKey(f.Spot.Key)))
        {
            var s = ScreenOf(f.Hwnd).box; var r = f.Box;
            int x = Math.Max(s.L, Math.Min(r.L, s.R - (r.R - r.L))), y = Math.Max(s.T, Math.Min(r.T, s.B - (r.B - r.T)));
            if (x == r.L && y == r.T) continue;
            Put(f.Hwnd, x, y); log("A widget was partly off the screen, pulled it in");
        }
    }

    // Without waiting for the other program, so a hung widget can never hold up the lid protection.
    void Put(IntPtr h, int x, int y) { if (!Native.SetWindowPos(h, 0, x, y, 0, 0, 0x4215)) log("A widget could not be moved, error " + Marshal.GetLastWin32Error()); }

    static (Box box, double scale) ScreenOf(IntPtr h)
    {
        var m = Native.MonitorFromWindow(h, 2); var i = new ScreenInfo { Size = sizeof(ScreenInfo) };
        Native.GetMonitorInfoW(m, ref i);
        return (i.Work, Native.GetDpiForMonitor(m, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1);
    }

    /// <summary>C:\...\Skins\illustro\Clock\Clock.ini is the skin that Rainmeter calls illustro\Clock.</summary>
    public static string? Config(string file, string? skinFolder)
    {
        string? rest = null;
        if (!string.IsNullOrEmpty(skinFolder) && file.StartsWith(skinFolder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) rest = file[(skinFolder.TrimEnd('\\').Length + 1)..];
        else if (file.IndexOf(@"\Skins\", StringComparison.OrdinalIgnoreCase) is >= 0 and var i) rest = file[(i + 7)..];
        int cut = rest?.LastIndexOf('\\') ?? -1;
        return cut > 0 ? rest![..cut] : null;
    }

    static string? SkinFolder()
    {
        try
        {
            var ini = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Rainmeter", "Rainmeter.ini");
            return File.Exists(ini) ? File.ReadLines(ini).FirstOrDefault(l => l.StartsWith("SkinPath=", StringComparison.OrdinalIgnoreCase))?[9..].Trim() : null;
        }
        catch (IOException) { return null; }
    }

    public static void Bang(string command)
    {
        var w = Native.FindWindowW("DummyRainWClass", "Rainmeter control window");
        if (w == 0) return;
        fixed (char* p = command)
        {
            var c = new CopyData { Kind = 1, Size = (command.Length + 1) * 2, Data = (IntPtr)p };
            Native.SendMessageTimeoutW(w, 0x4A, 0, ref c, 2, 1000, out _);
        }
    }
}
