namespace Ttmux.Core.Config;

/// <summary>ttmux が使うファイルの場所。既定は %APPDATA%\ttmux。</summary>
public sealed class AppPaths
{
    public AppPaths(string configDir) => ConfigDir = configDir;

    public static AppPaths Default() => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ttmux"));

    public string ConfigDir { get; }
    public string SettingsFile => Path.Combine(ConfigDir, "settings.json");
    public string HostsFile => Path.Combine(ConfigDir, "hosts.json");
    public string LockFile => Path.Combine(ConfigDir, "lock.json");
    public string MemoDir => Path.Combine(ConfigDir, "memo");
    public string WorkspaceDir => Path.Combine(ConfigDir, "workspaces");
    public string TempDir => Path.Combine(ConfigDir, "tmp");
}
