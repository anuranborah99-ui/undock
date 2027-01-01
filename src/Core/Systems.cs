namespace Undock.Core;

public interface IDisplays
{
    List<Monitor> Connected();
    List<ScreenMode> Capture();
    /// <summary>Returns null when everything was accepted, otherwise what went wrong.</summary>
    string? ApplyModes(IReadOnlyList<ScreenMode> screens);
    void ApplyLook(IReadOnlyList<ScreenMode> screens);
}

public interface IDesktop
{
    DesktopState? Capture();
    void Apply(DesktopState state, bool wallpaper);
    List<IconSpot> Widgets();
    void PlaceWidgets(IReadOnlyList<IconSpot> spots);
}

public interface IPower
{
    bool CanHibernate { get; }
    bool OnBattery { get; }
    /// <summary>Sets what Windows itself does when the lid shuts, in every power plan. False if Windows refused.</summary>
    bool SetLid(LidAction pluggedIn, LidAction battery);
    IReadOnlyList<PowerValue> ReadOptions();
    bool SetOption(PowerOption option, bool battery, uint value);
    Dictionary<string, uint[]> ReadOriginals();
    void Restore(Dictionary<string, uint[]> originals);
    bool Suspend(LidAction how);
}

public interface IStore
{
    Settings Load();
    void Save(Settings s);
}
