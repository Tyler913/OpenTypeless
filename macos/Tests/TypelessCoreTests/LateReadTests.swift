import Foundation
import Testing
@testable import TypelessCore

/// Keys that couldn't be read at launch, read later: what was saved stays, what was changed meanwhile goes on top. The same
/// case on Windows.
@Suite struct LateReadTests {
    @Test func keysChangedMeanwhileGoOverTheSavedOnes() {
        let keys = LateRead.keys(["openai": "a", "groq": "b", "mistral": "c"], changes: ["groq": "new", "mistral": "", "deepgram": "d"])
        #expect(keys == ["openai": "a", "groq": "new", "deepgram": "d"])
        #expect([0, 1, 2, 3, 4, 99].map(LateRead.delay(after:)) == [2, 5, 10, 30, 60, 60])
    }
}
