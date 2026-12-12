using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ttmux.Core.Config;

namespace Ttmux.Core.Security;

/// <summary>AES-256-GCM で暗号化したもの。</summary>
public sealed class Sealed
{
    public byte[] Nonce { get; set; } = Array.Empty<byte>();
    public byte[] Tag { get; set; } = Array.Empty<byte>();
    public byte[] Cipher { get; set; } = Array.Empty<byte>();
}

/// <summary>データ鍵を開く 1 つの方法(マスターパスワードか Windows Hello)。</summary>
public sealed class LockSlot
{
    public const string PasswordKind = "password";
    public const string HelloKind = "hello";

    /// <summary>"password" か "hello"。</summary>
    public string Kind { get; set; } = "";

    /// <summary>password は "PBKDF2-SHA256"、hello は "HKDF-SHA256"。</summary>
    public string Kdf { get; set; } = "";

    /// <summary>PBKDF2 の回数。hello は 0。</summary>
    public int Iterations { get; set; }

    public byte[] Salt { get; set; } = Array.Empty<byte>();

    /// <summary>データ鍵を、この方法で作った鍵で包んだもの。</summary>
    public Sealed Key { get; set; } = new();
}

/// <summary>ロックの設定(lock.json)。これがあれば、起動したときにロックする。</summary>
public sealed class LockFile
{
    public const string FormatName = "ttmux-lock";

    public string Format { get; set; } = FormatName;
    public int Version { get; set; } = 1;
    public List<LockSlot> Slots { get; set; } = new();

    public bool HasPassword => Slots.Any(s => s.Kind == LockSlot.PasswordKind);
    public bool HasHello => Slots.Any(s => s.Kind == LockSlot.HelloKind);
}

/// <summary>暗号化した hosts.json の中身。</summary>
public sealed class LockedData
{
    public const string FormatName = "ttmux-hosts-locked";

    public string Format { get; set; } = FormatName;
    public int Version { get; set; } = 1;
    public Sealed Data { get; set; } = new();
}

/// <summary>開いている間だけメモリに置くデータ鍵と、その開け方。閉じるとき(ロックするとき)に消す。</summary>
public sealed class LockKey : IDisposable
{
    private readonly byte[] _key;

    internal LockKey(byte[] key, LockFile file)
    {
        _key = key;
        File = file;
    }

    /// <summary>lock.json に書く中身。</summary>
    public LockFile File { get; }

    internal byte[] Key => _key;

    public void Dispose() => CryptographicOperations.ZeroMemory(_key);
}

/// <summary>開けなかった(パスワードが違う、Hello の鍵が変わった、ファイルが壊れている)。</summary>
public sealed class UnlockException : Exception
{
    public UnlockException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>
/// Windows Hello で、決まったデータに署名する。同じ鍵・同じデータなら同じ署名が返る(RSA PKCS#1 v1.5)。
/// 本物は画面側(KeyCredentialManager)。テストでは偽物に差し替える。
/// </summary>
public interface IHelloSigner
{
    /// <summary>この PC で Windows Hello が使えるか。</summary>
    Task<bool> IsAvailableAsync();

    /// <summary>署名する。Hello の確認が出る。create なら、鍵がまだ無いときに作る(作るときにも確認が出る)。</summary>
    /// <exception cref="UnlockException">取り消した、鍵が無い、Hello が使えない。</exception>
    Task<byte[]> SignAsync(byte[] data, bool create);

    /// <summary>この PC の鍵を消す(ロックを外すとき)。</summary>
    Task DeleteAsync();
}

/// <summary>起動時のロックの鍵と、hosts.json の暗号化。</summary>
public static class AppLock
{
    public const int PasswordIterations = 600_000;
    public const int MinPasswordLength = 8;

    private const string PasswordKdf = "PBKDF2-SHA256";
    private const string HelloKdf = "HKDF-SHA256";
    private static readonly byte[] HelloChallengePrefix = Encoding.ASCII.GetBytes("ttmux/lock/hello-challenge/v1");
    private static readonly byte[] HelloKdfInfo = Encoding.ASCII.GetBytes("ttmux/lock/hello-key/v1");
    private static readonly byte[] SlotAad = Encoding.ASCII.GetBytes("ttmux/lock/slot/v1");
    private static readonly byte[] DataAad = Encoding.ASCII.GetBytes("ttmux/hosts/v1");

    /// <summary>マスターパスワードの決まり。よければ null、だめなら理由。</summary>
    public static string? ValidatePassword(string? password)
    {
        if (string.IsNullOrEmpty(password)) return "マスターパスワードを入れてください。";
        if (password.Length < MinPasswordLength) return $"マスターパスワードは {MinPasswordLength} 文字以上にしてください。";
        return null;
    }

    /// <summary>
    /// 新しくロックの鍵を作る。password と hello の少なくとも片方がいる。
    /// current を渡すと、今のデータ鍵をそのまま使う(暗号化し直さずに開け方だけ変える)。
    /// 開け方を変えないもの(keepPassword / keepHello)は、今の包みを使い回す。
    /// </summary>
    public static async Task<LockKey> CreateAsync(string? password, IHelloSigner? hello, LockKey? current = null,
        bool keepPassword = false, bool keepHello = false, int iterations = PasswordIterations)
    {
        var oldPassword = keepPassword ? current?.File.Slots.FirstOrDefault(s => s.Kind == LockSlot.PasswordKind) : null;
        var oldHello = keepHello ? current?.File.Slots.FirstOrDefault(s => s.Kind == LockSlot.HelloKind) : null;
        if (password == null && oldPassword == null && hello == null && oldHello == null)
            throw new ArgumentException("マスターパスワードか Windows Hello のどちらかがいります。");
        if (password != null && ValidatePassword(password) is { } bad) throw new ArgumentException(bad);

        var dataKey = current != null ? (byte[])current.Key.Clone() : RandomNumberGenerator.GetBytes(32);
        try
        {
            var file = new LockFile();
            if (oldPassword != null) file.Slots.Add(oldPassword);
            else if (password != null) file.Slots.Add(PasswordSlot(password, dataKey, iterations));
            if (oldHello != null) file.Slots.Add(oldHello);
            else if (hello != null) file.Slots.Add(await HelloSlotAsync(hello, dataKey, checkTwice: !file.HasPassword).ConfigureAwait(true));
            return new LockKey(dataKey, file);
        }
        catch
        {
            CryptographicOperations.ZeroMemory(dataKey);
            throw;
        }
    }

    public static LockKey UnlockWithPassword(LockFile file, string password)
    {
        var slot = file.Slots.FirstOrDefault(s => s.Kind == LockSlot.PasswordKind)
            ?? throw new UnlockException("マスターパスワードでは開けない設定です。");
        var kek = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), slot.Salt, slot.Iterations, HashAlgorithmName.SHA256, 32);
        try
        {
            return new LockKey(Open(kek, slot.Key, SlotAad, "マスターパスワードが違います。"), file);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(kek);
        }
    }

    public static async Task<LockKey> UnlockWithHelloAsync(LockFile file, IHelloSigner hello)
    {
        var slot = file.Slots.FirstOrDefault(s => s.Kind == LockSlot.HelloKind)
            ?? throw new UnlockException("Windows Hello では開けない設定です。");
        var kek = await HelloKeyAsync(hello, slot.Salt, create: false).ConfigureAwait(true);
        try
        {
            return new LockKey(Open(kek, slot.Key, SlotAad, "この PC の Windows Hello の鍵では開けません(鍵が作り直されたか、別の PC で作った設定です)。マスターパスワードで開いてください。"), file);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(kek);
        }
    }

    /// <summary>lock.json を読む。無ければ null(ロックしない)。</summary>
    public static LockFile? LoadLockFile(string path)
    {
        if (!System.IO.File.Exists(path)) return null;
        try
        {
            var file = JsonSerializer.Deserialize<LockFile>(System.IO.File.ReadAllBytes(path), JsonStore.Options);
            if (file == null || file.Format != LockFile.FormatName || file.Slots.Count == 0 || file.Slots.Any(s => !WellFormed(s)))
                throw new UnlockException("ロックの設定(lock.json)が壊れています。");
            return file;
        }
        catch (JsonException ex)
        {
            throw new UnlockException("ロックの設定(lock.json)が壊れています。", ex);
        }
    }

    /// <summary>暗号化した hosts.json か。</summary>
    public static bool IsLockedData(byte[] bytes)
    {
        try
        {
            using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            return doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("format", out var f)
                && f.ValueKind == JsonValueKind.String
                && f.GetString() == LockedData.FormatName;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>平文を暗号化して、ファイルに書く中身(JSON)にする。</summary>
    public static byte[] Seal(LockKey key, byte[] plain) =>
        JsonSerializer.SerializeToUtf8Bytes(new LockedData { Data = Encrypt(key.Key, plain, DataAad) }, JsonStore.Options);

    /// <summary>暗号化した中身を平文に戻す。</summary>
    public static byte[] Unseal(LockKey key, byte[] bytes)
    {
        LockedData? data;
        try
        {
            data = JsonSerializer.Deserialize<LockedData>(bytes, JsonStore.Options);
        }
        catch (JsonException ex)
        {
            throw new UnlockException("暗号化した登録のファイルが壊れています。", ex);
        }
        if (data == null || data.Format != LockedData.FormatName)
            throw new UnlockException("暗号化した登録のファイルが壊れています。");
        return Open(key.Key, data.Data, DataAad, "この鍵では登録のファイルを開けません(別の鍵で暗号化されています)。");
    }

    private static LockSlot PasswordSlot(string password, byte[] dataKey, int iterations)
    {
        var slot = new LockSlot { Kind = LockSlot.PasswordKind, Kdf = PasswordKdf, Iterations = iterations, Salt = RandomNumberGenerator.GetBytes(16) };
        var kek = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), slot.Salt, iterations, HashAlgorithmName.SHA256, 32);
        try
        {
            slot.Key = Encrypt(kek, dataKey, SlotAad);
            return slot;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(kek);
        }
    }

    /// <summary>Hello の包みを作る。checkTwice なら、もう一度署名して同じ鍵になるか確かめる(Hello だけで開くとき、開けなくなるのを防ぐ)。</summary>
    private static async Task<LockSlot> HelloSlotAsync(IHelloSigner hello, byte[] dataKey, bool checkTwice)
    {
        if (!await hello.IsAvailableAsync().ConfigureAwait(true))
            throw new UnlockException("この PC では Windows Hello が使えません。Windows の設定でサインインのオプション(PIN や顔・指紋)を設定してください。");
        var slot = new LockSlot { Kind = LockSlot.HelloKind, Kdf = HelloKdf, Salt = RandomNumberGenerator.GetBytes(32) };
        var kek = await HelloKeyAsync(hello, slot.Salt, create: true).ConfigureAwait(true);
        try
        {
            if (checkTwice)
            {
                var again = await HelloKeyAsync(hello, slot.Salt, create: false).ConfigureAwait(true);
                var same = CryptographicOperations.FixedTimeEquals(kek, again);
                CryptographicOperations.ZeroMemory(again);
                if (!same) throw new UnlockException("この PC の Windows Hello では、毎回同じ鍵を作れませんでした。マスターパスワードを使ってください。");
            }
            slot.Key = Encrypt(kek, dataKey, SlotAad);
            return slot;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(kek);
        }
    }

    private static async Task<byte[]> HelloKeyAsync(IHelloSigner hello, byte[] salt, bool create)
    {
        var challenge = HelloChallengePrefix.Concat(salt).ToArray();
        var signature = await hello.SignAsync(challenge, create).ConfigureAwait(true);
        try
        {
            if (signature.Length < 32) throw new UnlockException("Windows Hello の署名が短すぎます。");
            return HKDF.DeriveKey(HashAlgorithmName.SHA256, signature, 32, salt, HelloKdfInfo);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(signature);
        }
    }

    private static bool WellFormed(LockSlot s) =>
        (s.Kind == LockSlot.PasswordKind && s.Kdf == PasswordKdf && s.Iterations > 0 || s.Kind == LockSlot.HelloKind && s.Kdf == HelloKdf)
        && s.Salt.Length >= 16 && s.Key.Nonce.Length == 12 && s.Key.Tag.Length == 16 && s.Key.Cipher.Length == 32;

    private static Sealed Encrypt(byte[] key, byte[] plain, byte[] aad)
    {
        var result = new Sealed { Nonce = RandomNumberGenerator.GetBytes(12), Tag = new byte[16], Cipher = new byte[plain.Length] };
        using var aes = new AesGcm(key, 16);
        aes.Encrypt(result.Nonce, plain, result.Cipher, result.Tag, aad);
        return result;
    }

    private static byte[] Open(byte[] key, Sealed data, byte[] aad, string wrong)
    {
        if (data.Nonce.Length != 12 || data.Tag.Length != 16) throw new UnlockException("暗号化したデータが壊れています。");
        var plain = new byte[data.Cipher.Length];
        try
        {
            using var aes = new AesGcm(key, 16);
            aes.Decrypt(data.Nonce, data.Cipher, data.Tag, plain, aad);
            return plain;
        }
        catch (CryptographicException ex)
        {
            throw new UnlockException(wrong, ex);
        }
    }
}
