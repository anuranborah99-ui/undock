namespace Undock.Win;

static class Log
{
    public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Undock");
    public static string File => Path.Combine(Folder, "undock.log");
    static readonly object gate = new();

    public static void Write(string text)
    {
        lock (gate)
            try
            {
                Directory.CreateDirectory(Folder);
                var f = new FileInfo(File);
                if (f.Exists && f.Length > 1_000_000) System.IO.File.Move(File, File + ".old", true);
                System.IO.File.AppendAllText(File, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {text}\r\n");
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
    }
}
