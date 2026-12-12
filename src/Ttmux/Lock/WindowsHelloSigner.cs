using System.Runtime.InteropServices;
using Ttmux.Core.Security;
using Windows.Security.Credentials;
using Windows.Security.Cryptography;

namespace Ttmux.Lock;

/// <summary>
/// Windows Hello(KeyCredentialManager)で署名する。秘密鍵は TPM の中に作られ、外には出ない。
/// 署名のたびに Hello の確認(顔・指紋・PIN)が出る。
/// </summary>
internal sealed class WindowsHelloSigner : IHelloSigner
{
    /// <summary>起動時のロックの鍵の名前。ユーザーごと・PC ごとに 1 つ。</summary>
    public const string KeyName = "ttmux-lock-v1";

    public async Task<bool> IsAvailableAsync()
    {
        try
        {
            return await KeyCredentialManager.IsSupportedAsync();
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException)
        {
            return false;
        }
    }

    public async Task<byte[]> SignAsync(byte[] data, bool create)
    {
        KeyCredential credential;
        try
        {
            var open = await KeyCredentialManager.OpenAsync(KeyName);
            if (open.Status == KeyCredentialStatus.NotFound && create)
            {
                using var _ = HelloDialogFocus.Start();
                var created = await KeyCredentialManager.RequestCreateAsync(KeyName, KeyCredentialCreationOption.FailIfExists);
                ThrowIfFailed(created.Status, "Windows Hello の鍵を作れませんでした");
                credential = created.Credential;
            }
            else
            {
                ThrowIfFailed(open.Status, "Windows Hello の鍵を開けませんでした");
                credential = open.Credential;
            }

            using var focus = HelloDialogFocus.Start();
            var signed = await credential.RequestSignAsync(CryptographicBuffer.CreateFromByteArray(data));
            ThrowIfFailed(signed.Status, "Windows Hello の確認ができませんでした");
            CryptographicBuffer.CopyToByteArray(signed.Result, out var signature);
            return signature;
        }
        catch (COMException ex)
        {
            throw new UnlockException($"Windows Hello を使えませんでした: {ex.Message}", ex);
        }
    }

    public async Task DeleteAsync()
    {
        try
        {
            await KeyCredentialManager.DeleteAsync(KeyName);
        }
        catch (Exception ex) when (ex is COMException or FileNotFoundException)
        {
            // もともと鍵がなければ何もしない
        }
    }

    private static void ThrowIfFailed(KeyCredentialStatus status, string what)
    {
        switch (status)
        {
            case KeyCredentialStatus.Success:
                return;
            case KeyCredentialStatus.UserCanceled:
            case KeyCredentialStatus.UserPrefersPassword:
                throw new UnlockException("Windows Hello の確認を取り消しました。");
            case KeyCredentialStatus.NotFound:
                throw new UnlockException("この PC に Windows Hello の鍵がありません。マスターパスワードで開いてください。");
            case KeyCredentialStatus.SecurityDeviceLocked:
                throw new UnlockException($"{what}: セキュリティデバイス(TPM)がロックされています。しばらく待ってからやり直してください。");
            default:
                throw new UnlockException($"{what}({status})。");
        }
    }
}

/// <summary>
/// デスクトップアプリから Windows Hello を呼ぶと、確認の画面がほかの窓の後ろに出ることがある。
/// しばらく確認の画面を探し、見つかったら前に出す。
/// </summary>
internal sealed class HelloDialogFocus : IDisposable
{
    private const string DialogClassName = "Credential Dialog Xaml Host";
    private readonly CancellationTokenSource _cts = new();

    private HelloDialogFocus() => _ = Task.Run(() => PollAsync(_cts.Token));

    public static HelloDialogFocus Start() => new();

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }

    private static async Task PollAsync(CancellationToken token)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!token.IsCancellationRequested && DateTime.UtcNow < deadline)
        {
            var hwnd = FindWindowW(DialogClassName, null);
            if (hwnd != IntPtr.Zero)
            {
                SetForegroundWindow(hwnd);
                return;
            }
            try
            {
                await Task.Delay(100, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern IntPtr FindWindowW(string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}
