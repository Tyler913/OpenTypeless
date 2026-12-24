import Foundation

/// "Asked lately", on Ask's page (4.0): the last questions History has, each with the start of its answer, at most `limit`;
/// none while History keeps nothing. Before the first question there are `examples` of what to ask. Nothing is kept for it, sent
/// or logged. The same as Windows' `AskedLately`; both test suites read `testdata/asked-lately-cases.json`.
public enum AskedLately {
    public static let limit = 4

    /// A History record, as far as the choice looks at it.
    public struct Candidate: Sendable {
        public let id: String
        public let status: HistoryPruning.Kind
        public let kind: HistoryKind
        /// The question as it was said.
        public let question: String
        public let answer: String?
        public let date: Date

        public init(id: String, status: HistoryPruning.Kind, kind: HistoryKind, question: String, answer: String?, date: Date) {
            self.id = id
            self.status = status
            self.kind = kind
            self.question = question
            self.answer = answer
            self.date = date
        }
    }

    /// A question asked, on one line, and the start of its answer on another.
    public struct Question: Equatable, Sendable, Identifiable {
        /// The History record it's from.
        public let id: String
        public let question: String
        public let answer: String
        public let date: Date
    }

    /// The newest answered questions among `records`, which are newest first; one asked again only once, as it was asked last.
    /// `isKept`: false while History keeps nothing.
    public static func questions<Records: Sequence>(_ records: Records, isKept: Bool = true) -> [Question]
    where Records.Element == Candidate {
        guard isKept else { return [] }
        var found: [Question] = []
        for record in records where record.kind == .question && record.status == .finished {
            let question = ListLine.start(of: record.question)
            let answer = ListLine.start(of: record.answer ?? "")
            guard !question.isEmpty, !answer.isEmpty,
                  !found.contains(where: { $0.question.lowercased() == question.lowercased() }) else { continue }
            found.append(Question(id: record.id, question: question, answer: answer, date: record.date))
            if found.count == limit { break }
        }
        return found
    }

    /// What one might ask, in the app's language: a question of its own, one about the text selected, and one about a word.
    public static var examples: [String] {
        [L("怎么礼貌地推掉一个会议？", "How do I politely turn down a meeting?"),
         L("我选中的这段文字主要说了什么？", "What are the main points of the text I selected?"),
         L("「重要」还可以怎么说？", "What's another word for “important”?")]
    }
}
