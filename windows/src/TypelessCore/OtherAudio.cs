namespace TypelessCore;

/// <summary>
/// What happens to other apps' sound while recording (General › While recording › Other audio, WO-61): it plays on, is
/// lowered, the speakers are muted, or what's playing is paused and then resumed. Every choice is undone when the
/// recording stops, however it stops.
/// </summary>
public enum OtherAudio
{
    KeepPlaying,
    Lower,
    Mute,
    /// <summary>Windows only: macOS gives other apps no public way to see what's playing.</summary>
    Pause,
}

public static class OtherAudios
{
    /// <summary>The share of the volume that's left when lowered.</summary>
    public const float LoweredVolume = 0.3f;

    /// <summary>The choices a platform offers, in menu order.</summary>
    public static OtherAudio[] Choices(bool canPause) => canPause
        ? [OtherAudio.KeepPlaying, OtherAudio.Lower, OtherAudio.Mute, OtherAudio.Pause]
        : [OtherAudio.KeepPlaying, OtherAudio.Lower, OtherAudio.Mute];

    /// <summary>The name it's saved by, the same as the macOS app's.</summary>
    public static string Id(this OtherAudio choice) => choice switch
    {
        OtherAudio.Lower => "lower",
        OtherAudio.Mute => "mute",
        OtherAudio.Pause => "pause",
        _ => "keep",
    };

    /// <summary>The choice saved as <paramref name="id"/>; null for none, or for one this version doesn't know.</summary>
    public static OtherAudio? From(string? id) => id switch
    {
        "keep" => OtherAudio.KeepPlaying,
        "lower" => OtherAudio.Lower,
        "mute" => OtherAudio.Mute,
        "pause" => OtherAudio.Pause,
        _ => null,
    };

    /// <summary>
    /// The choice saved as the old on/off switch (<c>muteWhileRecording</c>, which older versions read and write) and the
    /// choice next to it (<c>otherAudio</c>, only this version's). The switch decides whether: off is KeepPlaying; on is
    /// the choice, or Mute (what the switch always meant) when there is none, it's one this version doesn't know or it
    /// says keep playing (an older version turned the switch on). So a setting from before the menu becomes Mute.
    /// </summary>
    public static OtherAudio Stored(bool muteSwitch, string? choice)
    {
        if (!muteSwitch) return OtherAudio.KeepPlaying;
        return From(choice) is { } known && known != OtherAudio.KeepPlaying ? known : OtherAudio.Mute;
    }

    /// <summary>The old switch's value for this choice, so an older version still silences the sound in some way.</summary>
    public static bool MuteSwitch(this OtherAudio choice) => choice != OtherAudio.KeepPlaying;

    /// <summary>What's done on a platform: Pause, read where it can't be done (a Mac's settings file), mutes instead.</summary>
    public static OtherAudio Available(this OtherAudio choice, bool canPause) =>
        choice == OtherAudio.Pause && !canPause ? OtherAudio.Mute : choice;

    /// <summary>The volume to lower <paramref name="volume"/> (0…1) to.</summary>
    public static float Lowered(float volume) => Math.Clamp(volume, 0f, 1f) * LoweredVolume;

    /// <summary>
    /// Whether the volume is still the one it was lowered to, so restoring it won't undo a change the speaker made
    /// meanwhile (the volume keys pressed while recording). <paramref name="lowered"/> is what the output read back
    /// after lowering, so the tolerance only covers float rounding: one volume-key step is 0.02.
    /// </summary>
    public static bool IsStillLowered(float current, float lowered) => Math.Abs(current - lowered) < 0.005f;

    /// <summary>Its name in the menu.</summary>
    public static string Title(this OtherAudio choice) => choice switch
    {
        OtherAudio.Lower => L("调低音量", "Lower volume"),
        OtherAudio.Mute => L("静音", "Mute"),
        OtherAudio.Pause => L("暂停", "Pause"),
        _ => L("继续播放", "Keep playing"),
    };

    /// <summary>
    /// The line under the row while it's chosen (WO-184): what its name leaves out, how far it's lowered and what's
    /// paused; null for the choices whose name says it all.
    /// </summary>
    public static string? Line(this OtherAudio choice) => choice switch
    {
        OtherAudio.Lower => L("说话时降到 30%", "To 30% while you speak"),
        OtherAudio.Pause => L("音量弹出框里的应用", "Apps in the volume flyout"),
        _ => null,
    };
}
