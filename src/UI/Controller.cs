using System.Text.Json;
using Avalonia.Threading;
using Undock.Core;
using Undock.Win;

namespace Undock.UI;

public sealed record ViewState(Status Status, Settings Settings);

public interface IController
{
    ViewState? State { get; }
    /// <summary>Raised on the UI thread, only when something on show is different.</summary>
    event Action? Changed;
    event Action<string, string>? Notified;
    void Do(Action<Engine, DateTime> command);
    void EnableHibernate();
    void OpenWindowsPower();
    void OpenLog();
    void Uninstall();
}

/// <summary>Carries state from the engine's thread to the window as copies, so the two never share a list.</summary>
sealed class Controller : IController
{
    readonly EngineHost host;
    string last = "";
    public ViewState? State { get; private set; }
    public event Action? Changed;
    public event Action<string, string>? Notified;

    public Controller(Engine engine, EngineHost host)
    {
        this.host = host;
        engine.StatusChanged += s =>
        {
            var v = Copy(s, engine.Settings, out var text);
            if (text == last) return;
            last = text;
            Dispatcher.UIThread.Post(() => { State = v; Changed?.Invoke(); });
        };
        engine.Notify += (t, m) => Dispatcher.UIThread.Post(() => Notified?.Invoke(t, m));
    }

    public static ViewState Copy(Status status, Settings s, out string text)
    {
        var slim = new Settings
        {
            Paused = s.Paused, GuardLid = s.GuardLid, AloneAction = s.AloneAction, StayOnOnBattery = s.StayOnOnBattery, GraceSeconds = s.GraceSeconds,
            TrackIcons = s.TrackIcons, RestoreWallpaper = s.RestoreWallpaper, Notify = s.Notify, StartWithWindows = s.StartWithWindows, OpenAtStart = s.OpenAtStart,
            Setups = s.Setups.Select(x => new Setup { Key = x.Key, Name = x.Name, Screens = x.Screens, SavedAt = x.SavedAt }).ToList()
        };
        text = JsonSerializer.Serialize(new { status, slim }, JsonStore.Options);
        return new(status, slim);
    }

    public void Do(Action<Engine, DateTime> command) => host.Post(e => command(e, DateTime.UtcNow));
    public void EnableHibernate() => Install.EnableHibernate();
    public void OpenWindowsPower() => Install.OpenUrl("ms-settings:powersleep");
    public void OpenLog() => Install.OpenFolder(Log.Folder);
    public Action? OnUninstall { get; init; }
    public void Uninstall() => OnUninstall?.Invoke();
}
