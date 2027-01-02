namespace TypelessCore;

/// <summary>
/// The longest recording (General › Maximum recording), at whose end it stops and is transcribed as if the speaker had
/// stopped it. They're told a little before, or a long dictation ends in the middle of a sentence. The same as the macOS
/// RecordingLimit; checked against testdata/recording-limit-cases.json.
/// </summary>
public static class RecordingLimit
{
    /// <summary>How long before the end the capsule says so, in seconds.</summary>
    public const double Warning = 60;
    /// <summary>And for how long.</summary>
    public const double ShownFor = 10;

    /// <summary>The longest recording for the setting's <paramref name="minutes"/>, in seconds.</summary>
    public static double Seconds(int minutes) => Math.Max(1, minutes) * 60.0;

    /// <summary>When in the recording the capsule says that it ends soon; null when that would be as it starts.</summary>
    public static double? WarnsAt(int minutes)
    {
        var limit = Seconds(minutes);
        return limit > Warning ? limit - Warning : null;
    }
}
