using Ttmux.Core.Config;
using Ttmux.Core.View;
using Ttmux.ViewWindow;

namespace Ttmux;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        if (ViewLaunchOptions.IsViewMode(args))
        {
            RunView(args);
            return;
        }

        var paths = AppPaths.Default();
        var settings = JsonStore.Load<AppSettings>(paths.SettingsFile);
        settings.Normalize();
        if (string.IsNullOrEmpty(settings.TeraTermPath))
        {
            settings.TeraTermPath = AppSettings.TeraTermPathCandidates(
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles))
                .FirstOrDefault(File.Exists) ?? "";
        }

        Application.Run(new MainForm(paths, settings));
    }

    /// <summary>view ウィンドウとして動く(ttmux --view)。</summary>
    private static void RunView(string[] args)
    {
        if (!ViewLaunchOptions.TryParse(args, out var options, out var error))
        {
            MessageBox.Show(error, "ttmux view", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        string? token = null;
        if (options.TokenFromStdin)
        {
            try { token = Console.In.ReadLine()?.Trim(); }
            catch (IOException) { }
        }
        var host = options.Host;
        var port = options.Port;
        if (!options.HasTarget || string.IsNullOrEmpty(token))
        {
            using var dlg = new ViewConnectForm(host, port, token);
            if (dlg.ShowDialog() != DialogResult.OK) return;
            host = dlg.Host;
            port = dlg.Port;
            token = dlg.Token;
        }
        Application.Run(new ViewForm(host!, port!.Value, token!));
    }
}
