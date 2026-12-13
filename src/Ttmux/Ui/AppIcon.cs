namespace Ttmux.Ui;

/// <summary>ttmux のアイコン。exe に埋め込んだ ttmux.ico を、タスクバーに出る画面のタイトルバー用に読む。</summary>
internal static class AppIcon
{
    private static Icon? _icon;

    /// <summary>読めなければ null(既定のアイコンのままにする)。</summary>
    public static Icon? Current => _icon ??= Load();

    private static Icon? Load()
    {
        try
        {
            using var stream = typeof(AppIcon).Assembly.GetManifestResourceStream("Ttmux.Assets.ttmux.ico");
            return stream is null ? null : new Icon(stream);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>フォームにアイコンを付ける。読めないときは何もしない。</summary>
    public static void ApplyTo(Form form)
    {
        if (Current is { } icon) form.Icon = icon;
    }
}
