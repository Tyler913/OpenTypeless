/// The lines of a byte stream, ended by LF, CR or CRLF and nothing else, as an event stream's are (and as .NET's
/// `StreamReader` reads them). Foundation's `AsyncBytes.lines` also ends a line at U+2028, U+2029 and U+0085, which JSON
/// may hold as they are: a piece of an answer with one in it was cut in two there, and both halves were lost.
struct ByteLines<Base: AsyncSequence>: AsyncSequence where Base.Element == UInt8 {
    typealias Element = String
    private let base: Base

    init(_ base: Base) { self.base = base }

    func makeAsyncIterator() -> Iterator { Iterator(base: base.makeAsyncIterator()) }

    struct Iterator: AsyncIteratorProtocol {
        fileprivate var base: Base.AsyncIterator
        private var buffer: [UInt8] = []
        /// The last line ended in CR: an LF right after it belongs to that ending.
        private var afterCR = false

        fileprivate init(base: Base.AsyncIterator) { self.base = base }

        mutating func next() async throws -> String? {
            buffer.removeAll(keepingCapacity: true)
            while let byte = try await base.next() {
                let endsCRLF = afterCR && byte == 0x0A
                afterCR = byte == 0x0D
                if endsCRLF { continue }
                if byte == 0x0A || byte == 0x0D { return String(decoding: buffer, as: UTF8.self) }
                buffer.append(byte)
            }
            return buffer.isEmpty ? nil : String(decoding: buffer, as: UTF8.self)
        }
    }
}
