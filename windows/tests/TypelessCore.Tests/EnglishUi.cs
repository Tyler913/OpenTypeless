using System.Globalization;

namespace TypelessCore.Tests;

/// <summary>
/// For test classes whose cases are English figures: money, counts and sizes follow the app's language (round 9,
/// <see cref="LocalNumbers"/>), which follows the system's while the app's own is unset, and the pipeline also runs
/// these tests under de-DE, zh-CN and tr-TR. The UI culture is English for each test and put back after it.
/// </summary>
public abstract class EnglishUi : IDisposable
{
    private readonly CultureInfo _ui = CultureInfo.CurrentUICulture;

    protected EnglishUi() => CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");

    public void Dispose()
    {
        CultureInfo.CurrentUICulture = _ui;
        GC.SuppressFinalize(this);
    }
}
