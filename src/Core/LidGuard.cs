namespace Undock.Core;

/// <summary>
/// Keeps a shut laptop from running in a bag. It looks at the situation every tick rather than waiting for a
/// "lid closed" or "cable pulled" event, so the order things happen in, a missed event or an unexpected wake
/// cannot leave the laptop on.
/// </summary>
public sealed class LidGuard
{
    readonly IPower power;
    readonly Action<string> log;
    DateTime? unsafeSince;
    DateTime lastTick, nextTry;
    int tries;
    (LidAction, LidAction)? written;
    DateTime writtenAt;
    public event Action? SettingsChanged;

    public LidGuard(IPower power, Action<string> log) { this.power = power; this.log = log; }

    public bool LidWriteFailed { get; private set; }
    public int? SecondsLeft { get; private set; }

    public static LidAction Alone(Settings s, IPower p) =>
        s.AloneAction == LidAction.Hibernate && !p.CanHibernate ? LidAction.Sleep : s.AloneAction;

    public static (LidAction plugged, LidAction battery) Wanted(Settings s, IPower p, bool external)
    {
        var alone = Alone(s, p);
        return external ? (LidAction.Nothing, s.StayOnOnBattery ? LidAction.Nothing : alone) : (alone, alone);
    }

    /// <summary>What happens if the lid is shut right now.</summary>
    public static LidAction IfClosedNow(Settings s, IPower p, bool external)
    {
        var w = Wanted(s, p, external);
        return p.OnBattery ? w.battery : w.plugged;
    }

    public void Forget() { written = null; unsafeSince = null; SecondsLeft = null; }

    public void Tick(DateTime now, Settings s, bool? lidClosed, bool external)
    {
        // A long gap between ticks means the laptop was asleep: start the countdown again.
        if (lastTick != default && now - lastTick > TimeSpan.FromSeconds(30)) { unsafeSince = null; tries = 0; nextTry = default; }
        lastTick = now;
        if (!s.GuardLid) { SecondsLeft = null; return; }

        var want = Wanted(s, power, external);
        // Written again now and then because tools such as Armoury Crate swap or reset power plans.
        if (written != want || now - writtenAt > TimeSpan.FromMinutes(1))
        {
            bool ok = power.SetLid(want.plugged, want.battery);
            if (written != want) log($"Lid action set to {want.plugged} plugged in, {want.battery} on battery, ok={ok}");
            LidWriteFailed = !ok; written = want; writtenAt = now;
        }
        if (!s.SafetyTimerSet && power.CanHibernate)
        {
            // Never or hours is how a sleeping laptop cooks in a bag. A shorter time the person chose is kept.
            if (power.ReadOptions().FirstOrDefault(o => o.Option == PowerOption.HibernateAfter) is { } h && h.Battery is 0 or > 900) power.SetOption(PowerOption.HibernateAfter, true, 900);
            s.SafetyTimerSet = true; SettingsChanged?.Invoke();
        }

        bool risky = lidClosed == true && IfClosedNow(s, power, external) != LidAction.Nothing;
        if (!risky) { unsafeSince = null; tries = 0; nextTry = default; SecondsLeft = null; return; }

        if (unsafeSince is null) { unsafeSince = now; log("Lid is shut and nothing should keep the laptop on"); }
        int left = s.GraceSeconds - (int)(now - unsafeSince.Value).TotalSeconds;
        SecondsLeft = Math.Max(0, left);
        if (left > 0 || now < nextTry) return;

        // If Windows refuses, switch between hibernate and sleep on each retry.
        var how = Alone(s, power);
        if (tries % 2 == 1) how = how == LidAction.Hibernate ? LidAction.Sleep : power.CanHibernate ? LidAction.Hibernate : how;
        tries++;
        nextTry = now.AddSeconds(20);
        log($"Putting the laptop away: {how}, try {tries}");
        if (!power.Suspend(how)) log($"{how} was refused");
    }
}
