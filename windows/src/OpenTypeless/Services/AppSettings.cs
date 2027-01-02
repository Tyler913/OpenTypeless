using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using OpenTypeless.Input;
using TypelessCore;

namespace OpenTypeless.Services;

/// <summary>
/// User preferences. API keys live in Windows Credential Manager; everything else in
/// <c>%LOCALAPPDATA%\OpenTypeless\settings.json</c>, with the same keys and defaults as the macOS app's UserDefaults.
/// </summary>
public sealed class AppSettings : INotifyPropertyChanged, IProviderForgetter
{
    public static AppSettings Shared { get; } = new();

    public event PropertyChangedEventHandler? PropertyChanged;

    private static readonly JsonSerializerOptions FileJson = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly object _lock = new();
    private readonly string _path;
    private JsonObject _store;
    /// <summary>False when the settings file is there but couldn't be read: the defaults run and nothing is saved over it.</summary>
    private bool _writable = true;
    /// <summary>
    /// The stand-in the app started with when the settings file was in use, so that what's changed until it's read (see
    /// <see cref="ReadAgain"/>) can be told from it; null once the settings are the saved ones.
    /// </summary>
    private JsonObject? _standIn;
    /// <summary>
    /// The keys changed while the saved ones couldn't be read or written ("" for one cleared), to go on top of those (see
    /// <see cref="ReadAgain"/>); null when what's here is what's saved.
    /// </summary>
    private Dictionary<string, string>? _unsavedKeys;
    /// <summary>The saved keys only: OPENROUTER_API_KEY overrides one in <see cref="ApiKey"/> but never lands in here.</summary>
    private readonly Dictionary<string, string> _apiKeys;

    private AppSettings()
    {
        _path = AppPaths.SettingsFile;
        var existed = File.Exists(_path);
        var inUse = false;
        // Six tries over a second and a half: at sign-in an antivirus or OneDrive may be busy with the file.
        _store = existed ? LoadStore(_path, attempts: 6, out _writable, out inUse) : new JsonObject();
        Repair(existed);
        if (inUse) _standIn = (JsonObject)_store.DeepClone();
        // Loaded even when OPENROUTER_API_KEY is set: it only stands in for the OpenRouter key, and the app launched
        // with it still needs the others (and must not save over them when one is edited).
        if (Credentials.Load(attempts: 4) is { } keys) _apiKeys = keys;
        else (_apiKeys, _unsavedKeys) = (new Dictionary<string, string>(), new Dictionary<string, string>());
        Localization.Preference = () => GetString(Localization.SettingsKey, "system");
        // Saving waits a moment (see Save): whatever is still waiting is written as the process ends, after the removals
        // still waiting for their Undo to run out are carried out (WO-71).
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Flush();
    }

    /// <summary>What a store just read needs before it's used; saved when that changed anything. In the constructor, or with <see cref="_lock"/> held.</summary>
    private void Repair(bool existed)
    {
        // The hotkey is always stored, so a new default only reaches new installs: one that ran before without
        // choosing a hotkey had Right Ctrl, the default until 1.4.0, and keeps it.
        if (_store["hotkey"] == null)
        {
            _store["hotkey"] = JsonSerializer.SerializeToNode(existed ? Hotkey.RightControl : Hotkey.Default);
            Save();
        }
        // Profiles are read from the store on every access, so an ID that's missing or taken is repaired once, here, and
        // saved: edits, Remove and retries then keep finding their profile.
        if (_store["appProfiles"] is JsonArray savedProfiles)
        {
            var profiles = AppProfile.ListFromJson(savedProfiles);
            var repaired = AppProfile.WithUniqueIds(profiles);
            if (!repaired.SequenceEqual(profiles))
            {
                _store["appProfiles"] = AppProfile.ListToJson(repaired);
                Save();
            }
        }
        if (NameModelProviders()) Save();
        // Snippets are told apart by ID: one saved without its own (none, or another's) is given one now, and kept, so
        // editing or deleting it works (an ID made up on every read would change under the editor).
        var (savedSnippets, snippetsRepaired) = Snippet.ReadList(_store["snippets"]);
        if (snippetsRepaired)
        {
            _store["snippets"] = JsonSerializer.SerializeToNode(savedSnippets);
            Save();
        }
    }

    // MARK: Settings or keys that couldn't be read at launch

    /// <summary>
    /// The settings running are stand-ins for a file that couldn't be read yet: nothing that can't be taken back (expiring
    /// recordings, the first launch's own steps) goes by them.
    /// </summary>
    public bool AreStandIns
    {
        get { lock (_lock) return _standIn != null; }
    }

    /// <summary>The saved keys couldn't be read yet, so that one seems missing says nothing.</summary>
    public bool KeysAreUnread
    {
        get { lock (_lock) return _unsavedKeys != null; }
    }

    /// <summary>The saved settings are in, after standing in for them: raised on the UI thread, after each one's own change.</summary>
    public event Action? ReadLate;

    /// <summary>Runs something on the UI thread; null in the command-line tool, which never reads again.</summary>
    private Action<Action>? _onUiThread;
    private bool _readScheduled;

    /// <summary>Called once, at launch, on the UI thread: reads what couldn't be read then again, until it can be.</summary>
    public void KeepReading(Action<Action> onUiThread)
    {
        _onUiThread = onUiThread;
        bool waits;
        lock (_lock) waits = _standIn != null || _unsavedKeys != null;
        if (waits) ScheduleRead(0);
    }

    private void ScheduleRead(int tries)
    {
        if (_onUiThread is not { } onUiThread) return;
        lock (_lock)
        {
            if (_readScheduled) return;
            _readScheduled = true;
        }
        _ = Task.Run(async () =>
        {
            await Task.Delay(LateRead.Delay(tries)).ConfigureAwait(false);
            onUiThread(() => ReadAgain(tries));
        });
    }

    private void ReadAgain(int tries)
    {
        var changed = new List<string>();
        var wasStandIn = false;
        bool keysCame, waits;
        lock (_lock)
        {
            _readScheduled = false;
            if (_standIn is { } standIn)
            {
                var saved = LoadStore(_path, attempts: 1, out var writable, out var inUse);
                if (!inUse)
                {
                    wasStandIn = true;
                    var before = _store;
                    _store = LateRead.Settings(saved, standIn, before, DefaultVocabulary);
                    _standIn = null;
                    _writable = writable;
                    Repair(existed: true);
                    Save();
                    changed.AddRange(_store.Select(pair => pair.Key).Union(before.Select(pair => pair.Key))
                                           .Where(key => !JsonNode.DeepEquals(_store[key], before[key])));
                }
            }
            var known = _apiKeys.Count;
            SaveKeys();
            keysCame = _apiKeys.Count != known;
            waits = _standIn != null || _unsavedKeys != null;
        }
        if (waits) ScheduleRead(tries + 1);
        if (wasStandIn)
        {
            AppLog.Info("settings", $"the saved settings could be read after {tries + 2} tries");
            // As an imported settings file does (see Import).
            foreach (var key in changed) Raise(char.ToUpperInvariant(key[0]) + key[1..]);
            Raise("");
            ReadLate?.Invoke();
        }
        if (keysCame) Raise("ApiKeys");
    }

    /// <summary>
    /// A mode's model saved without its provider (3.21.0, or a settings file it wrote) is the clean-up provider's as it is
    /// now, and named so (WO-166): a later switch then leaves the mode on the clean-up's model instead of asking the new
    /// provider for it. True when any was. Changes the store without saving it: in the constructor, or with
    /// <see cref="_lock"/> held.
    /// </summary>
    private bool NameModelProviders()
    {
        if (_store["customModes"] is not JsonArray saved) return false;
        var modes = TypelessCore.CustomModes.Decode(saved).Modes;
        var named = TypelessCore.CustomModes.WithModelProviders(modes, PolishProvider);
        if (named.SequenceEqual(modes)) return false;
        _store["customModes"] = TypelessCore.CustomModes.Encode(named);
        return true;
    }

    /// <summary>
    /// The saved settings. One that can't be parsed is moved aside (see <see cref="SafeFile"/>) and the defaults start,
    /// rather than blocking launch or being saved over it. One that still can't be read after a few tries is held by
    /// another program (antivirus, OneDrive) rather than damaged (<paramref name="inUse"/>): it stays, the defaults run until it
    /// can be (<see cref="ReadAgain"/>), and <paramref name="writable"/> is false so nothing is saved over it.
    /// </summary>
    private static JsonObject LoadStore(string path, int attempts, out bool writable, out bool inUse)
    {
        writable = true;
        inUse = false;
        string text;
        try
        {
            // Read as text so a byte-order mark (e.g. after hand-editing in Notepad) is handled.
            text = SafeFile.ReadAllText(path, attempts);
        }
        catch (FileNotFoundException)
        {
            // Gone since it was last looked for: what's here is all there is.
            return new JsonObject();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            AppLog.Debug("settings", $"can't read {path}, not saving over it until it can be: {e.Message}");
            writable = false;
            inUse = true;
            return new JsonObject();
        }
        try
        {
            if (JsonNode.Parse(text) is JsonObject loaded) return loaded;
        }
        catch (JsonException e)
        {
            AppLog.Debug("settings", $"can't parse {path}: {e.Message}");
        }
        var aside = SafeFile.MoveAside(path);
        AppLog.Debug("settings", aside != null ? $"damaged settings moved to {aside}" : "damaged settings couldn't be moved aside");
        // Not moved aside: it's the only copy, so it isn't saved over either.
        writable = aside != null;
        return new JsonObject();
    }

    // MARK: Stored values

    public AppLanguage AppLanguage
    {
        get => Localization.ParseLanguage(GetString(Localization.SettingsKey, "system"));
        set => SetValue(Localization.SettingsKey, value.RawValue());
    }

    public Hotkey Hotkey
    {
        get
        {
            lock (_lock)
            {
                if (_store["hotkey"] is JsonObject obj)
                {
                    try
                    {
                        if (obj.Deserialize<Hotkey>() is { } hotkey) return hotkey;
                    }
                    catch (JsonException) { }
                }
            }
            return Hotkey.Default;
        }
        set => SetNode("hotkey", JsonSerializer.SerializeToNode(value));
    }

    /// <summary>
    /// What turns speech into text: the speech-to-text provider below (the default) or the model on this PC, which
    /// needs no API key (see <see cref="SpeechModel"/>). The same key and values as on macOS.
    /// </summary>
    public SpeechEngine SpeechEngine
    {
        get => SpeechEngines.Parse(GetString("speechEngine", ""));
        set => SetValue("speechEngine", value.RawValue());
    }

    public ProviderId SttProvider
    {
        get => ProviderIdExtensions.Parse(GetString("sttProvider", "")) ?? ProviderId.OpenRouter;
        set => SetValue("sttProvider", value.RawValue());
    }

    public string SttModel
    {
        get => GetString("sttModel", ProviderId.OpenRouter.DefaultSttModel());
        set => SetValue("sttModel", value);
    }

    public ProviderId PolishProvider
    {
        get => ProviderIdExtensions.Parse(GetString("polishProvider", "")) ?? ProviderId.OpenRouter;
        set => SetValue("polishProvider", value.RawValue());
    }

    public string PolishModel
    {
        get => GetString("polishModel", ProviderId.OpenRouter.DefaultChatModel());
        set => SetValue("polishModel", value);
    }

    /// <summary>
    /// Whether dictations are cleaned up; <see cref="PolishStrength"/> says how heavily, and is what Settings changes. Kept,
    /// and kept in step, for older versions, which only know this switch.
    /// </summary>
    public bool PolishEnabled
    {
        get => GetBool("polishEnabled", true);
        set => SetValue("polishEnabled", value);
    }

    /// <summary>
    /// How heavily dictations are cleaned up, as far as the global settings go: <see cref="PolishEnabled"/> with the level
    /// saved next to it (see <see cref="PolishStrengths.Stored"/>).
    /// </summary>
    public PolishStrength PolishStrength
    {
        get => PolishStrengths.Stored(PolishEnabled, GetString("polishStrength", "")) ?? TypelessCore.PolishStrength.Standard;
        set
        {
            SetValue("polishStrength", value.Id());
            PolishEnabled = value != TypelessCore.PolishStrength.Off;
        }
    }

    /// <summary>A second speech-to-text route, asked when the first is late for a chunk or fails (see TranscriptionPipeline).</summary>
    public bool SttBackupEnabled
    {
        get => GetBool("sttBackupEnabled", false);
        set => SetValue("sttBackupEnabled", value);
    }

    public ProviderId SttBackupProvider
    {
        get => ProviderIdExtensions.Parse(GetString("sttBackupProvider", "")) ?? ProviderId.OpenRouter;
        set => SetValue("sttBackupProvider", value.RawValue());
    }

    public string SttBackupModel
    {
        get => GetString("sttBackupModel", ProviderId.OpenRouter.DefaultBackupSttModel());
        set => SetValue("sttBackupModel", value);
    }

    /// <summary>
    /// With a provider for speech-to-text, the model on this PC takes over while the network is down (see
    /// <see cref="OfflineFallback"/>). The same key as on macOS.
    /// </summary>
    public bool OnDeviceWhenOffline
    {
        get => GetBool(OfflineFallback.SettingsKey, true);
        set => SetValue(OfflineFallback.SettingsKey, value);
    }

    /// <summary>A second clean-up model that races the first when it is slow to start (see HedgedPolish).</summary>
    public bool PolishBackupEnabled
    {
        get => GetBool("polishBackupEnabled", true);
        set => SetValue("polishBackupEnabled", value);
    }

    public ProviderId PolishBackupProvider
    {
        get => ProviderIdExtensions.Parse(GetString("polishBackupProvider", "")) ?? ProviderId.OpenRouter;
        set => SetValue("polishBackupProvider", value.RawValue());
    }

    public string PolishBackupModel
    {
        get => GetString("polishBackupModel", ProviderId.OpenRouter.DefaultBackupChatModel());
        set => SetValue("polishBackupModel", value);
    }

    /// <summary>Spoken-language hint for STT; "" = auto-detect. (Key predates the UI language setting.)</summary>
    public string SttLanguage
    {
        get => GetString("language", "");
        set => SetValue("language", value);
    }

    public string Vocabulary
    {
        get => GetString("vocabulary", DefaultVocabulary);
        set => SetValue("vocabulary", value);
    }

    private const string DefaultVocabulary = "Claude, OpenRouter, SwiftUI, GitHub, Typeless";

    public string ExtraInstructions
    {
        get => GetString("extraInstructions", "");
        set => SetValue("extraInstructions", value);
    }

    /// <summary>Style's About me (WO-186), as it was typed; <see cref="AboutMe"/> is what's sent. Never logged.</summary>
    public string AboutMeName
    {
        get => GetString("aboutMeName", "");
        set => SetValue("aboutMeName", value);
    }

    public string AboutMeSignOff
    {
        get => GetString("aboutMeSignOff", "");
        set => SetValue("aboutMeSignOff", value);
    }

    public string AboutMeWork
    {
        get => GetString("aboutMeWork", "");
        set => SetValue("aboutMeWork", value);
    }

    /// <summary>Who is speaking (WO-186), as a mode's request and Ask's carry it.</summary>
    public AboutMe AboutMe => new(AboutMeName, AboutMeSignOff, AboutMeWork);

    public bool PlaySounds
    {
        get => GetBool("playSounds", true);
        set => SetValue("playSounds", value);
    }

    /// <summary>
    /// Whether an opentypeless:// link may start a dictation (see <see cref="AppLink"/>). Off until the user turns it on:
    /// any web page can open a link, and one that turns the microphone on mustn't work unasked.
    /// </summary>
    public bool LinksStartDictation
    {
        get => GetBool("linksStartDictation", false);
        set => SetValue("linksStartDictation", value);
    }

    public bool RestoreClipboard
    {
        get => GetBool("restoreClipboard", true);
        set => SetValue("restoreClipboard", value);
    }

    /// <summary>
    /// A dictation that goes to the clipboard because there's nowhere to type is also added to the Scratchpad (see
    /// <see cref="TypelessCore.ScratchpadCapture"/>).
    /// </summary>
    public bool SaveToScratchpad
    {
        get => GetBool("saveToScratchpad", true);
        set => SetValue("saveToScratchpad", value);
    }

    /// <summary>
    /// Whether a long dictation's "You said" is open in History's detail (WO-174): the same for every one, kept as it was last
    /// left, closed for someone who never touched it: what came of it comes first. How the window looks on this computer, not a setting:
    /// <see cref="SettingsTransfer"/> doesn't list it, so it's in no exported file and isn't synced, and nothing is told
    /// when it changes.
    /// </summary>
    public bool HistoryChangesOpen
    {
        get => GetBool("historyChangesOpen", false);
        set
        {
            lock (_lock)
            {
                if (GetBool("historyChangesOpen", false) == value) return;
                _store["historyChangesOpen"] = JsonValue.Create(value);
                Save();
            }
        }
    }

    /// <summary>Press Enter once the text is pasted, so a chat message or AI prompt is sent without touching the keyboard.</summary>
    public bool PressEnterAfterInsert
    {
        get => GetBool("pressEnterAfterInsert", false);
        set => SetValue("pressEnterAfterInsert", value);
    }

    /// <summary>
    /// Fit the spacing and capitalisation of pasted text to the text around the cursor (see InsertionJoiner). Safe on by
    /// default: a field that can't be read gets the text as it is.
    /// </summary>
    public bool FitToSurroundingText
    {
        get => GetBool("fitToSurroundingText", true);
        set => SetValue("fitToSurroundingText", value);
    }

    /// <summary>
    /// "New line" and "new paragraph" said on their own become line breaks (see <see cref="TypelessCore.SpokenLayout"/>). Off
    /// until the user turns it on: a command word said on its own in a list ("spaces, new line, tabs") becomes a break too.
    /// </summary>
    public bool SpokenLayoutCommands
    {
        get => GetBool("spokenLayoutCommands", false);
        set => SetValue("spokenLayoutCommands", value);
    }

    /// <summary>
    /// "Finish and send": the key that, pressed while recording, ends the dictation and sends it once it's pasted (see
    /// <see cref="TypelessCore.SendKey"/>). Off until the user picks one; a choice this version can't read is off too.
    /// </summary>
    public SendKey SendKey
    {
        get => SendKeys.Parse(GetString("sendKey", "off"));
        set => SetValue("sendKey", value.RawValue());
    }

    /// <summary>
    /// What happens to other apps' sound while recording (see OutputMute): the old "Mute audio while recording" switch
    /// (<c>muteWhileRecording</c>, kept in step for older versions) with the choice saved next to it (see
    /// <see cref="OtherAudios.Stored"/>).
    /// </summary>
    public OtherAudio OtherAudio
    {
        get => OtherAudios.Stored(GetBool("muteWhileRecording", false), GetString("otherAudio", ""));
        set
        {
            SetValue("otherAudio", value.Id());
            SetValue("muteWhileRecording", value.MuteSwitch());
        }
    }

    /// <summary>
    /// 1 to 6 pick one of the speaker's modes, and 0 plain dictation, while a dictation runs (WO-207, see
    /// <see cref="TypelessCore.ModeDigits"/>). Beside each mode's digit, for a keyboard where such keys mean something else.
    /// </summary>
    public bool ModeDigits
    {
        get => GetBool("modeDigits", true);
        set => SetValue("modeDigits", value);
    }

    public int MaxRecordingMinutes
    {
        get => GetInt("maxRecordingMinutes", 20);
        set => SetValue("maxRecordingMinutes", Math.Clamp(value, 1, 60));
    }

    /// <summary>
    /// "End hands-free after a pause" (WO-115, see <see cref="SilenceStop"/>): the seconds of silence after which a
    /// hands-free dictation ends by itself, as a second tap would; 0, the default, is Off. A value this version doesn't
    /// offer is Off too.
    /// </summary>
    public int HandsFreePause
    {
        get => SilenceStop.Choice(GetInt("handsFreePause", 0));
        set => SetValue("handsFreePause", SilenceStop.Choice(value));
    }

    public HistoryRetention HistoryRetention
    {
        get => Enum.TryParse<HistoryRetention>(GetString("historyRetention", ""), ignoreCase: true, out var value) ? value : HistoryRetention.Month;
        set => SetValue("historyRetention", value.ToString().ToLowerInvariant());
    }

    /// <summary>Learn vocabulary from the fixes the user makes to dictated text (see EditWatcher).</summary>
    public bool LearnFromEdits
    {
        get => GetBool("learnFromEdits", true);
        set => SetValue("learnFromEdits", value);
    }

    /// <summary>
    /// Learn how the user writes from their own texts, and add the note to the clean-up's preferences (see StyleLearner).
    /// Off by default: a sample of History goes to the clean-up provider.
    /// </summary>
    public bool LearnStyle
    {
        get => GetBool("learnStyle", false);
        set => SetValue("learnStyle", value);
    }

    /// <summary>The style note, learned or written by hand; used while <see cref="LearnStyle"/> is on.</summary>
    public string StyleNote
    {
        get => GetString("styleNote", "");
        set => SetValue("styleNote", value);
    }

    /// <summary>
    /// The note as it was last learned: a note that differs was edited by hand, and isn't replaced on its own (see
    /// <see cref="StyleLearning.IsDue"/>).
    /// </summary>
    public string StyleLearnedNote
    {
        get => GetString("styleLearnedNote", "");
        set => SetValue("styleLearnedNote", value);
    }

    /// <summary>Eligible dictations since the note was last learned (see <see cref="StyleLearning.RelearnEvery"/>).</summary>
    public int StyleNewDictations
    {
        get => GetInt("styleNewDictations", 0);
        set => SetValue("styleNewDictations", value);
    }

    /// <summary>
    /// Translation mode: holding the hotkey and pressing <see cref="TranslationChord"/> inserts that dictation translated
    /// (see <see cref="TranslationTarget"/>). Off until the user turns it on and picks a language.
    /// </summary>
    public bool TranslationEnabled
    {
        get => GetBool("translationEnabled", false);
        set => SetValue("translationEnabled", value);
    }

    /// <summary>
    /// A listed language's code (see <see cref="TypelessCore.TranslationLanguage"/>), or <see cref="OtherTranslationLanguage"/>
    /// for the one typed in <see cref="TranslationOtherLanguage"/>.
    /// </summary>
    public string TranslationLanguage
    {
        get => GetString("translationLanguage", TypelessCore.TranslationLanguage.English.Code());
        set => SetValue("translationLanguage", value);
    }

    public string TranslationOtherLanguage
    {
        get => GetString("translationOtherLanguage", "");
        set => SetValue("translationOtherLanguage", value);
    }

    public TranslationChord TranslationChord
    {
        get => TranslationChords.Parse(GetString("translationChord", "")) ?? TypelessCore.TranslationChord.Shift;
        set => SetValue("translationChord", value.RawValue());
    }

    /// <summary>
    /// Command mode: holding the hotkey and pressing <see cref="CommandChord"/> edits the text selected in the app in front
    /// by what is said (see <see cref="SelectionCommand"/>). Off until the user turns it on: while it's on, the chord's key
    /// pressed with the hotkey is kept from the app in front.
    /// </summary>
    public bool CommandModeEnabled
    {
        get => GetBool("commandModeEnabled", false);
        set => SetValue("commandModeEnabled", value);
    }

    /// <summary>
    /// One of the modifiers translation's chord is chosen from (see <see cref="TypelessCore.TranslationChord"/>); one
    /// translation mode also has is left to translation (see <see cref="SelectionCommand.ChordKeys"/>).
    /// </summary>
    public TranslationChord CommandChord
    {
        get => TranslationChords.Parse(GetString("commandChord", "")) ?? TypelessCore.TranslationChord.Control;
        set => SetValue("commandChord", value.RawValue());
    }

    /// <summary>Whether command mode's chord is the same as translation's, while both are on: then it does nothing.</summary>
    public bool CommandChordClashes => CommandModeEnabled && TranslationTarget != null && CommandChord == TranslationChord;

    /// <summary>What <see cref="TranslationLanguage"/> holds when the language is typed in.</summary>
    public const string OtherTranslationLanguage = "other";

    /// <summary>
    /// What a translation dictation is translated into; null while translation mode is off, or another language is picked
    /// without a name.
    /// </summary>
    public TranslationTarget? TranslationTarget => TranslationEnabled ? ChosenTranslationTarget : null;

    /// <summary>What Translate is set to, on or off (WO-216: its page tries it either way); null for another language without a name.</summary>
    public TranslationTarget? ChosenTranslationTarget =>
        TypelessCore.TranslationTarget.From(TranslationLanguage == OtherTranslationLanguage ? TranslationOtherLanguage : TranslationLanguage);

    /// <summary>
    /// Send the text around the cursor with the transcript, for the clean-up to spell names by (see CursorContextReader).
    /// Off by default: it goes to the clean-up provider.
    /// </summary>
    public bool UseCursorContext
    {
        get => GetBool("useCursorContext", false);
        set => SetValue("useCursorContext", value);
    }

    /// <summary>The microphone to record from, by endpoint ID; "" follows the default input.</summary>
    public string MicrophoneId
    {
        get => GetString("microphone", "");
        set => SetValue("microphone", value);
    }

    /// <summary>
    /// The microphones chosen by hand, newest first: while the chosen one isn't connected, the newest of these that is
    /// stands in for it (see <see cref="MicrophoneChoice"/>). This PC's own, never in a settings file.
    /// </summary>
    public IReadOnlyList<string> RecentMicrophones
    {
        get => GetString("recentMicrophones", "").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        set => SetValue("recentMicrophones", string.Join("\n", value));
    }

    /// <summary>Keep the microphone running between dictations, so recording starts at once with the moment before the key.</summary>
    public bool KeepMicrophoneWarm
    {
        get => GetBool("keepMicrophoneWarm", false);
        set => SetValue("keepMicrophoneWarm", value);
    }

    /// <summary>Show what's being said above the capsule while recording, recognised by Windows (see LivePreview).</summary>
    public bool LivePreview
    {
        get => GetBool("livePreview", false);
        set => SetValue("livePreview", value);
    }

    /// <summary>
    /// Where the recording capsule shows (see <see cref="HudPlacement"/>): the bottom of the screen, as it always was,
    /// unless the user picks another; a choice this version can't read is the bottom too.
    /// </summary>
    public HudPosition HudPosition
    {
        get => HudPositions.Parse(GetString("hudPosition", "bottom"));
        set => SetValue("hudPosition", value.RawValue());
    }

    /// <summary>Open the Home page when the app starts at sign-in (a manual launch always shows it).</summary>
    public bool ShowHomeAtLogin
    {
        get => GetBool("showHomeAtLogin", false);
        set => SetValue("showHomeAtLogin", value);
    }

    /// <summary>Clean up the transcript of a file transcribed from History (the switch in its import dialog), when clean-up is on.</summary>
    public bool FileCleanUp
    {
        get => GetBool("fileCleanUp", true);
        set => SetValue("fileCleanUp", value);
    }

    /// <summary>The typing speed "time saved" on the Home page is measured against.</summary>
    public int TypingWordsPerMinute
    {
        get => Math.Clamp(GetInt("typingWordsPerMinute", UsageTotals.DefaultTypingWordsPerMinute), 10, 300);
        set => SetValue("typingWordsPerMinute", Math.Clamp(value, 10, 300));
    }

    /// <summary>
    /// Remind when this month's spend nears and reaches <see cref="MonthlySpendLimit"/> (see <see cref="TypelessCore.SpendLimit"/>).
    /// Off by default; it never stops a dictation.
    /// </summary>
    public bool SpendLimitEnabled
    {
        get => GetBool("spendLimitEnabled", false);
        set => SetValue("spendLimitEnabled", value);
    }

    /// <summary>The monthly spending limit, in USD.</summary>
    public double MonthlySpendLimit
    {
        get => GetDouble("spendLimit", 10);
        set => SetValue("spendLimit", double.IsFinite(value) ? Math.Max(0, value) : 0);
    }

    /// <summary>The monthly spending limit in USD while it's on and a positive amount; null otherwise.</summary>
    public double? ActiveSpendLimit => SpendLimitEnabled && MonthlySpendLimit is var limit && double.IsFinite(limit) && limit > 0 ? limit : null;

    /// <summary>Which of this month's spending reminders were shown, so each comes once (see <see cref="TypelessCore.SpendLimit.State"/>).</summary>
    public SpendLimit.State SpendReminderState
    {
        get => SpendLimit.State.FromStored(GetString("spendReminder", ""));
        set => SetValue("spendReminder", value.Stored);
    }

    /// <summary>The first-launch guide has been shown (see Onboarding); it never comes back after that.</summary>
    public bool DidShowOnboarding
    {
        get => GetBool("didShowOnboarding", false);
        set => SetValue("didShowOnboarding", value);
    }

    /// <summary>
    /// Home's "Teach a mode" was taken up or closed, or a mode was made another way: it isn't offered again (WO-210, see
    /// <see cref="TeachMode"/>).
    /// </summary>
    public bool TeachModeSettled
    {
        get => GetBool("teachModeSettled", false);
        set => SetValue("teachModeSettled", value);
    }

    public bool DidEnableLaunchAtLoginByDefault
    {
        get => GetBool("didEnableLaunchAtLoginByDefault", false);
        set => SetValue("didEnableLaunchAtLoginByDefault", value);
    }

    /// <summary>Look for a new release once a day and download it in the background (see Updater).</summary>
    public bool AutoCheckUpdates
    {
        get => GetBool("autoCheckUpdates", true);
        set => SetValue("autoCheckUpdates", value);
    }

    /// <summary>Installs a downloaded update by itself, without a window (see <see cref="SilentUpdate"/>). Only while the checks are on.</summary>
    public bool AutoInstallUpdates
    {
        get => GetBool("autoInstallUpdates", false);
        set => SetValue("autoInstallUpdates", value);
    }

    /// <summary>When the install <see cref="InstallingUpdateVersion"/> names began, if nobody clicked for it.</summary>
    public DateTimeOffset? SilentUpdateSince
    {
        get => DateTimeOffset.TryParse(GetString("silentUpdateSince", ""), System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out var date) ? date : null;
        set => SetValue("silentUpdateSince", value?.ToString("o") ?? "");
    }

    /// <summary>How often a version failed to install by itself (<see cref="SilentUpdate.Failures"/>).</summary>
    public string SilentUpdateFailures
    {
        get => GetString("silentUpdateFailures", "");
        set => SetValue("silentUpdateFailures", value);
    }

    /// <summary>Downloads that need a newer Windows (<see cref="UpdateCheck.NeedingNewerSystem"/>).</summary>
    public string UpdatesNeedingNewerSystem
    {
        get => GetString("updatesNeedingNewerSystem", "");
        set => SetValue("updatesNeedingNewerSystem", value);
    }

    /// <summary>The version that came by itself, until Home has said so.</summary>
    public string SilentlyUpdatedTo
    {
        get => GetString("silentlyUpdatedTo", "");
        set => SetValue("silentlyUpdatedTo", value);
    }

    public DateTimeOffset? LastUpdateCheck
    {
        get => DateTimeOffset.TryParse(GetString("lastUpdateCheck", ""), System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out var date) ? date : null;
        set => SetValue("lastUpdateCheck", value?.ToString("o") ?? "");
    }

    /// <summary>
    /// From when on a recording without its record is one that was lost. Before, a delete that couldn't finish left the same
    /// behind without a mark (<see cref="HistoryFolders.Discard"/>), and what the user deleted mustn't come back. Set the first
    /// time it's asked for.
    /// </summary>
    public DateTimeOffset LostRecordsSince
    {
        get
        {
            if (DateTimeOffset.TryParse(GetString("lostRecordsSince", ""), System.Globalization.CultureInfo.InvariantCulture,
                                        System.Globalization.DateTimeStyles.None, out var since)) return since;
            var now = DateTimeOffset.Now;
            SetValue("lostRecordsSince", now.ToString("o"));
            return now;
        }
    }

    /// <summary>A version the user chose to skip; automatic checks don't offer it.</summary>
    public string SkippedUpdateVersion
    {
        get => GetString("skippedUpdateVersion", "");
        set => SetValue("skippedUpdateVersion", value);
    }

    /// <summary>The version being installed when the app quit, to tell after the restart whether it worked.</summary>
    public string InstallingUpdateVersion
    {
        get => GetString("installingUpdateVersion", "");
        set => SetValue("installingUpdateVersion", value);
    }

    // MARK: Providers

    /// <summary>The key requests use: OPENROUTER_API_KEY, when set, in place of the saved OpenRouter key.</summary>
    public string ApiKey(ProviderId id)
    {
        // A provider just removed has no key as far as the app goes, though it stays saved until Undo runs out (WO-71).
        if (_removals.Contains(id.RawValue())) return "";
        if (id == ProviderId.OpenRouter && OpenRouterKeyFromEnvironment is { } env) return env;
        return SavedApiKey(id);
    }

    /// <summary>The key saved in Settings, which is what a key field shows and edits, so OPENROUTER_API_KEY is never saved.</summary>
    public string SavedApiKey(ProviderId id)
    {
        if (_removals.Contains(id.RawValue())) return "";
        lock (_lock) return _apiKeys.GetValueOrDefault(id.RawValue(), "");
    }

    public static string? OpenRouterKeyFromEnvironment =>
        Environment.GetEnvironmentVariable("OPENROUTER_API_KEY") is { Length: > 0 } env ? env : null;

    /// <summary>
    /// Saves the key. False when Credential Manager refused it: the key still works until the app quits, but the
    /// caller should say it wasn't saved. It's tried again meanwhile (<see cref="ReadAgain"/>).
    /// </summary>
    public bool SetApiKey(string key, ProviderId id)
    {
        var trimmed = key.Trim();
        bool saved;
        lock (_lock)
        {
            if (_apiKeys.GetValueOrDefault(id.RawValue(), "") == trimmed) return true;
            if (trimmed.Length == 0) _apiKeys.Remove(id.RawValue()); else _apiKeys[id.RawValue()] = trimmed;
            _unsavedKeys ??= new Dictionary<string, string>();
            _unsavedKeys[id.RawValue()] = trimmed;
            saved = SaveKeys();
        }
        if (!saved) ScheduleRead(0);
        Raise("ApiKeys");
        return saved;
    }

    /// <summary>
    /// Saves the keys changed since the last time that worked, on top of what's stored now, not only what was read at
    /// launch, so a key never read here isn't erased. False, and nothing written, when what's stored can't be read, or when
    /// the change was refused. With <see cref="_lock"/> held.
    /// </summary>
    private bool SaveKeys()
    {
        if (_unsavedKeys is not { } changes) return true;
        if (Credentials.Load() is not { } stored) return false;
        foreach (var (name, key) in LateRead.Keys(stored, changes)) _apiKeys.TryAdd(name, key);
        if (changes.Count > 0 && !Credentials.Save(new Dictionary<string, string>(_apiKeys))) return false;
        _unsavedKeys = null;
        return true;
    }

    public string BaseUrl(ProviderId id)
    {
        lock (_lock)
        {
            return _store["baseURLs"] is JsonObject urls && urls[id.RawValue()] is JsonValue v && v.TryGetValue<string>(out var url)
                ? url
                : id.DefaultBaseUrl();
        }
    }

    public void SetBaseUrl(string url, ProviderId id)
    {
        var trimmed = url.Trim();
        lock (_lock)
        {
            if (_store["baseURLs"] is not JsonObject urls)
            {
                urls = new JsonObject();
                _store["baseURLs"] = urls;
            }
            if (trimmed.Length == 0 || trimmed == id.DefaultBaseUrl()) urls.Remove(id.RawValue()); else urls[id.RawValue()] = trimmed;
            Save();
        }
        Raise("BaseUrls");
    }

    public ProviderEndpoint? Endpoint(ProviderId id)
    {
        var raw = BaseUrl(id).Trim('/', ' ');
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var url) || !url.Scheme.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrEmpty(url.Host))
        {
            return null;
        }
        return new ProviderEndpoint(id, url, ApiKey(id));
    }

    public bool IsConfigured(ProviderId id) => Endpoint(id) != null && (!id.RequiresKey() || ApiKey(id).Length > 0);

    /// <summary>Whether a step uses this provider: speech to text, clean-up, or either's backup (while switched on).</summary>
    public bool IsInUse(ProviderId id) =>
        SttProvider == id || (PolishEnabled && PolishProvider == id) || (SttBackupEnabled && SttBackupProvider == id)
        || (PolishEnabled && PolishBackupEnabled && PolishBackupProvider == id);

    /// <summary>
    /// Providers added on the Providers page that have no key or address of their own yet (a local server, say), by raw
    /// value, so the page keeps showing them.
    /// </summary>
    public IReadOnlyList<string> AddedProviders
    {
        get
        {
            lock (_lock)
            {
                return _store["addedProviders"] is JsonArray list
                    ? list.Select(n => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null).OfType<string>().ToList()
                    : [];
            }
        }
    }

    /// <summary>Whether the Providers page lists this provider: one in use, with a key or an address of its own, or added there.</summary>
    public bool IsSetUp(ProviderId id)
    {
        if (_removals.Contains(id.RawValue()) && !IsInUse(id)) return false;
        if (IsInUse(id) || ApiKey(id).Length > 0 || AddedProviders.Contains(id.RawValue())) return true;
        lock (_lock) return _store["baseURLs"] is JsonObject urls && urls.ContainsKey(id.RawValue());
    }

    /// <summary>Lists a provider on the Providers page, to fill in its key or address.</summary>
    public void AddProvider(ProviderId id)
    {
        // Added again while its removal waits: the removal goes through first, so it comes back fresh.
        if (_removals.Undo(id.RawValue()))
        {
            Forget(id.RawValue());
            Raise("PendingRemovals");
        }
        var added = AddedProviders;
        if (added.Contains(id.RawValue())) return;
        SetNode("addedProviders", new JsonArray(added.Append(id.RawValue()).Select(s => (JsonNode)JsonValue.Create(s)!).ToArray()), "AddedProviders");
    }

    /// <summary>Providers just removed whose Undo still stands (WO-71).</summary>
    private readonly PendingRemovals _removals = new();
    /// <summary>Carries out the next removal when its Undo runs out; on a pool thread (the handlers of PropertyChanged dispatch).</summary>
    private System.Threading.Timer? _removalTimer;
    private readonly object _removalTimerLock = new();

    /// <summary>
    /// Takes a provider off the Providers page (WO-71): at once as far as the app goes, but its key, address and place are
    /// forgotten only when Undo runs out (<see cref="PendingRemovals.UndoWindow"/>) or the app quits, so
    /// <see cref="UndoRemoval"/> brings all of it back. Not one a step uses.
    /// </summary>
    /// <returns>Whether it's now waiting for its Undo to run out.</returns>
    public bool RemoveProvider(ProviderId id)
    {
        if (IsInUse(id) || _removals.Contains(id.RawValue())) return false;
        _removals.Add(id.RawValue(), DateTimeOffset.UtcNow);
        ScheduleRemovals();
        Raise("PendingRemovals");
        Raise("ApiKeys");
        return true;
    }

    /// <summary>Undo for a provider just removed: nothing saved had changed, so its row, key and address are as they were.</summary>
    public void UndoRemoval(ProviderId id)
    {
        if (!_removals.Undo(id.RawValue())) return;
        Raise("PendingRemovals");
        Raise("ApiKeys");
    }

    public bool IsPendingRemoval(ProviderId id) => _removals.Contains(id.RawValue());

    /// <summary>The provider removed last whose Undo hasn't run out: what Ctrl+Z on the Providers page brings back (WO-79).</summary>
    public ProviderId? NewestPendingRemoval =>
        _removals.Newest is { } newest
            ? ProviderIdExtensions.All.Cast<ProviderId?>().FirstOrDefault(p => p!.Value.RawValue() == newest)
            : null;

    /// <summary>The timer, set for the first removal due.</summary>
    private void ScheduleRemovals()
    {
        lock (_removalTimerLock)
        {
            _removalTimer?.Dispose();
            _removalTimer = null;
            if (_removals.NextDeadline is not { } next) return;
            var wait = next - DateTimeOffset.UtcNow + TimeSpan.FromMilliseconds(50);
            if (wait < TimeSpan.Zero) wait = TimeSpan.Zero;
            _removalTimer = new System.Threading.Timer(_ => ExpireRemovals(), null, wait, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>Carries out the removals whose Undo has run out, then waits for the next.</summary>
    private void ExpireRemovals()
    {
        var due = _removals.Expire(DateTimeOffset.UtcNow, this);
        ScheduleRemovals();
        if (due.Count > 0) Raise("PendingRemovals");
    }

    /// <summary>Carries out every removal still waiting (the app is quitting).</summary>
    public void CommitPendingRemovals()
    {
        lock (_removalTimerLock)
        {
            _removalTimer?.Dispose();
            _removalTimer = null;
        }
        if (_removals.ExpireAll(this).Count > 0) Raise("PendingRemovals");
    }

    /// <summary>
    /// Forgets a removed provider for good: its key (deleted from Credential Manager), its address and its place on the
    /// page. One a step was switched to meanwhile is kept as it is. A key Credential Manager refused to forget is logged.
    /// </summary>
    public void Forget(string provider)
    {
        if (ProviderIdExtensions.All.Cast<ProviderId?>().FirstOrDefault(p => p!.Value.RawValue() == provider) is not { } id) return;
        if (IsInUse(id)) return;
        if (!SetApiKey("", id)) AppLog.Debug("credentials", "a removed provider's key could not be deleted");
        SetBaseUrl("", id);
        var added = AddedProviders.Where(s => s != id.RawValue()).Select(s => (JsonNode)JsonValue.Create(s)!).ToArray();
        SetNode("addedProviders", new JsonArray(added), "AddedProviders");
    }

    public ProviderEndpoint? SttEndpoint => Endpoint(SttProvider);
    public ProviderEndpoint? PolishEndpoint => Endpoint(PolishProvider);

    /// <summary>Switching provider swaps in that provider's default model, since model IDs aren't portable.</summary>
    public void SelectSttProvider(ProviderId id)
    {
        // A provider whose removal waits keeps its key for the step at once (WO-79), rather than none for up to 10 s.
        UndoRemoval(id);
        if (id == SttProvider) return;
        SttProvider = id;
        SttModel = id.DefaultSttModel();
    }

    public void SelectPolishProvider(ProviderId id)
    {
        // A provider whose removal waits keeps its key for the step at once (WO-79), rather than none for up to 10 s.
        UndoRemoval(id);
        if (id == PolishProvider) return;
        PolishProvider = id;
        PolishModel = id.DefaultChatModel();
    }

    /// <summary>The backup speech-to-text route, when switched on, configured, and actually different from the primary.</summary>
    public ProviderEndpoint? SttBackupEndpoint
    {
        get
        {
            var model = SttBackupModel.Trim();
            if (!SttBackupEnabled || model.Length == 0 || !SttBackupProvider.SupportsStt() || !IsConfigured(SttBackupProvider)
                || (SttBackupProvider == SttProvider && model == SttModel.Trim())) return null;
            return Endpoint(SttBackupProvider);
        }
    }

    public void SelectSttBackupProvider(ProviderId id)
    {
        // A provider whose removal waits keeps its key for the step at once (WO-79), rather than none for up to 10 s.
        UndoRemoval(id);
        if (id == SttBackupProvider) return;
        SttBackupProvider = id;
        SttBackupModel = id.DefaultBackupSttModel();
    }

    /// <summary>The backup route, when switched on, configured, and actually different from the primary.</summary>
    public ProviderEndpoint? PolishBackupEndpoint
    {
        get
        {
            var model = PolishBackupModel.Trim();
            if (!PolishBackupEnabled || model.Length == 0 || !IsConfigured(PolishBackupProvider)
                || (PolishBackupProvider == PolishProvider && model == PolishModel.Trim())) return null;
            return Endpoint(PolishBackupProvider);
        }
    }

    public void SelectPolishBackupProvider(ProviderId id)
    {
        // A provider whose removal waits keeps its key for the step at once (WO-79), rather than none for up to 10 s.
        UndoRemoval(id);
        if (id == PolishBackupProvider) return;
        PolishBackupProvider = id;
        PolishBackupModel = id.DefaultBackupChatModel();
    }

    // MARK: Action shortcuts

    /// <summary>The shortcut the user gave <paramref name="action"/> (see <see cref="ShortcutAction"/>); none by default.</summary>
    public Hotkey? Shortcut(ShortcutAction action)
    {
        lock (_lock)
        {
            if ((_store["shortcuts"] as JsonObject)?[action.RawValue()] is JsonObject obj)
            {
                try
                {
                    return obj.Deserialize<Hotkey>();
                }
                catch (JsonException) { }
            }
        }
        return null;
    }

    /// <summary>
    /// Null clears it. Saved under "shortcuts" by the action's name, as on macOS; one saved by a newer version for an
    /// action this one doesn't know is left as it is.
    /// </summary>
    public void SetShortcut(ShortcutAction action, Hotkey? hotkey)
    {
        lock (_lock)
        {
            if (_store["shortcuts"] is not JsonObject shortcuts)
            {
                shortcuts = new JsonObject();
                _store["shortcuts"] = shortcuts;
            }
            if (hotkey is null) shortcuts.Remove(action.RawValue());
            else shortcuts[action.RawValue()] = JsonSerializer.SerializeToNode(hotkey);
            Save();
        }
        Raise(nameof(Shortcuts));
    }

    /// <summary>
    /// The actions' shortcuts, as the hotkey hook matches keys against them. A custom mode's slot only while a mode that's
    /// on is bound to it (WO-124): an off mode's keys go to the app in front as they did before.
    /// </summary>
    public ShortcutMap Shortcuts => MapOfShortcuts(onModesOnly: true);

    /// <summary>
    /// Every action's shortcut, a custom mode's slot even while its mode is off: what Modes checks a new key
    /// against, so turning a mode on never finds its key taken.
    /// </summary>
    public ShortcutMap RecordedShortcuts => MapOfShortcuts(onModesOnly: false);

    private ShortcutMap MapOfShortcuts(bool onModesOnly)
    {
        var modes = CustomModes;
        var slots = CustomModeSlots;
        var chords = new Dictionary<ShortcutAction, KeyChord>();
        foreach (var action in ShortcutActions.All)
        {
            if (action.CustomSlot() is { } slot)
            {
                var bound = slots.TryGetValue(slot, out var id) ? modes.Find(m => m.Id == id) : null;
                if (bound is null || (onModesOnly && !bound.IsOn)) continue;
            }
            if (Shortcut(action) is { } hotkey) chords[action] = hotkey.Chord;
        }
        return new ShortcutMap(chords);
    }

    // MARK: Custom modes (WO-124)

    /// <summary>
    /// The speaker's own modes (see <see cref="TypelessCore.CustomModes"/>), in the speaker's order (WO-188: as they were
    /// made until one is moved), which every list of them follows; at most 6.
    /// </summary>
    public List<CustomMode> CustomModes
    {
        get
        {
            lock (_lock)
            {
                var modes = TypelessCore.CustomModes.Decode(_store["customModes"]).Modes;
                if (_unfinishedCustomMode is { } blank && modes.Count < TypelessCore.CustomModes.Limit) modes.Add(blank.Mode);
                return modes;
            }
        }
    }

    /// <summary>
    /// A mode made blank that has no instruction of the speaker's yet (WO-188), and its slot: it's among
    /// <see cref="CustomModes"/>, so its editor works as any mode's, but isn't saved until it has one or its editor is left
    /// with it kept (<see cref="FinishCustomMode"/>), so quitting leaves nothing behind and the sync folder never sees it.
    /// As macOS' <c>unfinishedCustomMode</c>. With <see cref="_lock"/> held.
    /// </summary>
    private (CustomMode Mode, int Slot)? _unfinishedCustomMode;

    /// <summary>
    /// Which mode each key slot (1 to 6, <see cref="ShortcutAction.CustomMode1"/> …) is bound to, by the mode's ID. The
    /// keys themselves are the slots' shortcuts, under "shortcuts".
    /// </summary>
    public Dictionary<int, string> CustomModeSlots
    {
        get
        {
            var slots = new Dictionary<int, string>();
            lock (_lock)
            {
                if (_store["customModeSlots"] is JsonObject stored)
                {
                    foreach (var (key, value) in stored)
                    {
                        if (int.TryParse(key, out var slot) && value is JsonValue v && v.TryGetValue<string>(out var id)) slots[slot] = id;
                    }
                }
                if (_unfinishedCustomMode is { } blank) slots.TryAdd(blank.Slot, blank.Mode.Id);
            }
            return TypelessCore.CustomModes.BoundSlots(slots, CustomModes);
        }
    }

    /// <summary>The mode bound to key slot <paramref name="slot"/>, on or off; null when none is.</summary>
    public CustomMode? CustomModeIn(int slot) =>
        CustomModeSlots.TryGetValue(slot, out var id) ? CustomModes.Find(m => m.Id == id) : null;

    /// <summary>The mode with this ID; null once it's deleted.</summary>
    public CustomMode? CustomModeById(string? id) => id is null ? null : CustomModes.Find(m => m.Id == id);

    /// <summary>The key slot of the mode with this ID; null for none.</summary>
    public int? SlotOf(string id)
    {
        foreach (var (slot, bound) in CustomModeSlots)
        {
            if (bound == id) return slot;
        }
        return null;
    }

    /// <summary>
    /// Adds a mode, on and bound to the first free slot (its key still to be recorded). Null, and nothing added, when it
    /// can't be one (see <see cref="TypelessCore.CustomModes.Validate"/>). <paramref name="unfinished"/>: made blank, and not
    /// saved yet.
    /// </summary>
    public CustomMode? AddCustomMode(string name, string instruction, bool unfinished = false)
    {
        var modes = CustomModes;
        var slots = CustomModeSlots;
        if (TypelessCore.CustomModes.Validate(name, instruction, modes) is not null
            || TypelessCore.CustomModes.FreeSlot(slots) is not { } slot) return null;
        var mode = CustomMode.New(TypelessCore.CustomModes.TrimmedName(name), TypelessCore.CustomModes.TrimmedInstruction(instruction));
        modes.Add(mode);
        slots[slot] = mode.Id;
        // A key left on the free slot by a mode deleted long ago isn't this one's.
        if (ShortcutActions.CustomMode(slot) is { } action) SetShortcut(action, null);
        lock (_lock) _unfinishedCustomMode = unfinished ? (mode, slot) : null;
        SaveCustomModes(modes, slots);
        return mode;
    }

    /// <summary>Whether the mode with this ID was made blank and has no instruction yet (WO-188).</summary>
    public bool IsUnfinished(string id)
    {
        lock (_lock) return _unfinishedCustomMode?.Mode.Id == id;
    }

    /// <summary>A mode made blank is kept as it is now (WO-188): saved from here on.</summary>
    public void FinishCustomMode(string id)
    {
        var modes = CustomModes;
        var slots = CustomModeSlots;
        lock (_lock)
        {
            if (_unfinishedCustomMode?.Mode.Id != id) return;
            _unfinishedCustomMode = null;
        }
        SaveCustomModes(modes, slots);
    }

    /// <summary>Moves the mode with this ID <paramref name="steps"/> places down the list, up when negative (WO-188); false when it can't go there.</summary>
    public bool MoveCustomMode(string id, int steps)
    {
        var modes = CustomModes;
        if (!ModeList.CanMove(id, steps, modes)) return false;
        SaveCustomModes(ModeList.Moved(id, steps, modes), CustomModeSlots);
        return true;
    }

    /// <summary>Puts the mode with this ID at the place <paramref name="to"/> of the list, as a drag drops it (WO-216); false when it's there already.</summary>
    public bool PlaceCustomMode(string id, int to)
    {
        var modes = CustomModes;
        var after = ModeList.MovedTo(id, to, modes);
        if (after.SequenceEqual(modes)) return false;
        SaveCustomModes(after, CustomModeSlots);
        return true;
    }

    /// <summary>
    /// Adds a copy of the mode with this ID right after it (WO-202, <see cref="ModeList.Duplicating"/>), bound to the first free
    /// slot, its key still to be recorded. Null, and nothing added, when there are as many modes as there can be.
    /// </summary>
    public CustomMode? DuplicateCustomMode(string id)
    {
        var slots = CustomModeSlots;
        var copyId = Guid.NewGuid().ToString().ToUpperInvariant();
        if (ModeList.Duplicating(id, copyId, CustomModes) is not { } modes
            || TypelessCore.CustomModes.FreeSlot(slots) is not { } slot) return null;
        slots[slot] = copyId;
        // A key left on the free slot by a mode deleted long ago isn't this one's.
        if (ShortcutActions.CustomMode(slot) is { } action) SetShortcut(action, null);
        SaveCustomModes(modes, slots);
        return modes.Find(mode => mode.Id == copyId);
    }

    /// <summary>Changes the mode with <paramref name="mode"/>'s ID to it, trimmed; false, and nothing changed, when it can't be one.</summary>
    public bool UpdateCustomMode(CustomMode mode)
    {
        var modes = CustomModes;
        var index = modes.FindIndex(m => m.Id == mode.Id);
        if (index < 0 || TypelessCore.CustomModes.Validate(mode.Name, mode.Instruction, modes, mode.Id) is not null) return false;
        // Its model (WO-161) is the clean-up provider's when it was changed just now (WO-166).
        modes[index] = TypelessCore.CustomModes.Updated(mode, modes[index], PolishProvider);
        SaveCustomModes(modes, CustomModeSlots);
        return true;
    }

    /// <summary>Turns the mode with this ID on or off.</summary>
    public void SetCustomModeOn(string id, bool on)
    {
        var modes = CustomModes;
        var index = modes.FindIndex(m => m.Id == id);
        if (index < 0 || modes[index].IsOn == on) return;
        modes[index] = modes[index] with { IsOn = on };
        SaveCustomModes(modes, CustomModeSlots);
    }

    /// <summary>A deleted mode, with its slot and key, for Undo (see <see cref="RestoreCustomMode"/>).</summary>
    public sealed record CustomModeRemoval(UndoableRemoval<CustomMode> Removal, int? Slot, Hotkey? Key);

    /// <summary>Deletes the mode with this ID, freeing its slot and its key; what it returns puts them back.</summary>
    public CustomModeRemoval? DeleteCustomMode(string id)
    {
        var modes = CustomModes;
        var slots = CustomModeSlots;
        var bound = SlotOf(id);
        var action = bound is { } b ? ShortcutActions.CustomMode(b) : null;
        var key = action is { } a ? Shortcut(a) : null;
        if (UndoableRemoval<CustomMode>.RemoveFirst(modes, m => m.Id == id, DateTimeOffset.Now) is not { } removal) return null;
        if (bound is { } freed) slots.Remove(freed);
        if (action is { } cleared) SetShortcut(cleared, null);
        SaveCustomModes(modes, slots);
        return new CustomModeRemoval(removal, bound, key);
    }

    /// <summary>
    /// Undo for <see cref="DeleteCustomMode"/>: the mode back at its place, on its slot with its key while they're free;
    /// false when Undo ran out, or it can't go back (6 modes again, or its name taken).
    /// </summary>
    public bool RestoreCustomMode(CustomModeRemoval removed)
    {
        var modes = CustomModes;
        var slots = CustomModeSlots;
        var mode = removed.Removal.Item;
        if (TypelessCore.CustomModes.Validate(mode.Name, mode.Instruction, modes) is not null) return false;
        if (removed.Removal.Restore(modes, DateTimeOffset.Now, (x, y) => x.Id == y.Id) is null) return false;
        var ownSlot = removed.Slot is { } old && !slots.ContainsKey(old) ? old : (int?)null;
        if ((ownSlot ?? TypelessCore.CustomModes.FreeSlot(slots)) is not { } slot) return false;
        slots[slot] = mode.Id;
        SaveCustomModes(modes, slots);
        if (ShortcutActions.CustomMode(slot) is { } action)
        {
            Hotkey? key = null;
            if (removed.Slot == slot && removed.Key is { } saved
                && RecordedShortcuts.Conflict(saved.Chord, action, Hotkey.Chord, Hotkey.VK_ESCAPE) is null) key = saved;
            SetShortcut(action, key);
        }
        return true;
    }

    private bool HasSavedModes
    {
        get { lock (_lock) return TypelessCore.CustomModes.Decode(_store["customModes"]).Modes.Count > 0; }
    }

    private void SaveCustomModes(List<CustomMode> modes, Dictionary<int, string> slots)
    {
        bool blankShown;
        lock (_lock)
        {
            blankShown = _unfinishedCustomMode != null;
            // A blank mode is one of the speaker's as soon as it has an instruction of theirs (WO-188); until then it's
            // followed here and left out of what's saved.
            if (_unfinishedCustomMode is { } blank)
            {
                var now = modes.Find(mode => mode.Id == blank.Mode.Id);
                _unfinishedCustomMode = now is null || now.Instruction != blank.Mode.Instruction ? null : (now, blank.Slot);
                modes = modes.Where(mode => mode.Id != _unfinishedCustomMode?.Mode.Id).ToList();
            }
        }
        var bound = TypelessCore.CustomModes.BoundSlots(slots, modes);
        var stored = new JsonObject();
        foreach (var (slot, id) in bound.OrderBy(pair => pair.Key)) stored[slot.ToString(System.Globalization.CultureInfo.InvariantCulture)] = id;
        // Whoever has a mode, or deletes the last one, knows of them: Home doesn't offer one any more (WO-210).
        if (!TeachModeSettled && (modes.Count > 0 || HasSavedModes)) TeachModeSettled = true;
        SetNode("customModes", TypelessCore.CustomModes.Encode(modes), nameof(CustomModes));
        SetNode("customModeSlots", stored, nameof(CustomModeSlots));
        // What's saved doesn't tell of a blank one that came, changed or went.
        if (blankShown) Raise(nameof(CustomModes));
        // The hook's map leaves out the slots of modes that are off or gone.
        Raise(nameof(Shortcuts));
    }

    /// <summary>
    /// How many modes the sync folder may leave here (WO-199): a blank one that's being written has a place of its own.
    /// </summary>
    public int SyncModeLimit
    {
        get { lock (_lock) return TypelessCore.CustomModes.Limit - (_unfinishedCustomMode is null ? 0 : 1); }
    }

    /// <summary>The modes the sync folder shares (WO-199): all but a blank one that's being written (WO-188).</summary>
    public List<CustomMode> SyncedModes
    {
        get { lock (_lock) return TypelessCore.CustomModes.Decode(_store["customModes"]).Modes; }
    }

    /// <summary>
    /// The modes a sync leaves here, in their order (WO-199). Each keeps its slot and key; one that became another's
    /// (<paramref name="joined"/>) gives them to that one, one that's gone frees them, and one that came has a slot and no key
    /// (<see cref="SyncFolder.ModeSlots"/>). A blank mode that's being written stays after them: its editor is open.
    /// </summary>
    private void ReplaceSyncedModes(List<CustomMode> modes, IReadOnlyDictionary<string, string>? joined)
    {
        var list = TypelessCore.CustomModes.WithModelProviders(modes, PolishProvider);
        lock (_lock)
            if (_unfinishedCustomMode is { } blank) list.Add(blank.Mode);
        var (slots, cleared) = SyncFolder.ModeSlots(CustomModeSlots, list.Select(mode => mode.Id).ToList(), joined);
        foreach (var slot in cleared)
            if (ShortcutActions.CustomMode(slot) is { } action && Shortcut(action) is not null) SetShortcut(action, null);
        SaveCustomModes(list, slots);
    }

    // MARK: OpenRouter hosts

    /// <summary>The OpenRouter host (endpoint tag) to ask first for this clean-up model, or null to let OpenRouter pick the fastest.</summary>
    public string? OpenRouterHost(string model)
    {
        lock (_lock)
            return (_store["openRouterHosts"] as JsonObject)?[model.Trim()] is JsonValue v && v.TryGetValue<string>(out var host)
                && host.Length > 0 ? host : null;
    }

    public void SetOpenRouterHost(string? host, string model)
    {
        model = model.Trim();
        if (model.Length == 0) return;
        lock (_lock)
        {
            if (_store["openRouterHosts"] is not JsonObject hosts)
            {
                hosts = new JsonObject();
                _store["openRouterHosts"] = hosts;
            }
            if (string.IsNullOrWhiteSpace(host)) hosts.Remove(model); else hosts[model] = host.Trim();
            Save();
        }
        Raise("OpenRouterHosts");
    }

    // MARK: App profiles

    /// <summary>Settings for particular apps, by executable name, applied to a dictation started in them (see AppProfile). None at first.</summary>
    public List<AppProfile> AppProfiles
    {
        get
        {
            if (_sampleProfiles is { } samples) return samples.ToList();
            lock (_lock) return AppProfile.ListFromJson(_store["appProfiles"]);
        }
        private set
        {
            if (_sampleProfiles != null)
            {
                _sampleProfiles = value.ToList();
                Raise(nameof(AppProfiles));
                return;
            }
            SetNode("appProfiles", AppProfile.ListToJson(value));
        }
    }

    /// <summary>Set for the UI snapshots: these profiles are shown in place of the saved ones, and nothing about them is saved.</summary>
    private List<AppProfile>? _sampleProfiles;

    /// <summary>For the UI snapshots: shows these profiles in place of the saved ones, which stay as they are.</summary>
    public void ShowSampleAppProfiles(IEnumerable<AppProfile> profiles) => _sampleProfiles = profiles.ToList();

    /// <summary>
    /// For the UI snapshots (WO-125): these modes in place of the speaker's, bound to slots 1, 2, … with
    /// <paramref name="keys"/> (null: no key). They're stored settings (in the scenario's own data folder), so the action
    /// returned puts the modes, their slots and the slots' keys back. As macOS' <c>showSnapshotModes</c>.
    /// </summary>
    public Action ShowSnapshotModes(IReadOnlyList<CustomMode> modes, IReadOnlyList<Hotkey?> keys)
    {
        var savedModes = CustomModes;
        var savedSlots = CustomModeSlots;
        var actions = Enumerable.Range(1, TypelessCore.CustomModes.Limit)
            .Select(slot => ShortcutActions.CustomMode(slot)).OfType<ShortcutAction>().ToList();
        var savedKeys = actions.Select(Shortcut).ToList();
        var shown = modes.Take(TypelessCore.CustomModes.Limit).ToList();
        var slots = new Dictionary<int, string>();
        for (var index = 0; index < shown.Count; index++) slots[index + 1] = shown[index].Id;
        SaveCustomModes(shown, slots);
        for (var index = 0; index < actions.Count; index++) SetShortcut(actions[index], index < keys.Count ? keys[index] : null);
        return () =>
        {
            SaveCustomModes(savedModes, savedSlots);
            for (var index = 0; index < actions.Count; index++) SetShortcut(actions[index], savedKeys[index]);
        };
    }

    /// <summary>
    /// For the UI snapshots' crowded pictures (WO-51): far more terms, learned terms, snippets and apps than anyone starts
    /// with. The apps are samples (never saved); the rest are stored settings (in the scenario's own data folder), so the
    /// action returned puts them back once the pictures are taken. As macOS' <c>showCrowdedSamples</c>.
    /// </summary>
    public Action ShowCrowdedSamples(IEnumerable<string> vocabulary, List<string> starred, List<LearnedTerm> learned, List<Snippet> snippets,
                                     IEnumerable<AppProfile> profiles)
    {
        var saved = (Vocabulary, LearnedTerms, Snippets, _sampleProfiles, StoredStars);
        StoredStars = WordList.Stars(starred);
        Vocabulary = string.Join(", ", vocabulary);
        LearnedTerms = learned;
        Snippets = snippets;
        ShowSampleAppProfiles(profiles);
        return () =>
        {
            Vocabulary = saved.Vocabulary;
            LearnedTerms = saved.LearnedTerms;
            Snippets = saved.Snippets;
            _sampleProfiles = saved._sampleProfiles;
            StoredStars = saved.StoredStars;
        };
    }

    /// <summary>
    /// <c>style-snippets-&lt;lang&gt;.png</c> (WO-94): the snippets shown as <paramref name="samples"/>, as
    /// <see cref="ShowCrowdedSamples"/> does; the action puts the user's back.
    /// </summary>
    public Action ShowSampleSnippets(List<Snippet> samples)
    {
        var saved = Snippets;
        Snippets = samples;
        return () => Snippets = saved;
    }

    /// <summary>Common chat, mail and coding apps get the clean-up strength recommended for their kind (see <see cref="RecommendedApps"/>).</summary>
    public bool RecommendedAppSettings
    {
        get => GetBool("recommendedAppSettings", true);
        set => SetValue("recommendedAppSettings", value);
    }

    /// <summary>The global settings, as the global strength has them, before <see cref="Reachable"/>.</summary>
    private DictationSettings UnreachableGlobalSettings =>
        new DictationSettings(true, PressEnterAfterInsert, SttLanguage,
                              StyleLearning.Compose(ExtraInstructions, LearnStyle ? StyleNote : "")).WithStrength(PolishStrength);

    /// <summary>What a dictation runs with when no profile applies.</summary>
    public DictationSettings GlobalDictationSettings => Reachable(UnreachableGlobalSettings);

    /// <summary>What a dictation started in the app with this executable name ("slack.exe") runs with.</summary>
    public DictationSettings DictationSettingsForApp(string? executable) =>
        Reachable(UnreachableGlobalSettings.Applying(AppProfile.Matching(executable, AppProfiles), executable, RecommendationFor(executable)));

    /// <summary>
    /// What a dictation started in the browser <paramref name="executable"/> on <paramref name="host"/> runs with (WO-209):
    /// the website's settings; null when it has none, so the browser's own stay.
    /// </summary>
    public DictationSettings? DictationSettingsForSite(string? host, string? executable) =>
        WebSite.Matching(host, AppProfiles) is { } site ? Reachable(UnreachableGlobalSettings.Applying(site, executable)) : null;

    /// <summary>
    /// What a retry of a dictation made with the profile <paramref name="id"/> runs with: that profile's settings while it
    /// still exists, the global ones otherwise, with the strength recommended for <paramref name="recommendation"/> (the
    /// kind of app it was made in, as saved) while the recommended settings are on.
    /// </summary>
    public DictationSettings DictationSettingsForProfile(string? id, string? recommendation = null) =>
        Reachable(UnreachableGlobalSettings.Applying(AppProfiles.FirstOrDefault(p => p.Id == id),
                                                     recommendation: RecommendedAppSettings ? AppCategories.From(recommendation) : null));

    /// <summary>The kind of app <paramref name="executable"/> is, while the recommended settings are on and the table has it.</summary>
    public AppCategory? RecommendationFor(string? executable) => RecommendedAppSettings ? RecommendedApps.CategoryFor(executable) : null;

    /// <summary>
    /// The strength an app gets when its profile leaves it on Default: the one recommended for it while the recommended
    /// settings are on, else the global one (off while clean-up is off).
    /// </summary>
    public PolishStrength DefaultStrengthFor(string? executable) =>
        UnreachableGlobalSettings.Applying(null, executable, RecommendationFor(executable)).EffectiveStrength;

    /// <summary>
    /// Whether clean-up runs (a file's, and a dictation's where no app profile says otherwise): switched on, and, with
    /// on-device recognition, a provider set up for it. With no key at all, on-device dictations go in as spoken.
    /// </summary>
    public bool CleansUp => SpeechSetup.CleansUp(PolishEnabled, SpeechEngine, IsConfigured(PolishProvider));

    /// <summary>Clean-up off where it has nowhere to go (see <see cref="CleansUp"/>), whatever a profile says.</summary>
    private DictationSettings Reachable(DictationSettings settings) =>
        settings.PolishEnabled && !SpeechSetup.CleansUp(true, SpeechEngine, IsConfigured(PolishProvider))
            ? settings with { PolishEnabled = false }
            : settings;

    /// <summary>Adds a profile for an app, following the global settings until it's edited; an app that has one already keeps it.</summary>
    public AppProfile AddAppProfile(string executable, string name)
    {
        var profiles = AppProfiles;
        if (AppProfile.Matching(executable, profiles) is { } existing) return existing;
        var profile = new AppProfile { App = executable, Name = name };
        AppProfiles = [.. profiles, profile];
        return profile;
    }

    /// <summary>Adds settings for the website <paramref name="host"/> (WO-209, as <see cref="WebSite.Parse"/> gives it); one that has them already keeps them.</summary>
    public AppProfile AddWebsite(string host)
    {
        var profiles = AppProfiles;
        if (profiles.FirstOrDefault(p => p.Site == host) is { } existing) return existing;
        var profile = WebSite.NewProfile(host);
        AppProfiles = [.. profiles, profile];
        return profile;
    }

    public void UpdateAppProfile(AppProfile profile)
    {
        var profiles = AppProfiles;
        var index = profiles.FindIndex(p => p.Id == profile.Id);
        if (index < 0 || profiles[index] == profile) return;
        profiles[index] = profile;
        AppProfiles = profiles;
    }

    /// <summary>Removes the profile; what it returns puts the whole profile back (WO-68, <see cref="RestoreAppProfile"/>).</summary>
    public UndoableRemoval<AppProfile>? RemoveAppProfile(string id)
    {
        var profiles = AppProfiles;
        var removal = UndoableRemoval<AppProfile>.RemoveFirst(profiles, p => p.Id == id, DateTimeOffset.Now);
        AppProfiles = profiles.Where(p => p.Id != id).ToList();
        return removal;
    }

    /// <summary>
    /// Undo for <see cref="RemoveAppProfile"/> (WO-68): the profile back at its place, preferences and all, unless it has
    /// run out or the app has a profile again. Returns whether it went back.
    /// </summary>
    public bool RestoreAppProfile(UndoableRemoval<AppProfile> removal)
    {
        var profiles = AppProfiles;
        if (removal.Restore(profiles, DateTimeOffset.Now, (a, b) => a.Id == b.Id || a.Matches(b.App)) is null) return false;
        AppProfiles = profiles;
        return true;
    }

    // MARK: Model prices

    /// <summary>The price the user entered for a model of a provider other than OpenRouter (whose prices are live).</summary>
    public ModelPrice? CustomPrice(ProviderId provider, string model)
    {
        lock (_lock) return ModelPrice.FromJson((_store["modelPrices"] as JsonObject)?[ModelPrice.Key(provider, model)]);
    }

    public void SetCustomPrice(ProviderId provider, string model, ModelPrice? price)
    {
        if (model.Trim().Length == 0) return;
        lock (_lock)
        {
            if (_store["modelPrices"] is not JsonObject prices)
            {
                prices = new JsonObject();
                _store["modelPrices"] = prices;
            }
            var key = ModelPrice.Key(provider, model);
            if (price is null || price.IsEmpty) prices.Remove(key); else prices[key] = price.ToJson();
            Save();
        }
        Raise("ModelPrices");
    }

    // MARK: Learned vocabulary

    /// <summary>Terms learned from the user's corrections, oldest first.</summary>
    public List<LearnedTerm> LearnedTerms
    {
        get
        {
            lock (_lock)
            {
                try
                {
                    return _store["learnedVocabulary"]?.Deserialize<List<LearnedTerm>>() ?? [];
                }
                catch (JsonException)
                {
                    return [];
                }
            }
        }
        private set => SetNode("learnedVocabulary", JsonSerializer.SerializeToNode(value));
    }

    /// <summary>Learned terms the user removed; never learned again (lowercased).</summary>
    private List<string> ForgottenTerms
    {
        get
        {
            lock (_lock)
            {
                return _store["forgottenVocabulary"] is JsonArray array
                    ? array.Select(n => n is JsonValue v && v.TryGetValue<string>(out var s) ? KeyFold.Lower(s) : null).OfType<string>().ToList()
                    : [];
            }
        }
        set => SetNode("forgottenVocabulary", JsonSerializer.SerializeToNode(value));
    }

    /// <summary>The words to always get right (WO-196) as they're stored; <see cref="StarredWords"/> are the ones that count.</summary>
    private List<string> StoredStars
    {
        get
        {
            lock (_lock)
            {
                return _store["starredVocabulary"] is JsonArray array
                    ? array.Select(n => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null).OfType<string>().ToList()
                    : [];
            }
        }
        set => SetNode("starredVocabulary", JsonSerializer.SerializeToNode(value), nameof(StarredWords));
    }

    /// <summary>
    /// The words to always get right (WO-196), by their entries in lower case, in their order; only ones the vocabulary holds.
    /// </summary>
    public List<string> StarredWords => WordList.Stars(StoredStars, VocabularyList);

    /// <summary>Puts a word's star on or takes it off; nothing when there's no room for one more (<see cref="WordList.StarLimit"/>).</summary>
    public void Star(WordList.Row row, bool on)
    {
        if (WordList.Starring(row, on, StarredWords) is { } stars) StoredStars = stars;
    }

    /// <summary>
    /// Adds what the user's corrections taught to the vocabulary (<see cref="WordList.Learn"/>): a learned word it had lost
    /// comes back, one the user removed doesn't. Returns the terms the vocabulary got.
    /// </summary>
    public List<string> Learn(IEnumerable<Correction> corrections)
    {
        var words = Words;
        var added = WordList.Learn(corrections, words, DateTimeOffset.Now);
        // The learned words first, as Words' setter: it looks at their count, and a word learned before may only have gained
        // a misheard form.
        LearnedTerms = words.Learned;
        if (added.Count > 0) Vocabulary = string.Join(", ", words.Vocabulary);
        return added;
    }

    /// <summary>The vocabulary, the learned words, the forgotten ones and the starred ones, as <see cref="WordList"/> removes and restores them.</summary>
    private WordList.Words Words
    {
        get => new(VocabularyList, LearnedTerms, ForgottenTerms) { Starred = StarredWords };
        set
        {
            // The learned words first: a word in the vocabulary alone is a row, one only learned looks taken out.
            if (value.Learned.Count != LearnedTerms.Count) LearnedTerms = value.Learned;
            if (!value.Forgotten.SequenceEqual(ForgottenTerms)) ForgottenTerms = value.Forgotten;
            // Before the vocabulary, so a word Undo brings back is drawn with its star.
            if (!value.Starred.SequenceEqual(StarredWords)) StoredStars = value.Starred;
            if (!value.Vocabulary.SequenceEqual(VocabularyList)) Vocabulary = string.Join(", ", value.Vocabulary);
        }
    }

    /// <summary>
    /// ✕ on a word (WO-179): gone from the vocabulary and, if it was learned, from the learned words, and not learned
    /// again. What it returns undoes it (<see cref="RestoreWord"/>).
    /// </summary>
    public WordList.Removal? RemoveWord(WordList.Row row)
    {
        var words = Words;
        var removal = WordList.Remove(row, words, DateTimeOffset.Now);
        if (removal != null) Words = words;
        return removal;
    }

    /// <summary>Undo for <see cref="RemoveWord"/>: the word back in both lists at its places, unless it has run out.</summary>
    public bool RestoreWord(WordList.Removal removal)
    {
        var words = Words;
        if (!WordList.Restore(removal, words, DateTimeOffset.Now)) return false;
        Words = words;
        return true;
    }

    /// <summary>
    /// Adds an imported file's new terms to the vocabulary, leaving out ones already in it (ignoring case) and ones
    /// <see cref="VocabularyTransfer.Plan"/> keeps out of every clean-up request. Importing is the user asking for these
    /// terms, so one they once removed from the learned terms may be learned again too. Returns what it did.
    /// </summary>
    public VocabularyTransfer.ImportPlan ImportVocabulary(IReadOnlyCollection<string> terms)
    {
        var plan = VocabularyTransfer.Plan(terms, VocabularyList);
        if (plan.Added.Count > 0) Vocabulary = VocabularyTransfer.Merged(Vocabulary, plan.Added);
        var kept = VocabularyList.Select(t => KeyFold.Lower(t)).ToHashSet();
        kept.IntersectWith(terms.Select(t => KeyFold.Lower(VocabularyEntry.Normalized(t))));
        var forgotten = ForgottenTerms;
        if (forgotten.Any(kept.Contains)) ForgottenTerms = forgotten.Where(t => !kept.Contains(t)).ToList();
        return plan;
    }

    /// <summary>Makes a learned term's misheard form a correction pair (WO-60): from now on it's replaced in every dictation.</summary>
    public void AddReplacement(string heard, string term) => ImportVocabulary([new VocabularyEntry(heard, term).Text]);

    /// <summary>
    /// The vocabulary as it's exported: each term with how recognition misheard it, when it was learned from a fix, and
    /// each correction pair with what it replaces.
    /// </summary>
    public List<VocabularyTransfer.Term> VocabularyForExport
    {
        get
        {
            var learned = new Dictionary<string, List<string>>();
            foreach (var term in LearnedTerms) learned.TryAdd(KeyFold.Lower(term.Term), term.HeardAs);
            return VocabularyList
                .Select(item => VocabularyEntry.Parse(item) is { Heard: { } replaces } pair
                    ? new VocabularyTransfer.Term(pair.Term, [], replaces)
                    : new VocabularyTransfer.Term(item, learned.TryGetValue(KeyFold.Lower(item), out var heard) ? heard : new List<string>()))
                .ToList();
        }
    }

    /// <summary>The vocabulary's correction pairs, then the misheard forms of its terms, newest first, for the clean-up prompt.</summary>
    public List<Correction> MisheardHints
    {
        get
        {
            var terms = VocabularyTerms.Select(t => KeyFold.Lower(t)).ToHashSet();
            var learned = Enumerable.Reverse(LearnedTerms)
                .Where(t => terms.Contains(KeyFold.Lower(t.Term)))
                .SelectMany(t => t.HeardAs.Select(heard => new Correction(heard, t.Term)));
            return VocabularyReplacements.Concat(learned).Distinct().Take(40).ToList();
        }
    }

    /// <summary>The vocabulary's entries as stored and shown: terms, and correction pairs "heard → written" (<see cref="VocabularyEntry"/>).</summary>
    public List<string> VocabularyList =>
        Vocabulary.Split([',', '，', '\n'])
                  .Select(t => t.Trim(' ', '\t', '\r'))
                  .Where(t => t.Length > 0)
                  .ToList();

    /// <summary>The vocabulary's terms: a pair's written side.</summary>
    public List<string> VocabularyTerms => VocabularyEntry.Terms(VocabularyList);

    /// <summary>The vocabulary's correction pairs, put in after the clean-up (WO-60).</summary>
    public List<Correction> VocabularyReplacements => VocabularyEntry.Pairs(VocabularyList);

    /// <summary>
    /// What speech-to-text and the clean-up are given as vocabulary: the snippets' triggers ahead of the vocabulary's
    /// terms, so a trigger comes through as written for its snippet to be found, and the words to always get right (WO-196)
    /// ahead of both.
    /// </summary>
    public List<string> DictationVocabulary =>
        VocabularyHints.StarredFirst(StoredStars, VocabularyList, SnippetExpander.Vocabulary(Snippets, VocabularyTerms));

    // MARK: Snippets

    /// <summary>Spoken shortcuts: a trigger said in a dictation is replaced by its expansion (see SnippetExpander). None at first.</summary>
    public List<Snippet> Snippets
    {
        get
        {
            // Entry by entry: one edited by hand into null, or without its text, is left out rather than hiding the others.
            lock (_lock) return Snippet.ReadList(_store["snippets"]).Snippets;
        }
        private set => SetNode("snippets", JsonSerializer.SerializeToNode(value));
    }

    /// <summary>Adds the snippet, or replaces the one with its ID.</summary>
    public void SaveSnippet(Snippet snippet)
    {
        var snippets = Snippets;
        var index = snippets.FindIndex(s => s.Id == snippet.Id);
        if (index >= 0) snippets[index] = snippet; else snippets.Add(snippet);
        Snippets = snippets;
    }

    /// <summary>Removes the snippet; what it returns puts it back (WO-68, <see cref="RestoreSnippet"/>).</summary>
    public UndoableRemoval<Snippet>? DeleteSnippet(Snippet snippet)
    {
        var snippets = Snippets;
        var removal = UndoableRemoval<Snippet>.RemoveFirst(snippets, s => s.Id == snippet.Id, DateTimeOffset.Now);
        Snippets = snippets.Where(s => s.Id != snippet.Id).ToList();
        return removal;
    }

    /// <summary>
    /// Undo for <see cref="DeleteSnippet"/> (WO-68): the snippet back at its place, unless it has run out or its trigger
    /// is taken again. Returns whether it went back.
    /// </summary>
    public bool RestoreSnippet(UndoableRemoval<Snippet> removal)
    {
        var snippets = Snippets;
        var key = SnippetExpander.Key(removal.Item.Trigger);
        if (removal.Restore(snippets, DateTimeOffset.Now, (a, b) => a.Id == b.Id || SnippetExpander.Key(a.Trigger) == key) is null) return false;
        Snippets = snippets;
        return true;
    }

    /// <summary>Adds an imported file's new snippets (WO-62), leaving out ones whose trigger is already taken. Returns what it did.</summary>
    public AppImport.SnippetPlan ImportSnippets(IReadOnlyCollection<Snippet> imported)
    {
        var snippets = Snippets;
        var plan = AppImport.PlanSnippets(imported, snippets);
        if (plan.Added.Count > 0) Snippets = [.. snippets, .. plan.Added];
        return plan;
    }

    // MARK: Settings file

    /// <summary>A copy of every saved setting, by name, for a settings file (see <see cref="SettingsTransfer"/>). API keys aren't in here.</summary>
    public IReadOnlyDictionary<string, JsonNode?> StoredValues()
    {
        lock (_lock) return _store.ToDictionary(pair => pair.Key, pair => pair.Value?.DeepClone());
    }

    /// <summary>
    /// <see cref="StoredValues"/> for a copy the app makes by itself (see <see cref="SettingsBackup"/>); null while what runs
    /// isn't what's saved: stand-ins for a file that's in use, or the defaults beside a damaged one.
    /// </summary>
    public IReadOnlyDictionary<string, JsonNode?>? SavedValues()
    {
        lock (_lock) return _standIn == null && _writable ? StoredValues() : null;
    }

    /// <summary>
    /// Takes the settings a file holds (see <see cref="SettingsTransfer.Read"/>), saved at once, and tells everything that
    /// watches the settings: each changed one by its property, then all of them.
    /// </summary>
    public void Import(IReadOnlyDictionary<string, JsonNode> values)
    {
        var changed = new List<string>();
        lock (_lock)
        {
            foreach (var (key, value) in values)
            {
                if (JsonNode.DeepEquals(_store[key], value)) continue;
                _store[key] = value.DeepClone();
                changed.Add(key);
            }
            // By the provider the file brought, or the one there is (WO-166).
            if (changed.Contains("customModes")) NameModelProviders();
            if (changed.Count > 0) Save();
        }
        // Stored under the property's name in camel case (playSounds → PlaySounds, hotkey → Hotkey, shortcuts → Shortcuts).
        foreach (var key in changed) Raise(char.ToUpperInvariant(key[0]) + key[1..]);
        if (changed.Count > 0) Raise("");
    }

    // MARK: Sync folder (WO-76)

    /// <summary>The platform's name in the sync file.</summary>
    public const string SyncPlatform = "Windows";

    /// <summary>
    /// The folder the vocabulary, snippets, modes, app settings and the Style page are synced through (see
    /// <see cref="FolderSync"/>); "" while sync is off, the default. Never exported in a settings file.
    /// </summary>
    public string SyncFolderPath
    {
        get => GetString("syncFolder", "");
        set => SetValue("syncFolder", value);
    }

    /// <summary>Whether the modes earlier syncs took off the apps' profiles are back (once, <c>FolderSync</c>). Never synced or exported.</summary>
    public bool SyncRestoredModes
    {
        get => GetBool("syncRestoredModes", false);
        set => SetValue("syncRestoredModes", value);
    }

    /// <summary>This PC's name in the sync file, made once. Never synced or exported.</summary>
    public string SyncDevice
    {
        get
        {
            var saved = GetString("syncDevice", "");
            if (saved.Length > 0) return saved;
            var made = Guid.NewGuid().ToString().ToUpperInvariant();
            SetValue("syncDevice", made);
            return made;
        }
    }

    /// <summary>
    /// What the sync folder shares (see <see cref="TypelessCore.SyncFolder"/>): the vocabulary with its pairs, learned and
    /// forgotten terms, snippets, app settings and the websites' (WO-209), the clean-up preferences, About me (WO-186), the
    /// words to always get right (WO-196) and the speaker's modes with their order, without their keys (WO-199). Never an
    /// API key.
    /// </summary>
    public Dictionary<string, List<SyncFolder.Item>> SyncSnapshot()
    {
        var profiles = SyncFolder.ProfileItems(AppProfiles, SyncPlatform);
        return new(SyncFolder.ModeItems(SyncedModes))
        {
            ["vocabulary"] = SyncFolder.Items("vocabulary", VocabularyList.Select(SyncFolder.VocabularyValue)),
            ["learned"] = SyncFolder.Items("learned", LearnedTerms.Select(t => SyncFolder.LearnedValue(t.Term, t.HeardAs, t.Date))),
            ["forgotten"] = SyncFolder.Items("forgotten", ForgottenTerms.Distinct().Order(StringComparer.Ordinal).Select(SyncFolder.ForgottenValue)),
            ["snippets"] = SyncFolder.Items("snippets", Snippets.Select(s => SyncFolder.SnippetValue(s.Trigger, s.Expansion))),
            ["profiles"] = profiles["profiles"],
            [SyncFolder.Sites] = profiles[SyncFolder.Sites],
            ["settings"] = SyncFolder.Items("settings", [
                SyncFolder.SettingValue("extraInstructions", ExtraInstructions),
                SyncFolder.SettingValue("styleNote", StyleNote),
            ]),
            ["aboutMe"] = SyncFolder.Items("aboutMe", [
                SyncFolder.AboutMeValue(AboutMeField.Name, AboutMeName),
                SyncFolder.AboutMeValue(AboutMeField.SignOff, AboutMeSignOff),
                SyncFolder.AboutMeValue(AboutMeField.Work, AboutMeWork),
            ]),
            ["starred"] = SyncFolder.Items("starred", StarredWords.Select(SyncFolder.StarredValue)),
        };
    }

    /// <summary>
    /// Puts what a sync brought in place of what <paramref name="snapshot"/> held. A collection that didn't change is left
    /// as it is; a snippet or app setting that can't be synced (no trigger, no name or app) stays. <paramref name="joined"/>:
    /// the modes that became one with another computer's (<see cref="SyncFolder.Plan.Joined"/>).
    /// </summary>
    public void ApplySynced(IReadOnlyDictionary<string, List<SyncFolder.Item>> live, IReadOnlyDictionary<string, List<SyncFolder.Item>> snapshot,
                            IReadOnlyDictionary<string, string>? joined = null)
    {
        List<SyncFolder.Item>? Changed(string collection) =>
            live.TryGetValue(collection, out var after)
            && !(snapshot.TryGetValue(collection, out var before) && SyncFolder.SameItems(after, before)) ? after : null;

        if (Changed("vocabulary") is { } vocabularyItems)
            Vocabulary = string.Join(", ", vocabularyItems.Select(i => SyncFolder.StringOf(i.Value["text"])).OfType<string>());
        if (Changed("learned") is { } learnedItems)
        {
            var terms = new List<LearnedTerm>();
            foreach (var item in learnedItems)
            {
                if (SyncFolder.StringOf(item.Value["term"]) is not { } term) continue;
                var heardAs = item.Value["heardAs"] is JsonArray heard
                    ? heard.Select(SyncFolder.StringOf).OfType<string>().ToList()
                    : [];
                var at = Math.Clamp(SyncFolder.LongOf(item.Value["learnedAt"]) ?? 0, 0, 253_402_300_799_000);
                terms.Add(new LearnedTerm { Term = term, HeardAs = heardAs, Date = DateTimeOffset.FromUnixTimeMilliseconds(at) });
            }
            LearnedTerms = terms;
        }
        if (Changed("forgotten") is { } forgottenItems)
            ForgottenTerms = forgottenItems.Select(i => SyncFolder.StringOf(i.Value["term"])).OfType<string>().Select(KeyFold.Lower).Distinct().ToList();
        if (Changed("starred") is { } starredItems) StoredStars = WordList.Stars(starredItems.Select(i => i.Key));
        if (Changed("snippets") is { } snippetItems)
        {
            var current = Snippets;
            var ids = new Dictionary<string, string>();
            var unsynced = new List<Snippet>();
            foreach (var (snippet, key) in current.Zip(SyncFolder.Keys("snippets", current.Select(s => SyncFolder.SnippetValue(s.Trigger, s.Expansion)))))
            {
                if (key is null) unsynced.Add(snippet);
                else ids.TryAdd(key, snippet.Id);
            }
            var synced = new List<Snippet>();
            foreach (var item in snippetItems)
            {
                if (SyncFolder.StringOf(item.Value["trigger"]) is not { } trigger || SyncFolder.StringOf(item.Value["expansion"]) is not { } expansion) continue;
                synced.Add(new Snippet { Id = ids.TryGetValue(item.Key, out var id) ? id : Guid.NewGuid().ToString(), Trigger = trigger, Expansion = expansion });
            }
            Snippets = [.. synced, .. unsynced];
        }
        var (apps, sites) = (Changed("profiles"), Changed(SyncFolder.Sites));
        if (_sampleProfiles is null && (apps ?? sites) is not null)
            AppProfiles = SyncFolder.MergedProfiles(AppProfiles, apps, sites, SyncPlatform);
        if (Changed("modes") is { } modeItems) ReplaceSyncedModes(SyncFolder.ModesFrom(modeItems), joined);
        if (Changed("settings") is { } settingItems)
        {
            foreach (var item in settingItems)
            {
                if (SyncFolder.StringOf(item.Value["value"]) is not { } value) continue;
                if (item.Key == "extraInstructions" && ExtraInstructions != value) ExtraInstructions = value;
                else if (item.Key == "styleNote" && StyleNote != value) StyleNote = value;
            }
        }
        if (Changed("aboutMe") is { } aboutItems)
        {
            foreach (var item in aboutItems)
            {
                if (SyncFolder.StringOf(item.Value["value"]) is not { } value) continue;
                if (item.Key == AboutMe.RawValue(AboutMeField.Name) && AboutMeName != value) AboutMeName = value;
                else if (item.Key == AboutMe.RawValue(AboutMeField.SignOff) && AboutMeSignOff != value) AboutMeSignOff = value;
                else if (item.Key == AboutMe.RawValue(AboutMeField.Work) && AboutMeWork != value) AboutMeWork = value;
            }
        }
    }

    // MARK: Storage

    private string GetString(string key, string fallback)
    {
        lock (_lock) return _store[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : fallback;
    }

    private bool GetBool(string key, bool fallback)
    {
        lock (_lock) return _store[key] is JsonValue v && v.TryGetValue<bool>(out var b) ? b : fallback;
    }

    private int GetInt(string key, int fallback)
    {
        lock (_lock) return _store[key] is JsonValue v && v.TryGetValue<int>(out var i) ? i : fallback;
    }

    private double GetDouble(string key, double fallback)
    {
        lock (_lock) return _store[key] is JsonValue v && v.TryGetValue<double>(out var d) && double.IsFinite(d) ? d : fallback;
    }

    private void SetValue<T>(string key, T value, [CallerMemberName] string property = "")
    {
        SetNode(key, JsonValue.Create(value), property);
    }

    private void SetNode(string key, JsonNode? value, [CallerMemberName] string property = "")
    {
        lock (_lock)
        {
            if (JsonNode.DeepEquals(_store[key], value)) return;
            _store[key] = value;
            Save();
        }
        Raise(property);
    }

    /// <summary>
    /// Saves the settings shortly, off the UI thread. Called with <see cref="_lock"/> held, after a change. Writing the
    /// file and flushing it to disk took from a few to a few hundred milliseconds (antivirus scans the new file), and it
    /// ran on the UI thread for every switch flipped and every key typed into a settings field. Changes in quick
    /// succession are written once; <see cref="Flush"/> writes what's left when the app quits.
    /// </summary>
    private void Save()
    {
        if (!_writable) return;
        _pendingJson = _store.ToJsonString(FileJson);
        if (_saveScheduled) return;
        _saveScheduled = true;
        _ = Task.Run(async () =>
        {
            await Task.Delay(SaveDelay).ConfigureAwait(false);
            WritePending();
        });
    }

    /// <summary>How long a change waits for the next before the file is written.</summary>
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(300);

    /// <summary>The settings as they are to be written, or null when the file is up to date. Guarded by <see cref="_lock"/>.</summary>
    private string? _pendingJson;
    private bool _saveScheduled;
    /// <summary>Held while handing a write over, so they go in order, each with the newest settings.</summary>
    private readonly object _writeLock = new();
    private static readonly WriteQueue Writes = new(onFailure: (path, error) =>
    {
        // The next change writes again, and quitting does.
        AppLog.Info("storage", $"couldn't write {Path.GetFileName(path)} ({error.GetType().Name} 0x{error.HResult:X8})");
        _gaveUp = true;
        CantSave?.Invoke();
    });
    private static volatile bool _gaveUp;

    /// <summary>The settings couldn't be written, however often it was tried. Raised on any thread.</summary>
    public static event Action? CantSave;

    /// <summary>Writes any change not yet saved, now, on the calling thread. Called when the app quits.</summary>
    public void Flush()
    {
        CommitPendingRemovals();
        // A key Credential Manager refused, or that waited for the saved ones to be read: the last chance.
        lock (_lock)
        {
            SaveKeys();
            if (_gaveUp && _writable) _pendingJson ??= _store.ToJsonString(FileJson);
            _gaveUp = false;
        }
        WritePending();
        Writes.Flush();
    }

    private void WritePending()
    {
        lock (_writeLock)
        {
            string? json;
            lock (_lock)
            {
                json = _pendingJson;
                _pendingJson = null;
                _saveScheduled = false;
            }
            if (json == null) return;
            // Flushed to disk before it replaces the old file, so a power cut can't leave a file of zeros; a few more tries
            // when it can't be written now.
            Writes.Enqueue(_path, System.Text.Encoding.UTF8.GetBytes(json));
        }
    }

    private void Raise(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}

/// <summary>
/// How long finished dictations are kept. The recording is the big part (about 1.9 MB per minute
/// of 16 kHz WAV); the text is a few KB.
/// </summary>
public enum HistoryRetention { None, Day, Week, Month, Year, Forever }

public static class HistoryRetentionExtensions
{
    public static readonly HistoryRetention[] All = Enum.GetValues<HistoryRetention>();

    public static string Label(this HistoryRetention retention) => retention switch
    {
        HistoryRetention.None => L("不保存录音", "Don't keep recordings"),
        HistoryRetention.Day => L("保存 1 天", "1 day"),
        HistoryRetention.Week => L("保存 7 天", "7 days"),
        HistoryRetention.Month => L("保存 1 个月", "1 month"),
        HistoryRetention.Year => L("保存 1 年", "1 year"),
        _ => L("永不删除", "Forever"),
    };

    /// <summary>null = never expires.</summary>
    public static TimeSpan? MaxAge(this HistoryRetention retention) => retention switch
    {
        HistoryRetention.None => TimeSpan.Zero,
        HistoryRetention.Day => TimeSpan.FromDays(1),
        HistoryRetention.Week => TimeSpan.FromDays(7),
        HistoryRetention.Month => TimeSpan.FromDays(30),
        HistoryRetention.Year => TimeSpan.FromDays(365),
        _ => null,
    };
}
