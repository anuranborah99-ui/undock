using System.Runtime.InteropServices;
using Microsoft.Win32;
using Undock.Core;

namespace Undock.Win;

[ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
interface IShellWindows
{
    void Count(); void Item(); void NewEnum(); void Register(); void RegisterPending(); void Revoke(); void OnNavigate(); void OnActivated();
    [return: MarshalAs(UnmanagedType.IDispatch)] object FindWindowSW([In] ref object loc, [In] ref object root, int cls, out int hwnd, int options);
}
[ComImport, Guid("6d5140c1-7436-11ce-8034-00aa006009fa"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IServices { [return: MarshalAs(UnmanagedType.IUnknown)] object QueryService(in Guid service, in Guid iid); }
[ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IShellBrowser
{
    void GetWindow(); void ContextSensitiveHelp(); void InsertMenus(); void SetMenu(); void RemoveMenus(); void SetStatusText();
    void EnableModeless(); void TranslateAccelerator(); void BrowseObject(); void GetViewStateStream(); void GetControlWindow(); void SendControlMsg();
    [return: MarshalAs(UnmanagedType.IUnknown)] object QueryActiveShellView();
}
[ComImport, Guid("1af3a467-214f-4298-908e-06b03e0b39f9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IFolderView2
{
    uint GetCurrentViewMode(); void SetCurrentViewMode(uint mode);
    [return: MarshalAs(UnmanagedType.IUnknown)] object GetFolder(in Guid iid);
    IntPtr Item(int index); int ItemCount(uint flags);
    void Items(); void GetSelectionMarkedItem(); void GetFocusedItem();
    Pt GetItemPosition(IntPtr pidl);
    void GetSpacing(out Pt cell); void GetDefaultSpacing(); void GetAutoArrange(); void SelectItem();
    void SelectAndPositionItems(uint count, [In, MarshalAs(UnmanagedType.LPArray)] IntPtr[] pidls, [In, MarshalAs(UnmanagedType.LPArray)] Pt[] points, uint flags);
    void SetGroupBy(); void GetGroupBy(); void SetViewProperty(); void GetViewProperty(); void SetTileViewProperties(); void SetExtendedTileViewProperties(); void SetText();
    void SetCurrentFolderFlags(uint mask, uint flags); uint GetCurrentFolderFlags();
    void GetSortColumnCount(); void SetSortColumns(); void GetSortColumns(); void GetItem(); void GetVisibleItem(); void GetSelectedItem(); void GetSelection(); void GetSelectionState(); void InvokeVerbOnSelection();
    void SetViewModeAndIconSize(int mode, int size); void GetViewModeAndIconSize(out int mode, out int size);
}
[ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
unsafe interface IShellFolder
{
    void ParseDisplayName(); void EnumObjects(); void BindToObject(); void BindToStorage(); void CompareIDs(); void CreateViewObject(); void GetAttributesOf(); void GetUIObjectOf();
    void GetDisplayNameOf(IntPtr pidl, uint flags, byte* strret);
}
[ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IDesktopWallpaper
{
    void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitor, [MarshalAs(UnmanagedType.LPWStr)] string path);
    [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitor);
    void GetMonitorDevicePathAt(); void GetMonitorDevicePathCount(); void GetMonitorRECT(); void SetBackgroundColor(); void GetBackgroundColor();
    void SetPosition(int position); int GetPosition();
}

/// <summary>Icon positions, wallpaper and taskbar hiding, through the shell's own interfaces.</summary>
sealed unsafe class WinDesktop : IDesktop
{
    const uint AutoArrange = 1, SnapToGrid = 4, PositionItem = 0x80, AllItems = 2, FullParsing = 0x8000;
    readonly Action<string> log;
    readonly Widgets widgets;
    public WinDesktop(Action<string> log) { this.log = log; widgets = new(log); }

    public List<IconSpot> Widgets() { try { return widgets.Read(); } catch (Exception e) { log("Could not read the widgets: " + e.Message); return new(); } }
    public void PlaceWidgets(IReadOnlyList<IconSpot> spots) => Try("widgets", () => widgets.Place(spots));

    static IFolderView2 View()
    {
        var windows = (IShellWindows)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"))!)!;
        object desktop = 0, empty = null!;
        var disp = windows.FindWindowSW(ref desktop, ref empty, 8, out _, 1);
        var browser = (IShellBrowser)((IServices)disp).QueryService(new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837"), typeof(IShellBrowser).GUID);
        return (IFolderView2)browser.QueryActiveShellView();
    }

    /// <summary>Calls back with each icon's id and name.</summary>
    static void Each(IFolderView2 v, Action<IntPtr, string> use)
    {
        var folder = (IShellFolder)v.GetFolder(typeof(IShellFolder).GUID);
        int n = v.ItemCount(AllItems);
        var ret = stackalloc byte[272]; var buf = stackalloc char[1024];
        for (int i = 0; i < n; i++)
        {
            IntPtr pidl = 0;
            try
            {
                pidl = v.Item(i);
                new Span<byte>(ret, 272).Clear();
                folder.GetDisplayNameOf(pidl, FullParsing, ret);
                if (Native.StrRetToBufW(ret, pidl, buf, 1024) == 0) use(pidl, new string(buf));
            }
            catch (COMException) { /* the icon went away while we were looking */ }
            finally { Marshal.FreeCoTaskMem(pidl); }
        }
    }

    public DesktopState? Capture()
    {
        try
        {
            var v = View(); var icons = new List<IconSpot>();
            Each(v, (pidl, name) => { var p = v.GetItemPosition(pidl); icons.Add(new(name, p.X, p.Y)); });
            v.GetViewModeAndIconSize(out int mode, out int size);
            var (pictures, fit) = Wallpapers();
            return new DesktopState { Icons = icons, Widgets = Widgets(), ViewMode = mode, IconSize = size, Flags = v.GetCurrentFolderFlags() & (AutoArrange | SnapToGrid), Wallpapers = pictures, WallpaperFit = fit, TaskbarAutoHide = AutoHide() };
        }
        catch (Exception e) { log("Could not read the desktop: " + e.Message); return null; }
    }

    public void Apply(DesktopState s, bool wallpaper)
    {
        Try("taskbar", () => { if (s.TaskbarAutoHide is { } hide && AutoHide() != hide) SetAutoHide(hide); });
        if (wallpaper) Try("wallpaper", () => SetWallpapers(s));
        PlaceWidgets(s.Widgets);
        Try("icons", () =>
        {
            var v = View();
            v.GetViewModeAndIconSize(out int mode, out int size);
            if (s.IconSize > 0 && (mode != s.ViewMode || size != s.IconSize)) v.SetViewModeAndIconSize(s.ViewMode, s.IconSize);
            bool arrange = (s.Flags & AutoArrange) != 0;
            // Both off first, or Explorer nudges each icon as it lands.
            if (!arrange)
            {
                v.SetCurrentFolderFlags(AutoArrange | SnapToGrid, 0);
                int first = Move(v, s.Icons), left = first;
                for (int i = 0; i < 4 && left > 0; i++) { Thread.Sleep(60); left = Move(v, s.Icons); }
                v.SetCurrentFolderFlags(AutoArrange | SnapToGrid, s.Flags);
                // Turning the grid back on can nudge icons, so look once more.
                if (left == 0) left = Move(v, s.Icons);
                if (left > 0) left = Move(v, s.Icons);
                if (first > 0) log($"Moved {first} desktop icons back{(left > 0 ? $", {left} would not stay" : "")}");
            }
            else v.SetCurrentFolderFlags(AutoArrange | SnapToGrid, s.Flags);
        });
    }

    /// <summary>Puts every icon that is out of place back in one go, so swapped icons do not push each other aside. Returns how many were out of place.</summary>
    static int Move(IFolderView2 v, List<IconSpot> saved)
    {
        // A queue, because Undock 1.0 and 1.1 saved two icons with one name as two entries with the same key.
        var want = saved.DistinctBy(i => (i.X, i.Y)).GroupBy(i => i.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => new Queue<IconSpot>(g), StringComparer.OrdinalIgnoreCase);
        var pidls = new List<IntPtr>(); var points = new List<Pt>(); var strangers = new List<(IntPtr pidl, Pt at)>(); var taken = new HashSet<(int, int)>();
        try
        {
            Each(v, (pidl, name) =>
            {
                var p = v.GetItemPosition(pidl);
                // Those versions also left the folder out of the name.
                if (!(want.TryGetValue(name, out var q) && q.TryDequeue(out var w)) && !(want.TryGetValue(name[(name.LastIndexOf('\\') + 1)..], out q) && q.TryDequeue(out w))) { strangers.Add((Native.ILClone(pidl), p)); return; }
                taken.Add((w.X, w.Y));
                if (p.X != w.X || p.Y != w.Y) { pidls.Add(Native.ILClone(pidl)); points.Add(new Pt { X = w.X, Y = w.Y }); }
            });
            // An icon this setup has never seen may be sitting on a saved place. Move it to the nearest free one.
            v.GetSpacing(out var cell);
            if (cell.X > 0 && cell.Y > 0 && taken.Count > 0)
            {
                int ox = taken.Min(t => t.Item1), oy = taken.Min(t => t.Item2), bottom = Math.Max(taken.Max(t => t.Item2), oy + cell.Y * 4);
                bool Near((int x, int y) a, int x, int y) => Math.Abs(a.x - x) < cell.X / 2 && Math.Abs(a.y - y) < cell.Y / 2;
                foreach (var s in strangers) if (!taken.Any(t => Near(t, s.at.X, s.at.Y))) taken.Add((s.at.X, s.at.Y));
                    else
                        for (int i = 0, rows = (bottom - oy) / cell.Y + 1; i < 4000; i++)
                        {
                            int x = ox + i / rows * cell.X, y = oy + i % rows * cell.Y;
                            if (taken.Any(t => Near(t, x, y))) continue;
                            taken.Add((x, y)); pidls.Add(Native.ILClone(s.pidl)); points.Add(new Pt { X = x, Y = y }); break;
                        }
            }
            if (pidls.Count > 0) v.SelectAndPositionItems((uint)pidls.Count, pidls.ToArray(), points.ToArray(), PositionItem);
            return pidls.Count;
        }
        finally { foreach (var p in pidls) Marshal.FreeCoTaskMem(p); foreach (var s in strangers) Marshal.FreeCoTaskMem(s.pidl); }
    }

    void Try(string what, Action a) { try { a(); } catch (Exception e) { log($"Could not restore {what}: {e.Message}"); } }

    static IDesktopWallpaper Wallpaper() => (IDesktopWallpaper)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD"))!)!;

    /// <summary>0 is a picture. Slideshow and Spotlight change by themselves, so those are left alone.</summary>
    static bool PlainPicture() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Wallpapers", "BackgroundType", 0) is not int t || t == 0;

    (Dictionary<string, string>, int) Wallpapers()
    {
        var d = new Dictionary<string, string>();
        try
        {
            if (!PlainPicture()) return (d, -1);
            var w = Wallpaper();
            foreach (var (id, path) in WinDisplays.DevicePaths())
                try { if (w.GetWallpaper(path) is { Length: > 0 } p) d[id] = p; } catch (Exception) { /* not an active screen */ }
            return (d, w.GetPosition());
        }
        catch (Exception e) { log("Could not read the wallpaper: " + e.Message); return (d, -1); }
    }

    void SetWallpapers(DesktopState s)
    {
        if (s.Wallpapers.Count == 0 || !PlainPicture()) return;
        var w = Wallpaper(); var paths = WinDisplays.DevicePaths();
        foreach (var (id, picture) in s.Wallpapers)
        {
            if (!paths.TryGetValue(id, out var path) || !File.Exists(picture)) continue;
            string now = ""; try { now = w.GetWallpaper(path); } catch (Exception) { continue; }
            if (!string.Equals(now, picture, StringComparison.OrdinalIgnoreCase)) { w.SetWallpaper(path, picture); log("Wallpaper restored"); }
        }
        if (s.WallpaperFit >= 0 && w.GetPosition() != s.WallpaperFit) w.SetPosition(s.WallpaperFit);
    }

    static bool AutoHide() { var a = new AppBar { Size = sizeof(AppBar) }; return ((ulong)Native.SHAppBarMessage(4, ref a) & 1) != 0; }
    static void SetAutoHide(bool on) { var a = new AppBar { Size = sizeof(AppBar), LParam = on ? 1 : 2 }; Native.SHAppBarMessage(10, ref a); }
}
