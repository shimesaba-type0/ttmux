using Ttmux.Core.Config;

namespace Ttmux;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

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
}
