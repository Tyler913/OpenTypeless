namespace TypelessCore.Tests;

/// <summary>The text roles' faces and weights by UI language (WO-25): one weight per heading in Chinese, Japanese and Korean.</summary>
public class UiFontsTests
{
    private static readonly UiFontRole[] Headings = [UiFontRole.Display, UiFontRole.Title, UiFontRole.Title2, UiFontRole.Headline];
    private static readonly UiFontRole[] Texts = [UiFontRole.Body, UiFontRole.Caption, UiFontRole.Reading];

    [Theory]
    [InlineData(AppLanguage.Zh, "Microsoft YaHei UI")]
    [InlineData(AppLanguage.Ja, "Yu Gothic UI")]
    [InlineData(AppLanguage.Ko, "Malgun Gothic")]
    public void CjkRolesNameTheLanguagesFaceAfterSegoe(AppLanguage language, string cjk)
    {
        Assert.Equal(new UiFont("Segoe UI Variable Display, " + cjk, UiFontWeight.Bold), UiFonts.For(language, UiFontRole.Display));
        Assert.Equal(new UiFont("Segoe UI Variable Display, " + cjk, UiFontWeight.Bold), UiFonts.For(language, UiFontRole.Title));
        Assert.Equal(new UiFont("Segoe UI Variable Text, " + cjk, UiFontWeight.Bold), UiFonts.For(language, UiFontRole.Title2));
        Assert.Equal(new UiFont("Segoe UI Variable Text, " + cjk, UiFontWeight.Bold), UiFonts.For(language, UiFontRole.Headline));
        Assert.Equal(new UiFont("Segoe UI Variable Text, " + cjk, UiFontWeight.Normal), UiFonts.For(language, UiFontRole.Body));
        Assert.Equal(new UiFont("Segoe UI Variable Text, " + cjk, UiFontWeight.Normal), UiFonts.For(language, UiFontRole.Caption));
        Assert.Equal(new UiFont("Segoe UI Variable Text, " + cjk, UiFontWeight.Normal), UiFonts.For(language, UiFontRole.Reading));
        Assert.Equal("Segoe UI Variable Text, " + cjk, UiFonts.ControlFamily(language));
    }

    [Theory]
    [InlineData(AppLanguage.En)]
    [InlineData(AppLanguage.De)]
    [InlineData(AppLanguage.Fr)]
    [InlineData(AppLanguage.Ru)]
    [InlineData(AppLanguage.System)]
    public void LatinRolesAreAsBefore(AppLanguage language)
    {
        Assert.Equal(new UiFont("Segoe UI Variable Display", UiFontWeight.SemiBold), UiFonts.For(language, UiFontRole.Display));
        Assert.Equal(new UiFont("Segoe UI Variable Display", UiFontWeight.SemiBold), UiFonts.For(language, UiFontRole.Title));
        Assert.Equal(new UiFont(null, UiFontWeight.SemiBold), UiFonts.For(language, UiFontRole.Title2));
        Assert.Equal(new UiFont(null, UiFontWeight.SemiBold), UiFonts.For(language, UiFontRole.Headline));
        Assert.Equal(new UiFont(null, UiFontWeight.Normal), UiFonts.For(language, UiFontRole.Body));
        Assert.Equal(new UiFont(null, UiFontWeight.Normal), UiFonts.For(language, UiFontRole.Caption));
        Assert.Equal(new UiFont(null, UiFontWeight.Normal), UiFonts.For(language, UiFontRole.Reading));
        Assert.Null(UiFonts.ControlFamily(language));
    }

    [Fact]
    public void NoCjkHeadingIsSemiBold()
    {
        // Microsoft YaHei UI, Yu Gothic UI and Malgun Gothic all have Bold; YaHei UI and Malgun Gothic have no SemiBold.
        foreach (var language in new[] { AppLanguage.Zh, AppLanguage.Ja, AppLanguage.Ko })
        {
            foreach (var role in Headings) Assert.Equal(UiFontWeight.Bold, UiFonts.For(language, role).Weight);
            foreach (var role in Texts) Assert.Equal(UiFontWeight.Normal, UiFonts.For(language, role).Weight);
        }
    }

    [Fact]
    public void EveryLanguageAndRoleStartsWithASegoeFace()
    {
        // Latin text keeps its look: the CJK face only takes the characters Segoe UI has no glyph for.
        foreach (var language in Localization.Supported)
        {
            foreach (var role in Enum.GetValues<UiFontRole>())
            {
                var family = UiFonts.For(language, role).Family;
                if (family is null) continue;
                var segoe = role is UiFontRole.Display or UiFontRole.Title ? UiFonts.DisplayFace : UiFonts.TextFace;
                Assert.StartsWith(segoe, family);
            }
        }
    }
}
