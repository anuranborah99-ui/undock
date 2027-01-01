using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Undock.Core;

namespace Undock.Win;

/// <summary>Runs the engine on its own thread with a hidden window, which is how Windows reports lid, power and screen changes.</summary>
sealed class EngineHost
{
    const uint Run = 0x8001;
    static readonly Guid LidSwitch = new("BA3E0F4D-B817-4094-A2D1-D56379E6A0F3");
    readonly ConcurrentQueue<Action> jobs = new();
    readonly Engine engine;
    WndProc? proc; IntPtr hwnd;
    Thread? thread;

    public EngineHost(Engine e) => engine = e;

    public void Start()
    {
        var ready = new ManualResetEventSlim();
        thread = new Thread(() => Loop(ready)) { IsBackground = true, Name = "engine" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start(); ready.Wait(5000);
    }

    public void Post(Action<Engine> a) { jobs.Enqueue(() => a(engine)); Native.PostMessageW(hwnd, Run, 0, 0); }

    public void StopSafely()
    {
        var done = new ManualResetEventSlim();
        Post(e => { e.LeaveSafe(); done.Set(); Native.PostQuitMessage(0); });
        done.Wait(5000);
    }

    void Loop(ManualResetEventSlim ready)
    {
        proc = Handle;
        var cls = new WndClass { Proc = Marshal.GetFunctionPointerForDelegate(proc), Instance = Native.GetModuleHandleW(null), Name = "UndockEngine" };
        Native.RegisterClassW(cls);
        hwnd = Native.CreateWindowExW(0, "UndockEngine", "Undock engine", 0, 0, 0, 0, 0, 0, 0, cls.Instance, 0);
        if (hwnd == 0) Log.Write("No message window, error " + Marshal.GetLastWin32Error());
        if (Native.RegisterPowerSettingNotification(hwnd, LidSwitch, 0) == 0) Log.Write("No lid notifications");
        Native.SetTimer(hwnd, 1, 1000, 0);
        ready.Set();
        while (Native.GetMessageW(out var m, 0, 0, 0) > 0) Native.DispatchMessageW(m);
    }

    uint pace;
    /// <summary>Once a second when idle, ten times a second during a switch.</summary>
    void Pace() { uint ms = engine.Busy ? 100u : 1000u; if (ms != pace) { pace = ms; Native.SetTimer(hwnd, 1, ms, 0); } }

    IntPtr Handle(IntPtr h, uint msg, IntPtr w, IntPtr l)
    {
        try
        {
            switch (msg)
            {
                case 0x113: engine.Tick(DateTime.UtcNow); Pace(); return 0;
                case Run: while (jobs.TryDequeue(out var j)) j(); Pace(); return 0;
                case 0x7E or 0x219: engine.Poke(); Pace(); break; // WM_DISPLAYCHANGE, WM_DEVICECHANGE
                case 0x16 when w != 0: engine.LeaveSafe(); return 0; // WM_ENDSESSION
                case 0x218: // WM_POWERBROADCAST
                    if (w == 0x8013 && Marshal.PtrToStructure<Guid>(l) == LidSwitch) { engine.SetLid(Marshal.ReadInt32(l, 20) == 0); Pace(); }
                    else if (w == 4) Log.Write("Going to sleep");
                    else if (w == 0x12) { Log.Write("Woke up"); engine.Poke(); Pace(); }
                    return 1;
            }
        }
        catch (Exception e) { Log.Write("Engine error: " + e); }
        return Native.DefWindowProcW(h, msg, w, l);
    }
}
