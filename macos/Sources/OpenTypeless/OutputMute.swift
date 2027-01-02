import AudioToolbox
import CoreAudio
import Foundation
import TypelessCore

/// Quietens other apps while recording (General › While recording › Other audio, see `OtherAudio`), so music or a
/// video doesn't play on over the dictation, and puts the sound back afterwards: Lower turns the default output down to
/// 30 % of its volume, Mute uses its mute switch, or its volume where it has none (some USB and HDMI outputs). Only what
/// this changed is undone: an output that was already muted stays muted, and a volume the speaker changed while
/// recording is left as they set it.
///
/// Pause isn't offered on the Mac (`canPause`). macOS has no public API that says what's playing or that pauses it:
/// MediaRemote, which Control Center uses, is private and since macOS 15.4 refuses apps without Apple's entitlement.
/// What's public is either the play/pause media key, which toggles (it would start Music while the sound came from a
/// call, a game or a browser tab that doesn't answer the key, and resume something the speaker paused themselves), or
/// CoreAudio's "this device / process is playing" (`kAudioDevicePropertyDeviceIsRunningSomewhere`,
/// `kAudioProcessPropertyIsRunningOutput`), which says a stream is open, not that sound is coming out, and not which app
/// the media key would reach. Together they still guess, and a wrong guess starts music in the middle of dictating.
@MainActor
final class OutputMute {
    /// Whether this platform can pause what's playing (see the note above).
    static let canPause = false

    private static let defaultsKey = "outputMutedWhileRecording"
    private var pending: Task<Void, Never>?
    /// The output the recording under way has changed, by UID: put back when that ends, not when a device comes or goes.
    private static var running: String?
    /// A look at the outputs that came back, once they've settled (see `devicesChanged`).
    private var settling: Task<Void, Never>?

    /// Lowers or mutes the default output after `delay` (so the start sound isn't cut off), unless `restore` comes
    /// first. Keep playing does nothing; Pause, which a Mac can't do, mutes.
    func start(_ choice: OtherAudio, after delay: Duration) {
        pending?.cancel()
        pending = nil
        let choice = choice.available(canPause: Self.canPause)
        guard choice != .keepPlaying else { return }
        pending = Task {
            try? await Task.sleep(for: delay)
            guard !Task.isCancelled else { return }
            if choice == .lower { Self.lowerNow() } else { Self.muteNow() }
        }
    }

    /// Puts the sound back: once, however the recording ended (a second call finds nothing left to undo).
    func restore() {
        pending?.cancel()
        pending = nil
        Self.running = nil
        Self.undo()
    }

    /// Undoes a change a crash or force quit left in place. Called at launch, and when quitting.
    static func restoreLeftover() {
        running = nil
        undo()
    }

    /// A device was connected or disconnected: an output that went away while it was muted or lowered is put back once
    /// it's there again. A moment later, since a Bluetooth output sets its own volume as it connects.
    func devicesChanged() {
        guard settling == nil, Self.saved.contains(where: { $0.deviceUID != Self.running }) else { return }
        settling = Task {
            try? await Task.sleep(for: .seconds(1))
            settling = nil
            Self.undo()
        }
    }

    /// What's still to be undone (see `OutputChanges`), each output by UID (stable across reconnects). Kept in UserDefaults,
    /// so a crash mid-recording doesn't leave the Mac silent.
    private static var saved: [OutputChange] {
        get { OutputChanges.stored(UserDefaults.standard.data(forKey: defaultsKey)) }
        set {
            if newValue.isEmpty {
                UserDefaults.standard.removeObject(forKey: defaultsKey)
            } else {
                UserDefaults.standard.set(try? JSONEncoder().encode(newValue), forKey: defaultsKey)
            }
        }
    }

    /// The output to change now; nil when there is none, or it has a change left that couldn't be undone just now either.
    private static func outputToChange() -> (device: AudioDeviceID, uid: String)? {
        undo()
        guard let device = Microphones.defaultOutputID, let uid = uid(of: device),
              !saved.contains(where: { $0.deviceUID == uid }) else { return nil }
        return (device, uid)
    }

    /// Saved before the change is made: if the app dies in between, unmuting an output that never got muted is harmless.
    private static func save(_ change: OutputChange) {
        running = change.deviceUID
        saved = OutputChanges.adding(change, to: saved)
    }

    /// The output's overall volume, which macOS works out across its channels for outputs with no main volume (what
    /// the menu bar's volume slider sets).
    private static let mainVolume = kAudioHardwareServiceDeviceProperty_VirtualMainVolume

    private static func muteNow() {
        guard let (device, uid) = outputToChange() else { return }
        if isSettable(device, kAudioDevicePropertyMute) {
            guard let muted = uint32(device, kAudioDevicePropertyMute), muted == 0 else { return }
            save(OutputChange(deviceUID: uid))
            setUInt32(device, kAudioDevicePropertyMute, 1)
        } else if isSettable(device, kAudioDevicePropertyVolumeScalar),
                  let volume = float32(device, kAudioDevicePropertyVolumeScalar), volume > 0 {
            save(OutputChange(deviceUID: uid, volume: volume))
            setFloat32(device, kAudioDevicePropertyVolumeScalar, 0)
        }
    }

    private static func lowerNow() {
        guard let (device, uid) = outputToChange() else { return }
        // Muted already, or silent: there's nothing to lower.
        if let muted = uint32(device, kAudioDevicePropertyMute), muted != 0 { return }
        guard isSettable(device, mainVolume), let volume = float32(device, mainVolume), volume > 0 else {
            AppLog.info("audio", "the output has no volume to lower")
            return
        }
        let lowered = OtherAudio.lowered(from: volume)
        save(OutputChange(deviceUID: uid, volume: volume, lowered: lowered))
        setFloat32(device, mainVolume, lowered)
        // What the output really took: one with coarse steps reads back another volume, and comparing with the computed
        // one would never restore it (round 13c SF-1).
        if let taken = float32(device, mainVolume), taken != lowered {
            save(OutputChange(deviceUID: uid, volume: volume, lowered: taken))
        }
    }

    private static func undo() {
        let list = saved
        guard !list.isEmpty else { return }
        let left = OutputChanges.undoing(list, except: running, undo: undo)
        if left.contains(where: { $0.deviceUID != running }) {
            AppLog.info("audio", "an output that was muted or lowered isn't there: put back once it is")
        }
        // What was undone is crossed off only now: a crash in between undoes it again, which is harmless.
        if left != list { saved = left }
    }

    /// Undoes one change. False when it couldn't be: the output isn't there, or doesn't take it.
    private static func undo(_ change: OutputChange) -> Bool {
        guard let device = device(uid: change.deviceUID) else { return false }
        if let lowered = change.lowered, let volume = change.volume {
            guard let current = float32(device, mainVolume) else { return false }
            // Turned up or down while recording: the speaker's own setting stays.
            guard OtherAudio.isStillLowered(current: current, lowered: lowered) else { return true }
            return setFloat32(device, mainVolume, volume)
        }
        if let volume = change.volume {
            guard let current = float32(device, kAudioDevicePropertyVolumeScalar) else { return false }
            guard OtherAudio.isStillLowered(current: current, lowered: 0) else { return true }
            return setFloat32(device, kAudioDevicePropertyVolumeScalar, volume)
        }
        return setUInt32(device, kAudioDevicePropertyMute, 0)
    }

    // MARK: CoreAudio

    private static func address(_ selector: AudioObjectPropertySelector,
                                _ scope: AudioObjectPropertyScope = kAudioDevicePropertyScopeOutput) -> AudioObjectPropertyAddress {
        AudioObjectPropertyAddress(mSelector: selector, mScope: scope, mElement: kAudioObjectPropertyElementMain)
    }

    private static func isSettable(_ id: AudioObjectID, _ selector: AudioObjectPropertySelector) -> Bool {
        var address = address(selector)
        var settable: DarwinBoolean = false
        return AudioObjectHasProperty(id, &address)
            && AudioObjectIsPropertySettable(id, &address, &settable) == noErr && settable.boolValue
    }

    private static func uint32(_ id: AudioObjectID, _ selector: AudioObjectPropertySelector) -> UInt32? {
        var address = address(selector)
        var value: UInt32 = 0
        var size = UInt32(MemoryLayout<UInt32>.size)
        return AudioObjectGetPropertyData(id, &address, 0, nil, &size, &value) == noErr ? value : nil
    }

    private static func float32(_ id: AudioObjectID, _ selector: AudioObjectPropertySelector) -> Float32? {
        var address = address(selector)
        var value: Float32 = 0
        var size = UInt32(MemoryLayout<Float32>.size)
        return AudioObjectGetPropertyData(id, &address, 0, nil, &size, &value) == noErr ? value : nil
    }

    @discardableResult
    private static func setUInt32(_ id: AudioObjectID, _ selector: AudioObjectPropertySelector, _ value: UInt32) -> Bool {
        var address = address(selector)
        var value = value
        return AudioObjectSetPropertyData(id, &address, 0, nil, UInt32(MemoryLayout<UInt32>.size), &value) == noErr
    }

    @discardableResult
    private static func setFloat32(_ id: AudioObjectID, _ selector: AudioObjectPropertySelector, _ value: Float32) -> Bool {
        var address = address(selector)
        var value = value
        return AudioObjectSetPropertyData(id, &address, 0, nil, UInt32(MemoryLayout<Float32>.size), &value) == noErr
    }

    private static func uid(of id: AudioObjectID) -> String? {
        var address = address(kAudioDevicePropertyDeviceUID, kAudioObjectPropertyScopeGlobal)
        var value: Unmanaged<CFString>?
        var size = UInt32(MemoryLayout<Unmanaged<CFString>?>.size)
        guard AudioObjectGetPropertyData(id, &address, 0, nil, &size, &value) == noErr, let value else { return nil }
        return value.takeRetainedValue() as String
    }

    private static func device(uid: String) -> AudioDeviceID? {
        var address = address(kAudioHardwarePropertyTranslateUIDToDevice, kAudioObjectPropertyScopeGlobal)
        var uid = uid as CFString
        var id = AudioDeviceID(kAudioObjectUnknown)
        var size = UInt32(MemoryLayout<AudioDeviceID>.size)
        let status = withUnsafeMutablePointer(to: &uid) { qualifier in
            AudioObjectGetPropertyData(AudioObjectID(kAudioObjectSystemObject), &address,
                                       UInt32(MemoryLayout<CFString>.size), qualifier, &size, &id)
        }
        return status == noErr && id != AudioDeviceID(kAudioObjectUnknown) ? id : nil
    }
}
