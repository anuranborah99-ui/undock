using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using Undock.Core;
using Undock.Win;

namespace Undock.UI;

public sealed class App : Application
{
    internal static IController? Controller;
    internal static bool StartHidden, SayHello;
    internal static Action? Quit;
    MainWindow? window;
    Toast? toast;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime life && Controller is { } c)
        {
            life.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Tray(c);
            c.Notified += (t, m) => { toast?.Close(); toast = new Toast(t, m); toast.Show(); };
            if (!StartHidden) Open();
            else if (SayHello)
            {
                void Hello() { if (c.State is not { } s || s.Status.Key == "") return; c.Changed -= Hello; if (s.Settings.Notify && toast is null) { toast = new Toast("Undock is running", Words.Title(s) + ". Click the icon by the clock to open it."); toast.Show(); } }
                c.Changed += Hello;
            }
        }
        base.OnFrameworkInitializationCompleted();
    }

    void Tray(IController c)
    {
        NativeMenuItem Item(string text, Action a) { var i = new NativeMenuItem(text); i.Click += (_, _) => a(); return i; }
        var now = new NativeMenuItem("Starting") { IsEnabled = false };
        var lid = new NativeMenuItem("") { IsEnabled = false };
        var pause = Item("Pause setups", () => c.Do((e, _) => e.Change(s => s.Paused = !s.Paused)));
        var menu = new NativeMenu { now, lid, new NativeMenuItemSeparator(), Item("Open Undock", Open),
            Item("Save this setup", () => c.Do((e, _) => e.SaveCurrent())), Item("Restore this setup", () => c.Do((e, t) => e.RestoreCurrent(t))),
            pause, new NativeMenuItemSeparator(), Item("Quit", () => Quit?.Invoke()) };
        var icon = new TrayIcon { Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://Undock/Assets/undock.ico"))), ToolTipText = "Undock", Menu = menu };
        icon.Clicked += (_, _) => Open();
        TrayIcon.SetIcons(this, new TrayIcons { icon });
        void Show()
        {
            if (c.State is not { } s) return;
            now.Header = Words.Title(s); lid.Header = Words.Lid(s);
            pause.Header = s.Settings.Paused ? "Resume setups" : "Pause setups";
            icon.ToolTipText = $"Undock\n{Words.Title(s)}\n{Words.Lid(s)}";
        }
        c.Changed += Show; Show();
    }

    public void Open()
    {
        if (window is null) { window = new MainWindow(Controller!); window.Closed += (_, _) => window = null; window.Show(); }
        window.WindowState = WindowState.Normal; window.Activate();
    }
}
