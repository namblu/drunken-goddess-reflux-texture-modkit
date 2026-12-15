using System.IO.Compression;
using System.Text;

namespace DGRModKit;

internal static class ModExport
{
    public sealed record ContainerSet(string Utoc, string Ucas, string UtocBackup, string UcasBackup);

    /// <summary>Finds the game container plus its .bak copies in a Paks folder. Null when there is no .utoc.</summary>
    public static ContainerSet? FindContainers(string paks)
    {
        string? utoc;
        try
        {
            utoc = Directory.GetFiles(paks, "*.utoc")
                .Where(f => !Path.GetFileName(f).StartsWith("global", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => new FileInfo(f).Length)
                .FirstOrDefault();
        }
        catch { return null; }
        if (utoc is null) return null;

        var ucas = Path.ChangeExtension(utoc, ".ucas");
        return new ContainerSet(utoc, ucas, utoc + ".bak", ucas + ".bak");
    }

    /// <summary>Path of the Paks folder relative to the game folder, e.g. "PUKEY_GODDESS_SHOT_TRICK\Content\Paks".</summary>
    public static string RelativePaksPath(string gameRoot, string gameExe, string paksDir)
    {
        var roots = new List<string>();
        if (!string.IsNullOrWhiteSpace(gameRoot) && Directory.Exists(gameRoot)) roots.Add(gameRoot);
        var exeDir = Path.GetDirectoryName(gameExe);
        if (!string.IsNullOrWhiteSpace(exeDir) && Directory.Exists(exeDir)) roots.Add(exeDir);

        foreach (var root in roots)
        {
            try
            {
                var rel = Path.GetRelativePath(root, paksDir);
                if (!rel.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(rel))
                    return rel;
            }
            catch { }
        }
        return Path.Combine("PUKEY_GODDESS_SHOT_TRICK", "Content", "Paks");
    }

    public static string ModReadme(string paksRel, int textureCount, string utocName, string ucasName)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Drunken Goddess Reflux - texture mod");
        sb.AppendLine("Exported with DGR ModKit on " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
        sb.AppendLine("Modified textures: " + textureCount);
        sb.AppendLine();
        sb.AppendLine("INSTALL");
        sb.AppendLine("1. Close the game.");
        sb.AppendLine("2. Extract this zip into the game folder - the folder that");
        sb.AppendLine("   contains PUKEY_GODDESS_SHOT_TRICK.exe.");
        sb.AppendLine("3. Allow it to overwrite the container files in:");
        sb.AppendLine("   " + paksRel);
        sb.AppendLine("4. Start the game with PUKEY_GODDESS_SHOT_TRICK.exe (not through Steam).");
        sb.AppendLine();
        sb.AppendLine("FILES");
        sb.AppendLine("   " + utocName);
        sb.AppendLine("   " + ucasName);
        sb.AppendLine();
        sb.AppendLine("NOTES");
        sb.AppendLine("- These containers were rebuilt from the game version installed when");
        sb.AppendLine("  this zip was made. A game update may replace or invalidate them.");
        sb.AppendLine("- Keep a copy of your original containers before overwriting.");
        sb.AppendLine("- To undo the mod, extract a vanilla-container zip (Options ->");
        sb.AppendLine("  'Advanced: export vanilla containers') into the same folder.");
        return sb.ToString();
    }

    public static string VanillaReadme(string paksRel)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Drunken Goddess Reflux - original (vanilla) containers");
        sb.AppendLine("Exported with DGR ModKit on " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
        sb.AppendLine();
        sb.AppendLine("Extract into the game folder to undo every applied texture mod.");
        sb.AppendLine();
        sb.AppendLine("INSTALL");
        sb.AppendLine("1. Close the game.");
        sb.AppendLine("2. Extract this zip into the game folder - the folder that");
        sb.AppendLine("   contains PUKEY_GODDESS_SHOT_TRICK.exe.");
        sb.AppendLine("3. Allow it to overwrite the container files in:");
        sb.AppendLine("   " + paksRel);
        sb.AppendLine("4. Start the game with PUKEY_GODDESS_SHOT_TRICK.exe (not through Steam).");
        sb.AppendLine();
        sb.AppendLine("These are the untouched containers captured before the first modded");
        sb.AppendLine("write. They restore the shipped textures only; your PNG library in the");
        sb.AppendLine("mod kit is not included or changed.");
        return sb.ToString();
    }

    /// <summary>
    /// Writes a zip with the containers under their in-game relative folder plus README.txt.
    /// </summary>
    public static long WriteZip(string zipPath, string paksRel, IReadOnlyList<(string source, string entryName)> files, string readme)
    {
        if (File.Exists(zipPath)) File.Delete(zipPath);

        var dirPart = paksRel.Replace('\\', '/').Trim('/');
        using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        foreach (var (source, entryName) in files)
        {
            if (!File.Exists(source)) throw new FileNotFoundException("Missing file for zip: " + source);
            var entry = zip.CreateEntry(dirPart + "/" + entryName, CompressionLevel.NoCompression);
            using var es = entry.Open();
            using var fs = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read);
            fs.CopyTo(es, 1 << 20);
        }

        var readmeEntry = zip.CreateEntry("README.txt", CompressionLevel.Optimal);
        using var writer = new StreamWriter(readmeEntry.Open(), new UTF8Encoding(false));
        writer.Write(readme);

        return new FileInfo(zipPath).Length;
    }
}
