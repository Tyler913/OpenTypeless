using OpenTypeless.Input;
using OpenTypeless.Native;
using OpenTypeless.Services;
using OpenTypeless.UI;
using TypelessCore;

namespace OpenTypeless.Session;

/// <summary>"Undo last insertion", redoing a dictation's clean-up, and opentypeless:// links.</summary>
public sealed partial class SessionController
{
    // MARK: - Undo the last insertion

    /// <summary>
    /// What the last dictation (or "Paste last dictation") put at the cursor, for "Undo last insertion" (see
    /// <see cref="InsertionUndo"/>); null once it was sent with Enter or the send key, or taken back.
    /// </summary>
    public InsertionUndo.Insertion? LastInsertion { get; private set; }

    /// <summary>Raised (on the UI thread) when <see cref="LastInsertion"/> changes, for the tray panel's Undo row.</summary>
    public event Action? InsertionChanged;

    /// <summary>
    /// <see cref="HotkeyMonitor.InputCount"/> when <see cref="LastInsertion"/> went in: a key typed since then, in a field
    /// whose text can't be read, is the only sign that Ctrl+Z would take back the typing rather than the dictation.
    /// </summary>
    private long _inputAtInsertion;

    private static double Now => Environment.TickCount64 / 1000.0;

    private void NoteInsertion(string text)
    {
        var window = Win32.GetForegroundWindow();
        if (window == 0)
        {
            ForgetInsertion();
            return;
        }
        var at = Now;
        LastInsertion = new InsertionUndo.Insertion(text, window.ToString(), at);
        _inputAtInsertion = HotkeyMonitor.Shared.InputCount;
        InsertionChanged?.Invoke();
        _ = ForgetLater(at);

        // Past the window it can't be taken back: the tray panel stops offering it.
        async Task ForgetLater(double insertedAt)
        {
            await Task.Delay(InsertionUndo.Window + TimeSpan.FromSeconds(1));
            if (LastInsertion?.At == insertedAt) ForgetInsertion();
        }
    }

    private void ForgetInsertion()
    {
        if (LastInsertion == null) return;
        LastInsertion = null;
        InsertionChanged?.Invoke();
    }

    /// <summary>
    /// Takes back the text the last dictation put at the cursor with the app's own Undo (Ctrl+Z), only while it can be
    /// told that Undo would take back just that: within five minutes, in the same window, with the text before the cursor
    /// still ending in it (or, where that can't be read, nothing typed since).
    /// </summary>
    /// <param name="shortcut">
    /// The keys that asked for it, let go of first: Ctrl+Z read together with keys still held would be another shortcut.
    /// Null from the tray panel or a link, which first give focus back to the app.
    /// </param>
    public void UndoLastInsertion(Hotkey? shortcut)
    {
        _ = Run();

        async Task Run()
        {
            try
            {
                if (shortcut != null)
                {
                    if (!await HotkeyMonitor.Shared.WaitForRelease(shortcut, TimeSpan.FromSeconds(3)))
                    {
                        Note("undo last insertion → keys still held");
                        return;
                    }
                }
                else
                {
                    await Task.Delay(300);
                }
                await TakeBackInsertion();
            }
            catch (Exception error)
            {
                AppLog.Debug("session", "undo last insertion failed: " + error);
            }
        }
    }

    private async Task TakeBackInsertion()
    {
        if (State != SessionPhase.Idle) return;
        var last = LastInsertion;
        var front = Win32.GetForegroundWindow();
        var before = last is null ? null : await FocusProbe.TextBeforeCursor(Math.Min(last.Text.Length + 64, 4000));
        // Things may have moved on while the field was read.
        if (State != SessionPhase.Idle || !ReferenceEquals(last, LastInsertion) || Win32.GetForegroundWindow() != front) return;
        var verdict = InsertionUndo.Check(last, front == 0 ? null : front.ToString(), Now, before);
        if (verdict == InsertionUndo.Verdict.Undo && before == null && HotkeyMonitor.Shared.InputCount != _inputAtInsertion)
        {
            verdict = InsertionUndo.Verdict.Changed;
        }
        Note($"undo last insertion → {verdict.RawValue()}{(before == null ? " (field unreadable)" : "")}");
        switch (verdict)
        {
            case InsertionUndo.Verdict.Undo:
                ForgetInsertion();
                TextInserter.PressUndo();
                break;
            case InsertionUndo.Verdict.Nothing:
                Hud.Show(new HudPhase.Error(L("没有可以撤销的插入", "Nothing to undo")), 2);
                break;
            case InsertionUndo.Verdict.Expired:
                ForgetInsertion();
                Hud.Show(new HudPhase.Error(L("上一次插入已超过五分钟，不再撤销", "The last insertion is more than five minutes old")), 2.5);
                break;
            case InsertionUndo.Verdict.OtherApp:
                Hud.Show(new HudPhase.Error(L("上一次插入在另一个窗口里", "The last insertion was in another window")), 2.5);
                break;
            case InsertionUndo.Verdict.Changed:
                Hud.Show(new HudPhase.Error(L("插入后文字有改动，没有撤销", "The text changed after it went in, so nothing was undone")), 3);
                break;
        }
    }

    // MARK: - Redo a dictation

    /// <summary>A redo is under way: one at a time.</summary>
    public bool Redoing => _redoRuns.IsRunning;

    /// <summary>Which redo is under way, and whether the capsule is its (WO-167).</summary>
    private readonly RedoRuns _redoRuns = new();
    /// <summary>Cancels the redo under way; disposed by its own run, once it has wound down.</summary>
    private CancellationTokenSource? _redoCancel;
    /// <summary>WO-165: the modes that have said, since the app started, that the backup answered for their own model.</summary>
    private readonly ModeBackupNotices _modeBackupNotices = new();

    /// <summary>
    /// Esc, or the ✕ or ■ of a redo's capsule (WO-167): its request is cancelled, the capsule goes at once and the next redo
    /// can start. The entry and the clipboard stay as they are, whatever still comes back (see <see cref="RunRedo"/>).
    /// </summary>
    private void StopRedo()
    {
        if (!_redoRuns.Stop()) return;
        var cancel = _redoCancel;
        _redoCancel = null;
        Note("redo stopped");
        AppLog.Info("session", "redo stopped");
        Hud.Show(new HudPhase.Hidden());
        cancel?.Cancel();
    }

    /// <summary>"Redo last dictation" (a link): the newest finished dictation (see <see cref="LastDictation.Redoable"/>).</summary>
    public void RedoLast(RedoChoice choice)
    {
        var records = _history.Records.ToList();
        var entries = records.Select(r => new LastDictation.Entry(
            r.Status.PruningKind(), r.RawText.Trim().Length > 0, false, r.IsRequest, r.IsFile)).ToList();
        if (LastDictation.Redoable(entries) is not { } index)
        {
            Hud.Show(new HudPhase.Error(L("还没有可以重新整理的听写", "No dictation to redo yet")), 2);
            return;
        }
        Redo(records[index], choice);
    }

    /// <summary>
    /// Cleans up <paramref name="saved"/>'s transcript again at another strength (Off: the transcript as it was said),
    /// translates it, or runs it through one of the speaker's own modes (WO-136, the mode's own request as a dictation in it
    /// sends), with the settings it was dictated with (its app profile's, while that still exists). The result
    /// replaces the entry's text in History and goes to the clipboard: never pasted, since the place it went may have
    /// moved on. Only the clean-up request is sent (and counted); the recording isn't transcribed again.
    /// </summary>
    public void Redo(DictationRecord saved, RedoChoice choice)
    {
        if (Redoing) return;
        // A transcribed file runs one of your modes only (WO-145): clean-up and translation stay dictation-only.
        var fileMode = saved.IsFile && choice is RedoChoice.Mode;
        if ((saved.IsFile && !fileMode) || saved.IsRequest || saved.RawText.Trim().Length == 0)
        {
            Hud.Show(new HudPhase.Error(L("这条记录不能重新整理", "This entry can't be redone")), 2.5);
            return;
        }
        if (fileMode && !CustomModes.FitsFile(saved.RawText))
        {
            Hud.Show(new HudPhase.Error(CustomModes.FileTooLong), 3);
            return;
        }
        if (choice.UsesCleanUpModel && (_settings.PolishEndpoint == null || !_settings.IsConfigured(_settings.PolishProvider)))
        {
            Hud.Show(new HudPhase.Error(L("先在设置里选一个整理模型", "Choose a clean-up model in Settings first")), 3);
            return;
        }
        if (choice is RedoChoice.Mode && choice.CustomModeIn(_settings.CustomModes) is null)
        {
            Hud.Show(new HudPhase.Error(RedoModeGone), 3);
            return;
        }
        if (_redoRuns.Start() is not { } run) return;
        if (_recovery?.Id == saved.Id)
        {
            StopRecovery("the user redoes it");
            RecoveryGaveWay?.Invoke();
        }
        Note($"redo {saved.Id} → {choice}");
        _ = Run();

        async Task Run()
        {
            using var cancel = new CancellationTokenSource();
            _redoCancel = cancel;
            try
            {
                await RunRedo(saved, choice, run, cancel.Token);
            }
            catch (Exception error)
            {
                AppLog.Debug("session", "redo failed: " + error);
            }
            finally
            {
                // Stopped, it ended then, and another one may be under way.
                if (_redoRuns.End(run)) _redoCancel = null;
            }
        }
    }

    /// <summary>A redo as a mode that's been deleted or switched off since it was chosen.</summary>
    private static string RedoModeGone => L("这个模式已删除或已关闭，记录没有改动", "That mode was deleted or is off — the entry is unchanged");

    /// <param name="run">
    /// Its number (see <see cref="RedoRuns"/>). Once it's been stopped, nothing that comes back changes the entry or the
    /// clipboard; what its requests may have cost is counted (WO-167).
    /// </param>
    private async Task RunRedo(DictationRecord saved, RedoChoice choice, int run, CancellationToken token)
    {
        // A file's transcript as it was transcribed: no layout commands were said to it (WO-145).
        var layout = saved.IsFile ? SpokenLayout.Layout(saved.RawText, false) : LaidOutTranscript(saved.RawText);
        var dictation = _settings.DictationSettingsForProfile(saved.ProfileId, saved.Recommendation);
        var text = layout.Body;
        SegmentedPolishResult? result = null;
        // As a mode (WO-136): the one chosen, read again now. Its instruction is sent, never logged.
        var redoMode = choice.CustomModeIn(_settings.CustomModes);
        if (choice is RedoChoice.Mode && redoMode is null)
        {
            ShowRedoNotice(new HudPhase.Error(RedoModeGone));
            return;
        }
        var meter = new RequestMeter();
        // The redo's mode asks for its own model (WO-166): what the messages name.
        var ownModel = redoMode != null && CustomModes.Model(redoMode, _settings.PolishProvider) != null;
        if (choice.UsesCleanUpModel)
        {
            if (State == SessionPhase.Idle)
            {
                _redoRuns.CapsuleShown();
                Hud.ShowWorking(polishes: true);
                Hud.Model.Progress.Reach(new ProcessingProgress.Milestone.Transcribed());
            }
            try
            {
                result = choice switch
                {
                    RedoChoice.CleanUp cleanUp => await Polish(layout.Body, dictation.WithStrength(cleanUp.Strength), null, null, null, null,
                                                               token, dictatedLineBreaks: layout.DictatedBreaks, meter: meter),
                    RedoChoice.Translate translate => await Polish(layout.Body, dictation, translate.Target, null, null, null,
                                                                   token, dictatedLineBreaks: layout.DictatedBreaks, meter: meter),
                    RedoChoice.Mode when redoMode != null => await CustomAnswer(layout.Body, redoMode, dictation, null, token, meter: meter),
                    _ => null,
                };
            }
            catch (Exception error)
            {
                if (!_redoRuns.IsCurrent(run))
                {
                    ChargeStoppedRedo(meter);
                    return;
                }
                AppLog.Info("session", $"redo {saved.Id} failed: {AppLog.Kind(error)}");
                // WO-158: a mode on a file that took too long to answer says so, and what to try.
                if (redoMode != null && saved.IsFile && ApiException.From(error).IsTimeout)
                {
                    ShowRedoNotice(new HudPhase.Error(CustomModes.RedoFailure(redoMode.Name, true, null, timedOut: true, ownModel: ownModel)));
                    return;
                }
                ShowRedoNotice(new HudPhase.Error(L($"未能重新整理：{error.Message}", $"Couldn't redo: {error.Message}")));
                return;
            }
            // Its answer came as it was stopped: dropped.
            if (!_redoRuns.IsCurrent(run))
            {
                ChargeStoppedRedo(meter);
                return;
            }
        }
        // The entry as it is now: History may have changed it meanwhile (its retention, a retry).
        if (_history.Records.FirstOrDefault(r => r.Id == saved.Id) is not { } current) return;
        var record = current.Copy();
        if (result != null)
        {
            ChargeRedo(record, result);
            if (result.Fallbacks.Count >= result.Parts.Count)
            {
                _history.Update(record);
                var modeName = redoMode?.Name ?? "";
                // WO-149: a file's answer cut off says why, and what works better.
                ShowRedoNotice(new HudPhase.Error(redoMode != null
                    ? CustomModes.RedoFailure(modeName, saved.IsFile, result.Parts.Count > 0 ? result.Parts[0].Fallback : null,
                                              timedOut: result.Parts.Count > 0 && result.Parts[0].Error?.IsTimeout == true, ownModel: ownModel)
                    : choice is RedoChoice.Translate
                        ? L("未能翻译，记录没有改动", "Couldn't translate — the entry is unchanged")
                        : L("未能整理，记录没有改动", "Couldn't clean up — the entry is unchanged")));
                return;
            }
            text = result.Text;
        }
        // The text it had, kept as its newest earlier version (WO-142), as every redo keeps it, with what made it.
        var earlier = record.CurrentVersion(record.CurrentLabel(dictation.EffectiveStrength));
        // The vocabulary's pairs, as a dictation puts them in (see PolishAndDeliver).
        var written = text;
        text = VocabularyEntry.Replace(text, _settings.VocabularyReplacements).Text;
        record.PolishedText = choice is RedoChoice.CleanUp { Strength: PolishStrength.Off } ? null : layout.Around(text);
        record.Translation = choice.TranslatesInto;
        record.VersionLabel = RedoLabel(choice, redoMode, dictation);
        if (redoMode != null)
        {
            // Redone as a mode (WO-136), it's that mode's now: its chip shows, and a retry runs it again.
            record.Mode = CustomModes.RecordMode;
            record.CustomModeName = redoMode.Name;
            record.CustomModeId = redoMode.Id;
        }
        else
        {
            // Redone as a clean-up or a translation, it's no longer the custom mode's (WO-124).
            record.CustomModeName = null;
            record.CustomModeId = null;
        }
        record.ModeFault = redoMode == null ? null : result?.Fault?.RawValue();
        record.ModeMissing = redoMode == null ? null : result?.Missing;
        record.Status = DictationStatus.Done;
        record.Error = null;
        // Copied, so a {cursor} has nowhere to go; the clipboard is read before the copy replaces it. A file's text has no
        // snippets put in, as its transcription has none.
        var expanded = saved.IsFile ? text : SnippetExpander.Expand(text, _settings.Snippets, SnippetVariablesNow()).Text;
        record.InsertedText = expanded == (record.PolishedText == null ? written : text) ? null : layout.Around(expanded);
        if (!string.Equals(earlier.Text, record.OutputText, StringComparison.Ordinal)) record.Keep(earlier);
        _history.Update(record);
        var copied = await TextInserter.Copy(expanded, () => _redoRuns.IsCurrent(run));
        // Stopped while another app held the clipboard: the capsule has said so.
        if (!_redoRuns.IsCurrent(run)) return;
        Note($"redo {saved.Id} → {(copied ? "copied" : "not copied: another app holds the clipboard")}");
        ShowRedoNotice(CopiedOrNot(copied));
        // WO-205, WO-165: as after a dictation in the mode.
        if (redoMode != null && result != null) TellAbout(result, redoMode, record.Id);
    }

    /// <summary>
    /// The label of the text a redo by <paramref name="choice"/> makes (WO-142): the mode's name, the translation, "As
    /// said" or the clean-up's strength.
    /// </summary>
    private static string RedoLabel(RedoChoice choice, CustomMode? mode, DictationSettings dictation) => choice switch
    {
        RedoChoice.CleanUp cleanUp => RedoVersions.Label(null, null, cleanUp.Strength == PolishStrength.Off, cleanUp.Strength),
        RedoChoice.Translate translate => RedoVersions.Label(null, translate.Target, false, dictation.EffectiveStrength),
        _ => RedoVersions.Label(mode?.Name, null, false, dictation.EffectiveStrength),
    };

    /// <summary>
    /// "Use this version" (WO-142): the entry's earlier version at <paramref name="index"/> becomes its text again, as it
    /// was made, and the text it had goes in as the newest version. It's copied, as a redo's result is, and never pasted.
    /// Nothing is sent.
    /// </summary>
    public void UseVersion(int index, DictationRecord saved)
    {
        // A redo still out would write over it when its answer comes.
        if (Redoing) return;
        if (_recovery?.Id == saved.Id)
        {
            StopRecovery("the user chose a version");
            RecoveryGaveWay?.Invoke();
        }
        if (_history.Records.FirstOrDefault(r => r.Id == saved.Id) is not { } found) return;
        var record = found.Copy();
        var dictation = _settings.DictationSettingsForProfile(record.ProfileId, record.Recommendation);
        var current = record.CurrentVersion(record.CurrentLabel(dictation.EffectiveStrength));
        if (RedoVersions.Use(index, record.Versions, current) is not { } used) return;
        record.Restore(used.Chosen);
        record.EarlierVersions = used.Versions;
        record.RedoneFrom = null;
        _history.Update(record);
        var copied = TextInserter.CopyToClipboard(record.OutputText);
        Note($"version {index + 1} of {record.Id} put back → {(copied ? "copied" : "not copied: another app holds the clipboard")}");
        ShowRedoNotice(CopiedOrNot(copied));
    }

    private void ShowRedoNotice(HudPhase phase)
    {
        var hideAfter = phase is HudPhase.Copied ? 1.6 : 3;
        if (State == SessionPhase.Idle)
        {
            if (Hud.Model.Phase is HudPhase.Working) Hud.Model.Progress.Reach(new ProcessingProgress.Milestone.Delivered());
            Hud.Show(phase, hideAfter);
        }
        else
        {
            Hud.ShowWhenFree(phase, hideAfter);
        }
    }

    /// <summary>Adds a redo's clean-up requests to the entry's cost and this month's spend.</summary>
    private void ChargeRedo(DictationRecord record, SegmentedPolishResult result)
    {
        var cost = CountRedo(result.Billed);
        if (cost > 0) record.Cost = (record.Cost ?? 0) + cost;
    }

    /// <summary>
    /// What a stopped redo's requests may have cost goes to this month's spend (WO-167): those that had answered, and the
    /// ones cancelled at the estimate a cancelled race already uses. The entry stays as it was.
    /// </summary>
    private void ChargeStoppedRedo(RequestMeter meter)
    {
        var billed = meter.Billed;
        Note($"redo stopped: {billed.Count} request(s) counted");
        if (billed.Count > 0) CountRedo(billed);
    }

    /// <summary>Adds <paramref name="requests"/> (a redo's, or a trial's) to this month's spend; returns what they cost, as far as their models have a price.</summary>
    private double CountRedo(IReadOnlyList<BilledRequest> requests)
    {
        var prices = PriceStore.Shared;
        var cost = 0.0;
        var unpriced = 0;
        void Add(RequestUsage? usage, ProviderId provider, string model)
        {
            if (usage is null) return;
            if (CostEstimator.Chat(usage, prices.Price(provider, model), provider == ProviderId.OpenRouter) is { } price) cost += price;
            else unpriced++;
        }
        foreach (var request in requests) Add(request.Usage, request.Provider, request.Model);
        if (UsageStore.Shared.RecordCleanUp(cost, unpriced) is { } reminder) Hud.ShowWhenFree(new HudPhase.Spending(reminder), 4);
        return cost;
    }

    // MARK: - A trial

    /// <summary>What "Try it" runs a text as (WO-216): one of the five kinds of mode.</summary>
    internal abstract record TrialKind
    {
        /// <summary>Dictate: the clean-up.</summary>
        internal sealed record CleanUp : TrialKind;
        /// <summary>Ask: a question, about nothing selected, after the ones in <paramref name="Earlier"/>, oldest first.</summary>
        internal sealed record Question(IReadOnlyList<AskTurn>? Earlier) : TrialKind;
        /// <summary>Edit selection: how to change <paramref name="Selected"/>.</summary>
        internal sealed record Edit(string Selected) : TrialKind;
        /// <summary>Translate: into <paramref name="Target"/>.</summary>
        internal sealed record Translation(TranslationTarget Target) : TrialKind;
        /// <summary>One of the speaker's own.</summary>
        internal sealed record Own(CustomMode Mode) : TrialKind;
        public sealed override string ToString() => nameof(TrialKind);
    }

    /// <summary>
    /// "Try it" (WO-178, all five kinds since WO-216): <paramref name="said"/> as <paramref name="kind"/> would take it, with no
    /// app profile: the vocabulary, the preferences, the learned style and the backup included. A mode's context isn't read, and
    /// a question has nothing selected. The text goes back to the page that asked and nowhere else: no History entry, no
    /// clipboard, no capsule. What its requests cost counts in the month's spend. Neither the text nor the instruction is ever
    /// logged. Cancelling <paramref name="token"/> stops it. As macOS' <c>trial</c>.
    /// </summary>
    internal async Task<TrialOutcome> Try(string said, TrialKind kind, CancellationToken token)
    {
        var dictation = _settings.GlobalDictationSettings;
        if (kind is TrialKind.Question or TrialKind.Edit)
        {
            // Said to the model rather than written down: no layout commands, and nothing replaced or set around the answer.
            var words = TrySample.Cut(said).Trim();
            var reply = await Trial.Run(
                CountTrial,
                (meter, stop) => kind is TrialKind.Edit edit
                    ? Edit(edit.Selected, words, dictation.ExtraInstructions, null, stop, meter)
                    : Ask(words, null, dictation.ExtraInstructions, null, stop, (kind as TrialKind.Question)?.Earlier, meter),
                token);
            // An edit's answer is the text that takes the selection's place, or what was asked about it.
            if (kind is not TrialKind.Edit { Selected: var selected } || reply is not TrialOutcome.Answered edited) return reply;
            return edited with
            {
                Text = SelectionCommand.ReplyOf(edited.Text, selected) switch
                {
                    SelectionCommand.Reply.Answer answered => answered.Text,
                    SelectionCommand.Reply.Rewrite rewrite => rewrite.Text,
                    _ => edited.Text,
                },
            };
        }
        var pairs = _settings.VocabularyReplacements;
        var layout = LaidOutTranscript(TrySample.Cut(said));
        string Written(string text) => layout.Around(VocabularyEntry.Replace(text, pairs).Text);
        // The clean-up is off: the text goes in as it was said, and nothing is asked.
        if (kind is TrialKind.CleanUp && dictation.EffectiveStrength == PolishStrength.Off) return new TrialOutcome.Answered(Written(layout.Body), null, null, 0);
        var outcome = await Trial.Run(
            CountTrial,
            (meter, stop) => kind is TrialKind.Own { Mode: var mode }
                ? CustomAnswer(layout.Body, mode, dictation, null, stop, meter: meter)
                : Polish(layout.Body, dictation, (kind as TrialKind.Translation)?.Target, null, null, null, stop,
                         dictatedLineBreaks: layout.DictatedBreaks, meter: meter),
            token);
        return outcome is TrialOutcome.Answered answer ? answer with { Text = Written(answer.Text) } : outcome;
    }

    /// <summary>
    /// Counts a trial's requests in the month's spend, and gives back what they cost where each of them has its usage and a
    /// price (WO-187); null otherwise, so the page never shows a part of it as the whole.
    /// </summary>
    private double? CountTrial(IReadOnlyList<BilledRequest> billed)
    {
        if (billed.Count == 0) return null;
        var cost = CountRedo(billed);
        var known = billed.All(b => b.Usage is { } usage
                                    && CostEstimator.Chat(usage, PriceStore.Shared.Price(b.Provider, b.Model), b.Provider == ProviderId.OpenRouter) is not null);
        return known && cost > 0 ? cost : null;
    }

    // MARK: - Links

    /// <summary>
    /// What an opentypeless:// link asks for (see <see cref="AppLink"/>), from a launcher, a script or a web page.
    /// <paramref name="settingsPage"/> is the page a settings link names (?page=, old page names too), if any.
    /// </summary>
    public void Open(AppLink link, string? settingsPage = null)
    {
        Note($"link → {link}");
        // Starting a dictation, and pasting, undoing or redoing the last one, wait for "Let links start dictation":
        // any web page can offer a link, and paste-last would put the last dictation into that page.
        if (link.NeedsPermission && !_settings.LinksStartDictation)
        {
            Hud.Show(new HudPhase.Error(link.OpensMicrophone
                ? L("链接不能开始听写：在设置的“通用”里打开", "Links can't start dictation — turn it on in Settings → General")
                : L("链接已关闭：在设置的“通用”里打开", "Links are off — turn them on in Settings → General")), 3);
            return;
        }
        switch (link)
        {
            case AppLink.Scratchpad:
                ScratchpadWindow.Open();
                break;
            case AppLink.Settings:
                OpenSettingsRequested?.Invoke(settingsPage);
                break;
            case AppLink.Cancel:
                EscapePressed();
                break;
            case AppLink.Stop:
                FinishPressed();
                break;
            case AppLink.RedoLast redo:
                RedoLast(redo.Choice);
                break;
            case AppLink.Start:
                CarryOut(_session.StartRequested(), Now, "a dictation started");
                break;
            case AppLink.Toggle:
                if (State == SessionPhase.Idle) CarryOut(_session.StartRequested(), Now, "a dictation started");
                else FinishPressed();
                break;
            case AppLink.PasteLast:
                if (_session.ActionPressed(ShortcutAction.PasteLastDictation).Count > 0) PasteLastDictation(null, Win32.GetForegroundWindow());
                break;
            case AppLink.UndoLast:
                if (_session.ActionPressed(ShortcutAction.UndoLastInsertion).Count > 0) UndoLastInsertion(null);
                break;
        }
    }
}
