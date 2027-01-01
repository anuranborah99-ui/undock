using Undock.Core;

namespace Undock.UI;

static class Words
{
    public static string Title(ViewState v) => v.Status.Key == "" ? "Looking for screens" : v.Status.SetupName ?? SetupKey.DefaultName(v.Status.Connected, v.Status.LidClosed == true);

    public static string Phase(ViewState v) => v.Status switch
    {
        { Problem: { } p } => p,
        { Phase: Core.Phase.Paused } => "Paused. Your setups are not being restored.",
        { Phase: Core.Phase.Settling or Core.Phase.Starting } => "Waiting for the screens to settle",
        { Phase: Core.Phase.Learning } => "New setup. Saving it in a few seconds",
        { Phase: Core.Phase.Restoring } => "Putting your setup back",
        { Changed: true } => "Different from what you saved. Save it to keep it, or restore the old one.",
        { SetupName: null } => "Not saved yet",
        _ => "Saved. It comes back whenever you connect this way."
    };

    public static string Lid(ViewState v) => !v.Settings.GuardLid ? "Close the lid: Windows decides" : v.Status.IfClosed switch
    {
        LidAction.Nothing => "Close the lid: stays on",
        LidAction.Hibernate => "Close the lid: hibernates",
        LidAction.Sleep => "Close the lid: sleeps",
        _ => "Close the lid: shuts down"
    };

    public static string LidWhy(ViewState v)
    {
        var s = v.Status;
        if (!v.Settings.GuardLid) return "Lid protection is off, so the laptop may keep running in a bag.";
        if (s.LidWriteFailed) return "Windows did not accept the lid setting. Undock still puts the laptop away itself while it is running.";
        if (s.IfClosed == LidAction.Nothing) return $"A monitor is connected. Unplug it with the lid shut and the laptop goes away after {v.Settings.GraceSeconds} seconds.";
        if (s.IfClosed == LidAction.Hibernate) return "Fully off with your work kept. Safe to put in a bag.";
        return "Sleep can wake up in a bag and get hot. Hibernate is safer.";
    }

    public static (string label, string hint) Power(PowerOption o) => o switch
    {
        PowerOption.ScreenOff => ("Turn the screen off after", "Only the screen. Everything keeps running."),
        PowerOption.SleepAfter => ("Sleep after", "When you leave it alone this long. Wakes quickly."),
        PowerOption.HibernateAfter => ("Hibernate after", "Turns a sleeping laptop fully off. Keep this short on battery."),
        _ => ("Power button", "What a short press does.")
    };

    public static string Value(PowerOption o, uint v) => o == PowerOption.PowerButton
        ? v switch { 0 => "Nothing", 1 => "Sleep", 2 => "Hibernate", 3 => "Shut down", 4 => "Screen off", _ => "Other" }
        : v == 0 ? "Never" : v < 60 ? $"{v} sec" : v % 3600 == 0 ? v == 3600 ? "1 hour" : $"{v / 3600} hours" : $"{Math.Round(v / 60.0)} min";

    public static string Short(ScreenMode m) => $"{m.Width} × {m.Height}, {Math.Round(m.Hz)} Hz";

    public static string Screen(ScreenMode m)
    {
        bool turned = m.Rotation is 2 or 4;
        var parts = new List<string> { $"{m.Width} × {m.Height}" };
        if (Layouts.Aspect(m.Width, m.Height) is { Length: > 0 } a) parts.Add(a);
        parts.Add($"{Math.Round(m.Hz)} Hz");
        if (m.Dpi is { } d) parts.Add($"{d}% scaling");
        if (m.Hdr == true) parts.Add("HDR");
        if (turned) parts.Add("portrait");
        return string.Join(", ", parts);
    }
}
