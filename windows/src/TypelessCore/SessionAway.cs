namespace TypelessCore;

/// <summary>
/// Whether the user is at this Windows session, from what Windows tells of it. Away when its screen is locked, and when it's
/// disconnected: another user switched to, or the remote desktop window closed, which may come with no lock at all. Back once
/// it's neither. What happens then is <see cref="DictationSession.Locked"/> and <see cref="DictationSession.Unlocked"/>:
/// a recording doesn't go on in a session nobody is at. Windows only. UI thread only.
/// </summary>
public sealed class SessionAway
{
    public enum Event { Locked, Unlocked, Disconnected, Connected, Woke }

    public enum Change
    {
        None,
        /// <summary>The user has left the session. Told again for a second reason: nothing is lost by stopping twice.</summary>
        Away,
        Back,
    }

    private bool _locked;
    private bool _disconnected;

    public Change Note(Event what)
    {
        switch (what)
        {
            case Event.Locked:
                _locked = true;
                return Change.Away;
            case Event.Disconnected:
                _disconnected = true;
                return Change.Away;
            case Event.Unlocked:
                // Only someone connected can unlock it.
                _locked = false;
                _disconnected = false;
                return Change.Back;
            case Event.Connected:
                // At the lock screen still, usually: then the unlock is what counts.
                _disconnected = false;
                break;
        }
        // Waking without the sign-in screen (it isn't required after sleep) brings no unlock: the wake is the unlock.
        return _locked || _disconnected ? Change.None : Change.Back;
    }
}
