using System.Diagnostics;
using System.Text.RegularExpressions;

namespace DGRModKit;

/// <summary>Runs "DGRTex exportall" with a progress window. Produces a PNG tree that can be used as the texture library.</summary>
internal sealed class TextureExportForm : Form
{
    private static readonly Regex ScanRx = new(@"packages to scan:\s*(\d+)");
    private static readonly Regex StepRx = new(@"\[(\d+)/(\d+)\]\s+texturePkgs=(\d+)\s+png=(\d+)\s+fail=(\d+)\s+(\d+:\d+)");
    private static readonly Regex DoneRx = new(@"done packages=\d+\s+texturePkgs=\d+\s+png=(\d+)\s+fail=(\d+)\s+in\s+(.+)");

    private readonly Process _proc;
    private readonly Label _status = new();
    private readonly Queue<string> _tail = new();
    private bool _started;
    private bool _finished;

    public bool Success { get; private set; }
    public bool Canceled { get; private set; }
    public int PngCount { get; private set; }
    public int FailCount { get; private set; }
    public string Tail
    {
        get { lock (_tail) return string.Join(Environment.NewLine, _tail); }
    }

    public TextureExportForm(string tool, string paks, string dest, string texconv = "", string usmap = "")
    {
        Text = "Export texture library";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(460, 146);
        BackColor = Color.FromArgb(40, 40, 44);
        ForeColor = Color.Gainsboro;
        Font = new Font("Segoe UI", 9f);

        var title = new Label
        {
            Text = "Extracting every texture from the game as PNG.",
            Left = 16, Top = 14, Width = 428, Height = 20,
        };

        _status.Text = "starting...";
        _status.Left = 16;
        _status.Top = 40;
        _status.Width = 428;
        _status.Height = 20;
        _status.ForeColor = Color.FromArgb(160, 168, 178);

        var bar = new ProgressBar
        {
            Left = 16, Top = 66, Width = 428, Height = 16,
            Style = ProgressBarStyle.Marquee,
            MarqueeAnimationSpeed = 30,
        };

        var cancel = new Button
        {
            Text = "Cancel",
            Left = 352, Top = 100, Width = 92, Height = 28,
            DialogResult = DialogResult.Cancel,
        };
        cancel.Click += (_, _) => Stop();

        Controls.Add(title);
        Controls.Add(_status);
        Controls.Add(bar);
        Controls.Add(cancel);

        var psi = new ProcessStartInfo(tool)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(tool) ?? "",
        };
        psi.ArgumentList.Add("exportall");
        psi.ArgumentList.Add(paks);
        psi.ArgumentList.Add(dest);
        psi.ArgumentList.Add("");
        if (!string.IsNullOrWhiteSpace(texconv)) psi.Environment["DGR_TEXCONV"] = texconv;
        if (!string.IsNullOrWhiteSpace(usmap)) psi.Environment["DGR_USMAP"] = usmap;

        _proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
        _proc.OutputDataReceived += (_, e) => { if (e.Data != null) OnLine(e.Data); };
        _proc.ErrorDataReceived += (_, e) => { if (e.Data != null) OnLine(e.Data); };
        _proc.Exited += (_, _) => OnExit();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        try
        {
            _proc.Start();
            _started = true;
            _proc.BeginOutputReadLine();
            _proc.BeginErrorReadLine();
        }
        catch (Exception ex)
        {
            lock (_tail) _tail.Enqueue(ex.Message);
            Finish(false);
        }
    }

    private void OnLine(string line)
    {
        if (IsDisposed) return;
        try { BeginInvoke(new Action(() => Apply(line))); } catch { }
    }

    private void Apply(string line)
    {
        lock (_tail)
        {
            _tail.Enqueue(line);
            while (_tail.Count > 20) _tail.Dequeue();
        }

        var m = ScanRx.Match(line);
        if (m.Success)
        {
            _status.Text = $"scanning {int.Parse(m.Groups[1].Value):N0} packages...";
            return;
        }

        m = StepRx.Match(line);
        if (m.Success)
        {
            _status.Text = $"packages {int.Parse(m.Groups[1].Value):N0} / {int.Parse(m.Groups[2].Value):N0} - " +
                           $"PNGs {int.Parse(m.Groups[4].Value):N0} - {m.Groups[6].Value}";
            return;
        }

        m = DoneRx.Match(line);
        if (m.Success)
        {
            PngCount = int.Parse(m.Groups[1].Value);
            FailCount = int.Parse(m.Groups[2].Value);
            _status.Text = $"done: {PngCount:N0} PNGs, {FailCount:N0} failed ({m.Groups[3].Value.Trim()})";
        }
    }

    private void OnExit()
    {
        if (IsDisposed) return;
        try
        {
            BeginInvoke(new Action(() =>
            {
                if (_finished) return;
                Success = _proc.ExitCode == 0;
                Finish(Success);
            }));
        }
        catch { }
    }

    private void Stop()
    {
        if (_finished) return;
        Canceled = true;
        try { if (_started && !_proc.HasExited) _proc.Kill(true); } catch { }
        Finish(false);
    }

    private void Finish(bool success)
    {
        if (_finished) return;
        _finished = true;
        Success = success;
        DialogResult = success ? DialogResult.OK : DialogResult.Abort;
        Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_finished)
        {
            Canceled = true;
            try { if (_started && !_proc.HasExited) _proc.Kill(true); } catch { }
            _finished = true;
        }
        base.OnFormClosing(e);
    }
}
