import AppKit
import Foundation
import Security
import ServiceManagement
import SwiftUI
import TypelessCore

/// User preferences. API keys live in a private file (see Credentials); everything else in UserDefaults.
final class AppSettings: ObservableObject {
    static let shared = AppSettings()

    @AppStorage(AppLanguage.defaultsKey) var appLanguage: AppLanguage = .system

    @AppStorage("hotkeyV2") private var hotkeyData = Data()
    /// Who does the speech-to-text: the provider below, or the recognizer on this Mac (see `OnDeviceRoute`).
    @AppStorage(SpeechEngine.defaultsKey) var speechEngine: SpeechEngine = .provider
    @AppStorage("sttProvider") var sttProvider: ProviderID = .openrouter
    @AppStorage("sttModel") var sttModel: String = ProviderID.openrouter.defaultSTTModel
    @AppStorage("polishProvider") var polishProvider: ProviderID = .openrouter
    @AppStorage("polishModel") var polishModel: String = ProviderID.openrouter.defaultChatModel
    /// Whether dictations are cleaned up; `polishStrength` says how heavily, and is what Settings changes. Kept, and kept in
    /// step, for older versions, which only know this switch.
    @AppStorage("polishEnabled") var polishEnabled: Bool = true
    /// The level next to `polishEnabled` (see `PolishStrength.stored`); "" before there were levels.
    @AppStorage("polishStrength") private var polishLevel: String = ""
    /// A second speech-to-text route, asked when the first is late for a chunk or fails (see TranscriptionPipeline).
    @AppStorage("sttBackupEnabled") var sttBackupEnabled: Bool = false
    @AppStorage("sttBackupProvider") var sttBackupProvider: ProviderID = .openrouter
    @AppStorage("sttBackupModel") var sttBackupModel: String = ProviderID.openrouter.defaultBackupSTTModel
    /// With a provider for speech-to-text, the recognizer on this Mac takes over while the network is down (see
    /// `OfflineFallback`).
    @AppStorage(OfflineFallback.defaultsKey) var onDeviceWhenOffline: Bool = true
    /// A second clean-up model that races the first when it is slow to start (see HedgedPolish).
    @AppStorage("polishBackupEnabled") var polishBackupEnabled: Bool = true
    @AppStorage("polishBackupProvider") var polishBackupProvider: ProviderID = .openrouter
    @AppStorage("polishBackupModel") var polishBackupModel: String = ProviderID.openrouter.defaultBackupChatModel
    /// Spoken-language hint for STT; "" = auto-detect. (Key predates the UI language setting.)
    @AppStorage("language") var sttLanguage: String = ""
    @AppStorage("vocabulary") var vocabulary: String = "Claude, OpenRouter, SwiftUI, GitHub, Typeless"
    @AppStorage("extraInstructions") var extraInstructions: String = ""
    /// Style's About me (WO-186), as it was typed; `aboutMe` is what's sent. Never logged.
    @AppStorage("aboutMeName") var aboutMeName: String = ""
    @AppStorage("aboutMeSignOff") var aboutMeSignOff: String = ""
    @AppStorage("aboutMeWork") var aboutMeWork: String = ""
    @AppStorage("playSounds") var playSounds: Bool = true
    @AppStorage("restoreClipboard") var restoreClipboard: Bool = true
    /// A dictation that goes to the clipboard because there's nowhere to type is also added to the Scratchpad (see
    /// `ScratchpadCapture`).
    @AppStorage("saveToScratchpad") var saveToScratchpad: Bool = true
    /// opentypeless://start and opentypeless://toggle may open the microphone (see `AppLink`). Off until the user turns
    /// it on, since any web page can offer such a link; the other links work either way.
    @AppStorage("linksStartDictation") var linksStartDictation: Bool = false
    /// Press Return once the text is pasted, so a chat message or AI prompt is sent without touching the keyboard.
    @AppStorage("pressEnterAfterInsert") var pressEnterAfterInsert: Bool = false
    /// Fit the spacing and capitalisation of pasted text to the text around the cursor (see InsertionJoiner). Safe on by
    /// default: a field that can't be read gets the text as it is.
    @AppStorage("fitToSurroundingText") var fitToSurroundingText: Bool = true
    /// "New line" and "new paragraph" said on their own become line breaks (see `SpokenLayout`). Off until the user turns
    /// it on: a command word said on its own in a list ("spaces, new line, tabs") becomes a break too.
    @AppStorage("spokenLayoutCommands") var spokenLayoutCommands: Bool = false
    /// "Finish and send": the key that, pressed while recording, ends the dictation and sends it once it's pasted (see
    /// `SendKey`). Off until the user picks one; a choice this version can't read is off too.
    @AppStorage("sendKey") var sendKey: SendKey = .off
    /// The old "Mute audio while recording" switch. Kept, and kept in step, for older versions; `otherAudio` says what's
    /// done, and is what Settings changes.
    @AppStorage("muteWhileRecording") private var muteWhileRecording: Bool = false
    /// The choice next to `muteWhileRecording` (see `OtherAudio.stored`); "" before there was a menu.
    @AppStorage("otherAudio") private var otherAudioChoice: String = ""
    @AppStorage("maxRecordingMinutes") var maxRecordingMinutes: Int = 20
    /// "End hands-free after a pause" (WO-115, see `SilenceStop`): the seconds of silence after which a hands-free
    /// dictation ends by itself, as a second tap would; 0, the default, is Off. Read through `SilenceStop.choice`, so a
    /// value this version doesn't offer is Off too.
    @AppStorage("handsFreePause") var handsFreePause: Int = 0
    @AppStorage("historyRetention") var historyRetention: HistoryRetention = .month
    /// Look for a new release once a day and download it in the background (see Updater).
    @AppStorage("autoCheckUpdates") var autoCheckUpdates: Bool = true
    /// Installs a downloaded update by itself, without a window (see `SilentUpdate`). Only while the checks are on.
    @AppStorage("autoInstallUpdates") var autoInstallUpdates: Bool = false
    /// The microphone to record from, by CoreAudio UID; "" follows the system default input.
    @AppStorage("microphone") var microphoneUID: String = ""
    /// The microphones chosen by hand, newest first: while the chosen one isn't connected, the newest of these that is
    /// stands in for it (see `MicrophoneChoice`). This Mac's own, never in a settings file.
    var recentMicrophones: [String] {
        get { UserDefaults.standard.stringArray(forKey: "recentMicrophones") ?? [] }
        set { UserDefaults.standard.set(newValue, forKey: "recentMicrophones") }
    }
    /// Keep the microphone running between dictations, so recording starts at once with the moment before the key.
    @AppStorage("keepMicrophoneWarm") var keepMicrophoneWarm: Bool = false
    /// Show what's being said above the capsule while recording, recognised on this Mac (see LivePreview).
    @AppStorage("livePreview") var livePreview: Bool = false
    /// Where the recording capsule shows (see `HUDPlacement`): the bottom of the screen, as it always was, unless the user
    /// picks another; a choice this version can't read is the bottom too.
    @AppStorage("hudPosition") var hudPosition: HUDPosition = .bottom
    /// Open the Home page when the app starts at login (a manual launch always shows it).
    @AppStorage("showHomeAtLogin") var showHomeAtLogin: Bool = false
    /// The typing speed "time saved" on the Home page is measured against.
    @AppStorage("typingWordsPerMinute") var typingWordsPerMinute: Int = UsageTotals.defaultTypingWordsPerMinute
    /// Remind when this month's spend nears and reaches `monthlySpendLimit` (see `SpendLimit`). Off by default; it never
    /// stops a dictation.
    @AppStorage("spendLimitEnabled") var spendLimitEnabled: Bool = false
    /// The monthly spending limit, in USD.
    @AppStorage("spendLimit") var monthlySpendLimit: Double = 10
    /// Clean up the transcript of a file transcribed from History (the switch in its import sheet), when clean-up is on.
    @AppStorage("fileCleanUp") var fileCleanUp: Bool = true

    /// Translation mode: holding the hotkey and pressing `translationChord` inserts that dictation translated (see
    /// `translationTarget`). Off until the user turns it on and picks a language.
    @AppStorage("translationEnabled") var translationEnabled: Bool = false
    /// A listed language's code (see `TranslationLanguage`), or `otherTranslationLanguage` for the one typed in
    /// `translationOtherLanguage`.
    @AppStorage("translationLanguage") var translationLanguage: String = TranslationLanguage.english.rawValue
    @AppStorage("translationOtherLanguage") var translationOtherLanguage: String = ""
    @AppStorage("translationChord") var translationChord: TranslationChord = .shift

    /// Command mode: holding the hotkey and pressing `commandChord` edits the text selected in the app in front by what
    /// is said (see `SelectionCommand`). Off until the user turns it on: while it's on, the chord's key pressed with
    /// the hotkey is kept from the app in front.
    @AppStorage("commandModeEnabled") var commandModeEnabled: Bool = false
    /// One of the modifiers translation's chord is chosen from (see `TranslationChord`); one translation mode also has
    /// is left to translation (see `SelectionCommand.chordKeys`).
    @AppStorage("commandChord") var commandChord: TranslationChord = .control

    /// Home's "Teach a mode" was taken up or closed, or a mode was made another way: it isn't offered again (WO-210, see
    /// `TeachMode`).
    @AppStorage("teachModeSettled") var teachModeSettled: Bool = false

    /// While a dictation runs, 1 to 6 with the dictation key give it one of the speaker's modes and 0 plain dictation
    /// (WO-207, see `ModeDigits`). On: it means nothing until there's a mode.
    @AppStorage("modeDigits") var modeDigits: Bool = true

    /// Learn vocabulary from the fixes the user makes to dictated text (see EditWatcher).
    @AppStorage("learnFromEdits") var learnFromEdits: Bool = true
    @Published private(set) var learnedTerms: [LearnedTerm]
    /// Learn how the user writes from their own texts, and add the note to the clean-up's preferences (see StyleLearner).
    /// Off by default: a sample of History goes to the clean-up provider.
    @AppStorage("learnStyle") var learnStyle: Bool = false
    /// The style note, learned or written by hand; used while `learnStyle` is on.
    @AppStorage("styleNote") var styleNote: String = ""
    /// The note as it was last learned: a note that differs was edited by hand, and isn't replaced on its own (see
    /// `StyleLearning.isDue`).
    @AppStorage("styleLearnedNote") var styleLearnedNote: String = ""
    /// Eligible dictations since the note was last learned (see `StyleLearning.relearnEvery`).
    @AppStorage("styleNewDictations") var styleNewDictations: Int = 0
    /// Send the text around the cursor with the transcript, for the clean-up to spell names by (see CursorContextReader).
    /// Off by default: it goes to the clean-up provider.
    @AppStorage("useCursorContext") var useCursorContext: Bool = false
    /// The folder the vocabulary, snippets, modes, app settings and the You page are synced through (WO-76,
    /// see `FolderSync`); "" while sync is off, the default. Never exported in a settings file.
    @AppStorage("syncFolder") var syncFolder: String = ""
    /// Learned terms the user removed; never learned again (lowercased).
    private var forgottenTerms: Set<String>
    /// The words to always get right (WO-196) as they're stored; `starredWords` are the ones that count.
    @Published private(set) var storedStars: [String]
    /// Spoken shortcuts: a trigger said in a dictation is replaced by its expansion (see SnippetExpander). None at first.
    @Published private(set) var snippets: [Snippet]

    /// The saved keys only: OPENROUTER_API_KEY overrides one in `apiKey(for:)` but never lands in here.
    @Published private(set) var apiKeys: [String: String]
    @Published private(set) var baseURLs: [String: String]
    /// Providers added on the Providers page that have no key or address of their own yet (a local server, say), by raw
    /// value, so the page keeps showing them.
    @Published private(set) var addedProviders: [String]
    /// Providers just removed, Undo still possible (WO-71): off the page and out of use, but their key, address and place
    /// stay saved until Undo runs out (`PendingRemovals.undoWindow`) or the app quits.
    @Published private(set) var pendingRemovals = PendingRemovals()
    /// Prices the user entered for models of providers other than OpenRouter (whose prices are live), by `ModelPrice.key`.
    @Published private(set) var modelPrices: [String: ModelPrice]
    /// The OpenRouter host the user picked for a clean-up model (endpoint tag, by model ID); none means automatic.
    @Published private(set) var openRouterHosts: [String: String]
    /// Settings for particular apps, by bundle ID, applied to a dictation started in them (see AppProfile). None at first.
    @Published private(set) var appProfiles: [AppProfile]
    /// Common chat, mail and coding apps get the clean-up strength recommended for their kind (see `RecommendedApps`).
    @AppStorage("recommendedAppSettings") var recommendedAppSettings: Bool = true
    /// The shortcuts the user gave to actions besides dictating (see `ShortcutAction`), by the action's name; none by
    /// default.
    @Published private var actionShortcuts: [String: Hotkey]
    /// The same as saved, changed one entry at a time (see `StoredEntries`), so one saved by a newer version, or one
    /// that can't be read, is kept as it is.
    private var storedShortcuts: Data?
    /// The speaker's own modes (WO-124, see `CustomModes`), in the speaker's order (WO-188: as they were made until one is
    /// moved), which every list of them follows; none at first, at most 6.
    @Published private(set) var customModes: [CustomMode] = []
    /// Which mode each key slot (1 to 6, `ShortcutAction.customMode1` …) is bound to, by the mode's `id`. The keys
    /// themselves are the slots' shortcuts, in `shortcuts`.
    @Published private(set) var customModeSlots: [Int: String] = [:]
    /// A mode made blank that has no instruction of the speaker's yet (WO-188), by its ID: it's among `customModes`, so its
    /// editor works as any mode's, but isn't saved until it has one or its editor is left with it kept
    /// (`finishCustomMode`), so quitting leaves nothing behind and the sync folder never sees it.
    private var unfinishedCustomMode: String?

    /// The keys changed while the saved ones couldn't be read or written ("" for one cleared), to go on top of those (see
    /// `saveKeys`); nil when what's here is what's saved.
    private var unsavedKeys: [String: String]?
    private var keysRetry: Task<Void, Never>?
    /// The saved keys couldn't be read yet, so that one seems missing says nothing.
    var keysAreUnread: Bool { unsavedKeys != nil }

    private init() {
        // Loaded even when OPENROUTER_API_KEY is set: it only stands in for the OpenRouter key, and the app launched
        // with it still needs the others (and must not save over them when one is edited).
        let savedKeys = Credentials.load()
        apiKeys = savedKeys ?? [:]
        unsavedKeys = savedKeys == nil ? [:] : nil
        baseURLs = (UserDefaults.standard.dictionary(forKey: "baseURLs") as? [String: String]) ?? [:]
        addedProviders = UserDefaults.standard.stringArray(forKey: "addedProviders") ?? []
        learnedTerms = UserDefaults.standard.data(forKey: "learnedVocabulary")
            .flatMap { try? JSONDecoder().decode([LearnedTerm].self, from: $0) } ?? []
        forgottenTerms = Set(UserDefaults.standard.stringArray(forKey: "forgottenVocabulary") ?? [])
        storedStars = UserDefaults.standard.stringArray(forKey: "starredVocabulary") ?? []
        let savedSnippets = UserDefaults.standard.data(forKey: "snippets").map(Snippet.list(from:))
        snippets = savedSnippets?.snippets ?? []
        modelPrices = UserDefaults.standard.data(forKey: "modelPrices")
            .flatMap { try? JSONDecoder().decode([String: ModelPrice].self, from: $0) } ?? [:]
        openRouterHosts = (UserDefaults.standard.dictionary(forKey: "openRouterHosts") as? [String: String]) ?? [:]
        storedShortcuts = UserDefaults.standard.data(forKey: "shortcuts")
        actionShortcuts = StoredEntries.decode(storedShortcuts, as: Hotkey.self)
        // An entry that isn't a profile is skipped, not the whole list; an ID that's missing or taken is repaired once and
        // saved, so edits, Remove and retries keep finding their profile.
        let savedProfiles = UserDefaults.standard.data(forKey: "appProfiles").flatMap(AppProfile.list(from:)) ?? []
        appProfiles = AppProfile.withUniqueIDs(savedProfiles)
        if appProfiles != savedProfiles { saveAppProfiles() }
        loadCustomModes()
        // IDs given to entries that had none (or another's) are kept, so editing or deleting them works next time too.
        if savedSnippets?.repaired == true { saveSnippets() }
        // A removal still waiting for its Undo to run out is carried out as the app quits (WO-71).
        NotificationCenter.default.addObserver(forName: NSApplication.willTerminateNotification, object: nil,
                                               queue: .main) { [weak self] _ in
            self?.commitPendingRemovals()
        }
    }

    /// Reads the settings kept outside `@AppStorage` again, after a settings file wrote them (see `SettingsFile`). API keys
    /// are left as they are: a settings file never holds them.
    func reloadStoredSettings() {
        objectWillChange.send()
        baseURLs = (UserDefaults.standard.dictionary(forKey: "baseURLs") as? [String: String]) ?? [:]
        addedProviders = UserDefaults.standard.stringArray(forKey: "addedProviders") ?? []
        learnedTerms = UserDefaults.standard.data(forKey: "learnedVocabulary")
            .flatMap { try? JSONDecoder().decode([LearnedTerm].self, from: $0) } ?? []
        forgottenTerms = Set(UserDefaults.standard.stringArray(forKey: "forgottenVocabulary") ?? [])
        storedStars = UserDefaults.standard.stringArray(forKey: "starredVocabulary") ?? []
        snippets = UserDefaults.standard.data(forKey: "snippets").map(Snippet.list(from:))?.snippets ?? []
        modelPrices = UserDefaults.standard.data(forKey: "modelPrices")
            .flatMap { try? JSONDecoder().decode([String: ModelPrice].self, from: $0) } ?? [:]
        openRouterHosts = (UserDefaults.standard.dictionary(forKey: "openRouterHosts") as? [String: String]) ?? [:]
        storedShortcuts = UserDefaults.standard.data(forKey: "shortcuts")
        actionShortcuts = StoredEntries.decode(storedShortcuts, as: Hotkey.self)
        appProfiles = AppProfile.withUniqueIDs(UserDefaults.standard.data(forKey: "appProfiles").flatMap(AppProfile.list(from:)) ?? [])
        loadCustomModes()
    }

    // MARK: Hotkey

    var hotkey: Hotkey {
        get {
            if let decoded = try? JSONDecoder().decode(Hotkey.self, from: hotkeyData) { return decoded }
            // v0.1 stored one of four preset names.
            switch UserDefaults.standard.string(forKey: "hotkey") {
            case "rightOption": return .rightOption
            case "rightCommand": return .rightCommand
            case "rightControl": return .rightControl
            default: return .fn
            }
        }
        set { hotkeyData = (try? JSONEncoder().encode(newValue)) ?? Data() }
    }

    // MARK: Action shortcuts

    func shortcut(for action: ShortcutAction) -> Hotkey? {
        actionShortcuts[action.rawValue]
    }

    /// nil clears it.
    func setShortcut(_ hotkey: Hotkey?, for action: ShortcutAction) {
        guard let stored = StoredEntries.replacing(action.rawValue, with: hotkey, in: storedShortcuts) else { return }
        storedShortcuts = stored
        UserDefaults.standard.set(stored, forKey: "shortcuts")
        actionShortcuts = StoredEntries.decode(stored, as: Hotkey.self)
    }

    /// The actions' shortcuts, as the hotkey monitor matches keys against them. A custom mode's slot only while a mode
    /// that's on is bound to it (WO-124): an off mode's keys go to the app in front as they did before.
    var shortcutMap: ShortcutMap {
        var chords: [ShortcutAction: KeyChord] = [:]
        for action in ShortcutAction.allCases {
            if let slot = action.customSlot, customMode(slot: slot)?.isOn != true { continue }
            if let hotkey = shortcut(for: action) { chords[action] = hotkey.chord }
        }
        return ShortcutMap(chords)
    }

    /// Every action's shortcut, a custom mode's slot even while its mode is off: what Modes checks a new key
    /// against, so turning a mode on never finds its key taken.
    var recordedShortcutMap: ShortcutMap {
        var chords: [ShortcutAction: KeyChord] = [:]
        for action in ShortcutAction.allCases {
            if let slot = action.customSlot, customMode(slot: slot) == nil { continue }
            if let hotkey = shortcut(for: action) { chords[action] = hotkey.chord }
        }
        return ShortcutMap(chords)
    }

    // MARK: Custom modes (WO-124)

    /// The mode bound to key slot `slot`, on or off; nil when none is.
    func customMode(slot: Int) -> CustomMode? {
        guard let id = customModeSlots[slot] else { return nil }
        return customModes.first { $0.id == id }
    }

    /// The mode with this `id`; nil once it's deleted.
    func customMode(id: String?) -> CustomMode? {
        guard let id else { return nil }
        return customModes.first { $0.id == id }
    }

    /// The key slot `mode` is bound to; nil for none.
    func slot(of id: String) -> Int? {
        customModeSlots.first { $0.value == id }?.key
    }

    /// Adds a mode, on and bound to the first free slot (its key still to be recorded). nil, and nothing added, when it
    /// can't be one (see `CustomModes.validate`). `unfinished`: made blank, and not saved yet (`unfinishedCustomMode`).
    @discardableResult
    func addCustomMode(name: String, instruction: String, unfinished: Bool = false) -> CustomMode? {
        guard CustomModes.validate(name: name, instruction: instruction, existing: customModes) == nil,
              let slot = CustomModes.freeSlot(customModeSlots) else { return nil }
        let mode = CustomMode(name: CustomModes.trimmedName(name), instruction: CustomModes.trimmedInstruction(instruction))
        customModes.append(mode)
        customModeSlots[slot] = mode.id
        // A key left on the free slot by a mode deleted long ago isn't this one's.
        if let action = ShortcutAction.customMode(slot) { setShortcut(nil, for: action) }
        unfinishedCustomMode = unfinished ? mode.id : nil
        saveCustomModes()
        return mode
    }

    /// A mode made blank is kept as it is now (WO-188): saved from here on.
    func finishCustomMode(_ id: String) {
        guard unfinishedCustomMode == id else { return }
        unfinishedCustomMode = nil
        saveCustomModes()
    }

    /// Moves the mode with `id` `steps` places down the list, up when negative (WO-188); false when it can't go there.
    @discardableResult
    func moveCustomMode(_ id: String, by steps: Int) -> Bool {
        guard ModeList.canMove(id, by: steps, in: customModes) else { return false }
        customModes = ModeList.moved(id, by: steps, in: customModes)
        saveCustomModes()
        return true
    }

    /// Puts the mode with `id` at the place `index` in the list, where it was dragged (4.0); false when it's there already.
    @discardableResult
    func moveCustomMode(_ id: String, to index: Int) -> Bool {
        let list = ModeList.moved(id, to: index, in: customModes)
        guard list.map(\.id) != customModes.map(\.id) else { return false }
        customModes = list
        saveCustomModes()
        return true
    }

    /// Adds a copy of the mode with `id` right after it (WO-202, `ModeList.duplicating`), bound to the first free slot, its key
    /// still to be recorded; nil, and nothing added, when there are as many modes as there can be.
    func duplicateCustomMode(_ id: String) -> CustomMode? {
        let copyID = UUID().uuidString
        guard let list = ModeList.duplicating(id, as: copyID, in: customModes),
              let slot = CustomModes.freeSlot(customModeSlots) else { return nil }
        customModes = list
        customModeSlots[slot] = copyID
        // A key left on the free slot by a mode deleted long ago isn't this one's.
        if let action = ShortcutAction.customMode(slot) { setShortcut(nil, for: action) }
        saveCustomModes()
        return customMode(id: copyID)
    }

    /// Changes the mode with `mode.id` to `mode`, trimmed; false, and nothing changed, when it can't be one.
    @discardableResult
    func updateCustomMode(_ mode: CustomMode) -> Bool {
        guard let index = customModes.firstIndex(where: { $0.id == mode.id }),
              CustomModes.validate(name: mode.name, instruction: mode.instruction, existing: customModes,
                                   editing: mode.id) == nil else { return false }
        // A blank mode is one of the speaker's as soon as it has an instruction of theirs (WO-188).
        if unfinishedCustomMode == mode.id, customModes[index].instruction != CustomModes.trimmedInstruction(mode.instruction) {
            unfinishedCustomMode = nil
        }
        // Its context (WO-152) is kept as it's given; "nothing" is kept as none. Its model (WO-161) trimmed, blank as none,
        // and the clean-up provider's when it was changed just now (WO-166).
        customModes[index] = CustomModes.updated(mode, was: customModes[index], provider: polishProvider)
        saveCustomModes()
        return true
    }

    /// Turns the mode with `id` on or off.
    func setCustomMode(_ id: String, on: Bool) {
        guard let index = customModes.firstIndex(where: { $0.id == id }), customModes[index].isOn != on else { return }
        customModes[index].isOn = on
        saveCustomModes()
    }

    /// A deleted mode, with its slot and key, for Undo (see `restoreCustomMode`).
    struct CustomModeRemoval {
        let removal: UndoableRemoval<CustomMode>
        let slot: Int?
        let key: Hotkey?
    }

    /// Deletes the mode with `id`, freeing its slot and its key; what it returns puts them back.
    @discardableResult
    func deleteCustomMode(_ id: String) -> CustomModeRemoval? {
        let bound = self.slot(of: id)
        let action = bound.flatMap { ShortcutAction.customMode($0) }
        let key = action.flatMap { self.shortcut(for: $0) }
        guard let removal = UndoableRemoval<CustomMode>.remove(from: &customModes, where: { $0.id == id }) else { return nil }
        if let bound { customModeSlots[bound] = nil }
        if let action { setShortcut(nil, for: action) }
        // A blank one (WO-188) that Undo brings back is saved as any other.
        if unfinishedCustomMode == id { unfinishedCustomMode = nil }
        saveCustomModes()
        return CustomModeRemoval(removal: removal, slot: bound, key: key)
    }

    /// Undo for `deleteCustomMode`: the mode back at its place, on its slot with its key while they're free; false when
    /// Undo ran out, or it can't go back (6 modes again, or its name taken).
    @discardableResult
    func restoreCustomMode(_ removed: CustomModeRemoval) -> Bool {
        let mode = removed.removal.item
        guard CustomModes.validate(name: mode.name, instruction: mode.instruction, existing: customModes) == nil else { return false }
        var list = customModes
        guard removed.removal.restore(into: &list, isSame: { $0.id == $1.id }) != nil else { return false }
        let ownSlot = removed.slot.flatMap { self.customModeSlots[$0] == nil ? $0 : nil }
        guard let slot = ownSlot ?? CustomModes.freeSlot(customModeSlots) else { return false }
        customModes = list
        customModeSlots[slot] = mode.id
        if let action = ShortcutAction.customMode(slot) {
            var key: Hotkey?
            if removed.slot == slot, let saved = removed.key,
               recordedShortcutMap.conflict(saved.chord, for: action, dictation: hotkey.chord, escapeKeyCode: 53) == nil {
                key = saved
            }
            setShortcut(key, for: action)
        }
        saveCustomModes()
        return true
    }

    /// Reads the modes and their slots as saved: the modes as `CustomModes.decode` keeps them, the slots of modes that
    /// are there. A model saved without its provider (3.21.0, or a settings file it wrote) is the clean-up provider's as it
    /// is now, and saved so (WO-166): a later switch then leaves the mode on the clean-up's model instead of asking the new
    /// provider for it.
    private func loadCustomModes() {
        // A blank mode being written (WO-188) outlasts what the sync folder brings: its editor is open.
        let blank = customMode(id: unfinishedCustomMode)
        let blankSlot = blank.flatMap { self.slot(of: $0.id) }
        let saved = CustomModes.decode(UserDefaults.standard.data(forKey: "customModes")).modes
        // As stored, which an import has just written.
        let provider = UserDefaults.standard.string(forKey: "polishProvider").flatMap { ProviderID(rawValue: $0) } ?? .openrouter
        customModes = CustomModes.withModelProviders(saved, provider: provider)
        if customModes != saved { UserDefaults.standard.set(CustomModes.encode(customModes), forKey: "customModes") }
        let stored = (UserDefaults.standard.dictionary(forKey: "customModeSlots") as? [String: String]) ?? [:]
        var slots: [Int: String] = [:]
        for (key, id) in stored { if let slot = Int(key) { slots[slot] = id } }
        customModeSlots = CustomModes.boundSlots(slots, modes: customModes)
        guard let blank, let blankSlot, customModeSlots[blankSlot] == nil, customModes.count < CustomModes.limit else {
            unfinishedCustomMode = nil
            return
        }
        customModes.append(blank)
        customModeSlots[blankSlot] = blank.id
    }

    private func saveCustomModes() {
        customModeSlots = CustomModes.boundSlots(customModeSlots, modes: customModes)
        let saved = customModes.filter { $0.id != unfinishedCustomMode }
        // Whoever has a mode, or deletes the last one, knows of them: Home doesn't offer one any more (WO-210).
        if !teachModeSettled,
           !saved.isEmpty || !CustomModes.decode(UserDefaults.standard.data(forKey: "customModes")).modes.isEmpty {
            teachModeSettled = true
        }
        UserDefaults.standard.set(CustomModes.encode(saved), forKey: "customModes")
        var stored: [String: String] = [:]
        for (slot, id) in customModeSlots where id != unfinishedCustomMode { stored[String(slot)] = id }
        UserDefaults.standard.set(stored, forKey: "customModeSlots")
    }

    // MARK: Modes in the sync folder (WO-199)

    /// The modes the sync folder shares: all but a blank one that's being written (WO-188).
    var syncedModes: [CustomMode] { customModes.filter { $0.id != unfinishedCustomMode } }

    /// How many modes the sync folder may leave here: a blank one that's being written has a place of its own.
    var syncModeLimit: Int { CustomModes.limit - (unfinishedCustomMode == nil ? 0 : 1) }

    /// The modes a sync leaves here, in their order. Each keeps its slot and key; one that became another's (`joined`) gives
    /// them to that one, one that's gone frees them, and one that came has a slot and no key (`SyncFolder.modeSlots`). A blank
    /// mode that's being written stays after them: its editor is open.
    func replaceSyncedModes(_ modes: [CustomMode], joined: [String: String]) {
        var list = CustomModes.withModelProviders(modes, provider: polishProvider)
        if let blank = customMode(id: unfinishedCustomMode) { list.append(blank) }
        let after = SyncFolder.modeSlots(customModeSlots, ids: list.map(\.id), joined: joined)
        for slot in after.cleared {
            if let action = ShortcutAction.customMode(slot), shortcut(for: action) != nil { setShortcut(nil, for: action) }
        }
        customModes = list
        customModeSlots = after.slots
        saveCustomModes()
    }

    // MARK: Translation

    /// What `translationLanguage` holds when the language is typed in.
    static let otherTranslationLanguage = "other"

    /// What a translation dictation is translated into; nil while translation mode is off, or another language is picked
    /// without a name.
    var translationTarget: TranslationTarget? {
        guard translationEnabled else { return nil }
        return TranslationTarget(translationLanguage == Self.otherTranslationLanguage ? translationOtherLanguage
                                                                                      : translationLanguage)
    }

    /// Whether command mode's chord is the same as translation's, while both are on: then it does nothing.
    var commandChordClashes: Bool {
        commandModeEnabled && translationTarget != nil && commandChord == translationChord
    }

    // MARK: Providers

    /// The key requests use: OPENROUTER_API_KEY, when set, in place of the saved OpenRouter key.
    func apiKey(for id: ProviderID) -> String {
        // A provider just removed has no key as far as the app goes, though it stays saved until Undo runs out (WO-71).
        if pendingRemovals.contains(id.rawValue) { return "" }
        if id == .openrouter, let env = Self.openRouterKeyFromEnvironment { return env }
        return savedAPIKey(for: id)
    }

    /// The key saved in Settings, which is what a key field shows and edits, so OPENROUTER_API_KEY is never saved.
    func savedAPIKey(for id: ProviderID) -> String {
        pendingRemovals.contains(id.rawValue) ? "" : apiKeys[id.rawValue] ?? ""
    }

    /// Read once: the environment doesn't change while the app runs, and copying all of it on every call added up, with
    /// every provider's status and menu asking several times per redraw.
    static let openRouterKeyFromEnvironment: String? =
        ProcessInfo.processInfo.environment["OPENROUTER_API_KEY"].flatMap { $0.isEmpty ? nil : $0 }

    func setAPIKey(_ key: String, for id: ProviderID) {
        let trimmed = key.trimmingCharacters(in: .whitespacesAndNewlines)
        guard apiKeys[id.rawValue, default: ""] != trimmed else { return }
        apiKeys[id.rawValue] = trimmed.isEmpty ? nil : trimmed
        unsavedKeys = (unsavedKeys ?? [:]).merging([id.rawValue: trimmed]) { _, new in new }
        if !saveKeys() { retryKeys() }
    }

    /// Saves the keys changed since the last time that worked, on top of what the file holds now, not only what was read at
    /// launch, so a key never read here isn't erased. False, and nothing written, when the file can't be read, or when it
    /// couldn't be written.
    @discardableResult
    func saveKeys() -> Bool {
        guard let changes = unsavedKeys else { return true }
        guard let saved = Credentials.saved(attempts: 1) else { return false }
        let keys = LateRead.keys(saved, changes: changes).merging(apiKeys) { _, current in current }
        if keys != apiKeys { apiKeys = keys }
        guard changes.isEmpty || Credentials.save(keys) else { return false }
        unsavedKeys = nil
        return true
    }

    /// Reads and saves the keys again, until both work: called at launch, and after a change that couldn't be saved.
    func retryKeys() {
        guard unsavedKeys != nil, keysRetry == nil else { return }
        keysRetry = Task { @MainActor [weak self] in
            var tries = 0
            while let self, !Task.isCancelled {
                try? await Task.sleep(for: .seconds(LateRead.delay(after: tries)))
                tries += 1
                if self.saveKeys() { break }
                // Not a moment's trouble any more, and a key would be lost.
                if tries == 3, self.unsavedKeys?.isEmpty == false { AppDataWrites.onCantSave?() }
            }
            self?.keysRetry = nil
        }
    }

    func baseURL(for id: ProviderID) -> String {
        baseURLs[id.rawValue] ?? id.defaultBaseURL
    }

    func setBaseURL(_ url: String, for id: ProviderID) {
        let trimmed = url.trimmingCharacters(in: .whitespacesAndNewlines)
        baseURLs[id.rawValue] = (trimmed.isEmpty || trimmed == id.defaultBaseURL) ? nil : trimmed
        UserDefaults.standard.set(baseURLs, forKey: "baseURLs")
    }

    func endpoint(for id: ProviderID) -> ProviderEndpoint? {
        let raw = baseURL(for: id).trimmingCharacters(in: CharacterSet(charactersIn: "/ "))
        guard let url = URL(string: raw), let scheme = url.scheme, scheme.hasPrefix("http"), url.host != nil else {
            return nil
        }
        return ProviderEndpoint(id: id, baseURL: url, apiKey: apiKey(for: id))
    }

    func isConfigured(_ id: ProviderID) -> Bool {
        endpoint(for: id) != nil && (!id.requiresKey || !apiKey(for: id).isEmpty)
    }

    /// Whether a step uses this provider: speech to text (unless it runs on this Mac), clean-up, or either's backup
    /// (while switched on).
    func isInUse(_ id: ProviderID) -> Bool {
        let speech = speechEngine == .provider
        return (speech && sttProvider == id) || (polishEnabled && polishProvider == id)
            || (speech && sttBackupEnabled && sttBackupProvider == id)
            || (polishEnabled && polishBackupEnabled && polishBackupProvider == id)
    }

    /// Whether a dictation can be transcribed: on this Mac always, by a provider once it's configured.
    var speechReady: Bool {
        SpeechSetup.ready(engine: speechEngine, providerConfigured: isConfigured(sttProvider))
    }

    /// Whether dictations are cleaned up, as far as the global settings go (see `SpeechSetup.cleansUp`).
    var cleansUp: Bool {
        SpeechSetup.cleansUp(enabled: polishEnabled, engine: speechEngine, providerConfigured: isConfigured(polishProvider))
    }

    /// What the speech-to-text step reports when it can't run (see `speechReady`).
    var speechSetupMessage: String {
        L("请先在设置里配置语音转文字服务商（\(sttProvider.displayName)）",
          "Set up the speech-to-text provider (\(sttProvider.displayName)) in Settings first")
    }

    /// Whether the Providers page lists this provider: one in use, with a key or an address of its own, or added there.
    func isSetUp(_ id: ProviderID) -> Bool {
        if pendingRemovals.contains(id.rawValue), !isInUse(id) { return false }
        return isInUse(id) || !apiKey(for: id).isEmpty || baseURLs[id.rawValue] != nil || addedProviders.contains(id.rawValue)
    }

    /// Lists a provider on the Providers page, to fill in its key or address.
    func addProvider(_ id: ProviderID) {
        // Added again while its removal waits: the removal goes through first, so it comes back fresh.
        if pendingRemovals.contains(id.rawValue) {
            pendingRemovals.undo(id.rawValue)
            forget(id.rawValue)
        }
        guard !addedProviders.contains(id.rawValue) else { return }
        addedProviders.append(id.rawValue)
        UserDefaults.standard.set(addedProviders, forKey: "addedProviders")
    }

    /// Takes a provider off the Providers page (WO-71): at once as far as the app goes, but its key, address and place
    /// are forgotten only when Undo runs out (`PendingRemovals.undoWindow`) or the app quits, so `undoRemoval` brings all
    /// of it back. Not one a step uses.
    func removeProvider(_ id: ProviderID) {
        guard !isInUse(id), !pendingRemovals.contains(id.rawValue) else { return }
        pendingRemovals.add(id.rawValue, at: Date())
        DispatchQueue.main.asyncAfter(deadline: .now() + PendingRemovals.undoWindow + 0.05) { [weak self] in
            self?.expireRemovals()
        }
    }

    /// Undo for a provider just removed: nothing saved had changed, so its row, key and address are as they were.
    func undoRemoval(_ id: ProviderID) {
        pendingRemovals.undo(id.rawValue)
    }

    func isPendingRemoval(_ id: ProviderID) -> Bool {
        pendingRemovals.contains(id.rawValue)
    }

    /// The provider removed last whose Undo hasn't run out: what ⌘Z on the Providers page brings back (WO-79).
    var newestPendingRemoval: ProviderID? {
        pendingRemovals.newest.flatMap { ProviderID(rawValue: $0) }
    }

    /// A step switched to a provider whose removal waits keeps it: the removal is undone, so the step has its key at once
    /// rather than none until the removal runs out (WO-79).
    private func keepIfPendingRemoval(_ id: ProviderID) {
        if pendingRemovals.contains(id.rawValue) { pendingRemovals.undo(id.rawValue) }
    }

    /// Carries out the removals whose Undo has run out.
    private func expireRemovals() {
        guard !pendingRemovals.isEmpty else { return }
        var removals = pendingRemovals
        removals.expire(at: Date(), in: Forgetter(settings: self))
        pendingRemovals = removals
    }

    /// Carries out every removal still waiting (the app is quitting).
    func commitPendingRemovals() {
        guard !pendingRemovals.isEmpty else { return }
        var removals = pendingRemovals
        removals.expireAll(in: Forgetter(settings: self))
        pendingRemovals = removals
    }

    /// Forgets a removed provider for good: its key (deleted from the credentials file), its address and its place on
    /// the page. One a step was switched to meanwhile is kept as it is.
    private func forget(_ provider: String) {
        guard let id = ProviderID(rawValue: provider), !isInUse(id) else { return }
        setAPIKey("", for: id)
        setBaseURL("", for: id)
        addedProviders.removeAll { $0 == id.rawValue }
        UserDefaults.standard.set(addedProviders, forKey: "addedProviders")
    }

    /// The settings as `PendingRemovals` forgets through them.
    private struct Forgetter: ProviderForgetting {
        let settings: AppSettings
        func forget(_ provider: String) { settings.forget(provider) }
    }

    var sttEndpoint: ProviderEndpoint? { endpoint(for: sttProvider) }
    var polishEndpoint: ProviderEndpoint? { endpoint(for: polishProvider) }

    /// The backup speech-to-text route, when switched on, configured, and actually different from the primary.
    var sttBackupEndpoint: ProviderEndpoint? {
        let model = sttBackupModel.trimmingCharacters(in: .whitespaces)
        guard speechEngine == .provider, sttBackupEnabled, !model.isEmpty, sttBackupProvider.supportsSTT, isConfigured(sttBackupProvider),
              sttBackupProvider != sttProvider || model != sttModel.trimmingCharacters(in: .whitespaces) else { return nil }
        return endpoint(for: sttBackupProvider)
    }

    func selectSTTBackupProvider(_ id: ProviderID) {
        keepIfPendingRemoval(id)
        guard id != sttBackupProvider else { return }
        sttBackupProvider = id
        sttBackupModel = id.defaultBackupSTTModel
    }

    /// The backup route, when switched on, configured, and actually different from the primary.
    var polishBackupEndpoint: ProviderEndpoint? {
        let model = polishBackupModel.trimmingCharacters(in: .whitespaces)
        guard polishBackupEnabled, !model.isEmpty, isConfigured(polishBackupProvider),
              polishBackupProvider != polishProvider || model != polishModel else { return nil }
        return endpoint(for: polishBackupProvider)
    }

    /// Switching provider swaps in that provider's default model, since model IDs aren't portable.
    func selectSTTProvider(_ id: ProviderID) {
        keepIfPendingRemoval(id)
        guard id != sttProvider else { return }
        sttProvider = id
        sttModel = id.defaultSTTModel
    }

    func selectPolishProvider(_ id: ProviderID) {
        keepIfPendingRemoval(id)
        guard id != polishProvider else { return }
        polishProvider = id
        polishModel = id.defaultChatModel
    }

    func selectPolishBackupProvider(_ id: ProviderID) {
        keepIfPendingRemoval(id)
        guard id != polishBackupProvider else { return }
        polishBackupProvider = id
        polishBackupModel = id.defaultBackupChatModel
    }

    // MARK: OpenRouter hosts

    /// The host to ask first for this model, or nil to let OpenRouter pick the fastest.
    func openRouterHost(for model: String) -> String? {
        openRouterHosts[model.trimmingCharacters(in: .whitespaces)]
    }

    func setOpenRouterHost(_ host: String?, for model: String) {
        let model = model.trimmingCharacters(in: .whitespaces)
        guard !model.isEmpty else { return }
        openRouterHosts[model] = host?.isEmpty == false ? host : nil
        UserDefaults.standard.set(openRouterHosts, forKey: "openRouterHosts")
    }

    /// Who is speaking (WO-186), as a mode's request and Ask's carry it.
    var aboutMe: AboutMe { AboutMe(name: aboutMeName, signOff: aboutMeSignOff, work: aboutMeWork) }

    // MARK: App profiles

    /// How heavily dictations are cleaned up, as far as the global settings go: `polishEnabled` with its level.
    var polishStrength: PolishStrength {
        get { PolishStrength.stored(enabled: polishEnabled, level: polishLevel) ?? .standard }
        set {
            polishLevel = newValue.rawValue
            polishEnabled = newValue != .off
        }
    }

    /// What happens to other apps' sound while recording (see OutputMute): the old switch with the choice next to it.
    var otherAudio: OtherAudio {
        get { OtherAudio.stored(muteSwitch: muteWhileRecording, choice: otherAudioChoice) }
        set {
            otherAudioChoice = newValue.rawValue
            muteWhileRecording = newValue.muteSwitch
        }
    }

    /// What a dictation runs with when no profile applies.
    var globalDictationSettings: DictationSettings {
        DictationSettings(polishEnabled: true, pressEnter: pressEnterAfterInsert, language: sttLanguage,
                          extraInstructions: StyleLearning.compose(extraInstructions, note: learnStyle ? styleNote : ""))
            .withStrength(polishStrength)
    }

    /// What a dictation started in the app with this bundle ID runs with.
    func dictationSettings(forApp bundleID: String?) -> DictationSettings {
        runnable(globalDictationSettings.applying(AppProfile.matching(bundleID, in: appProfiles), app: bundleID,
                                                  recommendation: recommendation(for: bundleID)))
    }

    /// What a dictation started in the browser `bundleID` on `host` runs with (WO-209): the website's settings; nil when it has
    /// none, so the browser's own stay.
    func dictationSettings(forSite host: String?, browser bundleID: String?) -> DictationSettings? {
        guard let site = WebSite.matching(host, in: appProfiles) else { return nil }
        return runnable(globalDictationSettings.applying(site, app: bundleID))
    }

    /// What a retry of a dictation made with the profile `id` runs with: that profile's settings while it still exists,
    /// the global ones otherwise, with the strength recommended for `recommendation` (the kind of app it was made in, as
    /// saved) while the recommended settings are on.
    func dictationSettings(profileID id: String?, recommendation: String? = nil) -> DictationSettings {
        runnable(globalDictationSettings.applying(appProfiles.first { $0.id == id },
                                                  recommendation: recommendedAppSettings
                                                      ? recommendation.flatMap(AppCategory.init(rawValue:)) : nil))
    }

    /// The kind of app `bundleID` is, while the recommended settings are on and the table has it.
    func recommendation(for bundleID: String?) -> AppCategory? {
        recommendedAppSettings ? RecommendedApps.category(for: bundleID) : nil
    }

    /// `dictation` without a clean-up it can't have (see `SpeechSetup.cleansUp`).
    private func runnable(_ dictation: DictationSettings) -> DictationSettings {
        var dictation = dictation
        dictation.polishEnabled = SpeechSetup.cleansUp(enabled: dictation.polishEnabled, engine: speechEngine,
                                                       providerConfigured: isConfigured(polishProvider))
        return dictation
    }

    /// Adds a profile for an app, following the global settings until it's edited; an app that has one already keeps it.
    @discardableResult
    func addAppProfile(bundleID: String, name: String) -> AppProfile {
        if let existing = AppProfile.matching(bundleID, in: appProfiles) { return existing }
        let profile = AppProfile(app: bundleID, name: name)
        appProfiles.append(profile)
        saveAppProfiles()
        return profile
    }

    /// Adds settings for the website `host` (WO-209, as `WebSite.parse` gives it); one that has them already keeps them.
    @discardableResult
    func addWebsite(host: String) -> AppProfile {
        if let existing = appProfiles.first(where: { $0.site == host }) { return existing }
        let profile = WebSite.newProfile(host: host)
        appProfiles.append(profile)
        saveAppProfiles()
        return profile
    }

    func updateAppProfile(_ profile: AppProfile) {
        guard let index = appProfiles.firstIndex(where: { $0.id == profile.id }), appProfiles[index] != profile else { return }
        appProfiles[index] = profile
        saveAppProfiles()
    }

    /// Removes the profile; what it returns puts the whole profile back (WO-68, `restoreAppProfile`).
    @discardableResult
    func removeAppProfile(id: String) -> UndoableRemoval<AppProfile>? {
        let removal = UndoableRemoval<AppProfile>.remove(from: &appProfiles) { $0.id == id }
        appProfiles.removeAll { $0.id == id }
        saveAppProfiles()
        return removal
    }

    /// Undo for `removeAppProfile` (WO-68): the profile back at its place, preferences and all, unless it has run out or
    /// the app has a profile again. Returns whether it went back.
    @discardableResult
    func restoreAppProfile(_ removal: UndoableRemoval<AppProfile>) -> Bool {
        var profiles = appProfiles
        guard removal.restore(into: &profiles, isSame: { $0.id == $1.id || $0.matches($1.app) }) != nil else { return false }
        appProfiles = profiles
        saveAppProfiles()
        return true
    }

    /// Set for the UI snapshots: the profiles shown are samples, and nothing about them is saved.
    private var appProfilesAreSamples = false

    /// For the UI snapshots: shows these profiles in place of the saved ones, which stay as they are.
    func showSampleAppProfiles(_ profiles: [AppProfile]) {
        appProfilesAreSamples = true
        appProfiles = profiles
    }

    /// For the UI snapshots (WO-125): shows these modes in place of the speaker's, bound to slots 1, 2, … with `keys`
    /// (nil: no key). The modes are never saved, so a run that stops halfway leaves none behind; the slots' keys are
    /// stored settings, and the closure returned puts them back, and the modes.
    func showSnapshotModes(_ modes: [CustomMode], keys: [Hotkey?]) -> () -> Void {
        let savedModes = customModes
        let savedSlots = customModeSlots
        let actions = (1...CustomModes.limit).compactMap { ShortcutAction.customMode($0) }
        let savedKeys = actions.map { self.shortcut(for: $0) }
        let shown = Array(modes.prefix(CustomModes.limit))
        var slots: [Int: String] = [:]
        for (index, mode) in shown.enumerated() { slots[index + 1] = mode.id }
        customModes = shown
        customModeSlots = slots
        for (index, action) in actions.enumerated() { setShortcut(index < keys.count ? keys[index] : nil, for: action) }
        return { [self] in
            customModes = savedModes
            customModeSlots = savedSlots
            for (index, action) in actions.enumerated() { setShortcut(savedKeys[index], for: action) }
        }
    }

    /// For the UI snapshots' crowded pictures (WO-51): far more terms, learned terms, snippets and apps than anyone starts
    /// with, shown in place of the saved ones; the learned terms, snippets and apps aren't saved. The vocabulary is a
    /// stored setting, so the closure returned puts it back (and the rest) once the pictures are taken.
    func showCrowdedSamples(vocabulary terms: [String], starred: [String], learned: [LearnedTerm], snippets crowdedSnippets: [Snippet],
                            profiles: [AppProfile]) -> () -> Void {
        let saved = (vocabulary, learnedTerms, snippets, appProfiles, storedStars)
        storedStars = WordList.stars(starred)
        vocabulary = terms.joined(separator: ", ")
        learnedTerms = learned
        snippets = crowdedSnippets
        showSampleAppProfiles(profiles)
        return { [self] in
            vocabulary = saved.0
            learnedTerms = saved.1
            snippets = saved.2
            appProfiles = saved.3
            storedStars = saved.4
        }
    }

    /// `style-snippets-<lang>.png` (WO-94): the snippets shown as `samples` (never saved, as `showCrowdedSamples`); the
    /// closure puts the user's back.
    func showSampleSnippets(_ samples: [Snippet]) -> () -> Void {
        let saved = snippets
        snippets = samples
        return { [self] in snippets = saved }
    }

    private func saveAppProfiles() {
        guard !appProfilesAreSamples else { return }
        UserDefaults.standard.set(try? JSONEncoder().encode(appProfiles), forKey: "appProfiles")
    }

    // MARK: Model prices

    func customPrice(_ provider: ProviderID, _ model: String) -> ModelPrice? {
        modelPrices[ModelPrice.key(provider, model)]
    }

    func setCustomPrice(_ provider: ProviderID, _ model: String, _ price: ModelPrice?) {
        guard !model.trimmingCharacters(in: .whitespaces).isEmpty else { return }
        let key = ModelPrice.key(provider, model)
        if let price, !price.isEmpty { modelPrices[key] = price } else { modelPrices[key] = nil }
        UserDefaults.standard.set(try? JSONEncoder().encode(modelPrices), forKey: "modelPrices")
    }

    // MARK: Spending limit

    /// The monthly spending limit in USD while it's on and a positive amount; nil otherwise.
    var activeSpendLimit: Double? {
        spendLimitEnabled && monthlySpendLimit.isFinite && monthlySpendLimit > 0 ? monthlySpendLimit : nil
    }

    /// Which of this month's spending reminders were shown, so each comes once (see `SpendLimit.State`). Not published:
    /// nothing on screen shows it.
    var spendReminderState: SpendLimit.State {
        get { SpendLimit.State(stored: UserDefaults.standard.string(forKey: "spendReminder") ?? "") }
        set { UserDefaults.standard.set(newValue.stored, forKey: "spendReminder") }
    }

    // MARK: Learned vocabulary

    /// Adds what the user's corrections taught to the vocabulary (`WordList.learn`): a learned word it had lost comes back,
    /// one the user removed doesn't. Returns the terms the vocabulary got.
    @discardableResult
    func learn(_ corrections: [Correction]) -> [String] {
        var words = self.words
        let added = WordList.learn(corrections, into: &words)
        self.words = words
        return added
    }

    /// The vocabulary, the learned words, the forgotten ones and the starred ones, as `WordList` removes and restores them.
    private var words: WordList.Words {
        get {
            WordList.Words(vocabulary: vocabularyList, learned: learnedTerms, forgotten: forgottenTerms, starred: starredWords)
        }
        set {
            if newValue.learned != learnedTerms { replaceLearnedTerms(newValue.learned) }
            if newValue.forgotten != forgottenTerms { replaceForgottenTerms(newValue.forgotten) }
            if newValue.starred != starredWords { replaceStarredWords(newValue.starred) }
            if newValue.vocabulary != vocabularyList { vocabulary = newValue.vocabulary.joined(separator: ", ") }
        }
    }

    /// ✕ on a word (WO-179): gone from the vocabulary and, if it was learned, from the learned words, and not learned
    /// again. What it returns undoes it (`restoreWord`).
    func removeWord(_ row: WordList.Row) -> WordList.Removal? {
        var words = self.words
        guard let removal = WordList.remove(row, from: &words) else { return nil }
        self.words = words
        return removal
    }

    /// The words to always get right (WO-196), by their entries in lower case, in their order; only ones the vocabulary
    /// holds.
    var starredWords: [String] { WordList.stars(storedStars, in: vocabularyList) }

    /// Puts a word's star on or takes it off; nothing when there's no room for one more (`WordList.starLimit`).
    func star(_ row: WordList.Row, _ on: Bool) {
        guard let stars = WordList.starring(row, on, in: starredWords) else { return }
        replaceStarredWords(stars)
    }

    /// Undo for `removeWord`: the word back in both lists at its places, unless it has run out.
    @discardableResult
    func restoreWord(_ removal: WordList.Removal) -> Bool {
        var words = self.words
        guard WordList.restore(removal, to: &words) else { return false }
        self.words = words
        return true
    }

    /// Adds an imported file's new terms to the vocabulary, leaving out ones already in it (ignoring case) and ones
    /// `VocabularyTransfer.plan` keeps out of every clean-up request. Importing is the user asking for these terms, so
    /// one they once removed from the learned terms may be learned again too. Returns what it did.
    @discardableResult
    func importVocabulary(_ terms: [String]) -> VocabularyTransfer.ImportPlan {
        let plan = VocabularyTransfer.plan(terms, existing: vocabularyList)
        if !plan.added.isEmpty { vocabulary = VocabularyTransfer.merged(vocabulary, adding: plan.added) }
        let kept = Set(vocabularyList.map { $0.lowercased() }).intersection(terms.map { VocabularyEntry.normalized($0).lowercased() })
        if !forgottenTerms.isDisjoint(with: kept) {
            forgottenTerms.subtract(kept)
            UserDefaults.standard.set(Array(forgottenTerms), forKey: "forgottenVocabulary")
        }
        return plan
    }

    /// Makes a learned term's misheard form a correction pair (WO-60): from now on it's replaced in every dictation.
    func addReplacement(heard: String, term: String) {
        importVocabulary([VocabularyEntry(heard: heard, term: term).text])
    }

    /// The vocabulary as it's exported: each term with how recognition misheard it, when it was learned from a fix, and
    /// each correction pair with what it replaces.
    var vocabularyForExport: [VocabularyTransfer.Term] {
        let learned = Dictionary(learnedTerms.map { ($0.term.lowercased(), $0.heardAs) }, uniquingKeysWith: { first, _ in first })
        return vocabularyList.map { item in
            let entry = VocabularyEntry(item)
            if let heard = entry.heard { return VocabularyTransfer.Term(term: entry.term, replaces: heard) }
            return VocabularyTransfer.Term(term: item, heardAs: learned[item.lowercased()] ?? [])
        }
    }

    /// The vocabulary's correction pairs, then the misheard forms of its terms, newest first, for the clean-up prompt.
    var misheardHints: [Correction] {
        let terms = Set(vocabularyTerms.map { $0.lowercased() })
        let learned = learnedTerms.reversed()
            .filter { terms.contains($0.term.lowercased()) }
            .flatMap { learned in learned.heardAs.map { Correction(heard: $0, corrected: learned.term) } }
        var seen = Set<Correction>()
        return (vocabularyReplacements + learned).filter { seen.insert($0).inserted }.prefix(40).map { $0 }
    }

    private func saveLearnedTerms() {
        UserDefaults.standard.set(try? JSONEncoder().encode(learnedTerms), forKey: "learnedVocabulary")
    }

    /// The vocabulary's entries as stored and shown: terms, and correction pairs "heard → written" (`VocabularyEntry`).
    var vocabularyList: [String] {
        vocabulary.split(whereSeparator: { $0 == "," || $0 == "，" || $0 == "\n" })
            .map { $0.trimmingCharacters(in: .whitespaces) }
            .filter { !$0.isEmpty }
    }

    /// The vocabulary's terms: a pair's written side.
    var vocabularyTerms: [String] { VocabularyEntry.terms(vocabularyList) }

    /// The vocabulary's correction pairs, put in after the clean-up (WO-60).
    var vocabularyReplacements: [Correction] { VocabularyEntry.pairs(vocabularyList) }

    /// What speech-to-text and the clean-up are given as vocabulary: the snippets' triggers ahead of the vocabulary's
    /// terms, so a trigger comes through as written for its snippet to be found, and the words to always get right (WO-196)
    /// ahead of both.
    var dictationVocabulary: [String] {
        VocabularyHints.starredFirst(storedStars, vocabulary: vocabularyList,
                                     terms: SnippetExpander.vocabulary(snippets, before: vocabularyTerms))
    }

    // MARK: Snippets

    /// Adds the snippet, or replaces the one with its ID.
    func saveSnippet(_ snippet: Snippet) {
        if let index = snippets.firstIndex(where: { $0.id == snippet.id }) {
            snippets[index] = snippet
        } else {
            snippets.append(snippet)
        }
        saveSnippets()
    }

    /// Removes the snippet; what it returns puts it back (WO-68, `restoreSnippet`).
    @discardableResult
    func deleteSnippet(_ snippet: Snippet) -> UndoableRemoval<Snippet>? {
        let removal = UndoableRemoval<Snippet>.remove(from: &snippets) { $0.id == snippet.id }
        snippets.removeAll { $0.id == snippet.id }
        saveSnippets()
        return removal
    }

    /// Undo for `deleteSnippet` (WO-68): the snippet back at its place, unless it has run out or its trigger is taken
    /// again. Returns whether it went back.
    @discardableResult
    func restoreSnippet(_ removal: UndoableRemoval<Snippet>) -> Bool {
        var list = snippets
        let key = SnippetExpander.key(removal.item.trigger)
        guard removal.restore(into: &list, isSame: { $0.id == $1.id || SnippetExpander.key($0.trigger) == key }) != nil else { return false }
        snippets = list
        saveSnippets()
        return true
    }

    /// Adds an imported file's new snippets (WO-62), leaving out ones whose trigger is already taken. Returns what it did.
    @discardableResult
    func importSnippets(_ imported: [Snippet]) -> AppImport.SnippetPlan {
        let plan = AppImport.plan(snippets: imported, existing: snippets)
        guard !plan.added.isEmpty else { return plan }
        snippets.append(contentsOf: plan.added)
        saveSnippets()
        return plan
    }

    private func saveSnippets() {
        UserDefaults.standard.set(try? JSONEncoder().encode(snippets), forKey: "snippets")
    }

    // MARK: Sync folder (WO-76; see the extension below)

    /// The forgotten terms, in order, for the sync folder.
    var syncedForgottenTerms: [String] { forgottenTerms.sorted() }

    /// What the sync folder brought, saved. Not while the UI snapshots show samples.
    func replaceLearnedTerms(_ terms: [LearnedTerm]) {
        learnedTerms = terms
        saveLearnedTerms()
    }

    func replaceForgottenTerms(_ terms: Set<String>) {
        forgottenTerms = terms
        UserDefaults.standard.set(Array(forgottenTerms), forKey: "forgottenVocabulary")
    }

    func replaceStarredWords(_ stars: [String]) {
        storedStars = stars
        UserDefaults.standard.set(stars, forKey: "starredVocabulary")
    }

    func replaceSnippets(_ list: [Snippet]) {
        snippets = list
        saveSnippets()
    }

    func replaceAppProfiles(_ profiles: [AppProfile]) {
        guard !appProfilesAreSamples else { return }
        appProfiles = profiles
        saveAppProfiles()
    }
}

// MARK: - Sync folder (WO-76)

extension AppSettings {
    /// The platform's name in the sync file.
    static let syncPlatform = "macOS"

    /// This Mac's name in the sync file, made once. Never synced or exported.
    var syncDevice: String {
        if let saved = UserDefaults.standard.string(forKey: "syncDevice"), !saved.isEmpty { return saved }
        let made = UUID().uuidString
        UserDefaults.standard.set(made, forKey: "syncDevice")
        return made
    }

    /// What the sync folder shares (see `SyncFolder`): the vocabulary with its pairs, learned and forgotten terms,
    /// snippets, app settings and the websites' (WO-209), the clean-up preferences, About me (WO-186), the words to always
    /// get right (WO-196) and the speaker's modes with their order, without their keys (WO-199). Never an API key.
    func syncSnapshot() -> SyncFolder.Snapshot {
        // The modes and the profiles on their own: the literal is long enough for the type checker as it is.
        let others: SyncFolder.Snapshot = [
            "vocabulary": SyncFolder.items("vocabulary", vocabularyList.map { SyncFolder.vocabularyValue($0) }),
            "learned": SyncFolder.items("learned", learnedTerms.map {
                SyncFolder.learnedValue(term: $0.term, heardAs: $0.heardAs, learnedAt: $0.date)
            }),
            "forgotten": SyncFolder.items("forgotten", syncedForgottenTerms.map { SyncFolder.forgottenValue($0) }),
            "snippets": SyncFolder.items("snippets", snippets.map { SyncFolder.snippetValue(trigger: $0.trigger, expansion: $0.expansion) }),
            "settings": SyncFolder.items("settings", [
                SyncFolder.settingValue(name: "extraInstructions", value: extraInstructions),
                SyncFolder.settingValue(name: "styleNote", value: styleNote),
            ]),
            "aboutMe": SyncFolder.items("aboutMe", [
                SyncFolder.aboutMeValue(.name, aboutMeName),
                SyncFolder.aboutMeValue(.signOff, aboutMeSignOff),
                SyncFolder.aboutMeValue(.work, aboutMeWork),
            ]),
            "starred": SyncFolder.items("starred", starredWords.map { SyncFolder.starredValue($0) }),
        ]
        return others.merging(SyncFolder.profileItems(appProfiles, platform: Self.syncPlatform)) { _, profiles in profiles }
            .merging(SyncFolder.modeItems(syncedModes)) { _, modes in modes }
    }

    /// Puts what a sync brought in place of what `snapshot` held. A collection that didn't change is left as it is; a
    /// snippet or app setting that can't be synced (no trigger, no name or app) stays. `joined`: the modes that became one with
    /// another computer's (`SyncFolder.Plan.joined`).
    func applySynced(_ live: SyncFolder.Snapshot, over snapshot: SyncFolder.Snapshot, joined: [String: String] = [:]) {
        func changed(_ collection: String) -> [SyncFolder.Item]? {
            guard let items = live[collection], items != snapshot[collection] else { return nil }
            return items
        }
        if let items = changed("vocabulary") {
            vocabulary = items.compactMap { $0.value["text"]?.string }.joined(separator: ", ")
        }
        if let items = changed("learned") {
            replaceLearnedTerms(items.compactMap { item in
                guard let term = item.value["term"]?.string else { return nil }
                let heardAs = (item.value["heardAs"]?.array ?? []).compactMap { $0.string }
                let at = Double(item.value["learnedAt"]?.int ?? 0) / 1000
                return LearnedTerm(term: term, heardAs: heardAs, date: Date(timeIntervalSince1970: at))
            })
        }
        if let items = changed("forgotten") {
            replaceForgottenTerms(Set(items.compactMap { $0.value["term"]?.string?.lowercased() }))
        }
        if let items = changed("starred") {
            replaceStarredWords(WordList.stars(items.map(\.key)))
        }
        if let items = changed("snippets") {
            let values = snippets.map { SyncFolder.snippetValue(trigger: $0.trigger, expansion: $0.expansion) }
            var ids: [String: String] = [:]
            var unsynced: [Snippet] = []
            for (snippet, key) in zip(snippets, SyncFolder.keys("snippets", values)) {
                if let key { ids[key] = snippet.id } else { unsynced.append(snippet) }
            }
            let synced = items.compactMap { item -> Snippet? in
                guard let trigger = item.value["trigger"]?.string, let expansion = item.value["expansion"]?.string else { return nil }
                return Snippet(id: ids[item.key] ?? UUID().uuidString, trigger: trigger, expansion: expansion)
            }
            replaceSnippets(synced + unsynced)
        }
        let apps = changed("profiles")
        let sites = changed("sites")
        if apps != nil || sites != nil {
            replaceAppProfiles(SyncFolder.mergedProfiles(appProfiles, apps: apps, sites: sites, platform: Self.syncPlatform))
        }
        if let items = changed("modes") {
            replaceSyncedModes(SyncFolder.modes(from: items), joined: joined)
        }
        if let items = changed("settings") {
            for item in items {
                guard let value = item.value["value"]?.string else { continue }
                switch item.key {
                case "extraInstructions": if extraInstructions != value { extraInstructions = value }
                case "styleNote": if styleNote != value { styleNote = value }
                default: break
                }
            }
        }
        if let items = changed("aboutMe") {
            for item in items {
                guard let value = item.value["value"]?.string else { continue }
                switch AboutMe.Field(rawValue: item.key) {
                case .name?: if aboutMeName != value { aboutMeName = value }
                case .signOff?: if aboutMeSignOff != value { aboutMeSignOff = value }
                case .work?: if aboutMeWork != value { aboutMeWork = value }
                case nil: break
                }
            }
        }
    }
}

enum LaunchAtLogin {
    static var isEnabled: Bool { SMAppService.mainApp.status == .enabled }
    static var needsApproval: Bool { SMAppService.mainApp.status == .requiresApproval }

    /// Whether this launch came from the login item rather than the user. macOS marks login-item launches in the
    /// open-application Apple event; as a fallback, a launch within two minutes of the user logging in (when the
    /// Dock started) counts too. Call it while the app is finishing launching, when that event is current.
    static func wasLaunchedAtLogin() -> Bool {
        // 'oapp' event, 'prdt' parameter, 'lgit' value (kAEOpenApplication, keyAEPropData, keyAELaunchedAsLogInItem).
        if let event = NSAppleEventManager.shared().currentAppleEvent, event.eventID == 0x6F61_7070,
           event.paramDescriptor(forKeyword: 0x7072_6474)?.enumCodeValue == 0x6C67_6974 {
            return true
        }
        guard isEnabled else { return false }
        let loggedIn = NSRunningApplication.runningApplications(withBundleIdentifier: "com.apple.dock").first?.launchDate
        return (loggedIn.map { Date().timeIntervalSince($0) } ?? ProcessInfo.processInfo.systemUptime) < 120
    }

    static func set(_ enabled: Bool) throws {
        if enabled { try SMAppService.mainApp.register() } else { try SMAppService.mainApp.unregister() }
    }

    /// Turns it on once, the first time the installed app runs (the user asked for auto-start).
    static func enableByDefaultOnce() {
        let flag = "didEnableLaunchAtLoginByDefault"
        guard !UserDefaults.standard.bool(forKey: flag),
              Bundle.main.bundlePath.hasPrefix("/Applications/") else { return }
        UserDefaults.standard.set(true, forKey: flag)
        try? set(true)
    }
}

/// All provider keys in one JSON file only this user can read (Application Support/OpenTypeless/credentials.json).
/// Not the keychain: the app is self-signed, so every update has a new signature and macOS would ask for the
/// login password again before letting it read its own keys.
enum Credentials {
    /// The real Application Support folder, not `AppPaths.support`, which OPENTYPELESS_SUPPORT_DIR can move.
    static var file: URL {
        let directory = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
            .appendingPathComponent("OpenTypeless", isDirectory: true)
        try? FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true,
                                                 attributes: [.posixPermissions: 0o700])
        return directory.appendingPathComponent("credentials.json")
    }

    private static let movedFromKeychainKey = "credentialsMovedFromKeychain"

    /// The saved keys; nil when the file is there but can't be read, after `attempts` tries a moment apart.
    static func load(attempts: Int = 4) -> [String: String]? {
        guard var keys = saved(attempts: attempts) else { return nil }
        // Earlier versions kept the keys in the keychain: read them there once (the last prompt) and move them. Only a
        // read that worked, or found nothing, counts: after Deny, or with the keychain still locked at login, it's
        // tried again next launch.
        if !UserDefaults.standard.bool(forKey: movedFromKeychainKey), let legacy = LegacyKeychain.load() {
            if !legacy.isEmpty {
                keys = legacy.merging(keys) { _, saved in saved }
                // Not saved: moved next time.
                guard save(keys) else { return keys }
            }
            UserDefaults.standard.set(true, forKey: movedFromKeychainKey)
        }
        return keys
    }

    /// What the file holds. A damaged one is moved aside (see SafeFile), so the next save doesn't overwrite it; nil for one
    /// that can't be read, which may be fine and stays where it is.
    static func saved(attempts: Int) -> [String: String]? {
        let url = file
        for attempt in 1...max(attempts, 1) {
            guard FileManager.default.fileExists(atPath: url.path) else { return [:] }
            protect(url)
            if let data = try? Data(contentsOf: url) {
                if let keys = try? JSONDecoder().decode([String: String].self, from: data) { return keys }
                SafeFile.moveAside(url)
                return [:]
            }
            if attempt < attempts { Thread.sleep(forTimeInterval: 0.1 * Double(attempt)) }
        }
        return nil
    }

    /// False when the file is as it was: it couldn't be written, or can't be read, and replacing it would lose the keys this
    /// run couldn't read.
    static func save(_ keys: [String: String]) -> Bool {
        let url = file
        guard !keys.isEmpty, let data = try? JSONEncoder().encode(keys) else {
            try? FileManager.default.removeItem(at: url)
            return !FileManager.default.fileExists(atPath: url.path)
        }
        if FileManager.default.fileExists(atPath: url.path), (try? Data(contentsOf: url)) == nil { return false }
        // Created owner-only (0600) from the start, then swapped in whole.
        let temporary = url.deletingLastPathComponent().appendingPathComponent(".credentials-\(UUID().uuidString)")
        guard FileManager.default.createFile(atPath: temporary.path, contents: data,
                                             attributes: [.posixPermissions: 0o600]) else {
            // A full disk can leave a part of it.
            try? FileManager.default.removeItem(at: temporary)
            return false
        }
        guard (try? FileManager.default.replaceItemAt(url, withItemAt: temporary)) != nil else {
            try? FileManager.default.removeItem(at: temporary)
            return false
        }
        protect(url)
        return true
    }

    /// Owner-only again, in case a copy or a restore loosened it, and left out of backups, which would carry the keys
    /// off this Mac.
    private static func protect(_ url: URL) {
        try? FileManager.default.setAttributes([.posixPermissions: 0o600], ofItemAtPath: url.path)
        var values = URLResourceValues()
        values.isExcludedFromBackup = true
        var url = url
        try? url.setResourceValues(values)
    }
}

/// Where earlier versions kept the keys; read once to move them to the file, and left in place, since removing
/// the item could ask for the password a second time.
private enum LegacyKeychain {
    private static let service = "OpenTypeless"

    /// Nil when the keychain couldn't be read (the user clicked Deny, or it's locked); empty when there's nothing in it.
    static func load() -> [String: String]? {
        guard let credentials = read("credentials") else { return nil }
        if case let .found(data) = credentials, let keys = try? JSONDecoder().decode([String: String].self, from: data) {
            return keys
        }
        // v0.1 stored a single OpenRouter key.
        guard let openRouter = read("openrouter") else { return nil }
        if case let .found(data) = openRouter, let key = String(data: data, encoding: .utf8), !key.isEmpty {
            return ["openrouter": key]
        }
        return [:]
    }

    private enum Item {
        case found(Data)
        case missing
    }

    /// Nil when the keychain wouldn't say (any error other than "no such item").
    private static func read(_ account: String) -> Item? {
        let query: [String: Any] = [
            kSecClass as String: kSecClassGenericPassword,
            kSecAttrService as String: service,
            kSecAttrAccount as String: account,
            kSecReturnData as String: true,
            kSecMatchLimit as String: kSecMatchLimitOne,
        ]
        var item: CFTypeRef?
        switch SecItemCopyMatching(query as CFDictionary, &item) {
        case errSecSuccess: return (item as? Data).map(Item.found) ?? .missing
        case errSecItemNotFound: return .missing
        default: return nil
        }
    }
}

enum AppPaths {
    static var support: URL {
        // OPENTYPELESS_SUPPORT_DIR points history elsewhere, e.g. at sample data for screenshots.
        let url = ProcessInfo.processInfo.environment["OPENTYPELESS_SUPPORT_DIR"].map { URL(fileURLWithPath: $0, isDirectory: true) }
            ?? FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
            .appendingPathComponent("OpenTypeless", isDirectory: true)
        try? FileManager.default.createDirectory(at: url, withIntermediateDirectories: true)
        return url
    }

    static var sessions: URL {
        let url = support.appendingPathComponent("Sessions", isDirectory: true)
        try? FileManager.default.createDirectory(at: url, withIntermediateDirectories: true)
        return url
    }
}

extension Notification.Name {
    /// userInfo["page"]: a `SettingsPage` raw value to open at.
    static let openSettings = Notification.Name("OpenTypeless.openSettings")
}
