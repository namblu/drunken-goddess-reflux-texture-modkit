using System.Text;
using CUE4Parse.Compression;
using CUE4Parse.FileProvider;
using CUE4Parse.MappingsProvider.Usmap;
using CUE4Parse.UE4.Assets.Exports.Texture;
using CUE4Parse.UE4.Assets.Exports.Texture;
using CUE4Parse.UE4.IO.Objects;
using CUE4Parse.UE4.Versions;
using CUE4Parse_Conversion;
using CUE4Parse_Conversion.Options;
using Serilog;

Console.OutputEncoding = Encoding.UTF8;
Log.Logger = new LoggerConfiguration().MinimumLevel.Error().WriteTo.Console().CreateLogger();

var mode = args.ElementAtOrDefault(0) ?? "list";
var paks = args.ElementAtOrDefault(1) ?? Environment.GetEnvironmentVariable("DGR_PAKS") ?? "";
var outDir = args.ElementAtOrDefault(2) ?? Environment.GetEnvironmentVariable("DGR_OUT")
             ?? Path.Combine(Environment.CurrentDirectory, "export");
var filter = args.ElementAtOrDefault(3) ?? "";
var usmap = Environment.GetEnvironmentVariable("DGR_USMAP")
            ?? Path.Combine(AppContext.BaseDirectory, "PUKEY.usmap");

Console.WriteLine($"mode={mode} paks={paks} out={outDir} filter='{filter}'");
if (paks.Length == 0)
{
    Console.WriteLine("usage: DGRTex <mode> <paks-folder> [out-dir] [filter]");
    Console.WriteLine("  the paks folder can also be provided with the DGR_PAKS environment variable");
    return;
}

OodleHelper.Initialize(Path.Combine(AppContext.BaseDirectory, "oodle-data-shared.dll"));

var provider = new DefaultFileProvider(paks, SearchOption.TopDirectoryOnly, true, new VersionContainer(EGame.GAME_UE5_8));
if (File.Exists(usmap)) provider.MappingsContainer = new FileUsmapTypeMappingsProvider(usmap);
else Console.WriteLine($"note: no mappings file at {usmap} - set DGR_USMAP when packaging or cooking differs");
provider.Initialize();
provider.Mount();

var files = provider.Files.Keys
    .Where(k => filter.Length == 0 || k.Contains(filter, StringComparison.OrdinalIgnoreCase))
    .OrderBy(k => k, StringComparer.OrdinalIgnoreCase)
    .ToList();

Console.WriteLine($"Provider files: {provider.Files.Count}, matching: {files.Count}");

switch (mode)
{
    case "list":
        foreach (var f in files.Take(300)) Console.WriteLine(f);
        return;

    case "info":
        foreach (var key in files.Where(k => k.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase)))
            DumpInfo(provider, key);
        return;

    case "export":
    {
        Directory.CreateDirectory(outDir);
        var ok = 0; var fail = 0;
        var session = new ExportSession { MaxDegreeOfParallelism = 1 };
        foreach (var file in files.Where(k => k.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                var pkg = provider.LoadPackage(file);
                foreach (var export in pkg.GetExports())
                {
                    if (export is not UTexture tex) continue;
                    session.Clear();
                    session.Add(tex);
                    var opts = new ExportOptions(textureFormat: ETextureFormat.Png, exportAllTextureMips: false, exportMaterials: false);
                    foreach (var r in await session.RunAsync(outDir, opts))
                    {
                        if (r.Success) { ok++; Console.WriteLine($"OK   {file}"); }
                        else { fail++; Console.WriteLine($"FAIL {file}: {r.Error?.Message}"); }
                    }
                }
            }
            catch (Exception ex)
            {
                fail++;
                Console.WriteLine($"ERR  {file}: {ex.GetType().Name}: {ex.Message}");
            }
        }
        Console.WriteLine($"done ok={ok} fail={fail}");
        return;
    }

    case "patch":
    {
        var srcImage = args.ElementAtOrDefault(4) ?? throw new Exception("need image path");
        var install = args.ElementAtOrDefault(5) ?? "out";
        var key = files.FirstOrDefault(k => k.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase))
                  ?? throw new Exception("no .uasset matched filter");
        PatchTexture(provider, key, srcImage, install, paks);
        return;
    }

    case "apply":
    {
        var manifestPath = args.ElementAtOrDefault(2) ?? throw new Exception("need manifest path");
        var install = args.ElementAtOrDefault(3) ?? "inplace";
        ApplyManifest(provider, manifestPath, install, paks);
        return;
    }

    case "restore":
    {
        RestoreContainers(paks);
        return;
    }

    case "patchset":
    {
        var pngDir = args.ElementAtOrDefault(4) ?? throw new Exception("need png folder");
        var install = args.ElementAtOrDefault(5) ?? "out";
        PatchSet(provider, files, pngDir, install, paks);
        return;
    }

    case "oodleapi":
    {
        var asm = typeof(OodleDotNet.Oodle).Assembly;
        foreach (var t in asm.GetExportedTypes())
        {
            Console.WriteLine($"TYPE {t.FullName}");
            if (t.IsEnum) { Console.WriteLine("  " + string.Join(", ", Enum.GetNames(t))); continue; }
            foreach (var m in t.GetMethods().Where(m => m.DeclaringType == t))
                Console.WriteLine($"  {m.ReturnType.Name} {m.Name}({string.Join(", ", m.GetParameters().Select(p => p.ParameterType.Name + " " + p.Name))})");
            foreach (var c in t.GetConstructors())
                Console.WriteLine($"  ctor({string.Join(", ", c.GetParameters().Select(p => p.ParameterType.Name + " " + p.Name))})");
        }
        return;
    }

    case "exportall":
    {
        Directory.CreateDirectory(outDir);
        var texFiles = files.Where(k => k.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase)).ToList();
        Console.WriteLine($"packages to scan: {texFiles.Count}");
        var png = 0; var fail = 0; var pkgs = 0; var withTex = 0;
        var session = new ExportSession { MaxDegreeOfParallelism = 4 };
        var opts = new ExportOptions(textureFormat: ETextureFormat.Png, exportAllTextureMips: false, exportMaterials: false);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        foreach (var file in texFiles)
        {
            pkgs++;
            try
            {
                var pkg = provider.LoadPackage(file);
                var textures = pkg.GetExports().OfType<UTexture>().ToList();
                if (textures.Count > 0)
                {
                    withTex++;
                    session.Clear();
                    foreach (var t in textures) session.Add(t);
                    foreach (var r in await session.RunAsync(outDir, opts))
                    {
                        if (r.Success) png++;
                        else { fail++; Console.WriteLine($"FAIL {file}: {r.Error?.Message}"); }
                    }
                }
            }
            catch (Exception ex)
            {
                fail++;
                Console.WriteLine($"ERR  {file}: {ex.GetType().Name}: {ex.Message}");
            }
            if (pkgs % 250 == 0)
                Console.WriteLine($"[{pkgs}/{texFiles.Count}] texturePkgs={withTex} png={png} fail={fail} {sw.Elapsed:mm\\:ss}");
        }
        Console.WriteLine($"done packages={pkgs} texturePkgs={withTex} png={png} fail={fail} in {sw.Elapsed}");
        return;
    }

    case "paths":
    {
        Directory.CreateDirectory(outDir);
        var p = Path.Combine(outDir, "paths.txt");
        File.WriteAllLines(p, provider.Files.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase));
        Console.WriteLine($"wrote {p} ({provider.Files.Count} entries)");
        return;
    }

    case "dumpchunk":
    {
        foreach (var key in files)
        {
            if (provider.Files[key] is not FIoStoreEntry io) continue;
            var bytes = io.Read();
            var path = Path.Combine(outDir, key.Replace('/', '_') + ".chunk");
            Directory.CreateDirectory(outDir);
            File.WriteAllBytes(path, bytes);
            Console.WriteLine($"wrote {path} ({bytes.Length} bytes)");
        }
        return;
    }
}

static void DumpInfo(DefaultFileProvider provider, string key)
{
    var gf = provider.Files[key];
    Console.WriteLine($"\n=== {key}");
    Console.WriteLine($"  file: type={gf.GetType().Name} size={gf.Size}");
    byte[]? chunk = null;
    if (gf is FIoStoreEntry io)
    {
        var tr = io.IoStoreReader.TocResource;
        Console.WriteLine($"  chunkId=0x{io.ChunkId.ChunkId:X16} chunkType={io.ChunkId.ChunkType} index={io.ChunkId._chunkIndex}");
        var blockSize = (long)tr.Header.CompressionBlockSize;
        long firstBlock = (long)(io.Offset / blockSize);
        long blockCount = (io.Size + blockSize - 1) / blockSize;
        Console.WriteLine($"  uncompressedOffset={io.Offset} uncompressedLen={io.Size} blockSize={blockSize}");
        Console.WriteLine($"  firstBlock={firstBlock} blockCount={blockCount} partitions={tr.Header.PartitionCount}");
        long compTotal = 0;
        for (long b = firstBlock; b < firstBlock + blockCount && b < tr.CompressionBlocks.Length; b++)
        {
            var e = tr.CompressionBlocks[b];
            compTotal += e.CompressedSize;
            Console.WriteLine($"    block[{b}] offset={e.Offset} comp={e.CompressedSize} uncomp={e.UncompressedSize} method={tr.CompressionMethods[e.CompressionMethodIndex]} raw={e.Offset_CompressedSize:X16}/{e.UncompressedSize_CompressionMethodIndex:X8}");
        }
        Console.WriteLine($"  compressedTotal={compTotal}");
        Console.WriteLine($"  totalBlocks={tr.CompressionBlocks.Length} firstOffset={tr.CompressionBlocks[0].Offset} headerVersion={tr.Header.Version} flags={tr.Header.ContainerFlags} blockSize={tr.Header.CompressionBlockSize}");
        chunk = io.Read();
        Console.WriteLine($"  decompressed chunk: {chunk.Length} bytes");
    }

    try
    {
        var pkg = provider.LoadPackage(key);
        foreach (var export in pkg.GetExports())
        {
            if (export is not UTexture tex)
            {
                Console.WriteLine($"  export: {export.GetType().Name}");
                continue;
            }
            var pd = tex.PlatformData;
            Console.WriteLine($"  export: {export.GetType().Name}  Format={tex.Format} SRGB={tex.SRGB} Compression={tex.CompressionSettings} LODGroup={tex.LODGroup}");
            Console.WriteLine($"  platform: {pd.SizeX}x{pd.SizeY} packed=0x{pd.PackedData:X8} pixelFormat='{pd.PixelFormat}' firstMip={pd.FirstMipToSerialize} mips={pd.Mips.Length}");
            for (int i = 0; i < pd.Mips.Length; i++)
            {
                var mip = pd.Mips[i];
                var bd = mip.BulkData;
                var data = bd?.Data;
                var found = (data is { Length: > 0 } && chunk != null) ? chunk.AsSpan().IndexOf(data) : -1;
                Console.WriteLine($"    mip[{i}] {mip.SizeX}x{mip.SizeY}x{mip.SizeZ} flags={bd?.BulkDataFlags} sizeOnDisk={bd?.Header.SizeOnDisk} elem={bd?.Header.ElementCount} offInFile={bd?.Header.OffsetInFile} dataLen={data?.Length} chunkOffset={found}");
            }
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"  PARSE ERROR {ex.GetType().Name}: {ex.Message}");
    }
}

static string TexconvFormat(UTexture tex) => tex.Format switch
{
    EPixelFormat.PF_DXT1 => tex.SRGB ? "BC1_UNORM_SRGB" : "BC1_UNORM",
    EPixelFormat.PF_DXT5 => tex.SRGB ? "BC3_UNORM_SRGB" : "BC3_UNORM",
    EPixelFormat.PF_BC4 => "BC4_UNORM",
    EPixelFormat.PF_BC5 => "BC5_UNORM",
    EPixelFormat.PF_BC7 => tex.SRGB ? "BC7_UNORM_SRGB" : "BC7_UNORM",
    EPixelFormat.PF_B8G8R8A8 => tex.SRGB ? "B8G8R8A8_UNORM_SRGB" : "B8G8R8A8_UNORM",
    EPixelFormat.PF_R8G8B8A8 => tex.SRGB ? "R8G8B8A8_UNORM_SRGB" : "R8G8B8A8_UNORM",
    EPixelFormat.PF_G8 => "R8_UNORM",
    _ => throw new NotSupportedException($"pixel format {tex.Format} not mapped")
};

static byte[] LoadDdsMip0(string srcPath, int expectW, int expectH, string fmt)
{
    string dds;
    if (srcPath.EndsWith(".dds", StringComparison.OrdinalIgnoreCase))
    {
        dds = srcPath;
    }
    else
    {
        var tmp = Path.Combine(Path.GetTempPath(), "dgrtex_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        var texconv = Environment.GetEnvironmentVariable("DGR_TEXCONV");
        if (string.IsNullOrWhiteSpace(texconv))
        {
            var local = Path.Combine(AppContext.BaseDirectory, "texconv.exe");
            if (!File.Exists(local))
                throw new Exception("texconv.exe not found. Set the DGR_TEXCONV environment variable " +
                                    "or place texconv.exe next to DGRTex.exe.");
            texconv = local;
        }
        if (!File.Exists(texconv)) throw new Exception("texconv not found: " + texconv);
        var psi = new System.Diagnostics.ProcessStartInfo(texconv)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var a in new[] { "-f", fmt, "-m", "1", "-w", expectW.ToString(), "-h", expectH.ToString(), "-y", "-o", tmp, srcPath }) psi.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(psi)!;
        var so = p.StandardOutput.ReadToEnd();
        var se = p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0) throw new Exception($"texconv failed: {so}\n{se}");
        dds = Directory.GetFiles(tmp, "*.dds").Single();
    }

    var b = File.ReadAllBytes(dds);
    if (System.Text.Encoding.ASCII.GetString(b, 0, 4) != "DDS ") throw new Exception("not a dds");
    int h = BitConverter.ToInt32(b, 12), w = BitConverter.ToInt32(b, 16);
    int dataOff = System.Text.Encoding.ASCII.GetString(b, 84, 4) == "DX10" ? 148 : 128;
    var data = b[dataOff..];
    Console.WriteLine($"  replacement: {w}x{h} {data.Length} bytes from {Path.GetFileName(dds)}");
    if (w != expectW || h != expectH) throw new Exception($"size mismatch, expected {expectW}x{expectH}");
    return data;
}

static void PatchTexture(DefaultFileProvider provider, string key, string srcImage, string install, string paks)
{
    var io = (FIoStoreEntry)provider.Files[key];
    var reader = io.IoStoreReader;
    var tr = reader.TocResource;
    var tex = (UTexture2D)provider.LoadPackage(key).GetExports().OfType<UTexture2D>().First();
    var pd = tex.PlatformData;
    Console.WriteLine($"texture {pd.SizeX}x{pd.SizeY} fmt={tex.Format} mips={pd.Mips.Length}");

    var chunk = io.Read();
    var mip = pd.Mips[0];
    var mipData = mip.BulkData!.Data!;
    int at = chunk.AsSpan().IndexOf(mipData);
    if (at < 0) throw new Exception("mip data not found inside chunk");
    Console.WriteLine($"  chunk {chunk.Length} bytes, mip at {at}, mip {mipData.Length} bytes");

    var newMip = LoadDdsMip0(srcImage, pd.SizeX, pd.SizeY, TexconvFormat(tex));
    if (newMip.Length != mipData.Length) throw new Exception($"mip size mismatch {newMip.Length} vs {mipData.Length}");
    Array.Copy(newMip, 0, chunk, at, newMip.Length);

    var utocSrc = Directory.GetFiles(paks, "*.utoc")
        .Where(f => !Path.GetFileName(f).StartsWith("global", StringComparison.OrdinalIgnoreCase))
        .OrderByDescending(f => new FileInfo(f).Length).First();
    var ucasSrc = Path.ChangeExtension(utocSrc, ".ucas");
    Console.WriteLine($"  container: {Path.GetFileName(utocSrc)} / {Path.GetFileName(ucasSrc)}");

    string utocDst, ucasDst;
    if (install.Equals("inplace", StringComparison.OrdinalIgnoreCase))
    {
        utocDst = utocSrc; ucasDst = ucasSrc;
        var bak = ucasSrc + ".bak";
        if (!File.Exists(bak))
        {
            Console.WriteLine("  backing up container (first time)...");
            File.Copy(utocSrc, utocSrc + ".bak", false);
            File.Copy(ucasSrc, bak, false);
        }
    }
    else
    {
        Directory.CreateDirectory(install);
        utocDst = Path.Combine(install, Path.GetFileName(utocSrc));
        ucasDst = Path.Combine(install, Path.GetFileName(ucasSrc));
        Console.WriteLine("  copying container to output...");
        File.Copy(utocSrc, utocDst, true);
        File.Copy(ucasSrc, ucasDst, true);
    }

    long blockSize = tr.Header.CompressionBlockSize;
    long firstBlock = (long)(io.Offset / blockSize);
    long blockCount = (io.Size + blockSize - 1) / blockSize;
    var oodle = OodleHelper.Instance!;
    var levels = new[] {
        (OodleDotNet.OodleCompressor.Kraken, OodleDotNet.OodleCompressionLevel.Optimal5),
        (OodleDotNet.OodleCompressor.Leviathan, OodleDotNet.OodleCompressionLevel.Max),
        (OodleDotNet.OodleCompressor.LZNA, OodleDotNet.OodleCompressionLevel.Optimal5),
    };

    var newSizes = new uint[blockCount];
    var newMethods = new byte[blockCount];
    using (var fs = new FileStream(ucasDst, FileMode.Open, FileAccess.Write, FileShare.None))
    {
        for (long i = 0; i < blockCount; i++)
        {
            var orig = tr.CompressionBlocks[firstBlock + i];
            int uncompLen = (int)orig.UncompressedSize;
            var src = chunk.AsSpan((int)(i * blockSize), uncompLen);
            byte[] best = null!;
            bool bestRaw = false;
            foreach (var (comp, lvl) in levels)
            {
                int need = (int)(long)oodle.GetCompressedBufferSizeNeeded(comp, (long)uncompLen);
                var buf = new byte[Math.Max(need, uncompLen + 4096)];
                long n = (long)oodle.Compress(comp, lvl, src, buf.AsSpan());
                if (n <= 0) continue;
                if (n < orig.CompressedSize) { best = buf[..(int)n]; bestRaw = false; break; }
            }
            if (best is null && uncompLen <= orig.CompressedSize)
            {
                best = src.ToArray(); bestRaw = true;
            }
            if (best is null)
                throw new Exception($"block {i}: could not compress below original size {orig.CompressedSize}");

            newSizes[i] = (uint)best.Length;
            newMethods[i] = bestRaw ? (byte)0 : (byte)1;
            fs.Position = orig.Offset;
            fs.Write(best, 0, best.Length);
            Console.WriteLine($"    block[{i}] {uncompLen} -> {best.Length} (was {orig.CompressedSize}){(bestRaw ? " raw" : "")}");
        }
    }

    var toc = File.ReadAllBytes(utocDst);
    long n2 = tr.Header.TocEntryCount;
    long tocOff = 144 + n2 * 16 + n2 * 10
                  + 4L * tr.Header.TocChunkPerfectHashSeedsCount
                  + 4L * tr.Header.TocChunksWithoutPerfectHashCount;
    var h = tr.Header;
    Console.WriteLine($"  header: ver={h.Version} headerSize={h.TocHeaderSize} entries={h.TocEntryCount} blocks={h.TocCompressedBlockEntryCount} entrySize={h.TocCompressedBlockEntrySize} blkSize={h.CompressionBlockSize} dirIdx={h.DirectoryIndexSize} parts={h.PartitionCount} seeds={h.TocChunkPerfectHashSeedsCount} nohash={h.TocChunksWithoutPerfectHashCount} ivs={h.EncryptionIVCount} methodNames={h.CompressionMethodNameCount}x{h.CompressionMethodNameLength} fileLen={toc.Length}");
    if (BitConverter.ToUInt64(toc, (int)tocOff) != tr.CompressionBlocks[0].Offset_CompressedSize)
    {
        Console.WriteLine($"  computed offset {tocOff} wrong, scanning...");
        tocOff = -1;
        for (int o = 144; o < toc.Length - 12L * 8; o += 4)
        {
            bool ok = true;
            for (int i = 0; i < 6 && ok; i++)
            {
                ref readonly var e = ref tr.CompressionBlocks[i];
                ok = BitConverter.ToUInt64(toc, o + i * 12) == e.Offset_CompressedSize
                     && BitConverter.ToUInt32(toc, o + i * 12 + 8) == e.UncompressedSize_CompressionMethodIndex;
            }
            if (ok)
            {
                int last = tr.CompressionBlocks.Length - 1;
                ref readonly var e2 = ref tr.CompressionBlocks[last];
                if (BitConverter.ToUInt64(toc, o + last * 12) == e2.Offset_CompressedSize
                    && BitConverter.ToUInt32(toc, o + last * 12 + 8) == e2.UncompressedSize_CompressionMethodIndex)
                { tocOff = o; break; }
            }
        }
        if (tocOff < 0) throw new Exception("could not locate compression block table");
        Console.WriteLine($"  found block table at {tocOff}");
    }
    Console.WriteLine($"  toc block table at {tocOff}, entries={tr.CompressionBlocks.Length}");

    for (long i = 0; i < blockCount; i++)
    {
        long o = tocOff + (firstBlock + i) * 12;
        uint sz = newSizes[i];
        toc[o + 5] = (byte)(sz & 0xFF);
        toc[o + 6] = (byte)((sz >> 8) & 0xFF);
        toc[o + 7] = (byte)((sz >> 16) & 0xFF);
        toc[o + 11] = newMethods[i];
    }
    File.WriteAllBytes(utocDst, toc);
    Console.WriteLine($"  patched {blockCount} block entries in {Path.GetFileName(utocDst)}");
    Console.WriteLine("DONE");
}





static void PatchSet(DefaultFileProvider provider, List<string> files, string pngDir, string install, string paks)
{
    var targets = new List<(string key, UTexture2D tex, FIoStoreEntry io, string png)>();
    foreach (var key in files.Where(k => k.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase)))
    {
        UTexture2D? tex = null;
        try { tex = provider.LoadPackage(key).GetExports().OfType<UTexture2D>().FirstOrDefault(); }
        catch (Exception ex) { Console.WriteLine($"skip(parse) {key}: {ex.Message}"); }
        if (tex is null) continue;
        var png = Path.Combine(pngDir, Path.GetFileNameWithoutExtension(key) + ".png");
        if (!File.Exists(png)) { Console.WriteLine($"skip(no png) {Path.GetFileName(key)}"); continue; }
        targets.Add((key, tex, (FIoStoreEntry)provider.Files[key], png));
    }
    Console.WriteLine($"targets: {targets.Count}");
    if (targets.Count == 0) return;
    PatchTargets(provider, targets, install, paks);
}

static void ApplyManifest(DefaultFileProvider provider, string manifestPath, string install, string paks)
{
    var targets = new List<(string key, UTexture2D tex, FIoStoreEntry io, string png)>();
    var allKeys = provider.Files.Keys
        .Where(k => k.EndsWith(".uasset", StringComparison.OrdinalIgnoreCase))
        .ToList();
    var lines = File.ReadAllLines(manifestPath);
    Console.WriteLine($"manifest entries: {lines.Length}");
    foreach (var raw in lines)
    {
        var line = raw.Trim();
        if (line.Length == 0 || line.StartsWith("#")) continue;
        var sep = line.IndexOf('\t');
        if (sep < 0) sep = line.IndexOf('|');
        if (sep < 0) { Console.WriteLine($"BAD LINE: {line}"); continue; }
        var assetPart = line[..sep].Trim().Replace('/', '\\');
        var png = line[(sep + 1)..].Trim();
        if (!File.Exists(png)) { Console.WriteLine($"MISSING PNG: {png}"); continue; }

        var key = allKeys.FirstOrDefault(k =>
            k.Replace('/', '\\').EndsWith(assetPart, StringComparison.OrdinalIgnoreCase));
        if (key is null) { Console.WriteLine($"NO PACKAGE: {assetPart}"); continue; }

        try
        {
            var tex = provider.LoadPackage(key).GetExports().OfType<UTexture2D>().FirstOrDefault();
            if (tex is null) { Console.WriteLine($"NO TEXTURE2D: {key}"); continue; }
            targets.Add((key, tex, (FIoStoreEntry)provider.Files[key], png));
        }
        catch (Exception ex) { Console.WriteLine($"PARSE FAIL {key}: {ex.Message}"); }
    }
    Console.WriteLine($"resolved targets: {targets.Count}");
    if (targets.Count == 0) { Console.WriteLine("APPLY_RESULT 0"); return; }
    PatchTargets(provider, targets, install, paks);
}

static void RestoreContainers(string paks)
{
    var utocs = Directory.GetFiles(paks, "*.utoc")
        .Where(f => !Path.GetFileName(f).StartsWith("global", StringComparison.OrdinalIgnoreCase))
        .OrderByDescending(f => new FileInfo(f).Length).ToArray();
    if (utocs.Length == 0) { Console.WriteLine("no container found"); return; }
    var utoc = utocs[0];
    var ucas = Path.ChangeExtension(utoc, ".ucas");
    if (!File.Exists(utoc + ".bak") || !File.Exists(ucas + ".bak"))
    {
        Console.WriteLine("no backup (.bak) present - nothing to restore");
        return;
    }
    File.Copy(utoc + ".bak", utoc, true);
    File.Copy(ucas + ".bak", ucas, true);
    Console.WriteLine($"restored {Path.GetFileName(utoc)} + .ucas from .bak");
}

static void PatchTargets(DefaultFileProvider provider, List<(string key, UTexture2D tex, FIoStoreEntry io, string png)> targets,
                         string install, string paks)
{
    var reader = targets[0].io.IoStoreReader;
    var tr = reader.TocResource;
    var utocSrc = Directory.GetFiles(paks, "*.utoc")
        .Where(f => !Path.GetFileName(f).StartsWith("global", StringComparison.OrdinalIgnoreCase))
        .OrderByDescending(f => new FileInfo(f).Length).First();
    var ucasSrc = Path.ChangeExtension(utocSrc, ".ucas");

    string utocDst, ucasDst;
    bool inplace = install.Equals("inplace", StringComparison.OrdinalIgnoreCase);
    if (inplace)
    {
        utocDst = utocSrc; ucasDst = ucasSrc;
        if (!File.Exists(ucasSrc + ".bak"))
        {
            Console.WriteLine("backing up containers...");
            File.Copy(utocSrc, utocSrc + ".bak", false);
            File.Copy(ucasSrc, ucasSrc + ".bak", false);
        }
    }
    else
    {
        Directory.CreateDirectory(install);
        utocDst = Path.Combine(install, Path.GetFileName(utocSrc));
        ucasDst = Path.Combine(install, Path.GetFileName(ucasSrc));
    }

    long blockSize = tr.Header.CompressionBlockSize;
    var oodle = OodleHelper.Instance!;
    var levels = new[] {
        (OodleDotNet.OodleCompressor.Kraken, OodleDotNet.OodleCompressionLevel.Optimal5),
        (OodleDotNet.OodleCompressor.Leviathan, OodleDotNet.OodleCompressionLevel.Max),
        (OodleDotNet.OodleCompressor.LZNA, OodleDotNet.OodleCompressionLevel.Optimal5),
    };
    int oodleIdx = Array.FindIndex(tr.CompressionMethods, m => m == CUE4Parse.Compression.CompressionMethod.Oodle);
    if (oodleIdx < 0) oodleIdx = 1;

    var replaced = new Dictionary<long, (byte[] data, byte method)>();
    int patched = 0, skipped = 0;

    // Recompresses every compression block of one container entry into 'replaced'.
    long CompressEntry(FIoStoreEntry entry, byte[] chunk)
    {
        long first = (long)(entry.Offset / blockSize);
        long count = (entry.Size + blockSize - 1) / blockSize;
        long saved = 0;
        for (long i = 0; i < count; i++)
        {
            var orig = tr.CompressionBlocks[first + i];
            int uncompLen = (int)orig.UncompressedSize;
            var src = chunk.AsSpan((int)(i * blockSize), uncompLen);

            byte[] best = src.ToArray();
            byte method = 0;
            foreach (var (comp, lvl) in levels)
            {
                int need = (int)(long)oodle.GetCompressedBufferSizeNeeded(comp, (long)uncompLen);
                var buf = new byte[Math.Max(need, uncompLen + 4096)];
                long n = (long)oodle.Compress(comp, lvl, src, buf.AsSpan());
                if (n > 0 && n < best.Length) { best = buf[..(int)n]; method = (byte)oodleIdx; }
            }
            saved += orig.CompressedSize - best.Length;
            replaced[first + i] = (best, method);
        }
        return saved;
    }

    foreach (var (key, tex, io, png) in targets)
    {
        var pd = tex.PlatformData;
        if (pd.Mips.Length == 0)
        {
            Console.WriteLine($"SKIP {Path.GetFileName(key)}: no mips");
            skipped++;
            continue;
        }
        var chunk = io.Read();
        var store = io;
        var mipData = pd.Mips[0].BulkData!.Data!;
        int at = chunk.AsSpan().IndexOf(mipData);
        bool inBulk = false;
        if (at < 0)
        {
            // the playable-level mip sometimes lives in a sibling .ubulk container entry
            var bulkKey = Path.ChangeExtension(key, ".ubulk");
            if (provider.Files.TryGetValue(bulkKey, out var be) && be is FIoStoreEntry bulk)
            {
                var bulkChunk = bulk.Read();
                int bat = bulkChunk.AsSpan().IndexOf(mipData);
                if (bat >= 0) { chunk = bulkChunk; store = bulk; at = bat; inBulk = true; }
            }
        }
        if (at < 0) { Console.WriteLine($"SKIP {Path.GetFileName(key)}: mip not found in chunk or .ubulk"); skipped++; continue; }

        var enc = LoadDdsMip0(png, pd.SizeX, pd.SizeY, TexconvFormat(tex));
        if (enc.Length != mipData.Length)
        {
            Console.WriteLine($"SKIP {Path.GetFileName(key)}: encoded {enc.Length} != mip {mipData.Length}");
            skipped++;
            continue;
        }
        Array.Copy(enc, 0, chunk, at, enc.Length);

        long count = (store.Size + blockSize - 1) / blockSize;
        long saved = CompressEntry(store, chunk);
        Console.WriteLine($"PATCHED {Path.GetFileName(key)}  {pd.SizeX}x{pd.SizeY} blocks={count} mip={mipData.Length} bytesSaved={saved}{(inBulk ? " via .ubulk" : "")}");
        patched++;
    }

    if (replaced.Count == 0) { Console.WriteLine($"nothing replaced; abort (skipped={skipped})"); Console.WriteLine($"APPLY_RESULT patched=0 skipped={skipped}"); return; }

    var toc = File.ReadAllBytes(utocSrc);
    long tocOff = FindBlockTable(toc, tr);
    int totalBlocks = tr.CompressionBlocks.Length;
    long newTotal = 0;
    var tmp = ucasDst + ".tmp";
    using (var srcFs = new FileStream(ucasSrc, FileMode.Open, FileAccess.Read, FileShare.Read))
    using (var dstFs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
    {
        var buf = new byte[1 << 20];
        long pos = 0;
        for (int b = 0; b < totalBlocks; b++)
        {
            var e = tr.CompressionBlocks[b];
            long o = tocOff + (long)b * 12;
            for (int k = 0; k < 5; k++) toc[o + k] = (byte)(pos >> (8 * k));

            if (replaced.TryGetValue(b, out var rep))
            {
                dstFs.Write(rep.data, 0, rep.data.Length);
                uint sz = (uint)rep.data.Length;
                toc[o + 5] = (byte)(sz & 0xFF);
                toc[o + 6] = (byte)((sz >> 8) & 0xFF);
                toc[o + 7] = (byte)((sz >> 16) & 0xFF);
                toc[o + 11] = rep.method;
                pos += rep.data.Length;
            }
            else
            {
                srcFs.Position = e.Offset;
                long remaining = e.CompressedSize;
                while (remaining > 0)
                {
                    int n = (int)Math.Min(remaining, buf.Length);
                    int r = srcFs.Read(buf, 0, n);
                    if (r <= 0) throw new Exception($"unexpected EOF copying block {b}");
                    dstFs.Write(buf, 0, r);
                    remaining -= r;
                }
                pos += e.CompressedSize;
            }
        }
        newTotal = pos;
        // copy any trailing bytes after the last block
        long lastEnd = tr.CompressionBlocks[totalBlocks - 1].Offset + tr.CompressionBlocks[totalBlocks - 1].CompressedSize;
        if (srcFs.Length > lastEnd)
        {
            srcFs.Position = lastEnd;
            srcFs.CopyTo(dstFs);
            newTotal = dstFs.Length;
        }
    }
    // the provider still holds a handle (+ mmap) on the container we just rebuilt
    try { provider.Dispose(); } catch { }
    GC.Collect();
    GC.WaitForPendingFinalizers();
    for (int attempt = 0; ; attempt++)
    {
        try { File.Move(tmp, ucasDst, true); break; }
        catch (UnauthorizedAccessException) when (attempt < 40)
        {
            if (attempt == 0) Console.WriteLine("container still locked, waiting...");
            Thread.Sleep(500);
        }
    }
    File.WriteAllBytes(utocDst, toc);
    Console.WriteLine($"rebuilt ucas {newTotal} bytes, toc patched; DONE");
    Console.WriteLine($"APPLY_RESULT patched={patched} skipped={skipped}");
}
static long FindBlockTable(byte[] toc, CUE4Parse.UE4.IO.Objects.FIoStoreTocResource tr)
{
    long n = tr.Header.TocEntryCount;
    long guess = 144 + n * 16 + n * 10
                 + 4L * tr.Header.TocChunkPerfectHashSeedsCount
                 + 4L * tr.Header.TocChunksWithoutPerfectHashCount;
    if (guess + 12 <= toc.Length && BitConverter.ToUInt64(toc, (int)guess) == tr.CompressionBlocks[0].Offset_CompressedSize)
        return guess;
    for (int o = 144; o < toc.Length - 12L * 8; o += 4)
    {
        bool ok = true;
        for (int i = 0; i < 6 && ok; i++)
        {
            ref readonly var e = ref tr.CompressionBlocks[i];
            ok = BitConverter.ToUInt64(toc, o + i * 12) == e.Offset_CompressedSize
                 && BitConverter.ToUInt32(toc, o + i * 12 + 8) == e.UncompressedSize_CompressionMethodIndex;
        }
        if (!ok) continue;
        int last = tr.CompressionBlocks.Length - 1;
        ref readonly var e2 = ref tr.CompressionBlocks[last];
        if (BitConverter.ToUInt64(toc, o + last * 12) == e2.Offset_CompressedSize
            && BitConverter.ToUInt32(toc, o + last * 12 + 8) == e2.UncompressedSize_CompressionMethodIndex)
            return o;
    }
    throw new Exception("could not locate compression block table");
}


