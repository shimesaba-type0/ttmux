using System.Text.Json;
using Ttmux.Core.Config;
using Ttmux.Core.Hosts;

namespace Ttmux.Core.Security;

/// <summary>暗号化した hosts.json を、鍵がなくて読めない。</summary>
public sealed class HostsLockedException : Exception
{
    public HostsLockedException() : base("登録のファイルは暗号化されています。ロックを開いてください。") { }
}

/// <summary>hosts.json の読み書き。ロックしているときは暗号化して書く。</summary>
public static class HostsStore
{
    /// <summary>読む。暗号化してあって key が無ければ HostsLockedException。</summary>
    public static HostsFile Load(string path, LockKey? key)
    {
        if (!File.Exists(path)) return new HostsFile();
        var bytes = File.ReadAllBytes(path);
        if (AppLock.IsLockedData(bytes))
        {
            if (key == null) throw new HostsLockedException();
            bytes = AppLock.Unseal(key, bytes);
            try
            {
                return JsonSerializer.Deserialize<HostsFile>(bytes, JsonStore.Options) ?? new HostsFile();
            }
            finally
            {
                Array.Clear(bytes);
            }
        }
        return JsonStore.Load<HostsFile>(path);
    }

    /// <summary>書く。key があれば暗号化する。</summary>
    public static void Save(string path, HostsFile file, LockKey? key)
    {
        if (key == null)
        {
            JsonStore.Save(path, file);
            return;
        }
        var plain = JsonSerializer.SerializeToUtf8Bytes(file, JsonStore.Options);
        try
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var tmp = path + ".tmp";
            File.WriteAllBytes(tmp, AppLock.Seal(key, plain));
            File.Move(tmp, path, overwrite: true);
        }
        finally
        {
            Array.Clear(plain);
        }
    }

    /// <summary>暗号化してあるか。</summary>
    public static bool IsEncrypted(string path) => File.Exists(path) && AppLock.IsLockedData(File.ReadAllBytes(path));

    /// <summary>lock.json を書く。</summary>
    public static void SaveLockFile(string path, LockFile file) => JsonStore.Save(path, file);
}
