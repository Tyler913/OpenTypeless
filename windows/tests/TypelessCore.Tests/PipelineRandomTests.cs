using System.Collections.Concurrent;

namespace TypelessCore.Tests;

/// <summary>
/// Random recordings through <see cref="TranscriptionPipeline"/>, with a provider that fails, is late, answers out of order and
/// turns requests down, and a dictation that is cancelled at any moment. Every sample carries the number of its word, and the
/// provider answers with how much of each word it heard, so a word lost, sent twice or put in the wrong place shows. The same
/// as macOS' <c>PipelineRandomTests.swift</c>.
/// </summary>
public class PipelineRandomTests
{
    [Fact]
    public Task EveryWordIsInTheTextOrInAFailure() =>
        RandomRuns.Check(150, atOnce: 16, (random, steps) => new World(random, steps).Run());

    /// <summary>Esc between the cut of a chunk and its request, on two threads: here as the first of three chunks is told of.</summary>
    [Fact]
    public async Task AChunkCutAsTheDictationIsCancelledIsNotSent()
    {
        var provider = new Provider(new SeededRandom(1), trouble: 0);
        TranscriptionPipeline? pipeline = null;
        pipeline = new TranscriptionPipeline(provider, new TranscriptionOptions("fake"), new Chunker.Config(0.5, 1, PauseCutSeconds: 5),
                                             speculate: false, observer: (index, state) =>
        {
            if (index != 0 || state is not ChunkState.Queued) return;
            pipeline!.Cancel();
            provider.Cancelled();
        });
        var speech = new Speech();
        speech.Say(3.5);
        pipeline.Append(speech.Samples.ToArray());
        var error = await Assert.ThrowsAsync<ApiException>(() => pipeline.Finish());
        Assert.Equal(ApiErrorKind.Cancelled, error.Kind);
        Assert.Null(provider.Problem);
        Assert.True(provider.RequestCount <= 1); // the first one's may have been on its way
    }

    /// <summary>
    /// What was said: silence with words in it, each a number. Their samples go above and below zero by their place, so that no
    /// two pieces of a word are the same audio.
    /// </summary>
    private sealed class Speech
    {
        public const short Silence = 10, Click = 900, FirstWord = 1000;

        public List<short> Samples { get; } = new();
        public List<(int Number, int Start, int Count)> Words { get; } = new();

        public void Add(short value, double seconds)
        {
            var end = Samples.Count + AudioFormat.SampleCount(seconds);
            for (var place = Samples.Count; place < end; place++)
            {
                var isBelow = unchecked((ulong)place * 0x9E37_79B9_7F4A_7C15UL) >> 63 == 1;
                Samples.Add(isBelow ? (short)-value : value);
            }
        }

        public void Say(double seconds)
        {
            var (number, start) = (Words.Count, Samples.Count);
            Add((short)(FirstWord + number), seconds);
            Words.Add((number, start, Samples.Count - start));
        }

        /// <summary>The transcript of some audio: "w3x4800" is 4800 samples of word 3.</summary>
        public static string Transcript(short[] samples)
        {
            var parts = new List<(int Word, int Count)>();
            foreach (var sample in samples)
            {
                var word = Math.Abs((int)sample) - FirstWord;
                if (word < 0) continue;
                if (parts.Count > 0 && parts[^1].Word == word) parts[^1] = (word, parts[^1].Count + 1);
                else parts.Add((word, 1));
            }
            return string.Join(" ", parts.Select(part => $"w{part.Word}x{part.Count}"));
        }

        /// <summary>Null for a text that is no transcript.</summary>
        public static List<(int Word, int Count)>? Read(string text)
        {
            var parts = new List<(int Word, int Count)>();
            foreach (var token in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var numbers = token[1..].Split('x');
                if (token[0] != 'w' || numbers.Length != 2 || !int.TryParse(numbers[0], out var word) || !int.TryParse(numbers[1], out var count)) return null;
                parts.Add((word, count));
            }
            return parts;
        }
    }

    private sealed class Provider(SeededRandom random, int trouble) : ISpeechTranscriber
    {
        private readonly object _lock = new();
        private readonly Dictionary<string, int> _requests = new();
        private string? _problem;
        private bool _isCancelled;

        public string? Problem
        {
            get { lock (_lock) return _problem; }
        }

        /// <summary>How often the audio asked for most was sent.</summary>
        public int MostRequests
        {
            get { lock (_lock) return _requests.Values.DefaultIfEmpty().Max(); }
        }

        public int RequestCount
        {
            get { lock (_lock) return _requests.Values.Sum(); }
        }

        public void Cancelled()
        {
            lock (_lock) _isCancelled = true;
        }

        public Task<TranscriptionResult> TranscribeDetailedWithRetry(short[] samples, TranscriptionOptions options, RetryPolicy? policy = null,
                                                                     Action<int, ApiException>? onRetry = null,
                                                                     CancellationToken cancellationToken = default)
        {
            var audio = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(samples.AsSpan())));
            return (policy ?? new RetryPolicy()).Run(async (_, token) =>
            {
                int delay;
                ApiException? error = null;
                lock (_lock)
                {
                    _requests[audio] = _requests.GetValueOrDefault(audio) + 1;
                    // One that is cancelled is over before it begins.
                    if (_isCancelled && !token.IsCancellationRequested) _problem = "audio is sent after the dictation was cancelled";
                    delay = random.Pick([0, 0, 0, 1, 4]);
                    if (random.Chance(trouble))
                    {
                        error = random.Below(6) switch
                        {
                            0 => ApiException.Http(500, ""),
                            1 => ApiException.Http(429, "", 0.002),
                            2 => ApiException.TimedOut(1),
                            3 => ApiException.Network("gone"),
                            4 => ApiException.Http(503, ""),
                            _ => ApiException.Http(401, ""),
                        };
                    }
                }
                if (delay > 0) await Task.Delay(delay, token);
                if (error != null) throw error;
                return new TranscriptionResult(Speech.Transcript(samples), null);
            }, onRetry, cancellationToken);
        }

        public bool IsHeldBack(TranscriptionOptions options)
        {
            lock (_lock) return random.Chance(5);
        }
    }

    private sealed class World
    {
        private readonly SeededRandom _random;
        private readonly Steps _steps;
        private readonly Speech _speech = new();
        private readonly Chunker.Config _config;
        private readonly int _attempts;
        private readonly ConcurrentQueue<string> _told = new();
        /// <summary>How often each chunk was said to be sent.</summary>
        private readonly ConcurrentDictionary<int, int> _sent = new();
        private readonly object _settledLock = new();
        private string _settled = "";
        private string? _settledProblem;
        private int _changes;
        private int _blocks;

        public World(SeededRandom random, Steps steps)
        {
            _random = random;
            _steps = steps;
            var maxSeconds = random.Pick([0.8, 1.2, 1.8]);
            _config = new Chunker.Config(maxSeconds / 2, maxSeconds, 0.1, random.Pick([0.5, 0.7, 5.0]), 0.3);
            _attempts = 1 + random.Below(4);
        }

        public async Task<string?> Run()
        {
            var trouble = _random.Pick([0, 20, 50, 90]);
            var provider = new Provider(new SeededRandom(_random.Next()), trouble);
            // Cancelled by the audio's thread between two blocks, from another one, or as a chunk changes.
            var cancels = _random.Chance(35) ? _random.Below(3) : -1;
            var cancelAt = cancels == 0 ? _random.Below(60) : -1;
            var cancelChange = cancels == 2 ? 1 + _random.Below(12) : -1;
            _steps.Note($"chunks of {_config.MinSeconds} to {_config.MaxSeconds} s, pauses from {_config.PauseCutSeconds} s, {_attempts} attempts, {trouble}% go wrong");
            TranscriptionPipeline? made = null;
            var pipeline = new TranscriptionPipeline(provider, new TranscriptionOptions("fake"), _config, new RetryPolicy(_attempts, 0.0005),
                                                     maxConcurrentRequests: 1 + _random.Below(3), speculate: _random.Chance(70),
                                                     onSpeculation: ahead => { if (ahead != null) _told.Enqueue(ahead); },
                                                     observer: (index, state) =>
            {
                if (state is ChunkState.Transcribing) _sent.AddOrUpdate(index, 1, (_, times) => times + 1);
                if (Interlocked.Increment(ref _changes) != cancelChange) return;
                _steps.Note($"cancelled as chunk {index} is {state}");
                Volatile.Read(ref made)!.Cancel();
                provider.Cancelled();
            });
            Volatile.Write(ref made, pipeline);
            pipeline.OnSettled = Settle;
            var later = Task.CompletedTask;
            if (cancels == 1)
            {
                var delay = _random.Below(40);
                later = Task.Run(async () =>
                {
                    // Under the clock's resolution, a wait is as long as a few turns of the other threads.
                    if (delay < 30) Thread.SpinWait(delay * 2000);
                    else await Task.Delay(delay - 29);
                    _steps.Note("cancelled from another thread");
                    pipeline.Cancel();
                    provider.Cancelled();
                });
            }

            for (var count = 1 + _random.Below(5); count > 0; count--)
            {
                var spoken = _random.Pick([0.3, 0.4, 0.7, 1.3]);
                var pause = _random.Pick([0.06, 0.2, 0.35, 0.7]);
                _steps.Note($"word {_speech.Words.Count} for {spoken} s, quiet for {pause} s");
                await Record(pipeline, provider, cancelAt, () => _speech.Say(spoken));
                await Record(pipeline, provider, cancelAt, () => _speech.Add(Speech.Silence, pause));
                if (!_random.Chance(15)) continue;
                var takenBack = _random.Chance(50);
                _steps.Note("the key is pressed to stop" + (takenBack ? ", a digit takes it back" : ""));
                pipeline.StopPressed();
                await Record(pipeline, provider, cancelAt, () => _speech.Add(Speech.Click, 0.03));
                if (!takenBack) break;
                pipeline.StopTakenBack();
            }
            if (_random.Chance(30)) pipeline.EndRecording();

            string? text = null;
            PipelineFailure? failure = null;
            try
            {
                text = await pipeline.Finish();
            }
            catch (PipelineFailure error)
            {
                failure = error;
            }
            catch (ApiException error) when (error.Kind == ApiErrorKind.Cancelled)
            {
                if (cancels < 0) return "cancelled by nobody";
            }
            await later;
            // Whatever still runs after a cancel has to have wound down.
            await Task.Delay(2);
            if (provider.Problem is { } sent) return sent;
            lock (_settledLock)
            {
                if (_settledProblem != null) return _settledProblem;
            }
            // All its attempts, all once more in the last round, and before that all for the same audio sent ahead at a pause and
            // dropped, when the chunk is then cut in that pause.
            if (provider.MostRequests > 3 * _attempts) return $"the same audio is sent {provider.MostRequests} times";
            if (Speculated() is { } wrong) return wrong;
            if (text != null) return Lost(text, []) is { } gone ? $"{gone} in \"{text}\", and nothing is said to have failed" : null;
            return failure != null ? Check(failure, pipeline) : null;
        }

        /// <summary>More of the recording, a block at a time.</summary>
        private async Task Record(TranscriptionPipeline pipeline, Provider provider, int cancelAt, Action speak)
        {
            var from = _speech.Samples.Count;
            speak();
            while (from < _speech.Samples.Count)
            {
                var block = _speech.Samples.GetRange(from, Math.Min(_random.Pick([640, 640, 3000, 40_000]), _speech.Samples.Count - from)).ToArray();
                from += block.Length;
                if (_blocks == cancelAt)
                {
                    _steps.Note($"cancelled before block {_blocks}");
                    pipeline.Cancel();
                    provider.Cancelled();
                }
                pipeline.Append(block);
                _blocks++;
                if (_random.Chance(5)) await Task.Delay(1);
            }
        }

        private string? Check(PipelineFailure failure, TranscriptionPipeline pipeline)
        {
            if (failure.FailedChunks.Count == 0 || failure.Errors.Count != failure.FailedChunks.Count) return "a failure that names no chunk";
            var times = pipeline.ChunkTimes();
            // One that time could mend had its attempts, and at least one more in the last round. (What was sent ahead of time
            // isn't told of.)
            var last = times.Keys.Max();
            foreach (var (index, error) in failure.FailedChunks.Zip(failure.Errors))
            {
                if (!error.IsRetryable || (index == last && pipeline.TailWasSpeculative)) continue;
                if (_sent.GetValueOrDefault(index) <= _attempts) return $"chunk {index} is given up after {_sent.GetValueOrDefault(index)} attempts";
            }
            return Lost(failure.PartialText, failure.FailedChunks.Select(index => times[index]).ToList()) is { } gone
                ? $"{gone} in \"{failure.PartialText}\", and it isn't said to have failed (chunks {string.Join(", ", failure.FailedChunks)} are)"
                : null;
        }

        /// <summary>
        /// What's missing from <paramref name="text"/>, or not in its place. Not the last 0.3 s (the key's click, a breath), nor
        /// what was said at <paramref name="except"/>, in seconds.
        /// </summary>
        private string? Lost(string text, IReadOnlyList<(double Start, double End)> except)
        {
            if (Speech.Read(text) is not { } parts) return "no transcript";
            for (var index = 1; index < parts.Count; index++)
            {
                if (parts[index - 1].Word > parts[index].Word) return "the words are out of order";
            }
            var end = _speech.Samples.Count - AudioFormat.SampleCount(0.3);
            foreach (var (number, start, count) in _speech.Words)
            {
                var heard = parts.Where(part => part.Word == number).Sum(part => part.Count);
                if (heard > count) return $"word {number} is there twice";
                var late = Math.Max(0, start + count - Math.Max(end, start));
                var failed = except.Sum(range => Math.Max(0, Math.Min((int)Math.Round(range.End * AudioFormat.SampleRate), start + count)
                                                             - Math.Max((int)Math.Round(range.Start * AudioFormat.SampleRate), start)));
                if (heard + late + failed < count) return $"{count - heard} of {count} samples of word {number} are missing";
            }
            return null;
        }

        /// <summary>What was told ahead of time is what had been said by then.</summary>
        private string? Speculated()
        {
            foreach (var text in _told)
            {
                if (Speech.Read(text) is not { Count: > 0 } parts) return $"no transcript ahead of time: \"{text}\"";
                foreach (var (number, _, count) in _speech.Words.Where(word => word.Number <= parts[^1].Word))
                {
                    var heard = parts.Where(part => part.Word == number).Sum(part => part.Count);
                    if (heard != count) return $"ahead of time, word {number} is {heard} samples of {count}";
                }
            }
            return null;
        }

        /// <summary>The transcript of what's settled only grows.</summary>
        private void Settle(string text)
        {
            lock (_settledLock)
            {
                if (!text.StartsWith(_settled, StringComparison.Ordinal)) _settledProblem = $"what had settled changes: \"{_settled}\", then \"{text}\"";
                _settled = text;
            }
        }
    }
}
