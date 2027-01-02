namespace TypelessCore.Tests;

/// <summary>
/// Random keys, clicks, results and system events over <see cref="DictationSession"/> alone, each told at once. The same as
/// macOS' <c>SessionRandomTests.swift</c>, down to the seeds' sequences.
/// </summary>
public class SessionRandomTests
{
    [Fact]
    public void ARecordingAlwaysEndsAndNoTextGoesToAnotherDictation() =>
        RandomRuns.Check(20_000, (random, steps) => new World(random, steps).Run());

    /// <summary>What's held to record: the dictation key, Ask's and two modes'.</summary>
    private enum Key { Dictate, Ask, Mode1, Mode2 }

    private sealed class World(SeededRandom random, Steps steps)
    {
        private static readonly Key[] Keys = [Key.Dictate, Key.Ask, Key.Mode1, Key.Mode2];

        private readonly DictationSession _session = new();
        private readonly IReadOnlyList<CustomMode> _modes = [new("a", "A", "x"), new("b", "B", "y")];
        private readonly HashSet<Key> _down = new();
        private readonly List<(int Dictation, int Generation)> _results = new();
        private string? _problem;
        private double _now = 100;
        /// <summary>What the recording under way was started by; null for a click or a link, which is hands-free.</summary>
        private Key? _startedBy;
        private double _began;
        private int _dictation;
        private bool _sendKeyPressed;
        private bool _clipboardOnly;
        private (int Press, double At)? _stop;
        private int? _pasteLast;

        public string? Run()
        {
            _session.DigitsHoldStop = random.Chance(50);
            _session.Chords.Register(56, RecordingMode.Translate);
            _session.Chords.Register(59, RecordingMode.Command);
            for (var count = 5 + random.Below(40); count > 0 && _problem == null; count--) Step();
            if (_problem == null) End();
            return _problem;
        }

        private void Fail(string what) => _problem ??= what;

        private void Step()
        {
            _now += random.Pick([0.01, 0.05, 0.2, 0.4, 0.9, 1.1, 12.0]);
            // Held on, the press that waits for a digit means stop.
            if (_stop is { } stop && _now >= stop.At)
            {
                _stop = null;
                CarryOut("held for a second", _session.StopHeld(stop.Press));
            }
            var seconds = _now - _began;
            switch (random.Below(20))
            {
                case < 5:
                    Press(Keys[random.Below(4)]);
                    break;
                case < 10:
                    if (_down.Count > 0) Release(random.Pick(Keys.Where(_down.Contains).ToList()));
                    break;
                case 10:
                    CarryOut("another key", _session.OtherKey(random.Pick([56, 59, 7]), _now));
                    break;
                case 11:
                    CarryOut("another key with Ask's", _session.AskOtherKey(_now));
                    CarryOut("another key with a mode's", _session.ModeOtherKey(1 + random.Below(2), _now));
                    break;
                case 12:
                    CarryOut("a digit", _session.DigitDown(random.Below(4), _modes));
                    break;
                case 13:
                    CarryOut("Esc", _session.Escape(seconds));
                    break;
                case 14:
                    var wasProcessing = _session.Phase == SessionPhase.Processing;
                    CarryOut("the screen locks", _session.Locked(seconds));
                    if (_session.Phase == SessionPhase.Recording) Fail("the microphone is open on the lock screen");
                    if (wasProcessing) _clipboardOnly = true;
                    if (_pasteLast is { } waiting && _session.PasteLastIsCurrent(waiting)) Fail("pasted on the lock screen");
                    break;
                case 15:
                    _session.Unlocked();
                    break;
                case 16:
                    var isAsk = random.Chance(50);
                    var wasLocked = _session.IsLocked;
                    Start(isAsk ? _session.AskRequested() : _session.StartRequested(), null, isAsk ? RecordingMode.Ask : RecordingMode.Dictation);
                    if (wasLocked && _session.Phase == SessionPhase.Recording) Fail("a link opens the microphone on the lock screen");
                    break;
                case 17:
                    var key = random.Pick([SendKey.Off, SendKey.Enter]);
                    var effects = _session.SendKeyDown(key);
                    if (effects.Any(effect => effect is SessionEffect.FinishRecording)) _sendKeyPressed = true;
                    CarryOut($"the send key {key}", effects);
                    break;
                case 18:
                    if (random.Chance(50))
                    {
                        CarryOut("the capsule's ↑", _session.FinishRequested());
                    }
                    else if (_session.BeginPasteLast() is { } id)
                    {
                        _pasteLast = id;
                        if (_session.Phase != SessionPhase.Idle) Fail("the last dictation is pasted during another one");
                    }
                    break;
                default:
                    if (_results.Count > 0)
                    {
                        var index = random.Below(_results.Count);
                        var result = _results[index];
                        _results.RemoveAt(index);
                        Arrive(result.Dictation, result.Generation);
                    }
                    break;
            }
            CheckHeld();
        }

        private void Press(Key key)
        {
            if (!_down.Add(key)) return;
            switch (key)
            {
                case Key.Dictate:
                    Start(_session.HotkeyDown(), key, RecordingMode.Dictation);
                    _stop = _session.WaitingStop is { } press ? (press, _now + DictationSession.StopHoldLimit) : null;
                    break;
                case Key.Ask:
                    Start(_session.AskDown(), key, RecordingMode.Ask);
                    break;
                default:
                    Start(_session.ModeDown((int)key - 1), key, RecordingMode.Custom);
                    break;
            }
        }

        private void Release(Key key)
        {
            _down.Remove(key);
            CarryOut($"release {key}", key switch
            {
                Key.Dictate => _session.HotkeyUp(_now),
                Key.Ask => _session.AskUp(_now),
                _ => _session.ModeUp((int)key - 1),
            });
        }

        private void Start(IReadOnlyList<SessionEffect> effects, Key? key, RecordingMode mode)
        {
            var what = key is { } pressed ? $"press {pressed}" : $"a click for {mode}";
            if (effects.LastOrDefault() is not SessionEffect.StartRecording)
            {
                CarryOut(what, effects);
                return;
            }
            if (_session.Phase != SessionPhase.Idle) Fail("a recording starts during another dictation");
            if (_pasteLast is { } waiting && _session.PasteLastIsCurrent(waiting)) Fail("the last dictation is still pasted into the new one");
            if (random.Chance(5))
            {
                Note($"{what}: the microphone can't be opened");
                return;
            }
            Note($"{what}: recording");
            _session.Began(_now);
            _dictation++;
            _results.Add((_dictation, _session.Generation));
            _startedBy = key;
            _began = _now;
            _sendKeyPressed = false;
            _clipboardOnly = false;
            if (_session.Mode != mode || _session.HandsFree != (key == null)) Fail($"recording {_session.Mode}, hands-free {_session.HandsFree}");
            if (_session.SendKey != SendKey.Off || !_session.DeliversByPaste || _session.OwnMode != null) Fail("the last dictation's choices are the new one's");
        }

        private void CarryOut(string what, IReadOnlyList<SessionEffect> effects)
        {
            Note($"{what}: {string.Join(", ", effects.Select(effect => effect.Name))}");
            foreach (var effect in effects)
            {
                switch (effect)
                {
                    case SessionEffect.StartRecording:
                        Fail("a recording starts out of nothing");
                        break;
                    case SessionEffect.FinishRecording:
                        if (_session.Phase != SessionPhase.Recording)
                        {
                            Fail("ended twice");
                            return;
                        }
                        if (DictationSession.IsAccidental(_now - _began)) _session.Ended();
                        else _session.Processing();
                        break;
                    case SessionEffect.SwitchMode switched:
                        _session.Switched(switched.Mode);
                        break;
                    case SessionEffect.RunMode run:
                        _session.Switched(RecordingMode.Dictation, run.Id);
                        break;
                    case SessionEffect.Cancel or SessionEffect.KeepCancelled:
                        if (_session.Phase == SessionPhase.Idle) Fail("nothing is cancelled");
                        _session.Ended();
                        break;
                }
            }
        }

        private void Arrive(int dictation, int generation)
        {
            if (!_session.IsCurrent(generation)) return;
            if (dictation != _dictation)
            {
                Fail($"the text of dictation {dictation} goes to {_dictation}");
                return;
            }
            if (_session.Phase != SessionPhase.Processing)
            {
                _results.Add((dictation, generation));
                return;
            }
            Note("its text is in");
            if (_session.DeliversByPaste == _clipboardOnly) Fail($"pasted {_session.DeliversByPaste}, locked meanwhile {_clipboardOnly}");
            if (_session.SendKey != SendKey.Off != _sendKeyPressed) Fail($"sends {_session.SendKey}, the send key pressed {_sendKeyPressed}");
            _session.Ended();
        }

        private void CheckHeld()
        {
            if (_session.Phase != SessionPhase.Recording) return;
            if (!_session.HandsFree && !(_startedBy is { } key && _down.Contains(key))) Fail("recording on with its key let go of");
            if (_session.HandsFree && _session.Mode == RecordingMode.Custom) Fail("a mode is never hands-free");
        }

        /// <summary>Everything is let go of: what's then still recording is hands-free, and one press ends it. And the next one works.</summary>
        private void End()
        {
            foreach (var key in Keys.Where(_down.Contains).ToList()) Release(key);
            CheckHeld();
            if (_session.Phase == SessionPhase.Recording)
            {
                Tap(_session.Mode == RecordingMode.Ask ? Key.Ask : Key.Dictate);
                if (_session.Phase == SessionPhase.Recording) Fail("a press doesn't end the hands-free recording");
            }
            if (_session.Phase == SessionPhase.Processing) _session.Ended();
            if (_session.DigitRun != ModeDigits.Run.Idle) Fail("the digits are still the dictation's");
            if (_problem != null) return;
            var before = _dictation;
            for (var tries = 0; tries < 20 && _dictation == before; tries++) Tap(Key.Dictate); // the microphone may fail
            if (_dictation == before || _session.Phase != SessionPhase.Recording || !_session.HandsFree) Fail("a tap starts no recording");
            Tap(Key.Dictate);
            if (_session.Phase == SessionPhase.Recording) Fail("a second tap doesn't end it");
        }

        private void Tap(Key key)
        {
            _now += 1;
            Press(key);
            _now += 0.1;
            Release(key);
            _now += 1;
        }

        private void Note(string what) => steps.Note(FormattableString.Invariant($"{_now:0.00} {what}"));
    }
}
