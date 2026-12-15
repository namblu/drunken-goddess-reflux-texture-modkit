using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Text;

namespace DGRModKit;

internal sealed class TexItem
{
    public required string Rel { get; init; }
    public required string Full { get; init; }
    public required long Size { get; init; }
    public required int W { get; init; }
    public required int H { get; init; }
    public bool Changed { get; set; }
    public override string ToString() => Path.GetFileName(Full);
}

public sealed class MainForm : Form
{
    private Settings _cfg = Settings.Load();
    private Library _lib = null!;

    private readonly ToolStrip _toolbar = new() { GripStyle = ToolStripGripStyle.Hidden };
    private readonly TextBox _search = new() { Dock = DockStyle.Top, PlaceholderText = "Search all textures..." };
    private readonly TreeView _tree = new() { Dock = DockStyle.Fill, HideSelection = false, ShowLines = false };
    private readonly ListView _list = new();
    private readonly ImageList _thumbs = new() { ImageSize = new Size(100, 100), ColorDepth = ColorDepth.Depth32Bit };
    private readonly PictureBox _preview = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(28, 28, 30) };
    private readonly Label _lblName = new() { Dock = DockStyle.Bottom, Height = 22, AutoEllipsis = true, Padding = new Padding(4, 3, 4, 0) };
    private readonly Label _lblDims = new() { Dock = DockStyle.Bottom, Height = 20, Padding = new Padding(4, 2, 4, 0), ForeColor = Color.DimGray };
    private readonly Label _lblStatus = new() { Dock = DockStyle.Bottom, Height = 22, Padding = new Padding(4, 2, 4, 0) };
    private readonly TextBox _log = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, BackColor = Color.FromArgb(24, 24, 26), ForeColor = Color.Gainsboro, Font = new Font("Consolas", 8.5f) };
    private readonly StatusStrip _status = new();
    private readonly ToolStripStatusLabel _statusLabel = new("ready");

    private readonly ToolStripButton _btnLibrary = new("Library...");
    private readonly ToolStripButton _btnOpenFolder = new("Open folder");
    private readonly ToolStripButton _btnReplace = new("Replace image...");
    private readonly ToolStripButton _btnEditor = new("Open in editor");
    private readonly ToolStripButton _btnRevert = new("Revert");
    private readonly ToolStripButton _btnRefresh = new("Refresh");
    private readonly ToolStripButton _btnModified = new("Modified only") { CheckOnClick = true };
    private readonly ToolStripButton _btnApply = new("Apply to game");
    private readonly ToolStripButton _btnExport = new("Export mod...");
    private readonly ToolStripButton _btnRestore = new("Restore vanilla");
    private readonly ToolStripButton _btnLaunch = new("Launch game");
    private readonly ToolStripButton _btnOptions = new("Options...");
    private readonly ToolStripButton _btnKeys = new("Hotkeys");

    private List<TexItem> _items = new();
    private SplitContainer _mainSplit = null!;
    private Bitmap? _previewBmp;
    private string _folder = "";
    private string _query = "";
    private bool _busy;

    public MainForm()
    {
        Text = "DGR ModKit";
        Width = 1450;
        Height = 900;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(40, 40, 44);
        ForeColor = Color.Gainsboro;
        Font = new Font("Segoe UI", 9f);

        BuildToolbar();
        BuildLayout();
        KeyPreview = true;
        KeyDown += (_, e) => { if (HandleHotkey(e)) { e.Handled = true; e.SuppressKeyPress = true; } };
        Shown += (_, _) =>
        {
            try { _mainSplit.SplitterDistance = 330; } catch { }
            LoadLibrary();
            FirstRunSetup();
        };
    }

    // ---------------------------------------------------------------- layout

    private void BuildToolbar()
    {
        _toolbar.Items.AddRange(new ToolStripItem[]
        {
            _btnLibrary, _btnRefresh, _btnOpenFolder, _btnModified,
            new ToolStripSeparator(),
            _btnReplace, _btnEditor, _btnRevert,
            new ToolStripSeparator(),
            _btnApply, _btnExport, _btnRestore,
            new ToolStripSeparator(),
            _btnLaunch,
            new ToolStripSeparator(),
            _btnOptions, _btnKeys,
        });
        _toolbar.RenderMode = ToolStripRenderMode.System;

        _btnLibrary.ToolTipText = "Pick the texture library folder (Ctrl+L)";
        _btnRefresh.ToolTipText = "Rescan the library (F5)";
        _btnOpenFolder.ToolTipText = "Open the current folder in Explorer (Ctrl+O)";
        _btnModified.ToolTipText = "Show only textures you changed (Ctrl+D)";
        _btnReplace.ToolTipText = "Replace the selected texture with an image (F2)";
        _btnEditor.ToolTipText = "Open the selected PNG in your editor (F3 / Enter)";
        _btnRevert.ToolTipText = "Restore the selected texture to vanilla (Ctrl+Z)";
        _btnApply.ToolTipText = "Write all modified textures into the game (Ctrl+Enter)";
        _btnExport.ToolTipText = "Build a zip with patched containers for another device (Ctrl+E)";
        _btnRestore.ToolTipText = "Restore the original game container (Ctrl+Shift+R)";
        _btnLaunch.ToolTipText = "Start the game directly, not through Steam (F9)";
        _btnOptions.ToolTipText = "Game folder, Paks folder, library, editor (Ctrl+,)";
        _btnKeys.ToolTipText = "Keyboard shortcuts (F1)";

        _btnLibrary.Click += (_, _) => PickLibrary();
        _btnRefresh.Click += (_, _) => RefreshLibrary();
        _btnModified.Click += (_, _) => Populate();
        _btnOpenFolder.Click += (_, _) => OpenInShell(_folder.Length > 0 ? _folder : _lib.Root);
        _btnReplace.Click += (_, _) => ReplaceCurrent();
        _btnEditor.Click += (_, _) => EditCurrent();
        _btnRevert.Click += (_, _) => RevertCurrent();
        _btnApply.Click += async (_, _) => await ApplyAsync();
        _btnExport.Click += async (_, _) => await ExportModAsync();
        _btnRestore.Click += async (_, _) => await RestoreAsync();
        _btnLaunch.Click += (_, _) => LaunchGame();
        _btnOptions.Click += (_, _) => OpenOptions();
        _btnKeys.Click += (_, _) => ShowHotkeys();
    }

    private void BuildLayout()
    {
        _list.View = View.LargeIcon;
        _list.Dock = DockStyle.Fill;
        _list.LargeImageList = _thumbs;
        _list.MultiSelect = false;
        _list.HideSelection = false;
        _list.BorderStyle = BorderStyle.None;
        _list.BackColor = Color.FromArgb(32, 32, 36);
        _list.ForeColor = Color.Gainsboro;
        _list.SelectedIndexChanged += (_, _) => ShowPreview();
        _list.DoubleClick += (_, _) => EditCurrent();

        _search.TextChanged += (_, _) => { _query = _search.Text.Trim(); Populate(); };

        _tree.BorderStyle = BorderStyle.None;
        _tree.BackColor = Color.FromArgb(32, 32, 36);
        _tree.ForeColor = Color.Gainsboro;
        _tree.AfterSelect += (_, e) =>
        {
            if (e.Node?.Tag is string dir) { _folder = dir; _search.Clear(); Populate(); }
        };

        var left = new Panel { Dock = DockStyle.Fill };
        left.Controls.Add(_tree);
        left.Controls.Add(_search);

        var previewPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(28, 28, 30) };
        previewPanel.Controls.Add(_preview);
        previewPanel.Controls.Add(_lblName);
        previewPanel.Controls.Add(_lblDims);
        previewPanel.Controls.Add(_lblStatus);

        var listPanel = new Panel
        {
            Dock = DockStyle.Left,
            Width = 440,
            BackColor = Color.FromArgb(32, 32, 36),
            Padding = new Padding(6, 6, 0, 0),
        };
        listPanel.Controls.Add(_list);

        var previewSplitter = new Splitter
        {
            Dock = DockStyle.Left,
            Width = 5,
            BackColor = Color.FromArgb(52, 52, 58),
            MinSize = 280,
            MinExtra = 380,
        };

        var rightPanel = new Panel { Dock = DockStyle.Fill };
        rightPanel.Controls.Add(previewPanel);
        rightPanel.Controls.Add(previewSplitter);
        rightPanel.Controls.Add(listPanel);

        _mainSplit = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterWidth = 5 };
        var mainSplit = _mainSplit;
        mainSplit.Panel1.Controls.Add(left);
        mainSplit.Panel2.Controls.Add(rightPanel);

        _status.Items.Add(_statusLabel);
        _status.SizingGrip = false;

        var logPanel = new Panel { Dock = DockStyle.Bottom, Height = 150, Padding = new Padding(0, 3, 0, 0) };
        logPanel.Controls.Add(_log);

        Controls.Add(mainSplit);
        Controls.Add(logPanel);
        Controls.Add(_toolbar);
        Controls.Add(_status);
    }

    // ---------------------------------------------------------------- hotkeys

    private bool HandleHotkey(KeyEventArgs e)
    {
        bool ctrl = e.Control, shift = e.Shift;
        bool typing = _search.Focused;

        switch (e.KeyCode)
        {
            case Keys.F1: ShowHotkeys(); return true;
            case Keys.F2: ReplaceCurrent(); return true;
            case Keys.F3: EditCurrent(); return true;
            case Keys.F5: RefreshLibrary(); return true;
            case Keys.F9: LaunchGame(); return true;

            case Keys.Enter when ctrl && !typing: _ = ApplyAsync(); return true;
            case Keys.E when ctrl && !typing: _ = ExportModAsync(); return true;
            case Keys.Enter when !ctrl && !typing && _list.Focused: EditCurrent(); return true;

            case Keys.Z when ctrl && !shift && !typing: RevertCurrent(); return true;

            case Keys.F when ctrl && !shift: FocusSearch(); return true;
            case Keys.D when ctrl && !typing:
                _btnModified.Checked = !_btnModified.Checked;
                Populate();
                return true;

            case Keys.L when ctrl && !typing: PickLibrary(); return true;
            case Keys.O when ctrl: OpenInShell(_folder.Length > 0 ? _folder : _lib.Root); return true;
            case Keys.R when ctrl && shift && !typing: _ = RestoreAsync(); return true;

            case Keys.Oemcomma when ctrl: OpenOptions(); return true;

            case Keys.Back when !ctrl && !typing: GoUpFolder(); return true;
            case Keys.Left when e.Alt: GoUpFolder(); return true;

            case Keys.Escape when typing:
                _search.Clear();
                _tree.Focus();
                return true;
        }
        return false;
    }

    private void FocusSearch()
    {
        _search.Focus();
        _search.SelectAll();
    }

    private void GoUpFolder()
    {
        if (_folder.Length == 0) return;
        var node = FindNode(_tree.Nodes, n => string.Equals(n.Tag as string, _folder, StringComparison.OrdinalIgnoreCase));
        if (node?.Parent is { } parent)
        {
            _tree.SelectedNode = parent;
            parent.EnsureVisible();
        }
    }

    private static TreeNode? FindNode(TreeNodeCollection nodes, Func<TreeNode, bool> match)
    {
        foreach (TreeNode n in nodes)
        {
            if (match(n)) return n;
            var hit = FindNode(n.Nodes, match);
            if (hit != null) return hit;
        }
        return null;
    }

    private void RefreshLibrary()
    {
        if (_busy) return;
        var keep = _folder;
        _lib = new Library(_lib.Root);
        BuildTree();
        if (keep.Length > 0)
        {
            var node = FindNode(_tree.Nodes, n => string.Equals(n.Tag as string, keep, StringComparison.OrdinalIgnoreCase));
            if (node != null)
            {
                _tree.SelectedNode = node;
                node.EnsureVisible();
                return;
            }
        }
        Populate();
        _statusLabel.Text = "library refreshed";
    }

    /// <summary>First start on a fresh install: nothing configured yet.</summary>
    private void FirstRunSetup()
    {
        if (!string.IsNullOrWhiteSpace(_cfg.PaksDir)) return;

        var res = MessageBox.Show(this,
            "DGR ModKit has no game configured yet.\n\n" +
            "Click OK and pick the folder that contains the game's .exe.\n" +
            "The game exe and Paks folder are then filled in automatically.",
            "Welcome", MessageBoxButtons.OKCancel, MessageBoxIcon.Information);
        if (res == DialogResult.OK) OpenOptions();
    }

    private void OpenOptions()
    {
        // a modal dialog can end up behind an always-on-top owner, so normalize first
        var wasTop = TopMost;
        TopMost = false;
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        try
        {
            using var dlg = new OptionsForm(_cfg);
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
        }
        finally
        {
            TopMost = wasTop;
        }

        var oldRoot = _lib.Root;
        _cfg = Settings.Load();
        SetButtons(!_busy);

        Log("options saved:");
        Log($"  game   {_cfg.GameExe}");
        Log($"  paks   {_cfg.PaksDir}");
        Log($"  editor {(_cfg.EditorExe.Length > 0 ? _cfg.EditorExe : "(Windows default app)")}");

        if (!string.Equals(oldRoot, _cfg.LibraryRoot, StringComparison.OrdinalIgnoreCase))
            LoadLibrary();
        else
            Text = $"DGR ModKit - {_lib.Root}";
    }

    private void ShowHotkeys()
    {
        MessageBox.Show(this,
            "Navigation\n" +
            "  Up / Down / Left / Right   move through tree and textures\n" +
            "  Enter                      open the selected texture in your editor\n" +
            "  Backspace / Alt+Left       go up one folder\n" +
            "  Ctrl+F                     jump to the search box\n" +
            "  Esc (in search)            clear the search\n" +
            "  Ctrl+D                     show only modified textures\n" +
            "\nEditing\n" +
            "  F2                         replace the selected image\n" +
            "  F3                         open in editor\n" +
            "  Ctrl+Z                     revert the selected texture\n" +
            "  F5                         rescan the library\n" +
            "\nInstall\n" +
            "  Ctrl+Enter                 apply modified textures to the game\n" +
            "  Ctrl+E                     export a mod zip for another device\n" +
            "  Ctrl+Shift+R               restore vanilla container\n" +
            "  F9                         launch the game\n" +
            "\nGeneral\n" +
            "  Ctrl+L                     pick the texture library\n" +
            "  Ctrl+O                     open the current folder\n" +
            "  Ctrl+,                     options\n" +
            "  F1                         this list",
            "Keyboard shortcuts", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    // ---------------------------------------------------------------- library

    private void PickLibrary()
    {
        using var dlg = new FolderBrowserDialog { Description = "Pick the texture library folder (mirrors game paths)", SelectedPath = _lib.Root };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        _cfg.LibraryRoot = dlg.SelectedPath;
        _cfg.Save();
        LoadLibrary();
    }

    private void LoadLibrary()
    {
        var root = _cfg.LibraryRoot;
        if (string.IsNullOrWhiteSpace(root)) root = Settings.DefaultLibraryRoot;
        if (!Directory.Exists(root) &&
            !string.Equals(root, Settings.DefaultLibraryRoot, StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(this, $"Library folder not found:\n{root}\n\nPick it with the Library... button.",
                "DGR ModKit", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        _lib = new Library(Directory.CreateDirectory(root).FullName);

        if (!_lib.HasBaseline && _lib.AllPngs().Any())
        {
            if (MessageBox.Show(this,
                    "No baseline found for this library.\n\nAll textures currently on disk will be recorded as VANILLA (unchanged). " +
                    "Do that now?", "DGR ModKit", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                var n = _lib.BuildBaseline(new Progress<string>(s => _statusLabel.Text = "hashing " + s));
                Log($"baseline built: {n} textures recorded");
            }
        }

        BuildTree();
        Populate();
        SelectFirstFolderWithTextures();
        Text = $"DGR ModKit - {_lib.Root}";
    }

    private void BuildTree()
    {
        _tree.BeginUpdate();
        _tree.Nodes.Clear();
        var root = new TreeNode(Path.GetFileName(_lib.Root.TrimEnd('\\', '/'))) { Tag = _lib.Root };

        var dirs = Directory.EnumerateDirectories(_lib.Root, "*", SearchOption.AllDirectories)
            .Where(d => !d.Contains(@"\_vanilla", StringComparison.OrdinalIgnoreCase))
            .Where(d => Directory.EnumerateFiles(d, "*.png").Any())
            .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var map = new Dictionary<string, TreeNode>(StringComparer.OrdinalIgnoreCase) { [_lib.Root] = root };
        foreach (var d in dirs)
        {
            var parent = Path.GetDirectoryName(d)!;
            if (!map.TryGetValue(parent, out var pn))
            {
                // walk up until we find a known parent
                var stack = new Stack<string>();
                var cur = parent;
                while (!map.ContainsKey(cur) && cur.Length > _lib.Root.Length)
                {
                    stack.Push(cur);
                    cur = Path.GetDirectoryName(cur)!;
                }
                pn = map.TryGetValue(cur, out var found) ? found : root;
                while (stack.Count > 0)
                {
                    var dd = stack.Pop();
                    var nn = new TreeNode(Path.GetFileName(dd)) { Tag = dd };
                    pn.Nodes.Add(nn);
                    map[dd] = nn;
                    pn = nn;
                }
            }
            var node = new TreeNode(Path.GetFileName(d)) { Tag = d };
            pn.Nodes.Add(node);
            map[d] = node;
        }

        _tree.Nodes.Add(root);
        ExpandTo(root, 0, 5);
        _tree.EndUpdate();
    }

    private static void ExpandTo(TreeNode node, int depth, int maxDepth)
    {
        if (depth > maxDepth) return;
        node.Expand();
        foreach (TreeNode c in node.Nodes) ExpandTo(c, depth + 1, maxDepth);
    }

    private void SelectFirstFolderWithTextures()
    {
        // pick the folder with the most textures inside the game's Bacchus art tree
        TreeNode? best = null;
        int bestCount = 0;
        int bestAnyCount = 0;
        TreeNode? bestAny = null;

        void Walk(TreeNode n)
        {
            if (n.Tag is string dir && Directory.Exists(dir))
            {
                var count = Directory.EnumerateFiles(dir, "*.png").Count();
                if (count > 0)
                {
                    if (count > bestAnyCount) { bestAnyCount = count; bestAny = n; }
                    if (dir.Contains(@"\Bacchus\", StringComparison.OrdinalIgnoreCase) && count > bestCount)
                    {
                        bestCount = count;
                        best = n;
                    }
                }
            }
            foreach (TreeNode c in n.Nodes) Walk(c);
        }
        if (_tree.Nodes.Count > 0) Walk(_tree.Nodes[0]);

        var target = best ?? bestAny;
        if (target != null)
        {
            _tree.SelectedNode = target;
            target.EnsureVisible();
            if (_list.Items.Count > 0)
            {
                _list.Items[0].Selected = true;
                _list.Select();
                ShowPreview();
            }
        }
    }

    private void Populate()
    {
        if (_lib is null) return;
        _list.BeginUpdate();
        _list.Items.Clear();
        _thumbs.Images.Clear();
        _items.Clear();
        DisposePreview();

        IEnumerable<string> files;
        if (_query.Length > 0)
        {
            files = _lib.AllPngs().Where(f => Path.GetRelativePath(_lib.Root, f)
                .Contains(_query, StringComparison.OrdinalIgnoreCase)).Take(400);
        }
        else if (_folder.Length > 0 && Directory.Exists(_folder))
        {
            files = Directory.EnumerateFiles(_folder, "*.png").Take(400);
        }
        else files = Enumerable.Empty<string>();

        if (_btnModified.Checked)
            files = files.Where(f => _lib.IsChanged(Path.GetRelativePath(_lib.Root, f), f));

        foreach (var f in files.OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            var rel = Path.GetRelativePath(_lib.Root, f);
            int w = 0, h = 0;
            try { using var img = Image.FromStream(new MemoryStream(File.ReadAllBytes(f))); w = img.Width; h = img.Height; } catch { }
            var item = new TexItem
            {
                Rel = rel,
                Full = f,
                Size = new FileInfo(f).Length,
                W = w,
                H = h,
                Changed = _lib.IsChanged(rel, f),
            };
            _items.Add(item);
            _thumbs.Images.Add(Thumb(f));
            var lvi = new ListViewItem(Path.GetFileName(f)) { ImageIndex = _thumbs.Images.Count - 1, Tag = item };
            if (item.Changed) lvi.ForeColor = Color.FromArgb(255, 190, 90);
            _list.Items.Add(lvi);
        }
        _list.EndUpdate();
        var mod = _items.Count(i => i.Changed);
        _statusLabel.Text = (_query.Length > 0
            ? $"{_items.Count} result(s) for \"{_query}\" (capped at 400)"
            : $"{_items.Count} texture(s)")
            + (_btnModified.Checked ? "   [modified only]" : "")
            + (mod > 0 ? $"   |   {mod} modified" : "");
    }

    private static Bitmap Thumb(string path)
    {
        try
        {
            using var img = Image.FromStream(new MemoryStream(File.ReadAllBytes(path)));
            var bmp = new Bitmap(100, 100);
            using var g = Graphics.FromImage(bmp);
            g.Clear(Color.FromArgb(45, 45, 50));
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            float s = Math.Min(96f / img.Width, 96f / img.Height);
            int w = Math.Max(1, (int)(img.Width * s)), h = Math.Max(1, (int)(img.Height * s));
            g.DrawImage(img, (100 - w) / 2, (100 - h) / 2, w, h);
            return bmp;
        }
        catch
        {
            return new Bitmap(100, 100);
        }
    }

    private TexItem? Current => _list.SelectedItems.Count > 0 ? _list.SelectedItems[0].Tag as TexItem : null;

    private void ShowPreview()
    {
        DisposePreview();
        var it = Current;
        if (it is null)
        {
            _lblName.Text = "";
            _lblDims.Text = "";
            _lblStatus.Text = "";
            return;
        }
        try
        {
            using var ms = new MemoryStream(File.ReadAllBytes(it.Full));
            using var img = Image.FromStream(ms);
            _previewBmp = new Bitmap(img);
            _preview.Image = _previewBmp;
        }
        catch { _preview.Image = null; }

        _lblName.Text = it.Rel;
        _lblDims.Text = $"{it.W} x {it.H}   |   {it.Size / 1024.0:0.0} KB";
        _lblStatus.Text = it.Changed ? "MODIFIED  (will be written to the game)" : "vanilla";
        _lblStatus.ForeColor = it.Changed ? Color.FromArgb(255, 190, 90) : Color.MediumSeaGreen;
    }

    private void DisposePreview()
    {
        _preview.Image = null;
        _previewBmp?.Dispose();
        _previewBmp = null;
    }

    // ---------------------------------------------------------------- editing

    private void EditCurrent()
    {
        var it = Current;
        if (it is null) return;
        try
        {
            var editor = (_cfg.EditorExe ?? "").Trim();
            if (editor.Length > 0 && File.Exists(editor))
                Process.Start(new ProcessStartInfo(editor) { UseShellExecute = true, Arguments = "\"" + it.Full + "\"" });
            else
                Process.Start(new ProcessStartInfo(it.Full) { UseShellExecute = true });
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Open failed"); }
    }

    private void ReplaceCurrent()
    {
        var it = Current;
        if (it is null) { MessageBox.Show(this, "Select a texture first."); return; }

        using var dlg = new OpenFileDialog
        {
            Title = $"Replace {Path.GetFileName(it.Full)}",
            Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tga;*.tif;*.tiff|All files|*.*",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            BackupVanilla(it);
            int w = it.W > 0 ? it.W : 0, h = it.H > 0 ? it.H : 0;
            using var src = Image.FromStream(new MemoryStream(File.ReadAllBytes(dlg.FileName)));
            using var bmp = new Bitmap(w > 0 ? w : src.Width, h > 0 ? h : src.Height,
                System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.CompositingMode = CompositingMode.SourceOver;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(src, new Rectangle(0, 0, bmp.Width, bmp.Height));
            }
            bmp.Save(it.Full, System.Drawing.Imaging.ImageFormat.Png);
            Log($"replaced {it.Rel} with {Path.GetFileName(dlg.FileName)} ({bmp.Width}x{bmp.Height})");
            RefreshItemStatus(it);
            ShowPreview();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Replace failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void BackupVanilla(TexItem it)
    {
        var vp = Path.Combine(_lib.VanillaDir, it.Rel);
        if (File.Exists(vp)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(vp)!);
        File.Copy(it.Full, vp, true);
        _lib.MarkBaseline(it.Rel, vp);
        Log($"vanilla kept: _vanilla\\{it.Rel}");
    }

    private void RevertCurrent()
    {
        var it = Current;
        if (it is null) return;
        var vp = Path.Combine(_lib.VanillaDir, it.Rel);
        if (!File.Exists(vp))
        {
            MessageBox.Show(this, "No vanilla copy stored for this texture yet.", "Revert");
            return;
        }
        File.Copy(vp, it.Full, true);
        _lib.MarkBaseline(it.Rel, it.Full);
        RefreshItemStatus(it);
        ShowPreview();
        Log($"reverted {it.Rel}");
    }

    private void RefreshItemStatus(TexItem it)
    {
        it.Changed = _lib.IsChanged(it.Rel, it.Full);
        var lvi = _list.Items.Cast<ListViewItem>().FirstOrDefault(x => ReferenceEquals(x.Tag, it));
        if (lvi != null) lvi.ForeColor = it.Changed ? Color.FromArgb(255, 190, 90) : Color.Gainsboro;
    }

    // ---------------------------------------------------------------- install

    private bool GameRunning() =>
        Process.GetProcessesByName("PUKEY_GODDESS_SHOT_TRICK-Win64-Shipping").Length > 0;

    private bool EnsureGameClosed()
    {
        if (!GameRunning()) return true;
        var r = MessageBox.Show(this, "The game is running. Close it so the container file can be written?",
            "DGR ModKit", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (r != DialogResult.Yes) return false;
        foreach (var p in Process.GetProcessesByName("PUKEY_GODDESS_SHOT_TRICK-Win64-Shipping"))
        {
            try { p.Kill(); p.WaitForExit(15000); } catch { }
        }
        Thread.Sleep(1500);
        return !GameRunning();
    }

    private async Task ApplyAsync()
    {
        if (_busy) return;
        var changed = _lib.ChangedFiles();
        if (changed.Count == 0)
        {
            MessageBox.Show(this, "No modified textures to apply.", "DGR ModKit");
            return;
        }
        if (!EnsureGameClosed()) return;

        var sb = new StringBuilder();
        foreach (var f in changed)
        {
            var rel = Path.GetRelativePath(_lib.Root, f);
            var asset = Path.ChangeExtension(rel, ".uasset");
            sb.Append(asset).Append('\t').Append(f).AppendLine();
        }
        var manifest = Path.Combine(Path.GetTempPath(), "dgr_modkit_" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(manifest, sb.ToString(), new UTF8Encoding(false));

        _busy = true;
        SetButtons(false);
        _statusLabel.Text = $"applying {changed.Count} texture(s)...";
        Log($"applying {changed.Count} texture(s) to {_cfg.PaksDir}");
        try
        {
            var (code, output) = await Task.Run(() => RunTool(_cfg.ToolExe,
                "apply", _cfg.PaksDir, manifest, "inplace"));
            Log(output.TrimEnd());
            var result = output.Split('\n').LastOrDefault(l => l.Contains("APPLY_RESULT"))?.Trim()
                         ?? (code == 0 ? "APPLY_RESULT unknown" : $"exit code {code}");
            _statusLabel.Text = result;
            MessageBox.Show(this, $"Install finished.\n\n{result}\n\nLog is in the panel below.", "DGR ModKit",
                MessageBoxButtons.OK, code == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }
        catch (Exception ex)
        {
            Log("ERROR: " + ex.Message);
            MessageBox.Show(this, ex.Message, "Apply failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            try { File.Delete(manifest); } catch { }
            _busy = false;
            SetButtons(true);
        }
    }

    private async Task ExportModAsync()
    {
        if (_busy) return;
        var changed = _lib.ChangedFiles();
        if (changed.Count == 0)
        {
            MessageBox.Show(this, "No modified textures to export.", "DGR ModKit");
            return;
        }

        using var dlg = new SaveFileDialog
        {
            Title = "Export mod zip",
            Filter = "Zip archive|*.zip",
            FileName = $"DGR-Mod-{DateTime.Now:yyyyMMdd-HHmm}.zip",
            DefaultExt = "zip",
            AddExtension = true,
            OverwritePrompt = true,
        };
        if (Directory.Exists(_cfg.LibraryRoot)) dlg.InitialDirectory = _cfg.LibraryRoot;
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        _busy = true;
        SetButtons(false);
        _statusLabel.Text = "building mod zip...";
        var work = Path.Combine(Path.GetTempPath(), "dgr_export_" + Guid.NewGuid().ToString("N"));

        try
        {
            Directory.CreateDirectory(work);

            var manifest = Path.Combine(work, "manifest.txt");
            var sb = new StringBuilder();
            foreach (var f in changed)
            {
                var rel = Path.GetRelativePath(_lib.Root, f);
                sb.Append(Path.ChangeExtension(rel, ".uasset")).Append('\t').Append(f).AppendLine();
            }
            File.WriteAllText(manifest, sb.ToString(), new UTF8Encoding(false));

            var outDir = Path.Combine(work, "out");
            Log($"exporting {changed.Count} texture(s)...");

            // builds complete patched containers in outDir; the install is left untouched
            var (code, output) = await Task.Run(() => RunTool(_cfg.ToolExe, "apply", _cfg.PaksDir, manifest, outDir));
            Log(output.TrimEnd());

            var result = output.Split('\n').LastOrDefault(l => l.Contains("APPLY_RESULT"))?.Trim() ?? "";
            var m = System.Text.RegularExpressions.Regex.Match(result, @"patched=(\d+)\s+skipped=(\d+)");
            if (code != 0 || !m.Success || int.Parse(m.Groups[1].Value) == 0)
                throw new Exception("The patcher did not produce a mod.\n" + (result.Length > 0 ? result : "exit code " + code));

            int patched = int.Parse(m.Groups[1].Value);
            int skipped = int.Parse(m.Groups[2].Value);
            var skipLines = output.Split('\n')
                .Select(l => l.Trim())
                .Where(l => l.StartsWith("SKIP ", StringComparison.Ordinal))
                .ToList();

            var utoc = Directory.GetFiles(outDir, "*.utoc").FirstOrDefault()
                       ?? throw new Exception("The patcher did not write a .utoc.");
            var ucas = Path.ChangeExtension(utoc, ".ucas");
            if (!File.Exists(ucas)) throw new Exception("The patcher did not write a .ucas.");

            var paksRel = ModExport.RelativePaksPath(_cfg.GameRoot, _cfg.GameExe, _cfg.PaksDir);
            var utocName = Path.GetFileName(utoc);
            var ucasName = Path.GetFileName(ucas);
            var readme = ModExport.ModReadme(paksRel, patched, utocName, ucasName);

            long size = 0;
            var zipPath = dlg.FileName;
            await Task.Run(() => size = ModExport.WriteZip(zipPath, paksRel, new[]
            {
                (Path.Combine(outDir, utocName), utocName),
                (Path.Combine(outDir, ucasName), ucasName),
            }, readme));

            var mb = size / (1024.0 * 1024.0);
            _statusLabel.Text = $"exported {Path.GetFileName(zipPath)} ({mb:F0} MB)";
            Log($"exported {zipPath} ({mb:F0} MB, {patched} textures)");
            if (IsInstallPatched())
                Log("note: the installed container is patched, so already-applied textures are included too.");

            var skippedNote = "";
            if (skipped > 0)
            {
                var shown = string.Join("\n", skipLines.Take(8));
                if (skipLines.Count > 8) shown += $"\n... and {skipLines.Count - 8} more (see the log)";
                skippedNote = $"\n\nWarning: {skipped} texture(s) could not be patched and are NOT in the zip:\n" +
                              (shown.Length > 0 ? shown : "(see log)");
            }

            MessageBox.Show(this,
                $"Mod zip created:\n{zipPath}\n\n{patched} texture(s), {mb:F0} MB.{skippedNote}\n\n" +
                "On the other device: close the game, then extract this zip into the game folder\n" +
                "(the folder that contains PUKEY_GODDESS_SHOT_TRICK.exe).\n\n" +
                $"The files land in:\n{paksRel}",
                "Export mod",
                MessageBoxButtons.OK,
                skipped > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            Log("EXPORT ERROR: " + ex.Message);
            MessageBox.Show(this, ex.Message, "Export failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            try { Directory.Delete(work, true); } catch { }
            _busy = false;
            SetButtons(true);
        }
    }

    private bool IsInstallPatched()
    {
        try
        {
            var utoc = Directory.GetFiles(_cfg.PaksDir, "*.utoc")
                .Where(f => !Path.GetFileName(f).StartsWith("global", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => new FileInfo(f).Length)
                .FirstOrDefault();
            if (utoc is null) return false;
            var bak = utoc + ".bak";
            return File.Exists(bak) && Library.Hash(utoc) != Library.Hash(bak);
        }
        catch { return false; }
    }

    private async Task RestoreAsync()
    {
        if (_busy) return;
        if (MessageBox.Show(this, "Restore the original game container from the backup?\n\nThis undoes every applied texture.",
                "Restore vanilla", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        if (!EnsureGameClosed()) return;

        _busy = true;
        SetButtons(false);
        _statusLabel.Text = "restoring...";
        try
        {
            var (code, output) = await Task.Run(() => RunTool(_cfg.ToolExe, "restore", _cfg.PaksDir));
            Log(output.TrimEnd());
            _statusLabel.Text = "restored";
            MessageBox.Show(this, "Original container restored.", "DGR ModKit");
        }
        catch (Exception ex)
        {
            Log("ERROR: " + ex.Message);
            MessageBox.Show(this, ex.Message, "Restore failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _busy = false;
            SetButtons(true);
        }
    }

    private void SetButtons(bool enabled)
    {
        foreach (var b in new[] { _btnApply, _btnExport, _btnRestore, _btnReplace, _btnRevert, _btnRefresh, _btnLibrary })
            b.Enabled = enabled;
    }

    private void LaunchGame()
    {
        try { Process.Start(new ProcessStartInfo(_cfg.GameExe) { WorkingDirectory = Path.GetDirectoryName(_cfg.GameExe)!, UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Launch failed"); }
    }

    private (int code, string output) RunTool(string exe, params string[] args)
    {
        if (!File.Exists(exe)) throw new FileNotFoundException($"Tool not found: {exe}");
        var psi = new ProcessStartInfo(exe)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(exe)!,
        };
        if (!string.IsNullOrWhiteSpace(_cfg.TexconvExe)) psi.Environment["DGR_TEXCONV"] = _cfg.TexconvExe;
        if (!string.IsNullOrWhiteSpace(_cfg.UsmapPath)) psi.Environment["DGR_USMAP"] = _cfg.UsmapPath;
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var sb = new StringBuilder();
        p.OutputDataReceived += (_, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
        p.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        p.WaitForExit();
        lock (sb) return (p.ExitCode, sb.ToString());
    }

    private void OpenInShell(string path)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message); }
    }

    private void Log(string text)
    {
        if (InvokeRequired) { BeginInvoke(() => Log(text)); return; }
        _log.AppendText(text.Replace("\r\n", "\n").Replace("\n", Environment.NewLine) + Environment.NewLine);
        _log.SelectionStart = _log.TextLength;
        _log.ScrollToCaret();
    }
}



