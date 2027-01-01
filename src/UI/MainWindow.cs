using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Undock.Core;
using Undock.Win;

namespace Undock.UI;

public sealed class MainWindow : Window
{
    readonly IController c;
    readonly TextBlock title = new() { FontSize = 26, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock phase = Dim(""), lid = new() { FontSize = 17, FontWeight = FontWeight.SemiBold }, lidWhy = Dim("");
    readonly StackPanel modes = new() { Spacing = 2 }, setups = new() { Spacing = 4 };
    readonly Border map = new() { Height = 150 };
    readonly Ellipse dot = new() { Width = 10, Height = 10, VerticalAlignment = VerticalAlignment.Center };
    readonly Button save = new() { Content = "Save this setup" }, restore = new() { Content = "Restore" };
    readonly RadioButton hibernate = Choice("Hibernate", "Saves your open work to the disk and turns fully off. Starting takes a little longer. Uses almost no battery and stays cool in a bag."),
        sleep = Choice("Sleep", "Ready again in a second or two, but stays partly on. Drains the battery slowly and can wake up in a bag and get hot.");
    readonly StackPanel power = new() { Spacing = 10 }; string powerShown = "";
    readonly Border noHibernate;
    readonly List<Action<Settings>> sync = new();
    bool updating; string listed = "";

    public MainWindow(IController controller)
    {
        c = controller;
        Title = "Undock"; Width = 920; Height = 720; MinWidth = 760; MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://Undock/Assets/undock.ico")));
        save.Classes.Add("main");
        save.Click += (_, _) => c.Do((e, _) => e.SaveCurrent());
        restore.Click += (_, _) => c.Do((e, t) => e.RestoreCurrent(t));

        var hero = new Grid { ColumnDefinitions = new("*,300"), ColumnSpacing = 24 };
        hero.Children.Add(new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Children = { title, modes, phase,
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new(0, 8, 0, 0), Children = { save, restore } } } });
        Grid.SetColumn(map, 1); hero.Children.Add(map);

        var fix = new Button { Content = "Turn on hibernate" }; fix.Click += (_, _) => c.EnableHibernate();
        noHibernate = new Border { Margin = new(0, 4, 0, 4), Child = new StackPanel { Spacing = 8, Children = { Warn("Hibernate is switched off in Windows, so Undock uses sleep for now. Turning it on asks for administrator permission."), fix } } };
        hibernate.IsCheckedChanged += (_, _) => Alone(hibernate, LidAction.Hibernate);
        sleep.IsCheckedChanged += (_, _) => Alone(sleep, LidAction.Sleep);

        var lidPanel = Panel(new StackPanel { Spacing = 6, Children = {
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { dot, lid } }, lidWhy, noHibernate, new Border { Height = 4 },
            Row("Protect the laptop when the lid is shut", "Keeps it on with a monitor and puts it away without one.", s => s.GuardLid, (s, v) => s.GuardLid = v),
            new StackPanel { Margin = new(0, 6, 0, 2), Spacing = 2, Children = { new TextBlock { Text = "Without a monitor, closing the lid makes it" }, hibernate, sleep } },
            Row("Stay on with a monitor on battery too", null, s => s.StayOnOnBattery, (s, v) => s.StayOnOnBattery = v) } });
        var powerPanel = Panel(new StackPanel { Spacing = 12, Children = { Head("Power options"),
            Dim("These are Windows' own settings. Change them here and Windows follows. Change them in Windows and they update here. Only the lid is always set by Undock."), power, Quiet("Open Windows power settings", c.OpenWindowsPower) } });

        var general = Panel(new StackPanel { Spacing = 6, Children = { Head("General"),
            Row("Start with Windows", "Undock has to be running to do its job. It starts quietly by the clock.", s => s.StartWithWindows, (s, v) => s.StartWithWindows = v),
            Row("Open this window then too", null, s => s.OpenAtStart, (s, v) => s.OpenAtStart = v),
            Row("Remember icons and widgets as I move them", "Works with Rainmeter. New ones join the setup you are using.", s => s.TrackIcons, (s, v) => s.TrackIcons = v),
            Row("Restore the wallpaper", null, s => s.RestoreWallpaper, (s, v) => s.RestoreWallpaper = v),
            Row("Show a note when a setup comes back", null, s => s.Notify, (s, v) => s.Notify = v),
            Row("Pause setups", "Lid protection keeps working.", s => s.Paused, (s, v) => s.Paused = v) } });

        var log = Quiet("Open the log folder", c.OpenLog);
        var remove = Quiet("Remove Undock", () => ConfirmRemove());
        var left = new StackPanel { Spacing = 16, Children = { Panel(new StackPanel { Spacing = 12, Children = { Head("Your setups"), setups } }), general } };
        var right = new StackPanel { Spacing = 16, Children = { lidPanel } };
        var columns = new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = 16, Children = { left, right } };
        Grid.SetColumn(right, 1);
        Content = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = new StackPanel { Margin = new(28, 24), Spacing = 24, Children = { hero, new StackPanel { Spacing = 16, Children = { columns, powerPanel, new StackPanel { Orientation = Orientation.Horizontal, Children = { log, remove } } } } } } };

        c.Changed += Update; Closed += (_, _) => c.Changed -= Update;
        Update();
    }

    void Alone(RadioButton b, LidAction a) { if (!updating && b.IsChecked == true) c.Do((e, _) => e.Change(s => s.AloneAction = a)); }

    void Update()
    {
        if (c.State is not { } v) { title.Text = "Looking for screens"; return; }
        updating = true;
        var s = v.Status;
        title.Text = Words.Title(v); phase.Text = Words.Phase(v);
        phase.Foreground = Brush(s.Problem is not null || s.Changed ? "Warn" : "Dim");
        modes.Children.Clear();
        foreach (var m in s.Screens) modes.Children.Add(new TextBlock { Text = (s.Screens.Count > 1 ? m.Name + ": " : "") + Words.Screen(m), TextWrapping = TextWrapping.Wrap });
        map.Child = new ScreenMap(s.Screens, true);
        save.IsEnabled = s.Key != "" && s.Phase is Core.Phase.Ready or Core.Phase.Learning or Core.Phase.Paused;
        restore.IsEnabled = s.SetupName is not null && s.Phase == Core.Phase.Ready;
        lid.Text = Words.Lid(v); lidWhy.Text = Words.LidWhy(v);
        dot.Fill = Brush(!v.Settings.GuardLid || s.LidWriteFailed || s.IfClosed == LidAction.Sleep ? "Warn" : "Go");
        noHibernate.IsVisible = v.Settings.GuardLid && !s.CanHibernate;
        hibernate.IsChecked = v.Settings.AloneAction == LidAction.Hibernate; sleep.IsChecked = v.Settings.AloneAction == LidAction.Sleep;
        hibernate.IsEnabled = sleep.IsEnabled = v.Settings.GuardLid;
        foreach (var f in sync) f(v.Settings);
        var shown = string.Join("|", s.Power) + s.CanHibernate;
        if (shown != powerShown) { powerShown = shown; Power(v); }
        // Rebuilt only when it differs, so a name being typed is not wiped.
        var sign = s.Key + string.Join("|", v.Settings.Setups.Select(x => x.Key + x.Name + x.SavedAt.Ticks));
        if (sign != listed) { listed = sign; List(v); }
        updating = false;
    }

    void List(ViewState v)
    {
        setups.Children.Clear();
        if (v.Settings.Setups.Count == 0) setups.Children.Add(Dim("The setup you are using now is saved first. Connect your monitor and it gets its own."));
        foreach (var s in v.Settings.Setups.OrderByDescending(x => x.LaptopOnly).ThenBy(x => x.Name))
        {
            bool here = s.Key == v.Status.Key; var k = s.Key; var old = s.Name;
            var name = new TextBox { Text = s.Name, BorderThickness = new(0), Background = Brushes.Transparent, Padding = new(0), MinHeight = 22, FontWeight = FontWeight.SemiBold };
            ToolTip.SetTip(name, "Click to rename");
            void Commit() { if (name.Text is { } t && t.Trim() != "" && t != old) { old = t; c.Do((e, _) => e.Rename(k, t)); } }
            name.LostFocus += (_, _) => Commit();
            name.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Commit(); Focus(); } };
            var main = s.Screens.FirstOrDefault(x => x.Primary) ?? s.Screens.FirstOrDefault();
            var row = new Grid { ColumnDefinitions = new("68,*,Auto"), ColumnSpacing = 12 };
            row.Children.Add(new ScreenMap(s.Screens, false) { Height = 42 });
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, Dim(main is null ? "" : Words.Short(main)) } };
            Grid.SetColumn(words, 1); row.Children.Add(words);
            Control end = here ? new TextBlock { Text = "In use", Foreground = Brush("Go"), VerticalAlignment = VerticalAlignment.Center } : Quiet("Delete", () => c.Do((e, _) => e.Delete(k)));
            Grid.SetColumn(end, 2); row.Children.Add(end);
            setups.Children.Add(new Border { Padding = new(0, 8), Child = row });
        }
    }

    void Power(ViewState v)
    {
        power.Children.Clear();
        Grid Line(Control a, Control b, Control x) { var g = new Grid { ColumnDefinitions = new("*,150,150"), ColumnSpacing = 12, Children = { a, b, x } }; Grid.SetColumn(b, 1); Grid.SetColumn(x, 2); return g; }
        power.Children.Add(Line(new Panel(), Dim("On battery"), Dim("Plugged in")));
        foreach (var p in v.Status.Power)
        {
            if (p.Option == PowerOption.HibernateAfter && !v.Status.CanHibernate) continue;
            var (label, hint) = Words.Power(p.Option);
            var h = Dim(hint); h.FontSize = 13;
            power.Children.Add(Line(new StackPanel { Children = { new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap }, h } }, Pick(p, true, label), Pick(p, false, label)));
        }

        ComboBox Pick(PowerValue p, bool battery, string label)
        {
            uint now = battery ? p.Battery : p.PluggedIn;
            var values = p.Option == PowerOption.PowerButton ? new List<uint> { 1, 2, 3, 4, 0 } : new List<uint> { 60, 120, 180, 300, 600, 900, 1200, 1800, 2700, 3600, 7200, 10800, 18000, 0 };
            if (p.Option == PowerOption.PowerButton && !v.Status.CanHibernate) values.Remove(2);
            if (!values.Contains(now)) values.Insert(0, now);
            var box = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Top, ItemsSource = values.Select(x => Words.Value(p.Option, x)).ToList(), SelectedIndex = values.IndexOf(now) };
            Avalonia.Automation.AutomationProperties.SetName(box, label + (battery ? ", on battery" : ", plugged in"));
            box.SelectionChanged += (_, _) => { if (box.SelectedIndex >= 0 && values[box.SelectedIndex] != now) { now = values[box.SelectedIndex]; var set = now; c.Do((e, _) => e.SetPower(p.Option, battery, set)); } };
            return box;
        }
    }

    static RadioButton Choice(string name, string what)
    {
        var d = Dim(what); d.FontSize = 13;
        var b = new RadioButton { GroupName = "alone", VerticalContentAlignment = VerticalAlignment.Top, Content = new StackPanel { Children = { new TextBlock { Text = name }, d } } };
        Avalonia.Automation.AutomationProperties.SetName(b, name);
        return b;
    }

    void ConfirmRemove()
    {
        var yes = new Button { Content = "Remove Undock" }; var no = new Button { Content = "Keep it" };
        var text = Dim("This deletes your saved setups and puts Windows' own lid and sleep settings back the way they were. After that nothing stops the laptop running in a bag.");
        var d = new Window { Title = "Remove Undock", Width = 420, SizeToContent = SizeToContent.Height, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel { Margin = new(24), Spacing = 16, Children = { Head("Remove Undock?"), text, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { yes, no } } } } };
        yes.Click += (_, _) => { d.Close(); c.Uninstall(); }; no.Click += (_, _) => d.Close();
        d.ShowDialog(this);
    }

    Control Row(string label, string? hint, Func<Settings, bool> get, Action<Settings, bool> set)
    {
        var t = new ToggleSwitch { VerticalAlignment = VerticalAlignment.Center };
        Avalonia.Automation.AutomationProperties.SetName(t, label);
        t.IsCheckedChanged += (_, _) => { if (updating) return; bool v = t.IsChecked == true; c.Do((e, _) => e.Change(s => set(s, v))); };
        sync.Add(s => t.IsChecked = get(s));
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap } } };
        if (hint is not null) { var h = Dim(hint); h.FontSize = 13; words.Children.Add(h); }
        var g = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 12, MinHeight = 44, Children = { words, t } };
        Grid.SetColumn(t, 1);
        return g;
    }

    static IBrush Brush(string key) => (IBrush)Application.Current!.FindResource(key)!;
    static Button Quiet(string t, Action a) { var b = new Button { Content = t, VerticalAlignment = VerticalAlignment.Center }; b.Classes.Add("quiet"); b.Click += (_, _) => a(); return b; }
    static Border Panel(Control child) { var b = new Border { Child = child }; b.Classes.Add("panel"); return b; }
    static TextBlock Head(string t) { var x = new TextBlock { Text = t }; x.Classes.Add("head"); return x; }
    static TextBlock Dim(string t) { var x = new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap }; x.Classes.Add("dim"); return x; }
    static TextBlock Warn(string t) => new() { Text = t, TextWrapping = TextWrapping.Wrap, Foreground = Brush("Warn") };
}
