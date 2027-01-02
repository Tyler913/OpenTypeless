import Foundation
import Testing
@testable import TypelessCore

@Suite struct DiagnosticsTests {
    /// testdata/diagnostics-cases.json, shared with the Windows tests so both apps write the same log and report.
    private static func cases() throws -> [String: Any] {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        let data = try Data(contentsOf: root.appendingPathComponent("testdata/diagnostics-cases.json"))
        return try #require(JSONSerialization.jsonObject(with: data) as? [String: Any])
    }

    private static func list(_ key: String) throws -> [[String: Any]] {
        try #require(try cases()[key] as? [[String: Any]])
    }

    private static func int64(_ value: Any?) -> Int64? { (value as? NSNumber)?.int64Value }
    private static func double(_ value: Any?) -> Double? { (value as? NSNumber)?.doubleValue }
    private static func string(_ value: Any?) -> String? { value as? String }

    @Test func timestamps() throws {
        for item in try Self.list("timestamps") {
            let ms = try #require(Self.int64(item["ms"]))
            #expect(Diagnostics.timestamp(epochMilliseconds: ms) == item["text"] as? String, "\(ms)")
        }
    }

    @Test func logLines() throws {
        for item in try Self.list("logLines") {
            let line = Diagnostics.logLine(epochMilliseconds: try #require(Self.int64(item["ms"])),
                                           category: try #require(item["category"] as? String),
                                           message: try #require(item["message"] as? String))
            #expect(line == item["line"] as? String, "\(item["name"] ?? "")")
        }
    }

    @Test func redaction() throws {
        let cases = try Self.list("redact")
        #expect(cases.count >= 15)
        for item in cases {
            let input = try #require(item["input"] as? String)
            let output = try #require(item["output"] as? String)
            #expect(Diagnostics.redact(input) == output, "\(item["name"] ?? "")")
            // Redacting twice changes nothing more.
            #expect(Diagnostics.redact(output) == output, "\(item["name"] ?? ""): not idempotent")
        }
    }

    @Test func errorKinds() throws {
        for item in try Self.list("errorKinds") {
            #expect(Diagnostics.errorKind(item["message"] as? String) == item["kind"] as? String, "\(item["message"] ?? "nil")")
        }
    }

    @Test func markers() throws {
        for item in try Self.list("markers") {
            let name = item["name"] as? String ?? ""
            let parsed = Diagnostics.parseMarker(try #require(item["text"] as? String))
            guard let ms = Self.int64(item["ms"]) else {
                #expect(parsed == nil, "\(name)")
                continue
            }
            let expected = Diagnostics.UncleanExit(epochMilliseconds: ms, detail: item["detail"] as? String,
                                                   lastResponsive: Self.int64(item["responsive"]))
            #expect(parsed == expected, "\(name)")
            #expect(Diagnostics.markerText(expected) == item["write"] as? String, "\(name): written")
            #expect(Diagnostics.parseMarker(Diagnostics.markerText(expected)) == expected, "\(name): round trip")
        }
    }

    @Test func visibility() throws {
        for item in try Self.list("visible") {
            let marker = Diagnostics.UncleanExit(epochMilliseconds: try #require(Self.int64(item["markerMs"])),
                                                 lastResponsive: Self.int64(item["responsiveMs"]))
            let now = try #require(Self.int64(item["nowMs"]))
            #expect(Diagnostics.uncleanExitVisible(marker, nowMilliseconds: now) == (item["visible"] as? Bool), "\(now)")
        }
    }

    @Test func summaries() throws {
        for item in try Self.list("summaries") {
            let exit = Diagnostics.UncleanExit(epochMilliseconds: try #require(Self.int64(item["ms"])), detail: item["detail"] as? String,
                                               lastResponsive: Self.int64(item["responsive"]))
            #expect(Diagnostics.uncleanExitSummary(exit) == item["text"] as? String)
        }
    }

    @Test func logDays() throws {
        for item in try Self.list("logDays") {
            let day = Diagnostics.logDay(epochMilliseconds: try #require(Self.int64(item["ms"])),
                                         utcOffsetSeconds: try #require((item["offset"] as? NSNumber)?.intValue))
            #expect(day == item["day"] as? String)
        }
        for item in try Self.list("logFileNames") {
            let name = try #require(item["name"] as? String)
            #expect(Diagnostics.logDay(fileName: name) == item["day"] as? String, "\(name)")
            if let day = item["day"] as? String { #expect(Diagnostics.logFileName(day: day) == name) }
        }
    }

    @Test func expiredLogs() throws {
        for item in try Self.list("expiredLogs") {
            let expired = Diagnostics.expiredLogFiles(try #require(item["names"] as? [String]),
                                                      nowMilliseconds: try #require(Self.int64(item["nowMs"])),
                                                      utcOffsetSeconds: try #require((item["offset"] as? NSNumber)?.intValue))
            #expect(expired == item["expired"] as? [String])
        }
    }

    @Test func logWrites() throws {
        for item in try Self.list("logWrites") {
            let expected: Diagnostics.LogWrite
            switch item["result"] as? String {
            case "line": expected = .line
            case "fullNote": expected = .fullNote
            default: expected = .nothing
            }
            let write = Diagnostics.logWrite(fileBytes: try #require((item["fileBytes"] as? NSNumber)?.intValue),
                                             lineBytes: try #require((item["lineBytes"] as? NSNumber)?.intValue),
                                             noted: item["noted"] as? Bool ?? false)
            #expect(write == expected)
        }
    }

    @Test func hangs() throws {
        for item in try Self.list("hangs") {
            let seconds = try #require(Self.double(item["seconds"]))
            let lines = try #require((item["lines"] as? NSNumber)?.intValue)
            #expect(Diagnostics.hangLineDue(outstandingSeconds: seconds, linesSoFar: lines) == (item["due"] as? Bool),
                    "\(seconds) s after \(lines)")
        }
        for item in try Self.list("hangMessages") {
            let text = Diagnostics.hangMessage(thread: try #require(item["thread"] as? String),
                                               seconds: try #require(Self.double(item["seconds"])),
                                               step: item["step"] as? String, stepSeconds: Self.double(item["stepSeconds"]))
            #expect(text == item["text"] as? String)
        }
    }

    @Test func seconds() throws {
        for item in try Self.list("seconds") {
            let value = try #require(Self.double(item["value"]))
            #expect(Diagnostics.seconds(value) == item["text"] as? String, "\(value)")
        }
    }

    @Test func reports() throws {
        for item in try Self.list("reports") {
            let name = item["name"] as? String ?? ""
            var input = try Self.input(try #require(item["input"] as? [String: Any]))
            if let count = (item["generateDictations"] as? NSNumber)?.intValue {
                input.dictations += (1...count).map { Diagnostics.Dictation(id: "d\($0)", status: "done", duration: 1) }
            }
            if let count = (item["generateLog"] as? NSNumber)?.intValue {
                input.log += (1...count).map { "line \($0)" }
            }
            let report = Diagnostics.report(input)
            if let expected = item["expected"] as? [String] {
                #expect(report == expected.joined(separator: "\n") + "\n", "\(name)")
            }
            for text in item["contains"] as? [String] ?? [] {
                #expect(report.contains(text), "\(name): missing \(text)")
            }
            for text in item["absent"] as? [String] ?? [] {
                #expect(!report.contains(text), "\(name): has \(text)")
            }
        }
    }

    /// The report is built from names, states and numbers only: none of `Input`'s fields can hold what was dictated,
    /// typed, selected or copied, nor a key. A new field must be added here, after checking it can't.
    @Test func inputHasOnlyReviewedFields() {
        let input = Mirror(reflecting: Diagnostics.Input()).children.compactMap(\.label)
        #expect(input == ["generated", "appVersion", "build", "os", "architecture", "uiLanguage", "speechEngine", "sttProvider",
                          "sttModel", "sttKeySet", "cleanupEnabled", "cleanupProvider", "cleanupModel", "cleanupKeySet",
                          "retiringModels", "hotkey", "permissions", "secureInput", "uncleanExit", "crash", "reliability", "historyKept", "dictations", "log", "home"])
        let crash = Mirror(reflecting: Diagnostics.Crash()).children.compactMap(\.label)
        #expect(crash == ["epochMilliseconds", "version", "exception", "termination", "stack", "frames"])
        let figures = Mirror(reflecting: Reliability.Figures(days: 7)).children.compactMap(\.label)
        #expect(figures == ["days", "finished", "recovered", "withoutCleanup", "copied", "failures", "medianWait", "slowWait"])
        let dictation = Mirror(reflecting: Diagnostics.Dictation(id: "", status: "", duration: 0)).children.compactMap(\.label)
        #expect(dictation == ["id", "status", "duration", "transcription", "transcriptionBackupChunks", "polishFirstToken",
                              "polish", "polishModel", "usedBackup", "delivered", "delivery", "errorKind"])
    }

    private static func input(_ json: [String: Any]) throws -> Diagnostics.Input {
        var input = Diagnostics.Input()
        input.generated = string(json["generated"]) ?? ""
        input.appVersion = string(json["appVersion"]) ?? ""
        input.build = string(json["build"]) ?? ""
        input.os = string(json["os"]) ?? ""
        input.architecture = string(json["architecture"]) ?? ""
        input.uiLanguage = string(json["uiLanguage"]) ?? ""
        input.speechEngine = string(json["speechEngine"]) ?? ""
        input.sttProvider = string(json["sttProvider"]) ?? ""
        input.sttModel = string(json["sttModel"]) ?? ""
        input.sttKeySet = json["sttKeySet"] as? Bool ?? false
        input.cleanupEnabled = json["cleanupEnabled"] as? Bool ?? true
        input.cleanupProvider = string(json["cleanupProvider"]) ?? ""
        input.cleanupModel = string(json["cleanupModel"]) ?? ""
        input.cleanupKeySet = json["cleanupKeySet"] as? Bool ?? false
        input.retiringModels = (json["retiringModels"] as? [[String: String]] ?? []).map {
            ModelRetirement.Notice(model: $0["model"] ?? "", day: $0["day"] ?? "")
        }
        input.hotkey = string(json["hotkey"]) ?? ""
        input.permissions = (json["permissions"] as? [[String: Any]] ?? []).map {
            Diagnostics.Permission(name: string($0["name"]) ?? "", state: string($0["state"]) ?? "")
        }
        if let exit = json["uncleanExit"] as? [String: Any] {
            input.uncleanExit = Diagnostics.UncleanExit(epochMilliseconds: try #require(int64(exit["ms"])),
                                                        detail: string(exit["detail"]), lastResponsive: int64(exit["responsive"]))
        }
        if let crash = json["crash"] as? [String: Any] {
            input.crash = Diagnostics.Crash(epochMilliseconds: int64(crash["ms"]), version: string(crash["version"]),
                                            exception: string(crash["exception"]), termination: string(crash["termination"]),
                                            stack: string(crash["stack"]), frames: crash["frames"] as? [String] ?? [])
        }
        input.historyKept = string(json["historyKept"]) ?? ""
        input.reliability = try (json["reliability"] as? [[String: Any]] ?? []).map { f in
            func count(_ key: String) throws -> Int { try #require((f[key] as? NSNumber)?.intValue) }
            var figures = Reliability.Figures(days: try count("days"))
            figures.finished = try count("finished")
            figures.recovered = try count("recovered")
            figures.withoutCleanup = try count("withoutCleanup")
            figures.copied = try count("copied")
            figures.failures = (f["failures"] as? [[String: Any]] ?? []).map {
                Reliability.Failure(cause: string($0["cause"]) ?? "", count: ($0["count"] as? NSNumber)?.intValue ?? 0)
            }
            figures.medianWait = double(f["medianWait"])
            figures.slowWait = double(f["slowWait"])
            return figures
        }
        input.dictations = (json["dictations"] as? [[String: Any]] ?? []).map { d in
            Diagnostics.Dictation(
                id: string(d["id"]) ?? "", status: string(d["status"]) ?? "", duration: double(d["duration"]) ?? 0,
                transcription: double(d["transcription"]),
                transcriptionBackupChunks: (d["transcriptionBackupChunks"] as? NSNumber)?.intValue,
                polishFirstToken: double(d["polishFirstToken"]), polish: double(d["polish"]),
                polishModel: string(d["polishModel"]), usedBackup: d["usedBackup"] as? Bool ?? false,
                delivered: double(d["delivered"]), delivery: string(d["delivery"]), errorKind: string(d["errorKind"]))
        }
        input.log = json["log"] as? [String] ?? []
        input.home = string(json["home"]) ?? ""
        return input
    }
}
