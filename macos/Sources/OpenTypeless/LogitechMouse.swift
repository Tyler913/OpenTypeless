import AppKit
import CoreBluetooth
import IOKit.hid
import TypelessCore

/// Hears the buttons Logi Options+ took over from a Logitech mouse, which the system never gets (see `LogitechButtonSession`):
/// through a Logi receiver or a cable on the mouse's vendor HID interface, and over Bluetooth on Logitech's own GATT service,
/// where Options+ talks to it. From MasterKey. Both are shared with Options+, and only asked, never changed.
///
/// On only while a mouse button is a shortcut or one is being recorded (`isWanted`). Main thread.
final class LogitechMouse: NSObject, ObservableObject {
    static let shared = LogitechMouse()

    /// A button (its `MouseButton` code) went down or up.
    var onButton: ((Int64, Bool, TimeInterval) -> Void)?

    /// The mice heard from, for `--mouse-probe`.
    var onStatus: ((String) -> Void)?

    /// What macOS has to allow before the buttons can be heard, for the row that records one.
    enum Blocked: Hashable { case inputMonitoring, bluetooth }
    @Published private(set) var blocked: Set<Blocked> = []

    var isWanted = false {
        didSet {
            guard isWanted != oldValue else { return }
            stopWork?.cancel()
            stopWork = nil
            if isWanted { return start() }
            // A button just recorded is wanted again in a moment: finding the mice takes a second or two.
            let work = DispatchWorkItem { [weak self] in
                guard let self, !self.isWanted else { return }
                self.stop()
            }
            stopWork = work
            DispatchQueue.main.asyncAfter(deadline: .now() + Self.stopDelay, execute: work)
        }
    }

    private static let vendor = 0x046D
    private static let vendorPage = 0xFF00
    private static let stopDelay: TimeInterval = 5
    /// How many ticks of a second between looks for a mouse over Bluetooth: macOS doesn't say when it connects one.
    private static let bluetoothTicks = 3
    private static let service = CBUUID(string: LogitechBluetooth.service)
    private static let characteristic = CBUUID(string: LogitechBluetooth.characteristic)

    private var stopWork: DispatchWorkItem?
    private var timer: Timer?
    private var ticks = 0
    private var manager: IOHIDManager?
    private var interfaces: [UInt64: LogitechInterface] = [:]
    private var central: CBCentralManager?
    private var peripherals: [UUID: CBPeripheral] = [:]
    private var sessions: [UUID: LogitechButtonSession] = [:]

    private static var now: TimeInterval { ProcessInfo.processInfo.systemUptime }

    private func start() {
        guard timer == nil else { return }
        openInterfaces()
        ticks = 0
        connectBluetooth()
        let timer = Timer(timeInterval: 1, repeats: true) { [weak self] _ in self?.tick() }
        timer.tolerance = 0.2
        RunLoop.main.add(timer, forMode: .common)
        self.timer = timer
    }

    private func stop() {
        timer?.invalidate()
        timer = nil
        closeInterfaces()
        removePeripherals()
        central?.delegate = nil
        central = nil
        if !blocked.isEmpty { blocked = [] }
    }

    private func tick() {
        ticks += 1
        let now = Self.now
        for interface in interfaces.values { interface.session.tick(at: now) }
        for session in sessions.values { session.tick(at: now) }
        guard ticks % Self.bluetoothTicks == 0 else { return }
        connectBluetooth()
        if blocked.contains(.inputMonitoring), IOHIDCheckAccess(kIOHIDRequestTypeListenEvent) == kIOHIDAccessTypeGranted {
            closeInterfaces()
            openInterfaces()
        }
    }

    private func say(_ text: String) {
        AppLog.info("hotkey", "logitech: \(text)")
        onStatus?(text)
    }

    private func setBlocked(_ what: Blocked, _ isBlocked: Bool) {
        guard blocked.contains(what) != isBlocked else { return }
        if isBlocked { blocked.insert(what) } else { blocked.remove(what) }
    }

    private func prepare(_ session: LogitechButtonSession, name: String) {
        session.onButton = { [weak self] control, down, time in
            guard let code = MouseButton.code(logitechControl: control) else { return }
            self?.onButton?(code, down, time)
        }
        session.onReady = { [weak self] _, count in self?.say("\(name) ready, \(count) buttons") }
    }

    // MARK: Receiver and cable

    private func openInterfaces() {
        let manager = IOHIDManagerCreate(kCFAllocatorDefault, IOOptionBits(kIOHIDOptionsTypeNone))
        self.manager = manager
        IOHIDManagerSetDeviceMatching(manager, [kIOHIDVendorIDKey: Self.vendor, kIOHIDDeviceUsagePageKey: Self.vendorPage] as CFDictionary)
        let context = Unmanaged.passUnretained(self).toOpaque()
        IOHIDManagerRegisterDeviceMatchingCallback(manager, { context, _, _, device in
            guard let context else { return }
            Unmanaged<LogitechMouse>.fromOpaque(context).takeUnretainedValue().add(device)
        }, context)
        IOHIDManagerRegisterDeviceRemovalCallback(manager, { context, _, _, device in
            guard let context else { return }
            Unmanaged<LogitechMouse>.fromOpaque(context).takeUnretainedValue().remove(device)
        }, context)
        IOHIDManagerScheduleWithRunLoop(manager, CFRunLoopGetMain(), CFRunLoopMode.commonModes.rawValue)
        let result = IOHIDManagerOpen(manager, IOOptionBits(kIOHIDOptionsTypeNone))
        let devices = IOHIDManagerCopyDevices(manager) as? Set<IOHIDDevice> ?? []
        // Without one plugged in there's nothing to ask for.
        setBlocked(.inputMonitoring, result == kIOReturnNotPermitted && !devices.isEmpty)
        if result != kIOReturnSuccess { say("HID not open (0x\(String(UInt32(bitPattern: result), radix: 16)))") }
        for device in devices { add(device) }
    }

    private func closeInterfaces() {
        for interface in interfaces.values { interface.stop(at: Self.now) }
        interfaces = [:]
        guard let manager else { return }
        IOHIDManagerRegisterDeviceMatchingCallback(manager, nil, nil)
        IOHIDManagerRegisterDeviceRemovalCallback(manager, nil, nil)
        IOHIDManagerUnscheduleFromRunLoop(manager, CFRunLoopGetMain(), CFRunLoopMode.commonModes.rawValue)
        IOHIDManagerClose(manager, IOOptionBits(kIOHIDOptionsTypeNone))
        self.manager = nil
    }

    private static func id(of device: IOHIDDevice) -> UInt64 {
        var id: UInt64 = 0
        IORegistryEntryGetRegistryEntryID(IOHIDDeviceGetService(device), &id)
        return id
    }

    private func add(_ device: IOHIDDevice) {
        let id = Self.id(of: device)
        guard interfaces[id] == nil else { return }
        let interface = LogitechInterface(device)
        interfaces[id] = interface
        prepare(interface.session, name: interface.name)
        say("\(interface.name) found")
        interface.start(at: Self.now)
    }

    private func remove(_ device: IOHIDDevice) {
        guard let interface = interfaces.removeValue(forKey: Self.id(of: device)) else { return }
        interface.stop(at: Self.now)
        say("\(interface.name) gone")
    }

    // MARK: Bluetooth

    /// Asking for Bluetooth shows macOS's question, so it's only asked with a Logitech mouse connected that way.
    private func connectBluetooth() {
        if central == nil {
            // Without the reason in Info.plist (`swift run`), macOS ends an app that asks.
            guard Bundle.main.object(forInfoDictionaryKey: "NSBluetoothAlwaysUsageDescription") != nil,
                  Self.hasBluetoothMouse() else { return }
            central = CBCentralManager(delegate: self, queue: .main)
            return
        }
        guard let central, central.state == .poweredOn else { return }
        for peripheral in central.retrieveConnectedPeripherals(withServices: [Self.service]) where peripherals[peripheral.identifier] == nil {
            peripherals[peripheral.identifier] = peripheral
            peripheral.delegate = self
            central.connect(peripheral)
        }
    }

    /// Whether the system has a Logitech mouse over Bluetooth, from the I/O registry, which needs no permission.
    private static func hasBluetoothMouse() -> Bool {
        var iterator: io_iterator_t = 0
        guard IOServiceGetMatchingServices(kIOMainPortDefault, IOServiceMatching(kIOHIDDeviceKey), &iterator) == KERN_SUCCESS else { return false }
        defer { IOObjectRelease(iterator) }
        var found = false
        while case let service = IOIteratorNext(iterator), service != 0 {
            defer { IOObjectRelease(service) }
            func property(_ key: String) -> Any? {
                IORegistryEntryCreateCFProperty(service, key as CFString, kCFAllocatorDefault, 0)?.takeRetainedValue()
            }
            guard !found, (property(kIOHIDVendorIDKey) as? NSNumber)?.intValue == vendor,
                  (property(kIOHIDTransportKey) as? String)?.hasPrefix("Bluetooth") == true,
                  let usages = property(kIOHIDDeviceUsagePairsKey) as? [[String: Any]] else { continue }
            found = usages.contains { usage in
                (usage[kIOHIDDeviceUsagePageKey] as? NSNumber)?.intValue == kHIDPage_GenericDesktop
                    && (usage[kIOHIDDeviceUsageKey] as? NSNumber)?.intValue == kHIDUsage_GD_Mouse
            }
        }
        return found
    }

    /// Only this app's hold on the connection ends; the system keeps the mouse.
    private func removePeripherals() {
        for session in sessions.values { session.stop(at: Self.now) }
        sessions = [:]
        for peripheral in peripherals.values {
            peripheral.delegate = nil
            central?.cancelPeripheralConnection(peripheral)
        }
        peripherals = [:]
    }
}

extension LogitechMouse: CBCentralManagerDelegate, CBPeripheralDelegate {
    func centralManagerDidUpdateState(_ central: CBCentralManager) {
        setBlocked(.bluetooth, central.state == .unauthorized)
        if central.state == .poweredOn { return connectBluetooth() }
        removePeripherals()
        say("Bluetooth state \(central.state.rawValue)")
    }

    func centralManager(_ central: CBCentralManager, didConnect peripheral: CBPeripheral) {
        peripheral.discoverServices([Self.service])
    }

    func centralManager(_ central: CBCentralManager, didFailToConnect peripheral: CBPeripheral, error: Error?) {
        // Tried again at the next look.
        peripherals[peripheral.identifier] = nil
    }

    func centralManager(_ central: CBCentralManager, didDisconnectPeripheral peripheral: CBPeripheral, error: Error?) {
        peripherals[peripheral.identifier] = nil
        sessions.removeValue(forKey: peripheral.identifier)?.stop(at: Self.now)
        say("Bluetooth mouse gone")
    }

    func peripheral(_ peripheral: CBPeripheral, didDiscoverServices error: Error?) {
        for service in peripheral.services ?? [] where service.uuid == Self.service {
            peripheral.discoverCharacteristics([Self.characteristic], for: service)
        }
    }

    func peripheral(_ peripheral: CBPeripheral, didDiscoverCharacteristicsFor service: CBService, error: Error?) {
        for characteristic in service.characteristics ?? [] where characteristic.uuid == Self.characteristic {
            peripheral.setNotifyValue(true, for: characteristic)
        }
    }

    func peripheral(_ peripheral: CBPeripheral, didUpdateNotificationStateFor characteristic: CBCharacteristic, error: Error?) {
        guard characteristic.isNotifying, sessions[peripheral.identifier] == nil else { return }
        let type: CBCharacteristicWriteType = characteristic.properties.contains(.write) ? .withResponse : .withoutResponse
        let session = LogitechButtonSession(isReceiver: false, usesLongReports: true) { [weak peripheral] report in
            guard let peripheral, peripheral.state == .connected, let value = LogitechBluetooth.value(from: report) else { return false }
            peripheral.writeValue(Data(value), for: characteristic, type: type)
            return true
        }
        prepare(session, name: "Bluetooth mouse")
        sessions[peripheral.identifier] = session
        say("Bluetooth mouse found")
        session.discover(at: Self.now)
    }

    func peripheral(_ peripheral: CBPeripheral, didUpdateValueFor characteristic: CBCharacteristic, error: Error?) {
        guard characteristic.uuid == Self.characteristic, let value = characteristic.value,
              let report = LogitechBluetooth.report(from: Array(value)) else { return }
        sessions[peripheral.identifier]?.receive(report, at: Self.now)
    }
}

/// Carries reports between one vendor HID interface (a receiver's, a cabled mouse's) and its session.
private final class LogitechInterface {
    let session: LogitechButtonSession
    let name: String
    private let device: IOHIDDevice
    private let buffer: UnsafeMutablePointer<UInt8>
    private let size: Int

    init(_ device: IOHIDDevice) {
        self.device = device
        func number(_ key: String) -> Int? { (IOHIDDeviceGetProperty(device, key as CFString) as? NSNumber)?.intValue }
        size = max(64, min(4096, number(kIOHIDMaxInputReportSizeKey) ?? 64))
        buffer = .allocate(capacity: size)
        buffer.initialize(repeating: 0, count: size)
        name = IOHIDDeviceGetProperty(device, kIOHIDProductKey as CFString) as? String ?? "Logitech"
        let outputs = IOHIDDeviceCopyMatchingElements(device, [kIOHIDElementTypeKey: kIOHIDElementTypeOutput.rawValue] as CFDictionary,
                                                      IOOptionBits(kIOHIDOptionsTypeNone)) as? [IOHIDElement] ?? []
        // Up to six mice behind a receiver, by USB as a cabled one is. Bluetooth has a way of its own.
        let isUSB = IOHIDDeviceGetProperty(device, kIOHIDTransportKey as CFString) as? String == "USB"
        // Some only take long reports. Short ones where there's a choice: a receiver answers those for every device.
        let ids = Set(outputs.map { IOHIDElementGetReportID($0) })
        session = LogitechButtonSession(isReceiver: isUSB, usesLongReports: ids.contains(0x11) && !ids.contains(0x10)) { report in
            IOHIDDeviceSetReport(device, kIOHIDReportTypeOutput, CFIndex(report[0]), report, report.count) == kIOReturnSuccess
        }
    }

    deinit { buffer.deallocate() }

    func start(at time: TimeInterval) {
        // By the report's own time: read late by a busy main thread, it must still be the same click as the system's, which
        // the event tap has heard meanwhile (`MouseButtonTracker.echoWindow`).
        IOHIDDeviceRegisterInputReportWithTimeStampCallback(device, buffer, size, { context, result, _, _, _, bytes, length, stamp in
            guard result == kIOReturnSuccess, let context, length > 0 else { return }
            let time = HotkeyPress.eventTime(Double(stamp) * MachTime.secondsPerTick, now: ProcessInfo.processInfo.systemUptime)
            Unmanaged<LogitechInterface>.fromOpaque(context).takeUnretainedValue().session
                .receive(Array(UnsafeBufferPointer(start: bytes, count: length)), at: time)
        }, Unmanaged.passUnretained(self).toOpaque())
        session.discover(at: time)
    }

    func stop(at time: TimeInterval) {
        session.stop(at: time)
        IOHIDDeviceRegisterInputReportWithTimeStampCallback(device, buffer, size, nil, nil)
    }
}
