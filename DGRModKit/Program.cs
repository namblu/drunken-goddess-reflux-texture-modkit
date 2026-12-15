namespace DGRModKit;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        try
        {
            ApplicationConfiguration.Initialize();
            try { Application.SetColorMode(SystemColorMode.Dark); } catch { }

            if (args.Any(a => a.Equals("--options", StringComparison.OrdinalIgnoreCase)))
            {
                using var dlg = new OptionsForm(Settings.Load());
                Application.Run(dlg);
                return;
            }

            var texIdx = Array.FindIndex(args, a => a.Equals("--export-textures", StringComparison.OrdinalIgnoreCase));
            if (texIdx >= 0 && texIdx + 1 < args.Length)
            {
                var cfg = Settings.Load();
                using var dlg = new TextureExportForm(cfg.ToolExe, cfg.PaksDir, Path.GetFullPath(args[texIdx + 1]), cfg.TexconvExe, cfg.UsmapPath);
                Application.Run(dlg);
                return;
            }

            Application.Run(new MainForm());
        }
        catch (Exception ex)
        {
            try
            {
                var f = Path.Combine(Path.GetTempPath(), "DGRModKit_error.txt");
                File.WriteAllText(f, DateTime.Now + "\n" + ex);
                MessageBox.Show("DGR ModKit crashed:\n\n" + ex.Message + "\n\nDetails: " + f, "DGR ModKit");
            }
            catch { }
        }
    }
}
