using System.Runtime.InteropServices;

namespace Undock.Win;

[StructLayout(LayoutKind.Sequential)] struct Luid { public uint Low; public int High; }
[StructLayout(LayoutKind.Sequential)] struct Rational { public uint Num, Den; }
[StructLayout(LayoutKind.Sequential)] struct PathSource { public Luid Adapter; public uint Id, ModeIdx, Status; }
[StructLayout(LayoutKind.Sequential)]
struct PathTarget { public Luid Adapter; public uint Id, ModeIdx, Tech, Rotation, Scaling; public Rational Refresh; public uint ScanLine; public int Available; public uint Status; }
[StructLayout(LayoutKind.Sequential)] struct PathInfo { public PathSource Source; public PathTarget Target; public uint Flags; }
[StructLayout(LayoutKind.Sequential)] struct SourceMode { public uint Width, Height, PixelFormat; public int X, Y; }
[StructLayout(LayoutKind.Sequential)] unsafe struct Signal { public fixed byte Raw[48]; }
[StructLayout(LayoutKind.Explicit, Size = 64)]
struct ModeInfo
{
    [FieldOffset(0)] public uint Type; [FieldOffset(4)] public uint Id; [FieldOffset(8)] public Luid Adapter;
    [FieldOffset(16)] public SourceMode Source; [FieldOffset(16)] public Signal Target;
}
[StructLayout(LayoutKind.Sequential)] struct InfoHeader { public int Type; public uint Size; public Luid Adapter; public uint Id; }
[StructLayout(LayoutKind.Sequential)]
unsafe struct TargetName { public InfoHeader H; public uint Flags, Tech; public ushort Mfg, Product; public uint Connector; public fixed char Friendly[64]; public fixed char Path[128]; }
[StructLayout(LayoutKind.Sequential)] struct ColorInfo { public InfoHeader H; public uint Value, Encoding, Bits; }
[StructLayout(LayoutKind.Sequential)] struct SetValue { public InfoHeader H; public int Value; }
[StructLayout(LayoutKind.Sequential)] struct DpiInfo { public InfoHeader H; public int Min, Cur, Max; }
[StructLayout(LayoutKind.Sequential)] struct Pt { public int X, Y; }
[StructLayout(LayoutKind.Sequential)] struct Msg { public IntPtr Hwnd; public uint Message; public IntPtr W, L; public uint Time; public Pt P; }
[StructLayout(LayoutKind.Sequential)] struct PowerStatus { public byte Ac, Battery, Percent, Flag; public int Life, Full; }
[StructLayout(LayoutKind.Sequential)] struct AppBar { public int Size; public IntPtr Hwnd; public uint Callback, Edge; public int L, T, R, B; public IntPtr LParam; }
[StructLayout(LayoutKind.Sequential)] struct Privileges { public int Count; public Luid Id; public uint Attributes; }
[StructLayout(LayoutKind.Sequential)] struct Box { public int L, T, R, B; }
[StructLayout(LayoutKind.Sequential)] struct ScreenInfo { public int Size; public Box Screen, Work; public uint Flags; }
[StructLayout(LayoutKind.Sequential)] struct CopyData { public IntPtr Kind; public int Size; public IntPtr Data; }
delegate IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
struct WndClass { public uint Style; public IntPtr Proc; public int ClsExtra, WndExtra; public IntPtr Instance, Icon, Cursor, Brush; public string? Menu; public string Name; }

static unsafe class Native
{
    [DllImport("user32")] public static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32")] public static extern int QueryDisplayConfig(uint flags, ref uint nPaths, [Out] PathInfo[] paths, ref uint nModes, [Out] ModeInfo[] modes, IntPtr topology);
    [DllImport("user32")] public static extern int SetDisplayConfig(uint nPaths, PathInfo[] paths, uint nModes, ModeInfo[] modes, uint flags);
    [DllImport("user32")] public static extern int DisplayConfigGetDeviceInfo(void* info);
    [DllImport("user32")] public static extern int DisplayConfigSetDeviceInfo(void* info);

    [DllImport("powrprof")] public static extern uint PowerEnumerate(IntPtr root, IntPtr scheme, IntPtr sub, uint access, uint index, byte* buf, ref uint size);
    [DllImport("powrprof")] public static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
    [DllImport("powrprof")] public static extern uint PowerSetActiveScheme(IntPtr root, in Guid scheme);
    [DllImport("powrprof")] public static extern uint PowerReadACValueIndex(IntPtr root, in Guid scheme, in Guid sub, in Guid setting, out uint value);
    [DllImport("powrprof")] public static extern uint PowerReadDCValueIndex(IntPtr root, in Guid scheme, in Guid sub, in Guid setting, out uint value);
    [DllImport("powrprof")] public static extern uint PowerWriteACValueIndex(IntPtr root, in Guid scheme, in Guid sub, in Guid setting, uint value);
    [DllImport("powrprof")] public static extern uint PowerWriteDCValueIndex(IntPtr root, in Guid scheme, in Guid sub, in Guid setting, uint value);
    [DllImport("powrprof")] public static extern byte GetPwrCapabilities(byte* caps);
    [DllImport("powrprof", SetLastError = true)] public static extern byte SetSuspendState(byte hibernate, byte force, byte noWake);
    [DllImport("kernel32")] public static extern bool GetSystemPowerStatus(out PowerStatus s);
    [DllImport("kernel32")] public static extern IntPtr LocalFree(IntPtr p);
    [DllImport("kernel32")] public static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32")] public static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandleW(string? name);
    [DllImport("advapi32", SetLastError = true)] public static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32", SetLastError = true, CharSet = CharSet.Unicode)] public static extern bool LookupPrivilegeValueW(string? system, string name, out Luid id);
    [DllImport("advapi32", SetLastError = true)] public static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, in Privileges p, int len, IntPtr prev, IntPtr ret);

    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern ushort RegisterClassW(in WndClass c);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr CreateWindowExW(uint ex, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    [DllImport("user32")] public static extern IntPtr DefWindowProcW(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32")] public static extern int GetMessageW(out Msg m, IntPtr h, uint min, uint max);
    [DllImport("user32")] public static extern IntPtr DispatchMessageW(in Msg m);
    [DllImport("user32")] public static extern bool PostMessageW(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32")] public static extern void PostQuitMessage(int code);
    [DllImport("user32")] public static extern UIntPtr SetTimer(IntPtr h, UIntPtr id, uint ms, IntPtr proc);
    [DllImport("user32")] public static extern IntPtr RegisterPowerSettingNotification(IntPtr h, in Guid setting, uint flags);

    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowW(string cls, string? title);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string cls, string? title);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int GetWindowTextW(IntPtr h, System.Text.StringBuilder text, int max);
    [DllImport("user32")] public static extern bool PhysicalToLogicalPointForPerMonitorDPI(IntPtr h, ref Pt p);
    [DllImport("user32")] public static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("user32")] public static extern bool GetMonitorInfoW(IntPtr m, ref ScreenInfo i);
    [DllImport("shcore")] public static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);
    [DllImport("user32")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")] public static extern bool GetWindowRect(IntPtr h, out Box r);
    [DllImport("user32", SetLastError = true)] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
    [DllImport("user32")] public static extern IntPtr SendMessageTimeoutW(IntPtr h, uint m, IntPtr w, ref CopyData l, uint flags, uint ms, out IntPtr result);

    [DllImport("shell32")] public static extern IntPtr ILClone(IntPtr pidl);
    [DllImport("shell32")] public static extern UIntPtr SHAppBarMessage(uint msg, ref AppBar data);
    [DllImport("shlwapi", CharSet = CharSet.Unicode)] public static extern int StrRetToBufW(byte* ret, IntPtr pidl, char* buf, uint len);
}
