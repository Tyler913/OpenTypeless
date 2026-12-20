import Foundation
import Testing
@testable import TypelessCore

/// A keychain that only remembers, for the removal tests. Its keys are obviously fake.
private final class FakeKeychain: ProviderForgetting {
    var keys: [String: String]
    init(_ keys: [String: String]) { self.keys = keys }
    func forget(_ provider: String) { keys.removeValue(forKey: provider) }
}

@Suite struct ProviderRemovalsTests {
    private let start = Date(timeIntervalSinceReferenceDate: 1_000_000)

    @Test func aRemovedProvidersKeyStaysUntilTheUndoRunsOut() {
        let keychain = FakeKeychain(["openrouter": "test-key-not-real-0000", "groq": "test-key-not-real-1111"])
        var removals = PendingRemovals()
        removals.add("openrouter", at: start)
        #expect(removals.contains("openrouter"))
        #expect(keychain.keys["openrouter"] != nil)
        // Still there a moment before the ten seconds are up.
        let early = removals.expire(at: start.addingTimeInterval(9.9), in: keychain)
        #expect(early.isEmpty)
        #expect(keychain.keys["openrouter"] != nil)
        // Gone once they are, and only that one.
        let due = removals.expire(at: start.addingTimeInterval(PendingRemovals.undoWindow), in: keychain)
        #expect(due == ["openrouter"])
        #expect(keychain.keys["openrouter"] == nil)
        #expect(keychain.keys["groq"] != nil)
        #expect(removals.isEmpty)
    }

    @Test func undoKeepsTheKey() {
        let keychain = FakeKeychain(["groq": "test-key-not-real-1111"])
        var removals = PendingRemovals()
        removals.add("groq", at: start)
        let undone = removals.undo("groq")
        #expect(undone)
        let later = removals.expire(at: start.addingTimeInterval(60), in: keychain)
        #expect(later.isEmpty)
        #expect(keychain.keys["groq"] != nil)
        // Nothing left to undo.
        let again = removals.undo("groq")
        #expect(!again)
    }

    @Test func quittingForgetsEveryPendingRemoval() {
        let keychain = FakeKeychain(["groq": "a", "openai": "b", "deepseek": "c"])
        var removals = PendingRemovals()
        removals.add("groq", at: start)
        removals.add("openai", at: start.addingTimeInterval(5))
        let all = removals.expireAll(in: keychain)
        #expect(all == ["groq", "openai"])
        #expect(keychain.keys == ["deepseek": "c"])
    }

    @Test func removingAgainKeepsTheFirstDeadline() {
        var removals = PendingRemovals()
        removals.add("groq", at: start)
        removals.add("groq", at: start.addingTimeInterval(8))
        #expect(removals.nextDeadline == start.addingTimeInterval(PendingRemovals.undoWindow))
    }

    @Test func undoKeyBringsBackTheNewestFirst() {
        var removals = PendingRemovals()
        #expect(removals.newest == nil)
        removals.add("groq", at: start)
        removals.add("openai", at: start.addingTimeInterval(2))
        #expect(removals.newest == "openai")
        let undone = removals.undo("openai")
        #expect(undone)
        #expect(removals.newest == "groq")
        // Removed at the same moment: by name, so both platforms agree.
        removals.add("deepseek", at: start)
        #expect(removals.newest == "groq")
    }

    @Test func aSavedKeyShowsOnlyItsLastFour() {
        #expect(KeyMask.masked("") == nil)
        #expect(KeyMask.masked("   ") == nil)
        #expect(KeyMask.masked("short") == "••••")
        #expect(KeyMask.masked("test-key-not-real-3f9a") == "•••• 3f9a")
        #expect(KeyMask.masked("  test-key-not-real-3f9a\n") == "•••• 3f9a")
    }

    @Test func anEmptyKeyFieldNeverShowsKeyLikeText() {
        for id in ProviderID.allCases {
            let prompt = id.keyPlaceholder
            #expect(!prompt.contains("…") && !prompt.hasPrefix("sk") && !prompt.contains("_"), "\(id): \(prompt)")
        }
    }
}
