import Foundation

/// Settings in and out of a file, to take them to another computer: everything the user chose, the vocabulary (learned
/// and forgotten terms), snippets, providers and prices, but never an API key, nor what the app keeps for itself
/// (update state, counters, what it has already shown). Both apps write and read the same file: a setting both keep
/// goes across, under the same name; one that only means something where it was saved (the hotkey and shortcuts, in the
/// platform's own key codes; app settings, by bundle ID or program name) only goes to the same platform.
/// testdata/settings-transfer-cases.json keeps both apps reading it the same way.
public enum SettingsTransfer {
    /// What the file says it is.
    public static let format = "OpenTypeless settings"
    public static let version = 1
    /// The file's extension.
    public static let fileExtension = "json"

    /// The form a setting's value takes in the file.
    public enum Kind: Sendable {
        case bool, integer, number, text
        /// A JSON array.
        case list
        /// A JSON object.
        case table
    }

    /// Settings both apps keep under the same name, in the same form.
    public static let shared: [String: Kind] = [
        // WO-186: Style's About me.
        "aboutMeName": .text, "aboutMeSignOff": .text, "aboutMeWork": .text,
        "appLanguage": .text, "autoCheckUpdates": .bool, "autoInstallUpdates": .bool, "commandChord": .text, "commandModeEnabled": .bool,
        "extraInstructions": .text, "fileCleanUp": .bool, "fitToSurroundingText": .bool, "handsFreePause": .integer,
        "historyRetention": .text,
        "hudPosition": .text, "keepMicrophoneWarm": .bool, "language": .text, "learnFromEdits": .bool, "learnStyle": .bool,
        "livePreview": .bool, "maxRecordingMinutes": .integer, "modeDigits": .bool, "muteWhileRecording": .bool, "onDeviceWhenOffline": .bool,
        "otherAudio": .text,
        "playSounds": .bool, "polishBackupEnabled": .bool, "polishBackupModel": .text, "polishBackupProvider": .text,
        "polishEnabled": .bool, "polishModel": .text, "polishProvider": .text, "polishStrength": .text,
        "pressEnterAfterInsert": .bool, "recommendedAppSettings": .bool, "restoreClipboard": .bool,
        "saveToScratchpad": .bool, "sendKey": .text, "showHomeAtLogin": .bool, "speechEngine": .text, "spendLimit": .number,
        "spendLimitEnabled": .bool, "spokenLayoutCommands": .bool, "sttBackupEnabled": .bool, "sttBackupModel": .text,
        "sttBackupProvider": .text, "sttModel": .text, "sttProvider": .text, "styleLearnedNote": .text, "styleNote": .text,
        "translationChord": .text, "translationEnabled": .bool, "translationLanguage": .text,
        "translationOtherLanguage": .text, "typingWordsPerMinute": .integer, "useCursorContext": .bool,
        "linksStartDictation": .bool, "vocabulary": .text,
        "learnedVocabulary": .list, "forgottenVocabulary": .list, "starredVocabulary": .list, "snippets": .list, "addedProviders": .list,
        "baseURLs": .table, "modelPrices": .table, "openRouterHosts": .table,
        // WO-124: the speaker's own modes, and which key slot each is bound to (the keys are in `shortcuts`).
        "customModes": .list, "customModeSlots": .table,
    ]

    /// Settings that only go to the platform that saved them: macOS keeps its hotkey as `hotkeyV2`, Windows as `hotkey`.
    public static let samePlatform: [String: Kind] = [
        "hotkeyV2": .table, "hotkey": .table, "shortcuts": .table, "appProfiles": .list,
    ]

    /// What a file holds for this app, and what it leaves out.
    public struct Plan {
        /// The settings to take, by name, each of its kind.
        public var values: [String: Any]
        /// Names in the file that aren't taken: unknown to this version, of the wrong kind, or another platform's own.
        public var skipped: [String]
        /// The platform the file was written on.
        public var platform: String
        /// It was written on another platform, so the hotkey, shortcuts and app settings stay as they are.
        public var otherPlatform: Bool
        /// How many of the file's custom modes were left out (WO-124): past `CustomModes.limit`, or not a mode. The ones
        /// taken are in `values["customModes"]`, as `CustomModes.kept` keeps them.
        public var droppedModes = 0
    }

    public enum ReadError: Error, Equatable {
        /// Not JSON, or not a settings file.
        case notSettings
    }

    /// The file for `values` (each setting's name and value, as JSON values: Bool, numbers, String, arrays and
    /// dictionaries), written on `platform` ("macOS" or "Windows"). Values that aren't one of the settings, or not of their
    /// kind, are left out.
    public static func export(_ values: [String: Any], platform: String, appVersion: String, date: Date = Date()) -> Data {
        var settings: [String: Any] = [:]
        for (name, value) in values {
            guard let kind = shared[name] ?? samePlatform[name], fits(value, kind) else { continue }
            settings[name] = value
        }
        let formatter = ISO8601DateFormatter()
        let file: [String: Any] = [
            "format": format, "version": version, "platform": platform, "appVersion": appVersion,
            "exported": formatter.string(from: date), "settings": settings,
        ]
        return (try? JSONSerialization.data(withJSONObject: file, options: [.prettyPrinted, .sortedKeys])) ?? Data()
    }

    /// What the file `data` holds for this app, running on `platform`.
    public static func read(_ data: Data, platform: String) throws -> Plan {
        guard let file = try? JSONSerialization.jsonObject(with: data) as? [String: Any], file["format"] as? String == format,
              let settings = file["settings"] as? [String: Any] else { throw ReadError.notSettings }
        let from = file["platform"] as? String ?? ""
        let otherPlatform = from != platform
        var values: [String: Any] = [:]
        var skipped: [String] = []
        for (name, value) in settings {
            let kind = shared[name] ?? (otherPlatform ? nil : samePlatform[name])
            if let kind, fits(value, kind) {
                values[name] = value
            } else {
                skipped.append(name)
            }
        }
        var droppedModes = 0
        if let list = values["customModes"] {
            let read = CustomModes.decode(try? JSONSerialization.data(withJSONObject: list))
            droppedModes = read.dropped
            values["customModes"] = (try? JSONSerialization.jsonObject(with: CustomModes.encode(read.modes))) ?? [Any]()
        }
        // WO-196: the words to always get right, anything that isn't one left out.
        if let list = values["starredVocabulary"] as? [Any] {
            values["starredVocabulary"] = WordList.stars(list.compactMap { $0 as? String })
        }
        return Plan(values: values, skipped: skipped.sorted(), platform: from, otherPlatform: otherPlatform,
                    droppedModes: droppedModes)
    }

    /// Whether `value`, as JSONSerialization reads it, is of `kind`.
    static func fits(_ value: Any, _ kind: Kind) -> Bool {
        switch kind {
        case .bool:
            return isBool(value)
        case .integer:
            guard let number = value as? NSNumber, !isBool(value) else { return false }
            let double = number.doubleValue
            return double.isFinite && double == double.rounded() && abs(double) < 1e15
        case .number:
            guard let number = value as? NSNumber, !isBool(value) else { return false }
            return number.doubleValue.isFinite
        case .text:
            return value is String
        case .list:
            return value is [Any]
        case .table:
            return value is [String: Any]
        }
    }

    private static func isBool(_ value: Any) -> Bool {
        guard let number = value as? NSNumber else { return false }
        return CFGetTypeID(number) == CFBooleanGetTypeID()
    }
}
