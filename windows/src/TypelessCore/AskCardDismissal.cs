namespace TypelessCore;

/// <summary>
/// When the Ask card goes on its own, and whether Esc is kept from the app in front meanwhile (WO-80). While the card
/// shows, Esc closes it and is swallowed, so a dialog or vim behind it doesn't get that Esc too. But a card that is read
/// and left alone mustn't keep every later Esc from every app: the user has clearly moved on once they type a key into
/// another app, or click outside the card, from <see cref="Grace"/> after the answer was complete (a key already on its
/// way when the answer landed doesn't count). That key or click goes where it was going; nothing but Esc is ever
/// swallowed. With no input at all, the card goes <see cref="IdleLifetime"/> after the answer (or after the last click
/// inside it). A click inside the card keeps it. The answer stays in History either way. The app feeds it the low-level
/// hooks' keys and clicks (observed only), a timer's ticks and wheel turns over the card (<see cref="Activity"/>), and closes the card quietly when an input says
/// <see cref="Outcome.Close"/>. Times are seconds on any one clock. The same as the macOS app's, with shared cases in
/// <c>testdata/ask-dismiss-cases.json</c>. Not thread-safe: the UI thread's.
/// </summary>
public sealed class AskCardDismissal
{
    /// <summary>After the answer is complete, how long keys and clicks elsewhere are let be before they close the card.</summary>
    public const double Grace = 1;
    /// <summary>How long a card with no input at all stays, from its answer or the last click inside it.</summary>
    public const double IdleLifetime = 120;

    public enum Phase
    {
        Hidden,
        /// <summary>The answer is on its way: only Esc does anything (it cancels the question, and the card goes).</summary>
        Answering,
        /// <summary>The whole answer is in, with its buttons.</summary>
        Answered,
    }

    /// <summary>What an input did: <paramref name="Close"/>, the card goes now; <paramref name="Swallowed"/>, the input is
    /// kept from the app it was going to (only ever an Esc).</summary>
    public readonly record struct Outcome(bool Close, bool Swallowed)
    {
        public static Outcome Stays => new(false, false);
    }

    public Phase Current { get; private set; } = Phase.Hidden;
    /// <summary>When the answer was complete.</summary>
    private double _answeredAt;
    /// <summary>When the answer was complete, or the mouse last went down inside the card since: the idle clock's start.</summary>
    private double _activeAt;

    public bool IsShown => Current != Phase.Hidden;

    /// <summary>Whether an Esc now is kept from the app in front: while the card shows, and never once it's gone.</summary>
    public bool SwallowsEscape => IsShown;

    /// <summary>When a <see cref="Tick"/> closes the card, with no input till then; null while there's no whole answer.</summary>
    public double? Deadline => Current == Phase.Answered ? _activeAt + IdleLifetime : null;

    /// <summary>The card shows for a new question, waiting for its answer.</summary>
    public void Begin() => Current = Phase.Answering;

    /// <summary>The whole answer is in, at <paramref name="time"/>.</summary>
    public void AnswerComplete(double time)
    {
        if (!IsShown) return;
        Current = Phase.Answered;
        _answeredAt = time;
        _activeAt = time;
    }

    /// <summary>
    /// A key went down in another app at <paramref name="time"/> (or reached the hook, for Esc).
    /// <paramref name="isEscape"/>: Esc; <paramref name="isAskKey"/>: one of the Ask shortcut's own keys, which never
    /// closes the card.
    /// </summary>
    public Outcome KeyElsewhere(double time, bool isEscape, bool isAskKey)
    {
        if (!IsShown) return Outcome.Stays;
        if (isEscape)
        {
            Current = Phase.Hidden;
            return new Outcome(true, true);
        }
        if (Current != Phase.Answered || isAskKey || time < _answeredAt + Grace) return Outcome.Stays;
        Current = Phase.Hidden;
        return new Outcome(true, false);
    }

    /// <summary>A mouse button went down at <paramref name="time"/>, inside the card or not.</summary>
    public Outcome MouseDown(double time, bool insideCard)
    {
        if (Current != Phase.Answered) return Outcome.Stays;
        if (insideCard)
        {
            _activeAt = Math.Max(_activeAt, time);
            return Outcome.Stays;
        }
        if (time < _answeredAt + Grace) return Outcome.Stays;
        Current = Phase.Hidden;
        return new Outcome(true, false);
    }

    /// <summary>Something at <paramref name="time"/> shows the user is still reading the card, such as a scroll over it
    /// (WO-90): the idle clock starts again, as with a click inside. It never closes the card.</summary>
    public void Activity(double time)
    {
        if (Current != Phase.Answered) return;
        _activeAt = Math.Max(_activeAt, time);
    }

    /// <summary>The time is <paramref name="time"/>: closes the card once it has had no input for <see cref="IdleLifetime"/>.</summary>
    public Outcome Tick(double time)
    {
        if (Deadline is not { } deadline || time < deadline) return Outcome.Stays;
        Current = Phase.Hidden;
        return new Outcome(true, false);
    }

    /// <summary>The card went another way: a button, ✕, Esc handled elsewhere, the next dictation, a failed answer.</summary>
    public void Closed() => Current = Phase.Hidden;
}
