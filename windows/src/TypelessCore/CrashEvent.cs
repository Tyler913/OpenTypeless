using System.Globalization;
using System.Xml.Linq;

namespace TypelessCore;

/// <summary>
/// The little of a crash's entry in Windows' event log (Application Error, event 1000) that the copied diagnostics carry:
/// what stopped the app and in which module. A native crash (WinUI's 0xC000027B, say) leaves no other trace: no exception
/// reaches the app's own handlers. Everything in it is optional; an entry that gives nothing gives null. Paths are left out,
/// and so is the name of a module that's neither this app's nor Windows', which would be another app's. What macOS takes
/// from its crash report is in <c>CrashReport.swift</c>.
/// </summary>
public static class CrashEvent
{
    /// <summary>The event's values in order, as older versions of Windows give them, without names.</summary>
    private static readonly string[] Names =
    [
        "AppName", "AppVersion", "AppTimeStamp", "ModuleName", "ModuleVersion", "ModuleTimeStamp", "ExceptionCode",
        "FaultingOffset", "ProcessId", "ProcessCreationTime", "AppPath", "ModulePath",
    ];

    /// <param name="xml">The event as <c>EvtRender</c> writes it.</param>
    /// <param name="process">This app's file name: another's event is none.</param>
    public static Diagnostics.Crash? Parse(string xml, string process)
    {
        XElement root;
        try
        {
            root = XElement.Parse(xml);
        }
        catch (System.Xml.XmlException)
        {
            return null;
        }
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var place = 0;
        foreach (var data in root.Descendants().Where(element => element.Name.LocalName == "Data"))
        {
            var name = (string?)data.Attribute("Name") ?? (place < Names.Length ? Names[place] : null);
            if (name != null) values.TryAdd(name, data.Value.Trim());
            place++;
        }
        if (!string.Equals(values.GetValueOrDefault("AppName"), process, StringComparison.OrdinalIgnoreCase)) return null;

        var exception = Hex(values.GetValueOrDefault("ExceptionCode"));
        var frame = Module(values, process);
        if (exception == null && frame == null) return null;
        return new Diagnostics.Crash
        {
            EpochMilliseconds = Created(root),
            Version = Number(values.GetValueOrDefault("AppVersion")),
            Exception = exception,
            Stack = "module",
            Frames = frame == null ? Array.Empty<string>() : new[] { frame },
        };
    }

    /// <summary><c>Microsoft.UI.Xaml.dll 3.1.8.0 +0x398c12</c>.</summary>
    private static string? Module(Dictionary<string, string> values, string process)
    {
        if (values.GetValueOrDefault("ModuleName") is not { Length: > 0 } name) return null;
        var offset = Hex(values.GetValueOrDefault("FaultingOffset")) is { } at ? " +" + at : "";
        if (!IsKnown(name, values.GetValueOrDefault("ModulePath") ?? "", values.GetValueOrDefault("AppPath") ?? "", process)) return "another module" + offset;
        return name + (Number(values.GetValueOrDefault("ModuleVersion")) is { } version ? " " + version : "") + offset;
    }

    /// <summary>In this app's folder or Windows' own. An input method's (<c>.ime</c>) is somebody else's wherever it is.</summary>
    private static bool IsKnown(string name, string path, string appPath, string process)
    {
        if (string.Equals(name, process, StringComparison.OrdinalIgnoreCase)) return true;
        if (!name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) return false;
        var folder = appPath[..(appPath.LastIndexOf('\\') + 1)];
        if (folder.Length > 0 && path.StartsWith(folder, StringComparison.OrdinalIgnoreCase)) return true;
        return path.Length > 2 && path[1..].StartsWith(@":\Windows\", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>To the second: how many digits follow depends on the version of Windows.</summary>
    private static long? Created(XElement root)
    {
        var text = (string?)root.Descendants().FirstOrDefault(element => element.Name.LocalName == "TimeCreated")?.Attribute("SystemTime");
        if (text is not { Length: >= 19 }) return null;
        return DateTimeOffset.TryParseExact(text[..19], "yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at)
            ? at.ToUnixTimeMilliseconds()
            : null;
    }

    private static string? Hex(string? text)
    {
        if (text == null) return null;
        var digits = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text[2..] : text;
        return ulong.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value)
            ? "0x" + value.ToString("x", CultureInfo.InvariantCulture)
            : null;
    }

    private static string? Number(string? text) =>
        text is { Length: > 0 and <= 40 } && text.All(c => char.IsAsciiDigit(c) || c == '.') ? text : null;
}
