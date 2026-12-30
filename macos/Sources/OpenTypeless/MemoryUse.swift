import Darwin
import Foundation

/// How much memory the app holds, as Activity Monitor's Memory column counts it (the physical footprint), and the
/// handing back of what it freed.
///
/// The settings window is the app's biggest part by far: its pages, their SwiftUI graphs and the layers they draw into.
/// A menu-bar app that only dictates needs none of it, so the window goes some time after it's closed
/// (`SettingsWindowController.releaseDelay`) and the memory it held is given back to the system here.
enum MemoryUse {
    /// The physical footprint in bytes; nil if the kernel doesn't say.
    static var footprint: UInt64? {
        var info = task_vm_info_data_t()
        var count = mach_msg_type_number_t(MemoryLayout<task_vm_info_data_t>.size / MemoryLayout<integer_t>.size)
        let result = withUnsafeMutablePointer(to: &info) {
            $0.withMemoryRebound(to: integer_t.self, capacity: Int(count)) {
                task_info(mach_task_self_, task_flavor_t(TASK_VM_INFO), $0, &count)
            }
        }
        return result == KERN_SUCCESS ? info.phys_footprint : nil
    }

    /// The footprint in MB, one decimal, for app.log and the measurements.
    static var megabytes: Double? {
        footprint.map { (Double($0) / 1_048_576 * 10).rounded() / 10 }
    }

    /// What malloc's zones hold for the app's objects and what they have taken from the system for that, in MB: a big gap
    /// is memory freed but kept.
    static var malloc: (inUse: Double, allocated: Double) {
        var stats = malloc_statistics_t()
        malloc_zone_statistics(nil, &stats)
        func mb(_ bytes: Int) -> Double { (Double(bytes) / 1_048_576 * 10).rounded() / 10 }
        return (mb(Int(stats.size_in_use)), mb(Int(stats.size_allocated)))
    }

    /// The footprint and malloc's two numbers, for the measurements.
    static var snapshot: [String: Double] {
        let zones = malloc
        return ["footprint": megabytes ?? 0, "malloc_in_use": zones.inUse, "malloc_allocated": zones.allocated]
    }

    /// Freed memory that malloc still keeps for later goes back to the system, so the footprint drops with it.
    static func giveBack() {
        malloc_zone_pressure_relief(nil, 0)
    }

    /// "memory 61.2 MB (why)" in app.log.
    static func log(_ why: String) {
        guard let megabytes else { return }
        AppLog.info("memory", "memory \(megabytes) MB (\(why))")
    }
}

/// How many of a few classes are alive (made and not yet freed), for `--measure-ui` to tell whether pages it left are freed.
/// Counted in their `init` and `deinit`; on the main thread in practice, so a plain counter.
enum LiveObjects {
    nonisolated(unsafe) private(set) static var counts: [String: Int] = [:]

    static func made(_ name: String) { counts[name, default: 0] += 1 }
    static func freed(_ name: String) { counts[name, default: 0] -= 1 }
}
