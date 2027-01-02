namespace TypelessCore;

/// <summary>
/// Which microphone to open when the chosen one isn't connected: the newest of those chosen by hand before that is, rather
/// than the default input, which is often the AirPods nobody meant to dictate into. Only for someone who chose one:
/// "System default" stays just that.
/// </summary>
public static class MicrophoneChoice
{
    /// <summary>How many choices are remembered.</summary>
    public const int Remembered = 5;

    /// <summary>
    /// <paramref name="recent"/> (newest first) with <paramref name="id"/> chosen now; "" (the default input) is no
    /// microphone and changes nothing.
    /// </summary>
    public static IReadOnlyList<string> Remembering(string id, IReadOnlyList<string> recent) =>
        id.Length == 0 ? recent : recent.Where(other => other != id).Prepend(id).Take(Remembered).ToList();

    /// <summary>The microphone to open; null for the default input.</summary>
    public static string? Pick(string? chosen, IReadOnlyList<string> recent, Func<string, bool> isConnected) =>
        string.IsNullOrEmpty(chosen) ? null : recent.Where(other => other != chosen).Prepend(chosen).FirstOrDefault(isConnected);
}
