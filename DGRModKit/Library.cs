using System.Text.Json;

namespace DGRModKit;

internal sealed class Settings
{
    public static string DefaultLibraryRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "DGRModKit", "library");

    public string LibraryRoot { get; set; } = DefaultLibraryRoot;

    public string PaksDir { get; set; } = "";
    public string GameExe { get; set; } = "";
    public string ToolExe { get; set; } = DefaultTool();

    /// <summary>DGRTex ships next to this app; use it when the setting is untouched.</summary>
    private static string DefaultTool()
    {
        var local = System.IO.Path.Combine(AppContext.BaseDirectory, "DGRTex.exe");
        return File.Exists(local) ? local : "";
    }

    /// <summary>Program used by "Open in editor". Empty = Windows default app.</summary>
    public string EditorExe { get; set; } = "";

    /// <summary>Game root folder that contains the shipping exe.</summary>
    public string GameRoot { get; set; } = "";

    /// <summary>texconv.exe (DirectXTex) used to encode PNGs. Empty = next to DGRTex.exe.</summary>
    public string TexconvExe { get; set; } = "";

    /// <summary>.usmap mappings file. Empty = PUKEY.usmap next to DGRTex.exe.</summary>
    public string UsmapPath { get; set; } = "";

    private static string PathFile => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DGRModKit", "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(PathFile))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(PathFile)) ?? new Settings();
        }
        catch { }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            var dir = System.IO.Path.GetDirectoryName(PathFile)!;
            Directory.CreateDirectory(dir);
            File.WriteAllText(PathFile, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}

internal sealed class Library
{
    public string Root { get; }
    private readonly string _baselinePath;
    private Dictionary<string, string> _baseline = new(StringComparer.OrdinalIgnoreCase);

    public Library(string root)
    {
        Root = root;
        _baselinePath = Path.Combine(root, "_baseline.json");
        LoadBaseline();
    }

    public bool HasBaseline => _baseline.Count > 0;

    private void LoadBaseline()
    {
        try
        {
            if (File.Exists(_baselinePath))
            {
                var d = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(_baselinePath));
                if (d != null) _baseline = new Dictionary<string, string>(d, StringComparer.OrdinalIgnoreCase);
            }
        }
        catch { }
    }

    public string VanillaDir => Path.Combine(Root, "_vanilla");

    public string? VanillaPath(string rel) =>
        File.Exists(Path.Combine(VanillaDir, rel)) ? Path.Combine(VanillaDir, rel) : null;

    public static string Hash(string path)
    {
        using var fs = File.OpenRead(path);
        using var sha = System.Security.Cryptography.SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(fs));
    }

    public bool IsChanged(string rel, string full)
    {
        if (!HasBaseline) return false;
        if (!_baseline.TryGetValue(rel, out var h)) return true;
        try { return !string.Equals(Hash(full), h, StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }

    public void MarkBaseline(string rel, string full)
    {
        _baseline[rel] = Hash(full);
        SaveBaseline();
    }

    public void SaveBaseline()
    {
        try { File.WriteAllText(_baselinePath, JsonSerializer.Serialize(_baseline, new JsonSerializerOptions { WriteIndented = false })); }
        catch { }
    }

    /// <summary>Treat everything currently on disk as vanilla (first run).</summary>
    public int BuildBaseline(IProgress<string>? progress = null)
    {
        _baseline.Clear();
        var files = Directory.EnumerateFiles(Root, "*.png", SearchOption.AllDirectories)
            .Where(f => !f.Contains(@"\_vanilla\", StringComparison.OrdinalIgnoreCase))
            .ToList();
        for (int i = 0; i < files.Count; i++)
        {
            var rel = Path.GetRelativePath(Root, files[i]);
            _baseline[rel] = Hash(files[i]);
            if (i % 100 == 0) progress?.Report($"{i}/{files.Count}");
        }
        SaveBaseline();
        return files.Count;
    }

    public IEnumerable<string> AllPngs() =>
        Directory.EnumerateFiles(Root, "*.png", SearchOption.AllDirectories)
            .Where(f => !f.Contains(@"\_vanilla\", StringComparison.OrdinalIgnoreCase));

    public List<string> ChangedFiles() =>
        AllPngs().Where(f => IsChanged(Path.GetRelativePath(Root, f), f)).ToList();
}
