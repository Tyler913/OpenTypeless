namespace TypelessCore;

/// <summary>The app's text roles as <see cref="UiFonts"/> sees them (the WinUI project's <c>TextRole</c>, by the same names).</summary>
public enum UiFontRole { Display, Title, Title2, Headline, Body, Caption, Reading }

/// <summary>The weights the text roles use.</summary>
public enum UiFontWeight { Normal, SemiBold, Bold }

/// <summary>
/// A role's face and weight. <see cref="Family"/> is a XAML font family, its fallbacks after commas; null leaves the
/// text block's own (WinUI's default UI face).
/// </summary>
public readonly record struct UiFont(string? Family, UiFontWeight Weight);

/// <summary>
/// The faces and weights of the text roles on Windows, by UI language (DESIGN.md §UI, Localization). Segoe UI Variable
/// has no Han, kana or Hangul, so in Chinese, Japanese and Korean every role names the face Windows itself uses for that
/// language after the Segoe face: otherwise each character falls back on its own, and neighbouring characters land on
/// different faces or weights. Those faces have no SemiBold (Microsoft YaHei UI has Light, Regular and Bold), so the
/// heading roles are Bold there. Latin languages are as before: SemiBold headings, and only Display and Title name a
/// face. macOS needs none of this: its system font falls back to PingFang, Hiragino or Apple SD Gothic Neo, which
/// have every weight.
/// </summary>
public static class UiFonts
{
    /// <summary>The face of Display and Title.</summary>
    public const string DisplayFace = "Segoe UI Variable Display";
    /// <summary>The face of the other roles, and of the controls.</summary>
    public const string TextFace = "Segoe UI Variable Text";

    /// <summary>The face Windows uses for the language's UI text, or null for a language Segoe UI covers.</summary>
    public static string? CjkFace(AppLanguage language) => language switch
    {
        AppLanguage.Zh => "Microsoft YaHei UI",
        AppLanguage.Ja => "Yu Gothic UI",
        AppLanguage.Ko => "Malgun Gothic",
        _ => null,
    };

    /// <summary>Whether a role is a heading (drawn heavier than the text under it).</summary>
    public static bool IsHeading(UiFontRole role) =>
        role is UiFontRole.Display or UiFontRole.Title or UiFontRole.Title2 or UiFontRole.Headline;

    /// <summary>The face and weight of <paramref name="role"/> in <paramref name="language"/>.</summary>
    public static UiFont For(AppLanguage language, UiFontRole role)
    {
        var cjk = CjkFace(language);
        var segoe = role is UiFontRole.Display or UiFontRole.Title ? DisplayFace : TextFace;
        string? family = cjk is not null ? $"{segoe}, {cjk}" : segoe == DisplayFace ? DisplayFace : null;
        var weight = !IsHeading(role) ? UiFontWeight.Normal : cjk is not null ? UiFontWeight.Bold : UiFontWeight.SemiBold;
        return new UiFont(family, weight);
    }

    /// <summary>
    /// The controls' face (WinUI's <c>ContentControlThemeFontFamily</c>) in <paramref name="language"/>, or null to keep
    /// WinUI's own.
    /// </summary>
    public static string? ControlFamily(AppLanguage language) =>
        CjkFace(language) is { } cjk ? $"{TextFace}, {cjk}" : null;
}
