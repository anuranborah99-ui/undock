using Undock.Core;
using Xunit;

public class EngineTests
{
    /// <summary>Laptop saved, then ultrawide saved after arranging it by hand.</summary>
    static Rig TwoSetups()
    {
        var r = new Rig().Wait(20); r.Plug(); r.Wait(20);
        r.Modes = new() { Rig.UwMode, Rig.LapMode with { X = 3440 } }; r.Desk = Rig.Icons(700, 50);
        r.Wait(5); Assert.True(r.E.SaveCurrent());
        return r;
    }

    [Fact] public void Each_setup_comes_back_exactly()
    {
        var r = TwoSetups();
        Assert.Equal(new[] { "laptop", "GSM7714+laptop" }, r.Saved.Setups.Select(s => s.Key));
        for (int i = 0; i < 3; i++)
        {
            r.Unplug(); r.Wait(25);
            Assert.Equal(Rig.LapMode, Assert.Single(r.Modes)); Assert.Equal(Rig.Icons(10, 20).Icons, r.Desk.Icons); Assert.Equal(Phase.Ready, r.E.Status.Phase);
            r.Plug(); r.Wait(25);
            Assert.Equal(Rig.UwMode, r.Modes[0]); Assert.Equal(3440, r.Modes[1].X); Assert.Equal(Rig.Icons(700, 50).Icons, r.Desk.Icons);
        }
    }

    [Fact] public void Scrambled_icons_are_never_learned()
    {
        var r = TwoSetups(); r.Wait(59); r.Unplug(); r.Wait(200);
        Assert.Equal(Rig.Icons(10, 20).Icons, r.Saved.Setups[0].Desktop!.Icons); Assert.Equal(Rig.Icons(700, 50).Icons, r.Saved.Setups[1].Desktop!.Icons);
        r.Modes = new() { Rig.LapMode with { Width = 1280, Height = 720 } }; r.Desk = Rig.Icons(1, 1); r.Wait(130); // a full-screen game
        Assert.Equal(Rig.Icons(10, 20).Icons, r.Saved.Setups[0].Desktop!.Icons);
        Assert.True(r.E.Status.Changed);
    }

    [Fact] public void Moved_icons_are_remembered()
    { var r = new Rig().Wait(20); r.Desk = Rig.Icons(300, 300); r.Wait(61); Assert.Equal(Rig.Icons(300, 300).Icons, r.Saved.Setups[0].Desktop!.Icons); }

    static List<IconSpot> Clock(int x) => new() { new("clock", x, 40) };

    /// <summary>A clock saved at 2300 on the laptop and 3200 on the ultrawide.</summary>
    static Rig WithClock()
    {
        var r = new Rig { Open = Clock(2300) }; r.Wait(20); r.Plug(); r.Open = Clock(5); r.Wait(20);
        r.Modes = new() { Rig.UwMode, Rig.LapMode with { X = 3440 } }; r.Open = Clock(3200); Assert.True(r.E.SaveCurrent()); return r;
    }

    [Fact] public void Widgets_follow_the_setup()
    {
        var r = WithClock();
        r.Unplug(); r.Open = Clock(900); r.Wait(25); Assert.Equal(Clock(2300), r.Open);
        r.Plug(); r.Wait(25); Assert.Equal(Clock(3200), r.Open);
    }

    [Fact] public void Widgets_that_open_late_are_placed_not_learned()
    {
        var r = WithClock(); r.Open = new(); r.Unplug(); r.Wait(200); r.Open = Clock(77); r.Wait(6); Assert.Equal(Clock(2300), r.Open);
        r.Wait(130); Assert.Equal(Clock(2300), r.Saved.Setups[0].Desktop!.Widgets);
    }

    [Fact] public void Widgets_opening_just_before_learning_are_not_learned()
    {
        var r = WithClock(); r.Open = new(); r.Unplug(); r.Wait(30);
        for (int i = 0; i < 70; i++) { r.Open = new(); r.Wait(6); r.Open = Clock(77); r.Wait(1); Assert.Equal(Clock(2300), r.Saved.Setups[0].Desktop!.Widgets); }
    }

    [Fact] public void Widgets_I_drag_are_remembered_and_closed_ones_kept()
    {
        var r = WithClock(); r.Wait(10); r.Open = Clock(3000); r.Wait(70); Assert.Equal(Clock(3000), r.Saved.Setups[1].Desktop!.Widgets);
        r.Open = new(); r.Wait(130); Assert.Equal(Clock(3000), r.Saved.Setups[1].Desktop!.Widgets);
    }

    [Theory, InlineData(@"C:\U\Documents\Rainmeter\Skins\illustro\Clock\Clock.ini", null, @"illustro\Clock"), InlineData(@"D:\My\illustro\Clock.ini", @"D:\My\", "illustro"), InlineData(@"D:\x.ini", null, null)]
    public void Skin_names(string file, string? folder, string? config) => Assert.Equal(config, Undock.Win.Widgets.Config(file, folder));

    [Fact] public void An_icon_that_did_not_land_is_not_learned_and_is_tried_again()
    {
        var r = TwoSetups(); r.Wait(30);
        r.Mishap = d => d with { Icons = d.Icons.Select((i, n) => n == 0 ? i with { X = 888 } : i).ToList() };
        r.Unplug(); r.Wait(120); Assert.Equal(Rig.Icons(10, 20).Icons, r.Saved.Setups[0].Desktop!.Icons);
        r.Mishap = d => d; r.Plug(); r.Wait(25); r.Unplug(); r.Wait(25); Assert.Equal(Rig.Icons(10, 20).Icons, r.Desk.Icons);
    }

    [Fact] public void Moving_icons_in_one_setup_does_not_touch_the_other()
    {
        var r = TwoSetups(); r.Unplug(); r.Wait(25);
        r.Desk = r.Desk with { Icons = new() { new("bin", 10, 20), new("game", 400, 400), new("new", 10, 110) } }; r.Wait(15);
        r.Plug(); r.Wait(25);
        Assert.Equal(Rig.Icons(700, 50).Icons, r.Desk.Icons);
        r.Unplug(); r.Wait(25); Assert.Contains(new IconSpot("game", 400, 400), r.Desk.Icons); Assert.Contains(new IconSpot("new", 10, 110), r.Desk.Icons); Assert.Contains(new IconSpot("bin", 10, 20), r.Desk.Icons);
    }

    [Fact] public void Icons_come_back_after_a_game_changes_resolution()
    {
        var r = new Rig().Wait(40); r.Modes = new() { Rig.LapMode with { Width = 1280, Height = 720 } }; r.Desk = Rig.Icons(1, 1); r.Wait(60);
        r.Modes = new() { Rig.LapMode }; r.Wait(12); Assert.Equal(Rig.Icons(10, 20).Icons, r.Desk.Icons);
    }

    [Fact] public void Power_options_follow_windows_both_ways()
    {
        var r = new Rig().Wait(20); Assert.Equal(900u, r.Opt[PowerOption.HibernateAfter].Battery); // the safety net, set once
        r.E.SetPower(PowerOption.HibernateAfter, true, 3600); r.Wait(200); Assert.Equal(3600u, r.Opt[PowerOption.HibernateAfter].Battery);
        r.SetOption(PowerOption.SleepAfter, false, 0); r.Wait(6); Assert.Equal(0u, r.E.Status.Power.Single(p => p.Option == PowerOption.SleepAfter).PluggedIn);
    }

    [Fact] public void A_flicker_does_not_restore_anything()
    { var r = TwoSetups(); int n = r.Applied; var p = r.Plugged; r.Plugged = new(); r.Wait(2); r.Plugged = p; r.Wait(30); Assert.Equal(n, r.Applied); }

    [Fact] public void Resume_with_wrong_modes_is_repaired()
    { var r = new Rig().Wait(20); r.Scramble(); r.Now = r.Now.AddHours(8); r.Wait(20); Assert.Equal(Rig.LapMode, r.Modes[0]); }

    [Fact] public void Pausing_stops_setups_but_not_the_lid_guard()
    {
        var r = TwoSetups(); r.E.Change(s => s.Paused = true); int n = r.Applied; r.Unplug(); r.Wait(30); Assert.Equal(n, r.Applied);
        r.Shut(true); r.Wait(25); Assert.Equal(LidAction.Hibernate, r.Suspends[0]);
    }

    // The backpack

    [Theory, InlineData(true), InlineData(false)] public void Lid_shut_with_monitor_stays_on(bool battery)
    { var r = TwoSetups(); r.Battery = battery; r.Shut(true); r.Wait(7200); Assert.Empty(r.Suspends); Assert.Equal((LidAction.Nothing, LidAction.Nothing), r.Lid); }

    [Fact] public void Hdmi_pulled_with_lid_already_shut_hibernates()
    {
        var r = TwoSetups(); r.Shut(true); r.Wait(60); r.Plugged = new(); r.Wait(15); Assert.Empty(r.Suspends);
        r.Wait(10); Assert.Equal(new[] { LidAction.Hibernate }, r.Suspends); Assert.Equal((LidAction.Hibernate, LidAction.Hibernate), r.Lid);
    }

    [Fact] public void Laptop_screen_still_listed_when_shut_does_not_fool_it()
    { var r = TwoSetups(); r.Shut(true); r.Wait(60); r.Plugged = new() { Rig.Lap }; r.Wait(25); Assert.Single(r.Suspends); }

    [Fact] public void Hdmi_pulled_first_then_lid_is_left_to_windows_and_backed_up()
    { var r = TwoSetups(); r.Unplug(); r.Wait(3); Assert.Equal(LidAction.Hibernate, r.Lid.dc); r.Shut(true); r.Wait(25); Assert.Single(r.Suspends); }

    [Fact] public void Waking_in_the_bag_puts_it_away_again()
    { var r = new Rig().Wait(20); r.Shut(true); r.Wait(22); Assert.Single(r.Suspends); r.Now = r.Now.AddHours(1); r.Wait(23); Assert.Equal(2, r.Suspends.Count); }

    [Fact] public void Refused_hibernate_tries_sleep()
    { var r = new Rig { RefuseSuspend = true }.Wait(20); r.Shut(true); r.Wait(65); Assert.Equal(new[] { LidAction.Hibernate, LidAction.Sleep, LidAction.Hibernate }, r.Suspends); }

    [Fact] public void Unreadable_screens_with_lid_shut_count_as_no_monitor()
    { var r = TwoSetups(); r.Shut(true); r.Wait(30); r.FailDisplays = true; r.Wait(45); Assert.NotEmpty(r.Suspends); }

    [Fact] public void Opening_the_lid_cancels() { var r = new Rig().Wait(20); r.Shut(true); r.Wait(10); r.Shut(false); r.Wait(60); Assert.Empty(r.Suspends); }

    [Fact] public void Brief_hdmi_dropout_with_lid_shut_is_ignored()
    { var r = TwoSetups(); r.Shut(true); r.Wait(60); var p = r.Plugged; r.Plugged = new(); r.Wait(10); r.Plugged = p; r.Wait(120); Assert.Empty(r.Suspends); }

    [Fact] public void Quitting_leaves_windows_safe_and_turning_off_restores_originals()
    {
        var r = TwoSetups(); Assert.Equal(LidAction.Nothing, r.Lid.ac); r.E.LeaveSafe(); Assert.Equal((LidAction.Hibernate, LidAction.Hibernate), r.Lid);
        r.E.Change(s => s.GuardLid = false); Assert.True(r.Restored); Assert.Equal(LidAction.Nothing, r.Lid.ac);
    }

    [Fact] public void No_hibernate_falls_back_to_sleep() { var r = new Rig { Hib = false }.Wait(20); Assert.Equal(LidAction.Sleep, r.Lid.dc); }

    [Fact] public void Lid_closed_gets_its_own_setup_with_matching_icons()
    {
        var r = TwoSetups(); r.Shut(true); r.Modes = new() { Rig.UwMode }; r.Desk = Rig.Icons(999, 1); r.Wait(20);
        var s = r.Saved.Setups.Single(x => x.Key == "GSM7714"); Assert.Equal(Rig.Icons(700, 50).Icons, s.Desktop!.Icons); Assert.EndsWith("lid closed", s.Name);
    }

    [Fact] public void Settings_survive_a_damaged_file()
    {
        var f = Path.Combine(Directory.CreateTempSubdirectory().FullName, "s.json"); var st = new Undock.Win.JsonStore(f, _ => { });
        var r = TwoSetups(); st.Save(r.Saved); st.Save(r.Saved); File.WriteAllText(f, "{broken");
        var back = st.Load(); Assert.Equal(2, back.Setups.Count); Assert.Equal(r.Saved.Setups[1].Screens, back.Setups[1].Screens);
    }

    static byte[] Block(int w, int h, int mmW, int mmH, int cmW, int cmH)
    {
        var e = new byte[128]; for (int i = 1; i < 7; i++) e[i] = 255;
        e[21] = (byte)cmW; e[22] = (byte)cmH; e[54] = 1;
        e[56] = (byte)w; e[58] = (byte)(w >> 8 << 4); e[59] = (byte)h; e[61] = (byte)(h >> 8 << 4);
        e[66] = (byte)mmW; e[67] = (byte)mmH; e[68] = (byte)(mmW >> 8 << 4 | mmH >> 8);
        return e;
    }

    [Theory, InlineData(3440, 1440, 800, 335, 80, 34, "34\" ultrawide"), InlineData(2560, 1080, 673, 284, 67, 28, "29\" ultrawide"), InlineData(3440, 1440, 16, 9, 80, 34, "34\" ultrawide"),
     InlineData(2560, 1440, 597, 336, 60, 34, "27\" monitor"), InlineData(3840, 1080, 1196, 336, 120, 34, "49\" super ultrawide"), InlineData(3440, 1440, 0, 0, 0, 0, "3440 × 1440 ultrawide")]
    public void Monitor_size_is_read_from_the_monitor(int w, int h, int mw, int mh, int cw, int ch, string name) => Assert.Equal(name, Edid.Describe(Edid.Read(Block(w, h, mw, mh, cw, ch)), "MODEL"));

    [Fact] public void No_monitor_data_falls_back_to_the_model() => Assert.Equal("MODEL", Edid.Describe(Edid.Read(null), "MODEL"));

    [Fact] public void Names_saved_by_1_0_are_updated_but_my_own_are_kept()
    {
        var r = TwoSetups(); r.Saved.Setups[1].Name = "LG ULTRAWIDE + laptop"; r.Wait(6); Assert.Equal("34\" ultrawide + laptop", r.Saved.Setups[1].Name);
        r.E.Rename("GSM7714+laptop", "Desk"); r.Wait(6); Assert.Equal("Desk", r.Saved.Setups[1].Name);
    }

    [Theory, InlineData(2560, 1600, "16:10"), InlineData(3440, 1440, "21:9"), InlineData(2560, 1080, "21:9"), InlineData(1920, 1080, "16:9"), InlineData(5120, 1440, "32:9"), InlineData(1440, 2560, "9:16")]
    public void Aspect(int w, int h, string a) => Assert.Equal(a, Layouts.Aspect(w, h));
}
