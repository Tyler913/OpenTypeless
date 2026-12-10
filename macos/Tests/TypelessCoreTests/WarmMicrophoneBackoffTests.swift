import Foundation
import Testing
@testable import TypelessCore

struct WarmMicrophoneBackoffTests {
    private let first = WarmMicrophoneBackoff.pauses[0]

    @Test func aWarmMicrophoneThatNeverStoppedMayStart() {
        let backoff = WarmMicrophoneBackoff()
        #expect(backoff.mayStart(at: 0))
        #expect(backoff.pausedUntil == nil)
    }

    @Test func aStopPausesItBriefly() {
        // AirPods connecting for real: the warm microphone is off for a moment, then opened on the new route.
        var backoff = WarmMicrophoneBackoff()
        backoff.started(at: 0)
        #expect(backoff.failed(at: 2) == first)
        #expect(!backoff.mayStart(at: 2 + first - 0.1))
        #expect(backoff.mayStart(at: 2 + first))
    }

    @Test func stopsInARowPauseItLongerUpToALimit() {
        // AirPods hopping between the Mac and a phone: each reopening stops again within seconds.
        var backoff = WarmMicrophoneBackoff()
        var now: TimeInterval = 0
        var pauses: [TimeInterval] = []
        for _ in 0..<8 {
            backoff.started(at: now)
            now += 3
            let pause = backoff.failed(at: now)
            pauses.append(pause)
            now += pause
        }
        #expect(Array(pauses.prefix(WarmMicrophoneBackoff.pauses.count)) == WarmMicrophoneBackoff.pauses)
        #expect(pauses.allSatisfy { $0 <= WarmMicrophoneBackoff.pauses.last! })
        #expect(pauses.last == WarmMicrophoneBackoff.pauses.last)
        // Ten minutes of hopping opens the engine a handful of times, not hundreds.
        var opened = 0
        var clock: TimeInterval = 0
        var flapping = WarmMicrophoneBackoff()
        while clock < 600 {
            guard flapping.mayStart(at: clock) else {
                clock += 1
                continue
            }
            opened += 1
            flapping.started(at: clock)
            clock += 2
            flapping.failed(at: clock)
        }
        #expect(opened <= 8)
    }

    @Test func aMicrophoneThatRanQuietlyForAWhileStartsFromTheShortestPause() {
        var backoff = WarmMicrophoneBackoff()
        backoff.started(at: 0)
        backoff.failed(at: 1)
        backoff.started(at: 20)
        backoff.failed(at: 21)
        backoff.started(at: 60)
        #expect(backoff.failed(at: 60 + WarmMicrophoneBackoff.stableAfter) == first)
    }

    @Test func aFailureToOpenCountsToo() {
        // Opening it failed: no start in between, so the pause still grows.
        var backoff = WarmMicrophoneBackoff()
        #expect(backoff.failed(at: 0) == WarmMicrophoneBackoff.pauses[0])
        #expect(backoff.failed(at: 15) == WarmMicrophoneBackoff.pauses[1])
    }

    @Test func anotherChoiceStartsAfresh() {
        var backoff = WarmMicrophoneBackoff()
        backoff.failed(at: 0)
        backoff.failed(at: 15)
        backoff.reset()
        #expect(backoff.mayStart(at: 16))
        #expect(backoff.failed(at: 16) == first)
    }
}
