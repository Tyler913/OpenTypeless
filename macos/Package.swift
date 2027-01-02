// swift-tools-version: 6.0
import Foundation
import PackageDescription

// The macOS 27 SDK implements SwiftUI's @State as a macro whose plugin ships with Xcode but not with
// the Command Line Tools. When building with the CLT toolchain, borrow the plugin from Xcode.app.
let xcodeSwiftUIPlugins = "/Applications/Xcode.app/Contents/Developer/Platforms/MacOSX.platform/Developer/usr/lib/swift/host/plugins"
let usingCLT = (ProcessInfo.processInfo.environment["DEVELOPER_DIR"] ?? "").isEmpty
    && FileManager.default.fileExists(atPath: "/Library/Developer/CommandLineTools/usr/bin/swiftc")
let cltTestingPlugins = "/Library/Developer/CommandLineTools/usr/lib/swift/host/plugins/testing"
// Every target gets the same plugin search paths: SwiftPM shares one dependency scanner across targets
// in a build, and differing paths made the swift-testing macros intermittently "not found".
let swiftSettings: [SwiftSetting] = [.swiftLanguageMode(.v5)]
    + (usingCLT && FileManager.default.fileExists(atPath: xcodeSwiftUIPlugins + "/libSwiftUIMacros.dylib")
        ? [.unsafeFlags(["-plugin-path", xcodeSwiftUIPlugins, "-plugin-path", cltTestingPlugins])] : [])

let package = Package(
    name: "OpenTypeless",
    platforms: [.macOS("26.0")],
    // WO-128: TypelessCore is a library product so the performance bench (PerfBench/Package.swift, scripts/perf.sh) can
    // depend on it by path and build only it and the budgets in release. The app's product is the one SwiftPM made
    // for it before (build-app.sh builds `--product OpenTypeless`).
    products: [
        .executable(name: "OpenTypeless", targets: ["OpenTypeless"]),
        .library(name: "TypelessCore", targets: ["TypelessCore"]),
    ],
    targets: [
        .target(
            name: "TypelessCore",
            swiftSettings: swiftSettings
        ),
        .executableTarget(
            name: "OpenTypeless",
            dependencies: ["TypelessCore"],
            swiftSettings: swiftSettings,
            linkerSettings: [
                .linkedFramework("AppKit"),
                .linkedFramework("AVFoundation"),
                .linkedFramework("Carbon"),
                .linkedFramework("CoreBluetooth"),
                .linkedFramework("IOKit"),
            ]
        ),
        // The big test target isn't optimised in a release build (WO-117: whole-module optimisation of these 75 files
        // took most of the old perf build's 4-5 minutes). scripts/perf.sh no longer builds this package in release
        // (WO-128, PerfBench); debug builds (scripts/test.sh) are unchanged.
        .testTarget(
            name: "TypelessCoreTests",
            dependencies: ["TypelessCore"],
            swiftSettings: swiftSettings + [.unsafeFlags(["-Onone"], .when(configuration: .release))]
        ),
        // The performance budgets, in debug with the rest (scripts/test.sh), where the suite skips its budgets. Their
        // file is the bench package's (PerfBench/Tests/PerformanceTests), which scripts/perf.sh builds in release with
        // TypelessCore alone (WO-128).
        .testTarget(
            name: "TypelessCorePerfTests",
            dependencies: ["TypelessCore"],
            path: "PerfBench/Tests/PerformanceTests",
            swiftSettings: swiftSettings
        ),
    ]
)
