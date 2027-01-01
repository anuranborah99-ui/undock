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

    sealed record Found(IntPtr Hwnd, string Class, IconSpot Spot);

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
                if (key != "" && list.All(x => x.Spot.Key != key)) list.Add(new(h, cls, new(key, r.L, r.T)));
            }
        }
        return list;
    }

    public List<IconSpot> Read() => Find().Select(f => f.Spot).ToList();

    public void Place(IReadOnlyList<IconSpot> spots)
    {
        var want = spots.GroupBy(s => s.Key).ToDictionary(g => g.Key, g => g.First());
        List<Found> Wrong() => Find().Where(f => want.TryGetValue(f.Spot.Key, out var w) && w != f.Spot).ToList();
        var wrong = Wrong();
        if (wrong.Count == 0) return;
        // Ask Rainmeter first, so it also writes the place to its own settings and keeps it after a restart.
        var folder = SkinFolder();
        foreach (var f in wrong.Where(f => f.Class == Skin))
            if (Config(f.Spot.Key, folder) is { } config) Bang($"!Move \"{want[f.Spot.Key].X}\" \"{want[f.Spot.Key].Y}\" \"{config}\"");
        Thread.Sleep(300);
        // Then settle any difference directly. Rainmeter can count in scaled pixels when screens have different scaling.
        foreach (var f in Wrong())
            if (!Native.SetWindowPos(f.Hwnd, 0, want[f.Spot.Key].X, want[f.Spot.Key].Y, 0, 0, 0x4215)) log("A widget could not be moved, error " + Marshal.GetLastWin32Error());
        log($"Moved {wrong.Count} widgets back");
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
