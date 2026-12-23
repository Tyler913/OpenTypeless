using System.Globalization;
using System.Text;

namespace TypelessCore;

/// <summary>
/// Numbers, money and sizes written the way the app's language writes them (round 9, WO-39): "176,789" in English,
/// "176 789" in French, "176.789" in German; "1.5×" and "1,5×"; "$0.23", "0,23 $US", "0,23 $"; "90 KB", "90 Ko". The
/// separators and the currency's place are written out here per language, not taken from the system's culture data, so
/// the Windows and macOS apps write the same characters (<c>testdata/number-format-cases.json</c>, read by both apps'
/// tests). Amounts are US dollars, as the providers bill them.
/// </summary>
public sealed class LocalNumbers
{
    public AppLanguage Language { get; }

    public LocalNumbers(AppLanguage language) => Language = language;

    /// <summary>The UI language's.</summary>
    public static LocalNumbers Current => new(Localization.Resolved);

    // MARK: Separators

    /// <summary>
    /// Between groups of three digits: "," (English, Chinese, Japanese, Korean), "." (German, Spanish, Portuguese), a
    /// narrow no-break space (French) or a no-break space (Russian).
    /// </summary>
    public string GroupSeparator => Language switch
    {
        AppLanguage.De or AppLanguage.Es or AppLanguage.Pt => ".",
        AppLanguage.Fr => " ",
        AppLanguage.Ru => " ",
        _ => ",",
    };

    /// <summary>Before the fraction: "." or ",".</summary>
    public string DecimalSeparator => Language is AppLanguage.De or AppLanguage.Es or AppLanguage.Pt or AppLanguage.Fr or AppLanguage.Ru
        ? ","
        : ".";

    /// <summary>Spanish leaves a four-digit number ungrouped ("1234", but "12.345").</summary>
    private int MinimumGroupingDigits => Language == AppLanguage.Es ? 2 : 1;

    // MARK: Numbers

    /// <summary>
    /// A number written with "," between groups and "." before the fraction ("-1,234.50", "1234.5"), in this language's
    /// separators: the groups are made again from the digits, whatever grouping the text had.
    /// </summary>
    public string Number(string invariant)
    {
        var text = invariant.Replace(",", "");
        var sign = "";
        if (text.StartsWith('-'))
        {
            sign = "-";
            text = text[1..];
        }
        var dot = text.IndexOf('.');
        var integer = dot < 0 ? text : text[..dot];
        var fraction = dot < 0 ? "" : text[(dot + 1)..];
        var grouped = new StringBuilder();
        var groups = integer.Length > 3 && integer.Length >= 3 + MinimumGroupingDigits;
        for (var i = 0; i < integer.Length; i++)
        {
            if (groups && i > 0 && (integer.Length - i) % 3 == 0) grouped.Append(GroupSeparator);
            grouped.Append(integer[i]);
        }
        return sign + grouped + (fraction.Length == 0 ? "" : DecimalSeparator + fraction);
    }

    /// <summary>"12,345".</summary>
    public string Count(long value) => Number(value.ToString(CultureInfo.InvariantCulture));

    /// <summary>
    /// Fixed-point with <paramref name="digits"/> decimals, rounded half away from zero (as on macOS: 4.125 gives 4.13),
    /// then trailing zeros dropped down to <paramref name="minimumDigits"/> when given; grouped unless
    /// <paramref name="grouping"/> is false.
    /// </summary>
    public string Decimal(double value, int digits, int? minimumDigits = null, bool grouping = true)
    {
        var text = Fixed(value, digits, minimumDigits);
        return grouping ? Number(text) : text.Replace(".", DecimalSeparator);
    }

    /// <summary>One decimal and "×": "1.5×", "1,5×".</summary>
    public string Ratio(double value) => Decimal(value, 1) + "×";

    /// <summary>
    /// The invariant fixed-point text ("1234.50"), rounded half away from zero; the nudge keeps a half stored just under
    /// it (0.175 as 0.17499…) from rounding down.
    /// </summary>
    internal static string Fixed(double value, int digits, int? minimumDigits = null)
    {
        var scale = Math.Pow(10, digits);
        var rounded = Math.Sign(value) * Math.Round(Math.Abs(value) * scale + 1e-7, MidpointRounding.AwayFromZero) / scale;
        var text = rounded.ToString("F" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        var dot = text.IndexOf('.');
        if (minimumDigits is { } minimum && dot >= 0)
        {
            while (text.EndsWith('0') && text.Length - dot - 1 > minimum) text = text[..^1];
            if (text.EndsWith('.')) text = text[..^1];
        }
        return text;
    }

    // MARK: Money

    /// <summary>
    /// A number already in this language's separators with the dollar sign where this language puts it: "$1.20",
    /// "1,20 $US" (French), "1,20 $" (German, Russian), "1,20 US$" (Spanish), "US$ 1,20" (Portuguese).
    /// </summary>
    public string Currency(string localNumber) => Language switch
    {
        AppLanguage.Fr => localNumber + " $US",
        AppLanguage.De or AppLanguage.Ru => localNumber + " $",
        AppLanguage.Es => localNumber + " US$",
        AppLanguage.Pt => "US$ " + localNumber,
        _ => "$" + localNumber,
    };

    /// <summary>One dictation's cost: "$0", "&lt; $0.0001", "$0.0042", "$0.034", "$1.20", "$1,234.50".</summary>
    public string Money(double usd)
    {
        if (usd <= 0) return Currency("0");
        if (usd < 0.0001) return "< " + Currency(Number("0.0001"));
        var digits = usd < 0.01 ? 4 : usd < 1 ? 3 : 2;
        return Currency(Decimal(usd, digits));
    }

    /// <summary>An amount summed over many dictations, in cents: "$0", "&lt;$0.01", "$0.18", "$1,234.50".</summary>
    public string Spend(double usd)
    {
        if (!(usd > 0)) return Currency("0");
        if (usd < 0.005) return "<" + Currency(Number("0.01"));
        var cents = (long)Math.Round(usd * 100 + 1e-7, MidpointRounding.AwayFromZero);
        var fraction = cents % 100;
        return Currency(Number((cents / 100).ToString(CultureInfo.InvariantCulture) + "." + fraction.ToString("00", CultureInfo.InvariantCulture)));
    }

    /// <summary>
    /// A price per million tokens or per minute: "$1.50", "$15.00", "$0.006". Two decimals from ten cents up (WO-204), so
    /// prices beside each other line up; under a dollar the digits a price has past them stay ("$0.825").
    /// </summary>
    public string Rate(double usd)
    {
        // From where six decimals round to ten cents.
        var minimum = usd >= 0.0999995 ? 2 : 0;
        return Currency(usd >= 1 ? Decimal(usd, 2) : Decimal(usd, 6, minimumDigits: minimum, grouping: false));
    }

    // MARK: Sizes

    /// <summary>The units of a size, a thousand apart: "B, KB, MB…", French "o, Ko, Mo…", Russian "Б, КБ, МБ…".</summary>
    private string[] ByteUnits => Language switch
    {
        AppLanguage.Fr => ["o", "Ko", "Mo", "Go", "To"],
        AppLanguage.Ru => ["Б", "КБ", "МБ", "ГБ", "ТБ"],
        _ => ["B", "KB", "MB", "GB", "TB"],
    };

    /// <summary>
    /// A size on disk in thousands, as File Explorer and Finder count: "512 B", "90 KB", "1.2 MB" (one decimal under 10),
    /// "90 Ko".
    /// </summary>
    public string Bytes(long count)
    {
        var units = ByteUnits;
        if (count < 1000) return Count(Math.Max(0, count)) + " " + units[0];
        double value = count;
        var unit = 0;
        do
        {
            value /= 1000;
            unit++;
        } while (value >= 1000 && unit < units.Length - 1);
        return Decimal(value, value < 10 ? 1 : 0, minimumDigits: 0) + " " + units[unit];
    }
}
