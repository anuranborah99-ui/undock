using System.Runtime.InteropServices;
using Undock.Core;

namespace Undock.Win;

sealed unsafe class WinPower : IPower
{
    static readonly Guid Buttons = new("4f971e89-eebd-4455-a8de-9e59040e7347"), Lid = new("5ca83367-6e45-459f-a27b-476b1d01c936");
    static readonly Guid Sleep = new("238c9fa8-0aad-41ed-83f4-97be242c8f20"), HibernateAfter = new("9d7815a6-7ee4-497e-8888-515a05f02364");
    readonly Action<string> log;
    bool canHibernate; DateTime checkedAt;
    public WinPower(Action<string> log) => this.log = log;

    static byte[] Caps() { var b = new byte[256]; fixed (byte* p = b) return Native.GetPwrCapabilities(p) != 0 ? b : new byte[256]; }
    public static bool HasLid => Caps()[2] != 0;
    static bool HasS3 => Caps()[5] != 0;

    public bool CanHibernate
    {
        get
        {
            if (DateTime.UtcNow - checkedAt > TimeSpan.FromSeconds(10)) { var c = Caps(); canHibernate = c[6] != 0 && c[8] != 0; checkedAt = DateTime.UtcNow; }
            return canHibernate;
        }
    }

    public bool OnBattery => Native.GetSystemPowerStatus(out var s) && s.Ac == 0;

    static List<Guid> Plans()
    {
        var list = new List<Guid>();
        for (uint i = 0; i < 100; i++) { Guid g; uint size = 16; if (Native.PowerEnumerate(0, 0, 0, 16, i, (byte*)&g, ref size) != 0) break; list.Add(g); }
        if (Active() is { } a && !list.Contains(a)) list.Add(a);
        return list;
    }

    static Guid? Active()
    {
        if (Native.PowerGetActiveScheme(0, out var p) != 0) return null;
        var g = Marshal.PtrToStructure<Guid>(p); Native.LocalFree(p); return g;
    }

    /// <summary>Writes only what differs. True when every plan holds the wanted value afterwards.</summary>
    static bool Write(Guid plan, Guid sub, Guid setting, uint? ac, uint? dc, ref bool wrote)
    {
        bool ok = true;
        if (ac is { } a && (Native.PowerReadACValueIndex(0, plan, sub, setting, out var v) != 0 || v != a))
        { Native.PowerWriteACValueIndex(0, plan, sub, setting, a); wrote = true; ok &= Native.PowerReadACValueIndex(0, plan, sub, setting, out v) == 0 && v == a; }
        if (dc is { } d && (Native.PowerReadDCValueIndex(0, plan, sub, setting, out var w) != 0 || w != d))
        { Native.PowerWriteDCValueIndex(0, plan, sub, setting, d); wrote = true; ok &= Native.PowerReadDCValueIndex(0, plan, sub, setting, out w) == 0 && w == d; }
        return ok;
    }

    static bool Activate() => Active() is { } a && Native.PowerSetActiveScheme(0, a) == 0;

    public bool SetLid(LidAction pluggedIn, LidAction battery)
    {
        bool wrote = false, ok = true; var active = Active();
        foreach (var p in Plans()) { bool one = Write(p, Buttons, Lid, (uint)pluggedIn, (uint)battery, ref wrote); if (p == active) ok = one; }
        return active is not null && (!wrote || Activate()) && ok;
    }

    static (Guid sub, Guid setting) Ids(PowerOption o) => o switch
    {
        PowerOption.ScreenOff => (new("7516b95f-f776-4464-8c53-06167f40cc99"), new("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e")),
        PowerOption.SleepAfter => (Sleep, new("29f6c1db-86da-48c5-9fdb-f2b67b1f44da")),
        PowerOption.HibernateAfter => (Sleep, HibernateAfter),
        _ => (Buttons, new("7648efa3-dd9c-4e3e-b566-50f929386280"))
    };

    public IReadOnlyList<PowerValue> ReadOptions()
    {
        var list = new List<PowerValue>();
        if (Active() is not { } plan) return list;
        foreach (var o in Enum.GetValues<PowerOption>())
        {
            var (sub, id) = Ids(o);
            if (Native.PowerReadACValueIndex(0, plan, sub, id, out var ac) == 0 && Native.PowerReadDCValueIndex(0, plan, sub, id, out var dc) == 0) list.Add(new(o, ac, dc));
        }
        return list;
    }

    /// <summary>Every plan gets the value, so switching plans or performance modes does not bring an old one back.</summary>
    public bool SetOption(PowerOption option, bool battery, uint value)
    {
        bool wrote = false, ok = true; var (sub, id) = Ids(option); var active = Active();
        foreach (var p in Plans()) { bool one = Write(p, sub, id, battery ? null : value, battery ? value : null, ref wrote); if (p == active) ok = one; }
        return (!wrote || Activate()) && ok;
    }

    public Dictionary<string, uint[]> ReadOriginals()
    {
        var d = new Dictionary<string, uint[]>();
        foreach (var p in Plans())
        {
            if (Native.PowerReadACValueIndex(0, p, Buttons, Lid, out var ac) != 0 || Native.PowerReadDCValueIndex(0, p, Buttons, Lid, out var dc) != 0) continue;
            d[p.ToString()] = Native.PowerReadDCValueIndex(0, p, Sleep, HibernateAfter, out var h) == 0 ? new[] { ac, dc, h } : new[] { ac, dc };
        }
        return d;
    }

    public void Restore(Dictionary<string, uint[]> originals)
    {
        bool wrote = false;
        foreach (var (k, v) in originals)
        {
            var p = Guid.Parse(k);
            Write(p, Buttons, Lid, v[0], v[1], ref wrote);
            if (v.Length > 2) Write(p, Sleep, HibernateAfter, null, v[2], ref wrote);
        }
        if (wrote) Activate();
        log("Windows lid and sleep settings put back");
    }

    public bool Suspend(LidAction how)
    {
        if (how == LidAction.Sleep && !HasS3)
        {
            // Modern Standby has no sleep call. Turning the screens off is what starts it.
            return Native.PostMessageW(0xFFFF, 0x112, 0xF170, 2);
        }
        if (Native.OpenProcessToken(Native.GetCurrentProcess(), 0x28, out var t))
        {
            if (Native.LookupPrivilegeValueW(null, "SeShutdownPrivilege", out var id))
                Native.AdjustTokenPrivileges(t, false, new Privileges { Count = 1, Id = id, Attributes = 2 }, 0, 0, 0);
            Native.CloseHandle(t);
        }
        bool ok = Native.SetSuspendState((byte)(how == LidAction.Hibernate ? 1 : 0), 0, 1) != 0;
        if (!ok) log("SetSuspendState error " + Marshal.GetLastWin32Error());
        return ok;
    }
}
