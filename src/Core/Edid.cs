namespace Undock.Core;

/// <summary>The data block every monitor carries about itself: physical size and native resolution.</summary>
public static class Edid
{
    public sealed record Panel(double? Inches, int Width, int Height);

    public static Panel? Read(byte[]? e)
    {
        if (e is null || e.Length < 128 || e[0] != 0 || e[1] != 0xFF || e[7] != 0) return null;
        int w = 0, h = 0; double mmW = 0, mmH = 0;
        if (e[54] != 0 || e[55] != 0) // first timing block: the native mode, with size in millimetres
        {
            w = e[56] | (e[58] & 0xF0) << 4; h = e[59] | (e[61] & 0xF0) << 4;
            mmW = e[66] | (e[68] & 0xF0) << 4; mmH = e[67] | (e[68] & 0x0F) << 8;
        }
        double cmW = e[21] * 10.0, cmH = e[22] * 10.0;
        // Some monitors put an aspect ratio such as 16 by 9 where the millimetres belong.
        if (mmW < 100 || mmH < 50) (mmW, mmH) = (cmW, cmH);
        double inches = Math.Sqrt(mmW * mmW + mmH * mmH) / 25.4;
        return new(mmW > 0 && mmH > 0 && inches is > 5 and < 120 ? inches : null, w, h);
    }

    /// <summary>For example: 34" ultrawide. Falls back to the model name when the monitor does not say how big it is.</summary>
    public static string Describe(Panel? p, string model)
    {
        if (p is null || p.Width == 0 || p.Height == 0) return p?.Inches is { } only ? $"{Math.Round(only)}\" monitor" : model;
        double r = (double)p.Width / p.Height;
        string kind = r >= 3 ? "super ultrawide" : r >= 2.1 ? "ultrawide" : "monitor";
        return p.Inches is { } i ? $"{Math.Round(i)}\" {kind}" : $"{p.Width} × {p.Height} {kind}";
    }
}
