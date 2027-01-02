import AppKit

// `OpenTypeless --transcribe-file <audio>` runs the full STT + polish pipeline on a file and prints
// the result, without the UI. Useful for testing long recordings end to end. `--on-device` transcribes on this Mac
// whatever the settings say.
if let index = CommandLine.arguments.firstIndex(of: "--transcribe-file"),
   CommandLine.arguments.count > index + 1 {
    let path = CommandLine.arguments[index + 1]
    let polish = !CommandLine.arguments.contains("--no-polish")
    let realtime = CommandLine.arguments.contains("--realtime")
    Task {
        let code = await CLI.transcribe(path: path, polish: polish, realtime: realtime)
        exit(code)
    }
    dispatchMain()
}

// `OpenTypeless --measure-dictation <audio> [--runs 30]` dictates a short recording over and over and prints when each was
// let go of and when its text was ready, a line of JSON each (WO-208, scripts/ci/run_measurements.py).
if let index = CommandLine.arguments.firstIndex(of: "--measure-dictation"), CommandLine.arguments.count > index + 1 {
    let path = CommandLine.arguments[index + 1]
    var runs = 30
    if let at = CommandLine.arguments.firstIndex(of: "--runs"), CommandLine.arguments.count > at + 1 {
        runs = Int(CommandLine.arguments[at + 1]) ?? runs
    }
    let count = runs
    Task { exit(await CLI.measureDictation(path: path, runs: count)) }
    dispatchMain()
}

// `OpenTypeless --polish-text <file>` runs only the clean-up, as the app does it, on a transcript saved as text.
if let index = CommandLine.arguments.firstIndex(of: "--polish-text"), CommandLine.arguments.count > index + 1 {
    let path = CommandLine.arguments[index + 1]
    Task { exit(await CLI.polishText(path: path)) }
    dispatchMain()
}

// `OpenTypeless --mic-probe [seconds]` records through each capture method in turn and reports what each heard.
// Run it from Terminal while the microphone misbehaves (e.g. during a call).
if let index = CommandLine.arguments.firstIndex(of: "--mic-probe") {
    let seconds = CommandLine.arguments.count > index + 1 ? Double(CommandLine.arguments[index + 1]) ?? 4 : 4
    Task { @MainActor in exit(await MicProbe.run(seconds: max(1, seconds))) }
    dispatchMain()
}

// `OpenTypeless --mouse-probe [seconds]` prints what each mouse button pressed sends; with `--simulate` it presses some itself
// and checks what comes of them.
if let index = CommandLine.arguments.firstIndex(of: "--mouse-probe") {
    let seconds = CommandLine.arguments.count > index + 1 ? Double(CommandLine.arguments[index + 1]) ?? 20 : 20
    exit(CommandLine.arguments.contains("--simulate") ? MouseProbe.simulate() : MouseProbe.listen(seconds: max(1, seconds)))
}

if CommandLine.arguments.contains("--eval-polish") {
    Task { exit(await PolishEval.run()) }
    dispatchMain()
}

let app = NSApplication.shared

if let index = CommandLine.arguments.firstIndex(of: "--snapshot-ui"), CommandLine.arguments.count > index + 1 {
    // `OpenTypeless --measure-idle <file.json>` launches as usual and measures the launch and the idle app (see `IdleMeasure`):
// the app delegate reads the flag.
app.setActivationPolicy(.accessory)
    do {
        try MainActor.assumeIsolated { try UISnapshots.run(outputDirectory: CommandLine.arguments[index + 1]) }
        exit(0)
    } catch {
        fputs("UI snapshot failed: \(error.localizedDescription)\n", stderr)
        exit(1)
    }
}

// `OpenTypeless --measure-ui <file.json>` times the settings window and its pages (WO-208, see `UIMeasure`).
if let index = CommandLine.arguments.firstIndex(of: "--measure-ui"), CommandLine.arguments.count > index + 1 {
    let file = CommandLine.arguments[index + 1]
    exit(MainActor.assumeIsolated { UIMeasure.run(file: file) })
}

// `OpenTypeless --measure-idle <file.json>` launches as usual and measures the launch and the idle app (see `IdleMeasure`):
// the app delegate reads the flag.
app.setActivationPolicy(.accessory)
let delegate = MainActor.assumeIsolated { AppDelegate() }
app.delegate = delegate
app.run()
