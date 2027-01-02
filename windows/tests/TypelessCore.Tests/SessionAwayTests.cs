namespace TypelessCore.Tests;

/// <summary>When the user is away from a Windows session: locked, or disconnected.</summary>
public class SessionAwayTests
{
    private static SessionAway.Change[] After(params SessionAway.Event[] events)
    {
        var session = new SessionAway();
        return events.Select(what => session.Note(what)).ToArray();
    }

    [Fact]
    public void ALockedSessionIsBackOnceUnlocked()
    {
        Assert.Equal(new[] { SessionAway.Change.Away, SessionAway.Change.Back }, After(SessionAway.Event.Locked, SessionAway.Event.Unlocked));
        // Woken to its lock screen, it isn't yet.
        Assert.Equal(new[] { SessionAway.Change.Away, SessionAway.Change.None, SessionAway.Change.Back },
                     After(SessionAway.Event.Locked, SessionAway.Event.Woke, SessionAway.Event.Unlocked));
    }

    [Fact]
    public void WakingWithoutALockIsComingBack() =>
        Assert.Equal(new[] { SessionAway.Change.Back }, After(SessionAway.Event.Woke));

    [Fact]
    public void ADisconnectedSessionIsBackOnceConnected()
    {
        Assert.Equal(new[] { SessionAway.Change.Away, SessionAway.Change.None, SessionAway.Change.Back },
                     After(SessionAway.Event.Disconnected, SessionAway.Event.Woke, SessionAway.Event.Connected));
        // Moved from the PC's own screen to a remote desktop.
        Assert.Equal(new[] { SessionAway.Change.Away, SessionAway.Change.Back }, After(SessionAway.Event.Disconnected, SessionAway.Event.Connected));
    }

    [Fact]
    public void DisconnectedAndLockedItWaitsForTheUnlock()
    {
        Assert.Equal(new[] { SessionAway.Change.Away, SessionAway.Change.Away, SessionAway.Change.None, SessionAway.Change.Back },
                     After(SessionAway.Event.Disconnected, SessionAway.Event.Locked, SessionAway.Event.Connected, SessionAway.Event.Unlocked));
        Assert.Equal(new[] { SessionAway.Change.Away, SessionAway.Change.Away, SessionAway.Change.Back },
                     After(SessionAway.Event.Locked, SessionAway.Event.Disconnected, SessionAway.Event.Unlocked));
    }
}
