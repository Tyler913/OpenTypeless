import Foundation

/// Lower case for a key that both apps write or compare (the sync folder's keys, a word's in the vocabulary): each scalar's
/// own full mapping from Unicode, whatever the language and the letters around it. That is what Swift's `lowercased()` does;
/// .NET's `ToLowerInvariant` leaves İ as it is where this gives "i̇" (i and a combining dot), so "İstanbul" had one key on
/// the Mac and another on Windows, and each app took the other's for a word removed here. The Windows `KeyFold` maps it by
/// hand. Both are checked against `testdata/sync-cases.json` ("folds").
public enum KeyFold {
    public static func lower(_ text: String) -> String { text.lowercased() }

    /// The letter older Windows versions left as it was in a key.
    static let dottedI: Unicode.Scalar = "\u{130}"
}
