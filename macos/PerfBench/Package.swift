// swift-tools-version: 6.0
import Foundation
import PackageDescription

// WO-128: the macOS performance bench (scripts/perf.sh). A package of its own, so its release build compiles only
// TypelessCore (the main package's library product, by path) and the budgets, Tests/PerformanceTests: not the app's
// SwiftUI target and not the big TypelessCoreTests, which `swift build -c release --build-tests` in the main package
// built too (about 253 s in 3.18.0). The budgets use TypelessCore's public API only: a path dependency can't be built
// with -enable-testing, so there's no @testable import. The same file is the main package's TypelessCorePerfTests
// target, which scripts/test.sh runs in debug with the rest.

// As the main package (its Package.swift): with the Command Line Tools, borrow Xcode's SwiftUI and swift-testing macro
// plugins, with the same paths for every target. CI sets DEVELOPER_DIR, so it uses none of this.
let xcodeSwiftUIPlugins = "/Applications/Xcode.app/Contents/Developer/Platforms/MacOSX.platform/Developer/usr/lib/swift/host/plugins"
let usingCLT = (ProcessInfo.processInfo.environment["DEVELOPER_DIR"] ?? "").isEmpty
    && FileManager.default.fileExists(atPath: "/Library/Developer/CommandLineTools/usr/bin/swiftc")
let cltTestingPlugins = "/Library/Developer/CommandLineTools/usr/lib/swift/host/plugins/testing"
let swiftSettings: [SwiftSetting] = [.swiftLanguageMode(.v5)]
    + (usingCLT && FileManager.default.fileExists(atPath: xcodeSwiftUIPlugins + "/libSwiftUIMacros.dylib")
        ? [.unsafeFlags(["-plugin-path", xcodeSwiftUIPlugins, "-plugin-path", cltTestingPlugins])] : [])

let package = Package(
    name: "PerfBench",
    platforms: [.macOS("26.0")],
    dependencies: [
        // The main package, whose identity is its folder's name.
        .package(path: ".."),
    ],
    targets: [
        .testTarget(
            name: "PerfBenchTests",
            dependencies: [.product(name: "TypelessCore", package: "macos")],
            path: "Tests/PerformanceTests",
            swiftSettings: swiftSettings
        ),
    ]
)
