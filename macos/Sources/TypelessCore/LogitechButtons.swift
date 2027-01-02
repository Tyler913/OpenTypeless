import Foundation

/// A Logitech HID++ 2.0 message as it travels in a HID report: report ID, device index, feature index, function and software
/// ID, then parameters.
struct LogitechPacket: Equatable {
    static let short: UInt8 = 0x10
    static let long: UInt8 = 0x11
    /// A device connected by itself (cable, Bluetooth), not through a receiver.
    static let direct: UInt8 = 0xFF

    let device: UInt8
    let feature: UInt8
    let function: UInt8
    let software: UInt8
    let parameters: [UInt8]

    init?(_ bytes: [UInt8]) {
        let size: Int
        switch bytes.first {
        case Self.short: size = 7
        case Self.long: size = 20
        default: return nil
        }
        // Some transports pad the buffer past the message. One cut short is never read.
        guard bytes.count >= size else { return nil }
        device = bytes[1]
        feature = bytes[2]
        function = bytes[3] >> 4
        software = bytes[3] & 0x0F
        parameters = Array(bytes[4..<size])
    }

    /// The request an error reply (HID++ 1.0's 0x8F, 2.0's 0xFF) turns down.
    var rejected: (feature: UInt8, function: UInt8, software: UInt8)? {
        guard feature == 0x8F || feature == 0xFF, let echoed = parameters.first else { return nil }
        return ((function << 4) | software, echoed >> 4, echoed & 0x0F)
    }

    /// Long ones carry the same, padded with zeros.
    static func request(device: UInt8, feature: UInt8, function: UInt8, software: UInt8, parameters: [UInt8] = [],
                        isLong: Bool) -> [UInt8] {
        let size = isLong ? 16 : 3
        return [isLong ? long : short, device, feature, function << 4 | software & 0x0F]
            + (parameters + Array(repeating: 0, count: size)).prefix(size)
    }
}

/// Listens to the buttons of Logitech mice that Logi Options+ has taken over ("diverted"): the system never hears of those,
/// and the mouse says them in HID++ reports, which every program listening gets. One session per channel (a receiver, a
/// cable, a Bluetooth connection), however its reports travel.
///
/// It only asks (which feature the buttons are, how many there are, what each is) and never changes the mouse or what Options+
/// made of it. From MasterKey, where it was tried on an MX Master 4 through a Logi Bolt receiver and over Bluetooth. Main
/// thread, or whichever one the caller always uses. The same on Windows.
public final class LogitechButtonSession {
    /// Whose questions these are: replies carry it back, so Options+'s own aren't taken for ours.
    static let software: UInt8 = 0x0E
    static let timeout: TimeInterval = 2
    static let retryInterval: TimeInterval = 2
    private static let buttonsFeature: [UInt8] = [0x1B, 0x04]
    private static let receiverConnection: UInt8 = 0x41

    private enum Question { case feature, count, control(Int) }
    private struct Pending { let question: Question; let feature: UInt8; let function: UInt8; let expires: TimeInterval }
    /// What's known of one device's buttons; it only counts once all were asked for.
    private struct Buttons { var feature: UInt8; var count = 0; var controls: Set<UInt16> = [] }

    private let devices: [UInt8]
    private let usesLongReports: Bool
    private let send: ([UInt8]) -> Bool
    private var known: [UInt8: Buttons] = [:]
    private var learning: [UInt8: Buttons] = [:]
    private var pending: [UInt8: Pending] = [:]
    private var asked: [UInt8: TimeInterval] = [:]
    private var timeouts: [UInt8: Int] = [:]
    private var pressed: [UInt8: Set<UInt16>] = [:]

    /// A button (by Logitech's control ID) went down or up, at the time given to `receive`.
    public var onButton: ((UInt16, Bool, TimeInterval) -> Void)?
    /// A device's buttons are known: how many it has.
    public var onReady: ((UInt8, Int) -> Void)?

    /// `isReceiver`: up to six devices may be behind it, as well as one connected by its cable. `send` returns whether the
    /// request went out.
    public init(isReceiver: Bool, usesLongReports: Bool, send: @escaping ([UInt8]) -> Bool) {
        devices = isReceiver ? Array(1...6) + [LogitechPacket.direct] : [LogitechPacket.direct]
        self.usesLongReports = usesLongReports
        self.send = send
    }

    /// Whether any device's buttons are known.
    public var isReady: Bool { !known.isEmpty }

    /// Asks every device it doesn't know yet for its buttons.
    public func discover(at now: TimeInterval) {
        for device in devices where known[device] == nil { ask(device, at: now) }
    }

    /// To be called about once a second: a question that got no answer is given up, and asked twice more.
    public func tick(at now: TimeInterval) {
        for (device, request) in pending where request.expires <= now {
            pending[device] = nil
            learning[device] = nil
            // An empty place at a receiver never answers the first question: it's asked again once something is heard from
            // there. One that answered before, or is the only device, is there, and only missed the question.
            if case .feature = request.question, devices.count > 1, timeouts[device] == nil { continue }
            let count = (timeouts[device] ?? 0) + 1
            timeouts[device] = count
            guard count < 3 else { continue }
            asked[device] = nil
            ask(device, at: now)
        }
    }

    /// The channel is gone: what was held is let go of.
    public func stop(at now: TimeInterval) {
        for device in pressed.keys.sorted() { update(device, to: [], at: now) }
        known = [:]
        learning = [:]
        pending = [:]
    }

    public func receive(_ bytes: [UInt8], at now: TimeInterval) {
        guard let packet = LogitechPacket(bytes), devices.contains(packet.device) else { return }
        let device = packet.device
        if let rejected = packet.rejected {
            if rejected.software == Self.software, let request = pending[device],
               request.feature == rejected.feature, request.function == rejected.function {
                pending[device] = nil
                learning[device] = nil
            }
            return
        }
        // The receiver says a device came or went (bit 6: it went). One that came may be another mouse in the same place, so
        // it's asked again; what's known counts until then, or the press that woke the mouse up would be lost.
        if bytes[0] == LogitechPacket.short, packet.feature == Self.receiverConnection {
            if let flags = packet.parameters.first, flags & 0x40 != 0 { update(device, to: [], at: now) } else { ask(device, at: now) }
            return
        }
        if packet.software == Self.software {
            if let request = pending[device], request.feature == packet.feature, request.function == packet.function {
                pending[device] = nil
                answered(request.question, by: device, packet.parameters, at: now)
            }
            return
        }
        guard let buttons = known[device] else {
            // Something it said, so it's there, awake now.
            if device != LogitechPacket.direct || devices.count == 1 { ask(device, at: now) }
            return
        }
        // The buttons' own event, not another program's question answered (software ID) or the pointer's moves (function 1).
        guard packet.feature == buttons.feature, packet.function == 0, packet.software == 0, packet.parameters.count >= 8 else { return }
        let down = stride(from: 0, to: 8, by: 2).map { UInt16(packet.parameters[$0]) << 8 | UInt16(packet.parameters[$0 + 1]) }
        update(device, to: Set(down).intersection(buttons.controls), at: now)
    }

    private func update(_ device: UInt8, to down: Set<UInt16>, at now: TimeInterval) {
        let before = pressed[device] ?? []
        pressed[device] = down.isEmpty ? nil : down
        for control in before.subtracting(down).sorted() { onButton?(control, false, now) }
        for control in down.subtracting(before).sorted() { onButton?(control, true, now) }
    }

    private func ask(_ device: UInt8, at now: TimeInterval) {
        guard pending[device] == nil, asked[device].map({ now - $0 >= Self.retryInterval }) ?? true else { return }
        asked[device] = now
        request(.feature, of: device, feature: 0, function: 0, parameters: Self.buttonsFeature, at: now)
    }

    private func request(_ question: Question, of device: UInt8, feature: UInt8, function: UInt8, parameters: [UInt8] = [],
                         at now: TimeInterval) {
        pending[device] = Pending(question: question, feature: feature, function: function, expires: now + Self.timeout)
        let report = LogitechPacket.request(device: device, feature: feature, function: function, software: Self.software,
                                            parameters: parameters, isLong: usesLongReports)
        if !send(report) {
            pending[device] = nil
            learning[device] = nil
        }
    }

    private func answered(_ question: Question, by device: UInt8, _ parameters: [UInt8], at now: TimeInterval) {
        switch question {
        case .feature:
            // 0: this device (a keyboard, an older mouse) has no such buttons.
            guard let feature = parameters.first, feature != 0 else { return }
            learning[device] = Buttons(feature: feature)
            request(.count, of: device, feature: feature, function: 0, at: now)
        case .count:
            guard var buttons = learning[device], let count = parameters.first, (1...64).contains(count) else { return }
            buttons.count = Int(count)
            learning[device] = buttons
            request(.control(0), of: device, feature: buttons.feature, function: 1, parameters: [0], at: now)
        case let .control(index):
            guard var buttons = learning[device], parameters.count >= 5 else { return }
            let control = UInt16(parameters[0]) << 8 | UInt16(parameters[1])
            // A mouse's own button (bit 0), not a key of a keyboard or one that's only there for software (bit 7).
            if parameters[4] & 0x81 == 0x01, MouseButton.code(logitechControl: control) != nil { buttons.controls.insert(control) }
            guard index + 1 >= buttons.count else {
                learning[device] = buttons
                return request(.control(index + 1), of: device, feature: buttons.feature, function: 1,
                               parameters: [UInt8(index + 1)], at: now)
            }
            learning[device] = nil
            timeouts[device] = nil
            guard !buttons.controls.isEmpty else { return }
            known[device] = buttons
            onReady?(device, buttons.controls.count)
        }
    }
}

/// HID++ over Bluetooth on macOS: Options+ talks to a mouse through Logitech's own GATT service there, and its buttons are
/// heard there only. A value is a long report without its first two bytes.
public enum LogitechBluetooth {
    public static let service = "00010000-0000-1000-8000-011F2000046D"
    public static let characteristic = "00010001-0000-1000-8000-011F2000046D"

    public static func report(from value: [UInt8]) -> [UInt8]? {
        value.count == 18 ? [LogitechPacket.long, LogitechPacket.direct] + value : nil
    }

    public static func value(from report: [UInt8]) -> [UInt8]? {
        report.count == 20 && report[0] == LogitechPacket.long ? Array(report.dropFirst(2)) : nil
    }
}
