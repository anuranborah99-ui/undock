using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Undock.Core;
using Undock.UI;
using Xunit;

class RigController : IController
{
    readonly Rig r;
    public RigController(Rig r) { this.r = r; Refresh(); }
    void Refresh() { State = new(r.E.Status, r.E.Settings); Changed?.Invoke(); }
    public ViewState? State { get; private set; }
    public event Action? Changed; public event Action<string, string>? Notified { add { } remove { } }
    public void Do(Action<Engine, DateTime> c) { c(r.E, r.Now); r.Wait(12); Refresh(); }
    public void EnableHibernate() { } public void OpenLog() { } public void OpenWindowsPower() { } public void Uninstall() { }
}

public class Shots
{
    [Fact] public async Task Window_draws_and_buttons_work()
    {
        var dir = Environment.GetEnvironmentVariable("SHOTS") ?? Path.GetTempPath();
        using var s = HeadlessUnitTestSession.StartNew(typeof(Entry));
        await s.Dispatch(() =>
        {
            var r = new Rig().Wait(20); r.Plug(); r.Wait(20); r.Modes = new() { Rig.UwMode, Rig.LapMode with { X = 3440 } }; r.E.SaveCurrent(); r.Wait(2);
            var c = new RigController(r);
            var w = new MainWindow(c); w.Height = 1180; w.Show(); Save(w, dir, "monitor");
            r.Unplug(); r.Wait(30); r.Hib = false; r.Wait(1); c.Do((_, _) => { }); w.Width = 760; Save(w, dir, "laptop");
            var t = new Toast("Laptop on its own", "Your setup is back."); t.Show(); Save(t, dir, "toast"); t.Close();
            w.Close();
        }, default);
    }
    static void Save(Window w, string dir, string n) { Avalonia.Threading.Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(3); w.CaptureRenderedFrame()!.Save(Path.Combine(dir, n + ".png")); }
}
public class Entry { public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseSkia().WithInterFont().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }); }
