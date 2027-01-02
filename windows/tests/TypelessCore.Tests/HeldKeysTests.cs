namespace TypelessCore.Tests;

/// <summary>Following the keys held from a keyboard hook's events: auto-repeats, key-ups, and key-ups that were missed.</summary>
public class HeldKeysTests
{
    private const int F9 = 0x78, Z = 0x5A;

    [Fact]
    public void AKeyDownForAKeyAlreadyDownIsAnAutoRepeat()
    {
        var keys = new HeldKeys();
        Assert.False(keys.Note(F9, down: true, 1_000)); // the press
        Assert.True(keys.Note(F9, down: true, 1_500)); // the first repeat, after the keyboard's delay
        Assert.True(keys.Note(F9, down: true, 1_533));
        Assert.True(keys.IsHeld(F9, 1_600));
        Assert.False(keys.IsHeld(Z, 1_600));

        Assert.False(keys.Note(F9, down: false, 1_700));
        Assert.False(keys.IsHeld(F9, 1_700));
        Assert.False(keys.Note(F9, down: true, 1_800)); // pressed again
    }

    [Fact]
    public void AKeyUpThatWasMissedDoesntLastForever()
    {
        var keys = new HeldKeys();
        keys.Note(Z, down: true, 10_000u);
        // No repeat and no key-up for longer than any keyboard repeats: the key-up went by unseen.
        Assert.False(keys.IsHeld(Z, 10_000u + HeldKeys.TimeoutMs));
        Assert.False(keys.Note(Z, down: true, 10_000u + HeldKeys.TimeoutMs + 100u)); // a new press, not a repeat
    }

    /// <summary>Only the last key pressed repeats: F9 held, then Z with it, and F9 is silent from then on (WO-207).</summary>
    [Fact]
    public void AKeySilencedByAnotherMayStillBeHeld()
    {
        var keys = new HeldKeys();
        keys.Note(F9, down: true, 1_000);
        keys.Note(F9, down: true, 1_500);
        keys.Note(Z, down: true, 1_600);
        keys.Note(Z, down: false, 1_700);
        Assert.False(keys.IsHeld(F9, 9_000));
        Assert.True(keys.MayBeHeld(F9, 9_000));
        keys.Note(F9, down: false, 9_100);
        Assert.False(keys.MayBeHeld(F9, 9_100));

        // A key-up missed long before another key went down: that one silenced nothing.
        keys.Note(F9, down: true, 20_000);
        keys.Note(Z, down: true, 20_000 + HeldKeys.TimeoutMs);
        Assert.False(keys.MayBeHeld(F9, 20_000 + HeldKeys.TimeoutMs));
        // A new press of a silenced key speaks for itself again.
        keys.Note(F9, down: true, 30_000);
        keys.Note(Z, down: true, 30_100);
        keys.Note(F9, down: true, 40_000);
        Assert.False(keys.MayBeHeld(F9, 40_000 + HeldKeys.TimeoutMs));
    }

    /// <summary>Found by the random keys (<see cref="HeldKeysRandomTests"/>): Z's key-up went by unseen, so its next press looks like a repeat.</summary>
    [Fact]
    public void AKeySilencedByAPressThatLooksLikeARepeatIsStillHeld()
    {
        var keys = new HeldKeys();
        keys.Note(Z, down: true, 1_000);
        keys.Note(F9, down: true, 1_100);
        keys.Note(F9, down: true, 1_600);
        keys.Note(Z, down: true, 1_700);
        Assert.False(keys.StoppedRepeating(F9, 9_000));
        Assert.True(keys.MayBeHeld(F9, 9_000));
    }

    /// <summary>Only a key that was repeating says anything by stopping.</summary>
    [Fact]
    public void AKeyThatStopsRepeatingWasLetGoOf()
    {
        var keys = new HeldKeys();
        keys.Note(F9, down: true, 1_000);
        // Never seen to repeat: a mouse's software may hold it so for minutes.
        Assert.False(keys.StoppedRepeating(F9, 60_000));
        keys.Note(F9, down: false, 60_000);

        keys.Note(F9, down: true, 70_000);
        keys.Note(F9, down: true, 70_500);
        keys.Note(F9, down: true, 70_533);
        Assert.False(keys.StoppedRepeating(F9, 70_600));
        Assert.True(keys.StoppedRepeating(F9, 70_533 + HeldKeys.TimeoutMs));
        // Its key-up, seen after all, and a new press start over.
        keys.Note(F9, down: false, 73_000);
        Assert.False(keys.StoppedRepeating(F9, 90_000));
        keys.Note(F9, down: true, 91_000);
        Assert.False(keys.StoppedRepeating(F9, 99_000));

        // Silenced by another key, it may still be held.
        keys.Note(F9, down: false, 100_000);
        keys.Note(F9, down: true, 101_000);
        keys.Note(F9, down: true, 101_500);
        keys.Note(Z, down: true, 101_600);
        Assert.False(keys.StoppedRepeating(F9, 110_000));
    }

    [Fact]
    public void TimesAreReadAcrossTheTickCountWrap()
    {
        var keys = new HeldKeys();
        keys.Note(F9, down: true, 0xFFFF_FF00);
        Assert.True(keys.Note(F9, down: true, 0x0000_0100)); // 512 ms later, after the wrap
        Assert.True(keys.IsHeld(F9, 0x0000_0200));
    }

    [Fact]
    public void AKeySeenToComeUpIsNotDownHoweverItWasHeld()
    {
        var keys = new HeldKeys();
        Assert.False(keys.WentDownLast(0x74));
        keys.Note(0x74, down: true, 0);
        // Long ago, and never repeated: a mouse's own software sends it so, and it's held all the same.
        Assert.True(keys.WentDownLast(0x74));
        keys.Note(0x74, down: false, 60_000);
        Assert.False(keys.WentDownLast(0x74));
    }
}
