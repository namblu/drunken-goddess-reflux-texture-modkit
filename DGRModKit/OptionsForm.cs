using System.Text.Json;

namespace DGRModKit;

internal sealed class OptionsForm : Form
{
    private readonly Settings _cfg;

    private readonly TextBox _gameRoot = new();
    private readonly TextBox _gameExe = new();
    private readonly TextBox _paks = new();
    private readonly TextBox _library = new();
    private readonly TextBox _editor = new();
    private readonly TextBox _tool = new();
    private readonly TextBox _texconv = new();
    private readonly TextBox _usmap = new();

    private readonly LinkLabel _lnkVanilla = new()
    {
        Text = "Advanced: export vanilla containers (.zip)",
        AutoSize = true,
        LinkColor = Color.FromArgb(110, 118, 128),
        ActiveLinkColor = Color.FromArgb(175, 195, 215),
        VisitedLinkColor = Color.FromArgb(110, 118, 128),
        LinkBehavior = LinkBehavior.HoverUnderline,
    };

    public OptionsForm(Settings cfg)
    {
        _cfg = JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(cfg)) ?? new Settings();

        Text = "Options";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(780, 400);
        BackColor = Color.FromArgb(40, 40, 44);
        ForeColor = Color.Gainsboro;
        Font = new Font("Segoe UI", 9f);

        var host = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 6, 0, 0) };

        int y = 12;
        AddRow(host, y, "Game folder", _gameRoot, () => BrowseFolder(_gameRoot),
            "Folder that contains PUKEY_GODDESS_SHOT_TRICK.exe");
        y += 42;
        AddRow(host, y, "Game exe", _gameExe, () => BrowseFile(_gameExe, "Game executable|*.exe|All files|*.*"),
            "Started by the Launch game button (never through Steam)");
        y += 42;
        AddRow(host, y, "Paks folder", _paks, () => BrowseFolder(_paks),
            "Folder with the -Windows.utoc / .ucas containers");
        y += 42;
        AddRow(host, y, "Texture library", _library, () => BrowseFolder(_library),
            "Folder of PNGs that mirror the game's asset paths");
        y += 42;
        AddRow(host, y, "Editor program", _editor, () => BrowseFile(_editor, "Programs|*.exe|All files|*.*"),
            "Used by Open in editor. Leave blank for the Windows default app");
        y += 42;
        AddRow(host, y, "DGRTex tool", _tool, () => BrowseFile(_tool, "Programs|*.exe|All files|*.*"),
            "Texture patcher executable");
        y += 42;
        AddRow(host, y, "texconv tool", _texconv, () => BrowseFile(_texconv, "Programs|*.exe|All files|*.*"),
            "DirectXTex texconv.exe used to encode replacement PNGs. Leave blank if it sits next to DGRTex.exe");
        y += 42;
        AddRow(host, y, "Mappings file", _usmap, () => BrowseFile(_usmap, "Mappings|*.usmap|All files|*.*"),
            "CUE4Parse .usmap for this game build. Leave blank if PUKEY.usmap sits next to DGRTex.exe");

        var buttons = new Panel { Dock = DockStyle.Bottom, Height = 46, BackColor = Color.FromArgb(40, 40, 44) };
        var ok = new Button { Text = "OK", Left = 672, Top = 10, Width = 92, Height = 28, DialogResult = DialogResult.None };
        var cancel = new Button { Text = "Cancel", Left = 572, Top = 10, Width = 92, Height = 28, DialogResult = DialogResult.Cancel };
        ok.Click += (_, _) => Accept();
        buttons.Controls.Add(ok);
        buttons.Controls.Add(cancel);

        var btnTextures = new Button { Text = "Export textures...", Left = 18, Top = 9, Width = 168, Height = 28 };
        btnTextures.Click += (_, _) => ExportTextureLibrary();
        var texTip = new ToolTip();
        texTip.SetToolTip(btnTextures, "Extract every game texture as PNG into a folder you can use as the texture library");
        buttons.Controls.Add(btnTextures);

        _lnkVanilla.Left = 198;
        _lnkVanilla.Top = 13;
        _lnkVanilla.Click += (_, _) => ExportVanillaZip();
        var vanillaTip = new ToolTip();
        vanillaTip.SetToolTip(_lnkVanilla, "Make a zip of the original (unmodified) game containers");
        buttons.Controls.Add(_lnkVanilla);

        Controls.Add(host);
        Controls.Add(buttons);
        AcceptButton = ok;
        CancelButton = cancel;

        _gameRoot.Text = _cfg.GameRoot;
        _gameExe.Text = _cfg.GameExe;
        _paks.Text = _cfg.PaksDir;
        _library.Text = _cfg.LibraryRoot;
        _editor.Text = _cfg.EditorExe;
        _tool.Text = _cfg.ToolExe;
        _texconv.Text = _cfg.TexconvExe;
        _usmap.Text = _cfg.UsmapPath;
        _gameRoot.Leave += (_, _) => DetectFromGameRoot();
    }

    private void AddRow(Control host, int y, string label, TextBox box, Action browse, string tip)
    {
        var lbl = new Label
        {
            Text = label,
            Left = 18,
            Top = y + 4,
            Width = 112,
            Height = 20,
            TextAlign = ContentAlignment.MiddleLeft,
        };

        box.Left = 134;
        box.Top = y;
        box.Width = 530;
        box.Height = 26;

        var btn = new Button { Text = "Browse...", Left = 672, Top = y - 1, Width = 92, Height = 28 };
        btn.Click += (_, _) => browse();

        var tl = new ToolTip();
        tl.SetToolTip(lbl, tip);
        tl.SetToolTip(box, tip);

        host.Controls.Add(lbl);
        host.Controls.Add(box);
        host.Controls.Add(btn);
    }

    private void BrowseFolder(TextBox box)
    {
        using var dlg = new FolderBrowserDialog { SelectedPath = Directory.Exists(box.Text) ? box.Text : "" };
        if (dlg.ShowDialog(this) == DialogResult.OK) box.Text = dlg.SelectedPath;
    }

    private void BrowseFile(TextBox box, string filter)
    {
        using var dlg = new OpenFileDialog { Filter = filter };
        var dir = Path.GetDirectoryName(box.Text);
        if (File.Exists(box.Text)) dlg.FileName = box.Text;
        else if (dir != null && Directory.Exists(dir)) dlg.InitialDirectory = dir;
        if (dlg.ShowDialog(this) == DialogResult.OK) box.Text = dlg.FileName;
    }

    /// <summary>Fill exe + paks from the chosen game folder.</summary>
    private void DetectFromGameRoot()
    {
        var root = _gameRoot.Text.Trim();
        if (!Directory.Exists(root)) return;

        var exe = Path.Combine(root, Path.GetFileName(root) + ".exe");
        if (!File.Exists(exe))
        {
            exe = Directory.EnumerateFiles(root, "*.exe")
                .FirstOrDefault(f => Path.GetFileNameWithoutExtension(f)
                    .Equals(Path.GetFileName(root), StringComparison.OrdinalIgnoreCase)) ?? "";
        }
        if (exe.Length > 0 && !File.Exists(_gameExe.Text)) _gameExe.Text = exe;

        var paks = Path.Combine(root, Path.GetFileName(root), "Content", "Paks");
        if (!Directory.Exists(paks))
        {
            try
            {
                paks = Directory.EnumerateDirectories(root, "Paks", SearchOption.AllDirectories)
                    .Where(d => Directory.EnumerateFiles(d, "*-Windows.utoc").Any())
                    .OrderBy(d => d.Length)
                    .FirstOrDefault() ?? paks;
            }
            catch { }
        }
        if (Directory.Exists(paks) && !Directory.Exists(_paks.Text)) _paks.Text = paks;
    }

    private async void ExportVanillaZip()
    {
        var paks = _paks.Text.Trim();
        if (!Directory.Exists(paks))
        {
            MessageBox.Show(this, "The Paks folder does not exist:\n" + paks,
                "Export vanilla", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var set = ModExport.FindContainers(paks);
        if (set is null)
        {
            MessageBox.Show(this, "No container (.utoc) found in:\n" + paks,
                "Export vanilla", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var utoc = set.Utoc;
        var ucas = set.Ucas;
        var utocBak = set.UtocBackup;
        var ucasBak = set.UcasBackup;
        if (!File.Exists(utocBak) || !File.Exists(ucasBak))
        {
            MessageBox.Show(this,
                "No vanilla backup found.\n\nThe .bak copy of the containers is created the first time you " +
                "apply a mod, so apply something once (or copy your own backup next to the containers) before exporting.",
                "Export vanilla", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var dlg = new SaveFileDialog
        {
            Title = "Export vanilla containers",
            Filter = "Zip archive|*.zip",
            FileName = $"DGR-Vanilla-{DateTime.Now:yyyyMMdd-HHmm}.zip",
            DefaultExt = "zip",
            AddExtension = true,
            OverwritePrompt = true,
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        var paksRel = ModExport.RelativePaksPath(_gameRoot.Text.Trim(), _gameExe.Text.Trim(), paks);
        var utocName = Path.GetFileName(utoc);
        var ucasName = Path.GetFileName(ucas);
        var readme = ModExport.VanillaReadme(paksRel);
        var zipPath = dlg.FileName;

        _lnkVanilla.Enabled = false;
        UseWaitCursor = true;
        try
        {
            long size = 0;
            await Task.Run(() => size = ModExport.WriteZip(zipPath, paksRel, new[]
            {
                (utocBak, utocName),
                (ucasBak, ucasName),
            }, readme));

            var mb = size / (1024.0 * 1024.0);
            MessageBox.Show(this,
                $"Vanilla zip created:\n{zipPath}\n\n{mb:F0} MB.\n\n" +
                "Extract it into the game folder to restore the original containers.",
                "Export vanilla", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Export vanilla failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            UseWaitCursor = false;
            _lnkVanilla.Enabled = true;
        }
    }

    private async void ExportTextureLibrary()
    {
        var paks = _paks.Text.Trim();
        var tool = _tool.Text.Trim();
        if (!Directory.Exists(paks))
        {
            MessageBox.Show(this, "The Paks folder does not exist:\n" + paks,
                "Export textures", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!File.Exists(tool))
        {
            MessageBox.Show(this, "The DGRTex tool was not found:\n" + tool,
                "Export textures", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        using var dlg = new FolderBrowserDialog
        {
            Description = "Folder to extract every game texture into (PNG)",
            ShowNewFolderButton = true,
        };
        var lib = _library.Text.Trim();
        var parent = Directory.Exists(lib) ? Path.GetDirectoryName(lib) : null;
        if (parent != null && Directory.Exists(parent)) dlg.SelectedPath = parent;
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        var dest = dlg.SelectedPath;

        if (Directory.Exists(lib) &&
            string.Equals(Path.GetFullPath(dest).TrimEnd(Path.DirectorySeparatorChar),
                          Path.GetFullPath(lib).TrimEnd(Path.DirectorySeparatorChar),
                          StringComparison.OrdinalIgnoreCase))
        {
            if (MessageBox.Show(this,
                    "That is your current texture library.\n\nExporting writes vanilla PNGs over same-named files, " +
                    "so any edits in it would be lost. Continue?",
                    "Export textures", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        }
        else
        {
            bool hasPng;
            try { hasPng = Directory.EnumerateFiles(dest, "*.png", SearchOption.AllDirectories).Any(); }
            catch { hasPng = false; }
            if (hasPng && MessageBox.Show(this,
                    "This folder already contains PNG files. Same-named files will be overwritten. Continue?",
                    "Export textures", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        }

        using var prog = new TextureExportForm(tool, paks, dest, _texconv.Text.Trim(), _usmap.Text.Trim());
        prog.ShowDialog(this);

        if (prog.Canceled)
        {
            MessageBox.Show(this, "Texture export cancelled.", "Export textures",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (!prog.Success)
        {
            var tail = prog.Tail;
            MessageBox.Show(this,
                "Texture export failed." + (tail.Length > 0 ? "\n\n" + tail : ""),
                "Export textures", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        int total;
        try { total = Directory.EnumerateFiles(dest, "*.png", SearchOption.AllDirectories).Count(); }
        catch { total = prog.PngCount; }
        var exported = prog.PngCount > 0 ? prog.PngCount : total;

        var baselineNote = "";
        if (!File.Exists(Path.Combine(dest, "_baseline.json")))
        {
            try
            {
                UseWaitCursor = true;
                await Task.Run(() => new Library(dest).BuildBaseline());
                baselineNote = "\nA baseline was recorded, so these PNGs start out as vanilla.";
            }
            catch { }
            finally { UseWaitCursor = false; }
        }

        var use = MessageBox.Show(this,
            $"Extracted {exported:N0} textures ({prog.FailCount:N0} failed).\n" +
            $"The folder now contains {total:N0} PNGs:\n{dest}{baselineNote}\n\n" +
            "Use this folder as the texture library now?",
            "Export textures", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
        if (use == DialogResult.Yes) _library.Text = dest;
    }

    private void Accept()
    {
        var root = _gameRoot.Text.Trim();
        var exe = _gameExe.Text.Trim();
        var paks = _paks.Text.Trim();
        var lib = _library.Text.Trim();
        var tool = _tool.Text.Trim();

        if (exe.Length > 0 && !File.Exists(exe))
        {
            if (MessageBox.Show(this, "The game exe does not exist:\n" + exe + "\n\nSave anyway?",
                    "Options", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        }
        if (!Directory.Exists(paks))
        {
            if (MessageBox.Show(this, "The Paks folder does not exist:\n" + paks + "\n\nSave anyway?",
                    "Options", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        }
        if (!Directory.Exists(lib))
        {
            if (MessageBox.Show(this, "The texture library folder does not exist:\n" + lib + "\n\nSave anyway?",
                    "Options", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        }
        if (tool.Length > 0 && !File.Exists(tool))
        {
            if (MessageBox.Show(this, "The DGRTex tool does not exist:\n" + tool + "\n\nSave anyway?",
                    "Options", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        }
        var texconv = _texconv.Text.Trim();
        if (texconv.Length > 0 && !File.Exists(texconv))
        {
            if (MessageBox.Show(this, "The texconv tool does not exist:\n" + texconv + "\n\nSave anyway?",
                    "Options", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        }
        var usmap = _usmap.Text.Trim();
        if (usmap.Length > 0 && !File.Exists(usmap))
        {
            if (MessageBox.Show(this, "The mappings file does not exist:\n" + usmap + "\n\nSave anyway?",
                    "Options", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        }

        _cfg.GameRoot = root;
        _cfg.GameExe = exe;
        _cfg.PaksDir = paks;
        _cfg.LibraryRoot = lib;
        _cfg.EditorExe = _editor.Text.Trim();
        _cfg.ToolExe = tool;
        _cfg.TexconvExe = texconv;
        _cfg.UsmapPath = usmap;
        _cfg.Save();
        DialogResult = DialogResult.OK;
        Close();
    }
}
