namespace TypelessCore.Tests;

/// <summary>
/// Random days for <see cref="AutoRetry"/>: dictations that fail, a network that comes and goes, a provider that asks to be
/// left alone, quits and dictations in between, the app carrying out what it's told (docs/DESIGN.md §Failed dictations by
/// themselves). The same as macOS' <c>AutoRetryRandomTests.swift</c>, down to the seeds' days.
/// </summary>
public class AutoRetryRandomTests
{
    [Fact]
    public void AFailedDictationIsSentAgainSoonButNeverTooOften() => RandomRuns.Check(4000, (random, steps) => new Day(random, steps).Run());

    private sealed class Dictation(DateTimeOffset date)
    {
        public DateTimeOffset Date { get; } = date;
        public AutoRetry.Mark? Mark { get; set; }
        /// <summary>When it was sent by itself.</summary>
        public List<DateTimeOffset> Sent { get; } = new();
    }

    private sealed class Day(SeededRandom random, Steps steps)
    {
        private static readonly DateTimeOffset Start = DateTimeOffset.UnixEpoch.AddDays(20_000);

        private readonly List<Dictation> _dictations = new();
        private DateTimeOffset _now = Start;
        private AutoRetry.Conditions _conditions = new(NetworkDown: false, NetworkBackAt: Start, FreeSince: Start, OverLimit: false);
        private string? _problem;

        public string? Run()
        {
            for (var count = 5 + random.Below(40); count > 0 && _problem == null; count--)
            {
                Happens();
                var until = _now.AddSeconds(random.Pick([2, 30, 90, 400, 2000, 9000, 40_000]));
                Work(until);
                if (_now < until) _now = until;
            }
            return _problem;
        }

        private void Fail(string what) => _problem ??= what;

        private void Happens()
        {
            switch (random.Below(8))
            {
                case < 3:
                    if (_conditions.FreeSince == null) return;
                    _dictations.Add(new Dictation(_now));
                    _conditions = _conditions with { FreeSince = _now };
                    Failed(_dictations.Count - 1);
                    break;
                case 3:
                    var isDown = !_conditions.NetworkDown;
                    _conditions = _conditions with { NetworkDown = isDown, NetworkBackAt = isDown ? _conditions.NetworkBackAt : _now };
                    Note($"the network is {(isDown ? "gone" : "back")}");
                    break;
                case 4:
                    _conditions = _conditions with { FreeSince = _conditions.FreeSince == null ? _now : null };
                    Note($"a dictation {(_conditions.FreeSince == null ? "begins" : "ends")}");
                    break;
                case 5:
                    _conditions = _conditions with { OverLimit = random.Chance(20) };
                    break;
                case 6:
                    Note("the app starts anew");
                    _conditions = _conditions with { NetworkBackAt = _now, FreeSince = _now };
                    break;
            }
        }

        private void Failed(int index)
        {
            ApiException[] errors =
            [
                ApiException.Network("gone"), ApiException.TimedOut(10), ApiException.Http(503, ""), ApiException.Http(429, "", 600),
                ApiException.Http(429, ""), ApiException.Http(401, ""), ApiException.Cancelled(),
            ];
            var number = random.Below(errors.Length);
            var dictation = _dictations[index];
            dictation.Mark = AutoRetry.MarkFor([errors[number]], dictation.Mark, _now);
            Note($"dictation {index} fails: {errors[number].Kind} {errors[number].Status}");
            if (dictation.Mark != null != number < 5) Fail($"whether time mends {errors[number].Kind} {errors[number].Status} is got wrong");
        }

        /// <summary>The app asks whenever something changed, and again when it was told to.</summary>
        private void Work(DateTimeOffset until)
        {
            for (var times = 0; times < 200 && _problem == null; times++)
            {
                var marked = new List<int>();
                var entries = new List<AutoRetry.Entry>();
                for (var index = 0; index < _dictations.Count; index++)
                {
                    if (_dictations[index].Mark is not { } mark) continue;
                    marked.Add(index);
                    entries.Add(new AutoRetry.Entry(_dictations[index].Date, mark));
                }
                switch (AutoRetry.Next(entries, _now, _conditions))
                {
                    case AutoRetry.Decision.Run run:
                        if (run.Index < 0 || run.Index >= entries.Count)
                        {
                            Fail("no such entry");
                            return;
                        }
                        Send(marked[run.Index]);
                        break;
                    case AutoRetry.Decision.Wait wait:
                        if (wait.Until <= _now)
                        {
                            Fail($"waits for {(wait.Until - _now).TotalSeconds} s");
                            return;
                        }
                        if (wait.Until > until) return;
                        _now = wait.Until;
                        // What it waited for has come, unless an entry has grown too old meanwhile.
                        var isOld = entries.Any(entry => _now - entry.Date >= AutoRetry.MaxAge);
                        if (!isOld && AutoRetry.Next(entries, _now, _conditions) is not AutoRetry.Decision.Run) Fail("nothing happens at the time it waited for");
                        break;
                    default:
                        var waits = entries.Any(entry => entry.Mark.Tries < AutoRetry.MaxTries && _now - entry.Date < AutoRetry.MaxAge);
                        if (waits && !_conditions.NetworkDown && !_conditions.OverLimit && _conditions.FreeSince != null) Fail("a dictation is forgotten");
                        return;
                }
            }
            Fail("sent without end");
        }

        private void Send(int index)
        {
            var dictation = _dictations[index];
            var mark = dictation.Mark!;
            Note($"dictation {index} is sent by itself");
            if (_conditions.NetworkDown) Fail("sent without a network");
            if (_conditions.OverLimit) Fail("sent over the spend limit");
            if (_conditions.FreeSince is not { } free || _now - free < AutoRetry.Quiet) Fail("sent while dictating, or right after");
            if (_now - dictation.Date >= AutoRetry.MaxAge) Fail("sent though it's more than a day old");
            if (mark.NotBefore is { } notBefore && _now < notBefore) Fail("sent before the provider wants to hear of it");
            if (_now - _conditions.NetworkBackAt < AutoRetry.Settle) Fail("sent before the network has settled");
            if (dictation.Sent.Count > 0 && _now - dictation.Sent[^1] < AutoRetry.ShortestGap) Fail($"sent again after {(_now - dictation.Sent[^1]).TotalSeconds} s");
            // Its gap, unless the network was what it waited for.
            var networkIsBack = _conditions.NetworkBackAt > mark.FailedAt && mark.Cause is "network" or "timeout";
            if (!networkIsBack && _now - mark.FailedAt < AutoRetry.Gaps[mark.Tries]) Fail("sent before its gap is over");
            dictation.Sent.Add(_now);
            dictation.Mark = mark with { Tries = mark.Tries + 1 };
            if (dictation.Sent.Count > AutoRetry.MaxTries) Fail($"sent by itself {dictation.Sent.Count} times");
            _now = _now.AddSeconds(random.Pick([1, 3, 20]));
            if (random.Chance(60))
            {
                Failed(index);
                return;
            }
            dictation.Mark = null;
            Note($"dictation {index} has its text");
        }

        private void Note(string what) => steps.Note($"{(long)(_now - Start).TotalSeconds} s: {what}");
    }
}
