import Foundation
import Testing
@testable import TypelessCore

/// What the copied diagnostics take from a crash report: `testdata/crash-report.ips`, a made-up one in macOS's format.
@Suite struct CrashReportTests {
    private static func sample() throws -> String {
        let root = URL(fileURLWithPath: #filePath)
            .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
        return try String(contentsOf: root.appendingPathComponent("testdata/crash-report.ips"), encoding: .utf8)
    }

    private static func parse(_ text: String) -> Diagnostics.Crash? { CrashReport.parse(Data(text.utf8), process: "OpenTypeless") }

    @Test func theCrashedThreadsTop() throws {
        let crash = try #require(Self.parse(try Self.sample()))
        #expect(crash == Diagnostics.Crash(
            version: "2.8.0 (280)", exception: "EXC_BAD_ACCESS (SIGSEGV), KERN_INVALID_ADDRESS at 0x0000000000000010",
            termination: "SIGNAL 11, Segmentation fault: 11", stack: "thread 1", frames: [
                "OpenTypeless +0x1a2b4 closure #1 in SessionController.finish() + 120",
                "OpenTypeless +0x1000",
                "CoreFoundation +0x7a6c4",
                "another module +0x2000",
                "? +0xc",
                "? +0x10",
                "dyld +0x6d60 start",
            ]))
    }

    /// Neither the app's own message, a path, nor the name of somebody else's module gets into the report.
    @Test func nothingPrivateGetsThrough() throws {
        var input = Diagnostics.Input()
        input.crash = Self.parse(try Self.sample())
        let report = Diagnostics.report(input)
        #expect(report.contains("Last crash: version 2.8.0 (280)\n"))
        for text in ["diary", "Somebody", "/Users", "Applications", "00000000-1111", "exc handler"] { #expect(!report.contains(text), "\(text)") }
    }

    @Test func anExceptionsOwnStackGoesFirst() throws {
        let text = try Self.sample().replacingOccurrences(of: "\"faultingThread\" : 1,", with: """
        "faultingThread" : 0, "lastExceptionBacktrace" : [{"imageOffset":32,"symbol":"__exceptionPreprocess","symbolLocation":164,"imageIndex":2}],
        """)
        let crash = try #require(Self.parse(text))
        #expect(crash.stack == "thrown at")
        #expect(crash.frames == ["CoreFoundation +0x20 __exceptionPreprocess + 164"])
    }

    @Test func aFormatNobodyKnowsGivesWhatItHas() throws {
        // No header, no threads, numbers where texts were.
        #expect(Self.parse(#"{"version":9,"exception":{"type":"EXC_NEW","signal":5},"threads":"none","faultingThread":3}"#)
                == Diagnostics.Crash(exception: "EXC_NEW"))
        // A header that isn't JSON, an index past the end, frames that are none.
        #expect(Self.parse("v3\n" + #"{"termination":{"namespace":"SPRINGBOARD","code":2343432205},"faultingThread":-1,"threads":[{}]}"#)
                == Diagnostics.Crash(termination: "SPRINGBOARD 0x8badf00d"))
        let crash = Self.parse("{}\n" + #"{"threads":[{"triggered":true,"frames":[7,{"imageIndex":-1,"imageOffset":-5},{"symbol":"x"}]}]}"#)
        #expect(crash == Diagnostics.Crash(stack: "main thread", frames: ["?", "?", "?"]))
    }

    @Test func whatIsNoReportOfThisAppGivesNothing() throws {
        let sample = try Self.sample()
        for text in ["", "\n", "{}", "{}\n{}", "[]\n[]", "not one", String(sample.prefix(900)), String(sample.dropLast(3)),
                     #"{"procName":"Other","exception":{"type":"EXC_CRASH"}}"#] {
            #expect(Self.parse(text) == nil, "\(text.prefix(40))")
        }
        #expect(Self.parse(sample + String(repeating: " ", count: CrashReport.maxBytes)) == nil)
    }

    @Test func longOnesAreCut() throws {
        let frames = Array(repeating: #"{"imageOffset":1,"symbol":"\#(String(repeating: "ab ", count: 200))","imageIndex":0}"#, count: 50).joined(separator: ",")
        let crash = try #require(Self.parse(#"{"faultingThread":0,"threads":[{"frames":[\#(frames)]}],"usedImages":[{"name":"OpenTypeless"}]}"#))
        #expect(crash.frames.count == CrashReport.maxFrames)
        #expect(crash.frames.allSatisfy { $0.count < 200 })
    }
}
