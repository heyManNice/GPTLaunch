namespace GPTLaunch;

internal sealed class Preferences
{
    internal static readonly string PathName = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GPTLaunch", "settings.ini");
    public string Address = ProxyAddress.Default;
    public bool Quick;

    internal static Preferences Load(string file)
    {
        var result = new Preferences();
        try
        {
            if (!File.Exists(file)) return result;
            string[] lines = File.ReadAllLines(file);
            var parsed = ProxyAddress.Parse(lines.FirstOrDefault(l => l.StartsWith("proxy="))?.Substring(6));
            if (parsed != null)
            {
                result.Address = parsed.Url;
                result.Quick = lines.Contains("quick=1");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return result;
    }

    internal void Save(string file)
    {
        var proxy = ProxyAddress.Parse(Address) ?? throw new InvalidDataException();
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllLines(temp, new[] { "proxy=" + proxy.Url, Quick ? "quick=1" : "quick=0" });
            if (File.Exists(file)) File.Replace(temp, file, null);
            else File.Move(temp, file);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
