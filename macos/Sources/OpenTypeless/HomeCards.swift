import AppKit
import Combine
import SwiftUI
import TypelessCore

// design-tokens: strict (scripts/ci/test_design_tokens.py: text takes a TextStyle, symbols an IconSize)
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)

// What stands in Home's band (the chart and the figures), and under it on the page (the log of the last dictations and the
// strip of modes). Their measures are `HomeLayout`'s, shared with Windows.

// MARK: - The band's columns

/// The band's four columns, for seven views in this order: the time saved, the chart, the rule under them, and four figures.
/// Abreast (`HomeLayout.isAbreast`), the time saved has the first column, level with the chart's middle, the chart the other
/// three, and each figure one. On a narrow page the time saved keeps its own width (`HomeLayout.savedColumn`) and the figures
/// stand two and two; narrower still, the chart stands under the time saved.
struct BandColumns: Layout {
    private struct Place {
        var frames: [CGRect] = []
        var height: CGFloat = 0
    }

    private func height(_ view: LayoutSubview, _ width: CGFloat) -> CGFloat {
        view.sizeThatFits(ProposedViewSize(width: width, height: nil)).height
    }

    private func place(_ subviews: Subviews, width: CGFloat) -> Place {
        guard subviews.count == 7 else { return Place() }
        let gap = CGFloat(HomeLayout.figureGap)
        let page = Double(width + 2 * Sheet.panelInset)
        let abreast = HomeLayout.isAbreast(width: page)
        let first = CGFloat(HomeLayout.savedColumn(width: page, inset: Double(Sheet.panelInset)))
        var place = Place()
        var y: CGFloat = 0
        let column = max(0, (width - 3 * gap) / 4)
        if first > 0 {
            let chartWidth = max(0, width - first - gap)
            let saved = height(subviews[0], first)
            let chart = height(subviews[1], chartWidth)
            let tall = max(saved, chart)
            place.frames.append(CGRect(x: 0, y: (tall - saved) / 2, width: first, height: saved))
            place.frames.append(CGRect(x: first + gap, y: 0, width: chartWidth, height: chart))
            y = tall
        } else {
            let saved = height(subviews[0], width)
            let chart = height(subviews[1], width)
            place.frames.append(CGRect(x: 0, y: 0, width: width, height: saved))
            place.frames.append(CGRect(x: 0, y: saved + Space.m, width: width, height: chart))
            y = saved + Space.m + chart
        }
        // The bars stand 6 in from the chart's own edges, so it's as far to the rule as to the words over them.
        y += Space.s
        place.frames.append(CGRect(x: 0, y: y, width: width, height: 1))
        y += 1 + Space.m
        let perRow = abreast ? 4 : 2
        let figure = abreast ? column : max(0, (width - gap) / 2)
        for start in stride(from: 0, to: 4, by: perRow) {
            let row = Array(start..<(start + perRow))
            let heights = row.map { self.height(subviews[3 + $0], figure) }
            if start > 0 { y += Space.l }
            for (index, tall) in heights.enumerated() {
                place.frames.append(CGRect(x: CGFloat(index) * (figure + gap), y: y, width: figure, height: tall))
            }
            y += heights.max() ?? 0
        }
        place.height = y
        return place
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let width = proposal.width.flatMap { $0.isFinite ? $0 : nil } ?? PageFrame.maxWidth
        return CGSize(width: width, height: place(subviews, width: width).height)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        for (subview, frame) in zip(subviews, place(subviews, width: bounds.width).frames) {
            subview.place(at: CGPoint(x: bounds.minX + frame.minX, y: bounds.minY + frame.minY), anchor: .topLeading,
                          proposal: ProposedViewSize(width: frame.width, height: frame.height))
        }
    }
}

// MARK: - The chart

/// The chart in Home's band: a quiet pop-up that says what it shows, and under it the last 30 days as the voice they were
/// (`VoiceChart`) or the weeks of the last year (`ActivityHeatmap`). The choice is kept, and moves nothing under it: both are as
/// tall. As Windows' `BandChart`.
struct BandChart: View {
    @ObservedObject var settings: AppSettings
    let navigation: SettingsNavigation
    let ledger: UsageLedger
    let today: CalendarDay

    var body: some View {
        let month = VoiceMonth(ledger: ledger, today: today)
        VStack(alignment: .leading, spacing: Space.s) {
            choice
                .help(settings.homeChart == .days ? month.average ?? "" : "")
            if settings.homeChart == .weeks {
                ActivityHeatmap(ledger: ledger, today: today)
            } else {
                VoiceChart(month: month, navigation: navigation)
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }

    private var choice: some View {
        Menu {
            Picker(L("使用记录", "Activity"), selection: $settings.homeChart) {
                ForEach(HomeChart.allCases, id: \.self) { Text($0.title).tag($0) }
            }
            .pickerStyle(.inline)
            .labelsHidden()
        } label: {
            Text(settings.homeChart.title)
        }
        .menuStyle(.button)
        .buttonStyle(SheetLinkButtonStyle(glyph: "chevron.down"))
        .menuIndicator(.hidden)
        .fixedSize()
        // A line of text's height: what can be hit still reaches past it.
        .frame(height: Space.l)
        .accessibilityLabel(L("使用记录", "Activity"))
        .accessibilityValue(settings.homeChart.title)
    }
}

/// The last 30 days, oldest first, the last being today, and what is said of them.
struct VoiceMonth {
    static let count = 30

    struct Day {
        let date: CalendarDay
        let words: Int
        let dictations: Int
    }

    let days: [Day]
    let busiest: Int

    init(ledger: UsageLedger, today: CalendarDay) {
        let days: [Day] = (0..<Self.count).map { index in
            let date = today.adding(days: index - (Self.count - 1))
            let usage = ledger.day(date)
            return Day(date: date, words: usage?.words ?? 0, dictations: usage?.dictations ?? 0)
        }
        self.days = days
        self.busiest = days.map(\.words).max() ?? 0
    }

    /// "Average on days you dictated: 512 words"; nil before there's one.
    var average: String? {
        let active = days.map(\.words).filter { $0 > 0 }
        guard !active.isEmpty else { return nil }
        let mean = Double(active.reduce(0, +)) / Double(active.count)
        let words = UsageFormat.count(Int(mean.rounded()))
        return L("有听写的日子平均每天 \(words) 字", "Average on days you dictated: \(words) words")
    }

    /// "Last 30 days: 18,240 words, 412 today", and the average.
    var summary: String {
        let total = UsageFormat.count(days.reduce(0) { $0 + $1.words })
        let now = UsageFormat.count(days.last?.words ?? 0)
        let text = L("最近 30 天：\(total) 字，今天 \(now) 字", "Last 30 days: \(total) words, \(now) today")
        guard let average else { return text }
        return text + ". " + average
    }
}

/// The last 30 days drawn as the app draws a voice: a bar a day, as tall as its words against the busiest day's, on one middle
/// line, in the voice's amber, running up to the caret, which is now. It's the app's own mark with the speaker's month in it. A
/// day without words is a grey dot. The day under the pointer says its date, dictations and words in a bubble, as the weeks'
/// squares do; VoiceOver reads it as one picture.
///
/// Its one motion: as the window's Home is first seen, every bar grows out of its dot, left to right, and the caret comes last;
/// after a dictation only today's grows. Each frame draws where the clock is, so a window hidden in the middle comes back to bars
/// at their height. None with Reduce Motion, nor in the pictures.
struct VoiceChart: View {
    let month: VoiceMonth
    let navigation: SettingsNavigation
    /// The day under the pointer, by its place.
    @State private var hovered: Int?
    /// The motion while it runs; without one the bars are at their height.
    @State private var growth: Growth?

    private struct Growth: Equatable {
        let began: Date
        /// Only today's bar grows, from so many words; nil: all of them, from their dots.
        var todayFrom: Int?
    }

    private static let bar = CGFloat(HomeLayout.barWidth)
    private static let middle = CGFloat(HomeLayout.chartHeight) / 2

    var body: some View {
        GeometryReader { proxy in
            if let growth {
                TimelineView(.animation) { context in
                    self.chart(width: proxy.size.width, growth: growth, elapsed: context.date.timeIntervalSince(growth.began) * 1000)
                }
            } else {
                self.chart(width: proxy.size.width, growth: nil, elapsed: 0)
            }
        }
        .frame(height: CGFloat(HomeLayout.chartHeight))
        .onAppear {
            if HomeGreeting.isFirst(in: navigation) { self.grow(from: nil) }
        }
        .onChange(of: month.days.last?.words ?? 0) { before, now in
            if now > before { self.grow(from: before) }
        }
        // Over: back to the still picture.
        .task(id: growth) {
            guard growth != nil else { return }
            try? await Task.sleep(for: .milliseconds(Int(HomeLayout.growthLength(places: VoiceMonth.count + 1)) + 50))
            if !Task.isCancelled { self.growth = nil }
        }
        .accessibilityElement(children: .ignore)
        .accessibilityLabel(month.summary)
    }

    private func height(_ day: VoiceMonth.Day) -> CGFloat {
        CGFloat(HomeLayout.bar(words: day.words, busiest: month.busiest))
    }

    private func grow(from words: Int?) {
        guard !Motion.reduced, !UISnapshots.active else { return }
        growth = Growth(began: Date(), todayFrom: words)
    }

    /// A day's bar as it's drawn now: its height, or while the chart moves, on its way there.
    private func drawn(_ day: VoiceMonth.Day, at index: Int, growth: Growth?, elapsed: Double) -> CGFloat {
        let whole = height(day)
        guard let growth else { return whole }
        if let before = growth.todayFrom {
            guard index == month.days.count - 1 else { return whole }
            let from = CGFloat(HomeLayout.bar(words: before, busiest: month.busiest))
            return from + (whole - from) * CGFloat(HomeLayout.grown(elapsed: elapsed, place: 0))
        }
        return Self.bar + (whole - Self.bar) * CGFloat(HomeLayout.grown(elapsed: elapsed, place: index))
    }

    private func chart(width: CGFloat, growth: Growth?, elapsed: Double) -> some View {
        let caret: Double = growth != nil && growth?.todayFrom == nil
            ? HomeLayout.grown(elapsed: elapsed, place: month.days.count) : 1
        let step = CGFloat(HomeLayout.barStep(width: Double(width), days: month.days.count))
        return ZStack(alignment: .topLeading) {
            ForEach(Array(month.days.enumerated()), id: \.offset) { index, day in
                Capsule()
                    .fill(day.words > 0 ? Brand.voiceFill : Color.primary.opacity(0.09))
                    .frame(width: Self.bar, height: self.drawn(day, at: index, growth: growth, elapsed: elapsed))
                    .position(x: CGFloat(index) * step + Self.bar / 2, y: Self.middle)
            }
            Capsule()
                .fill(Brand.caret)
                .frame(width: CGFloat(HomeLayout.caretWidth), height: CGFloat(HomeLayout.caretHeight))
                .opacity(caret)
                .position(x: (width - CGFloat(HomeLayout.caretWidth)).rounded(.down) + CGFloat(HomeLayout.caretWidth) / 2, y: Self.middle)
            if let hovered, month.days.indices.contains(hovered) {
                self.bubble(hovered, step: step, width: width)
            }
        }
        .frame(width: max(0, width), height: CGFloat(HomeLayout.chartHeight), alignment: .topLeading)
        .contentShape(Rectangle())
        .onContinuousHover { phase in
            switch phase {
            case .active(let point): self.point(at: point.x, step: step)
            case .ended: self.hovered = nil
            }
        }
    }

    /// The day whose bar is nearest to `x`; none past the last one's.
    private func point(at x: CGFloat, step: CGFloat) {
        guard step > 0 else { return }
        let index = Int(((x - Self.bar / 2) / step).rounded())
        let day: Int? = month.days.indices.contains(index) ? index : nil
        if day != hovered { hovered = day }
    }

    private func bubble(_ index: Int, step: CGFloat, width: CGFloat) -> some View {
        let day = month.days[index]
        let half = height(day) / 2
        let text = ActivityHeatmap.tooltip(day.date, words: day.words, dictations: day.dictations, labels: DayLabels(AppLanguage.resolved))
        return DayBubble(text: text, x: CGFloat(index) * step + Self.bar / 2, width: width,
                         top: Self.middle - half, bottom: Self.middle + half, below: false)
    }
}

/// Whether the window's Home has shown its bars since it was opened: they come in once an opening, not with each visit.
@MainActor private enum HomeGreeting {
    private static var seen = false
    private static var closing: AnyCancellable?

    static func isFirst(in navigation: SettingsNavigation) -> Bool {
        if seen { return false }
        seen = true
        // The settings window's navigation outlives the window; it says when that closes.
        if closing == nil {
            closing = navigation.$isWindowOpen.sink { open in if !open { seen = false } }
        }
        return true
    }
}

/// What a day of the band's chart says under the pointer, in a bubble at it right away: a tooltip takes a second, and is easy to
/// miss on a bar or a square this small. It lies over the chart and takes no pointer.
struct DayBubble: View {
    let text: String
    /// The middle of the day's mark, and the chart's width, which the bubble stays within.
    let x: CGFloat
    let width: CGFloat
    let top: CGFloat
    let bottom: CGFloat
    let below: Bool
    @State private var size = CGSize(width: 190, height: 24)

    private static let gap: CGFloat = 6

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: Radius.control, style: .continuous)
        let half = size.width / 2
        let center = below ? bottom + Self.gap + size.height / 2 : top - Self.gap - size.height / 2
        Text(text)
            .font(TextStyle.caption.font().weight(.medium)) // a weight variant of caption, never another size
            .padding(.horizontal, Space.s)
            .padding(.vertical, Space.xs)
            .background(shape.fill(.regularMaterial))
            .overlay(shape.strokeBorder(Color.primary.opacity(0.1)))
            .shadow(color: .black.opacity(0.15), radius: 4, y: 1)
            .fixedSize()
            .onGeometryChange(for: CGSize.self) { $0.size } action: { self.size = $0 }
            .position(x: min(max(x, half), max(half, width - half)), y: center)
            .allowsHitTesting(false)
            .accessibilityHidden(true)
    }
}

// MARK: - The figures

/// A figure of the band: what it counts, the figure with its unit small beside it, and a line under it. `accessory` stands after
/// the title, `under` below the line. A `line` too long for its column is its first part ("Speech $0.19" of "Speech $0.19 ·
/// Clean-up $0.10"), so the four figures keep one height; all of it is the tooltip.
private struct BandFigure<Accessory: View, Under: View>: View {
    let title: String
    let value: String
    var line: String? = nil
    @ViewBuilder var accessory: Accessory
    @ViewBuilder var under: Under

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            HStack(spacing: Space.s) {
                Text(title)
                    .textStyle(.detail)
                    .foregroundStyle(Sheet.secondary)
                    .lineLimit(1)
                    .fitProbe(title, .detail)
                accessory
            }
            // One height for all four: the spend's has buttons in it, and its figure stood a point lower than the others.
            .frame(height: Space.l)
            FigureText(value: value, style: .title2)
                .fixedSize()
            if let line, !line.isEmpty {
                let first = line.components(separatedBy: " · ")[0]
                if first == line {
                    caption(line, lines: 2)
                        .fixedSize(horizontal: false, vertical: true)
                } else {
                    ViewThatFits(in: .horizontal) {
                        caption(line)
                        caption(first)
                    }
                    .help(line)
                    .accessibilityElement(children: .ignore)
                    .accessibilityLabel(line)
                }
            }
            under
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .contentShape(Rectangle())
        .accessibilityElement(children: Accessory.self == EmptyView.self ? .combine : .contain)
    }

    private func caption(_ line: String, lines: Int = 1) -> some View {
        Text(line)
            .textStyle(.detail)
            .foregroundStyle(Sheet.secondary)
            .lineLimit(lines)
            .fitProbe(line, .detail)
    }
}

extension BandFigure where Accessory == EmptyView, Under == EmptyView {
    init(title: String, value: String, line: String? = nil) {
        self.init(title: title, value: value, line: line, accessory: { EmptyView() }, under: { EmptyView() })
    }
}

/// The words of all time over the month's; today's are the tooltip (WO-52: "today" is the dictations' line).
struct WordsFigure: View {
    let all: UsageTotals
    let today: UsageTotals
    let month: UsageTotals

    var body: some View {
        BandFigure(title: L("总字数", "Words dictated"), value: UsageFormat.count(all.words),
                   line: L("本月 \(UsageFormat.count(month.words))", "\(UsageFormat.count(month.words)) this month"))
            .help(L("今天 \(UsageFormat.count(today.words))", "\(UsageFormat.count(today.words)) today"))
    }
}

/// The speaking speed over this month's (4.1: "1.5× your typing speed" read like a sales line).
struct SpeedFigure: View {
    let all: UsageTotals
    let month: UsageTotals

    var body: some View {
        BandFigure(title: L("说话速度", "Speaking speed"), value: value, line: line)
    }

    private var value: String {
        guard let speed = all.speakingWordsPerMinute else { return "—" }
        return L("\(Int(speed.rounded())) 字/分钟", "\(Int(speed.rounded())) wpm")
    }

    private var line: String? {
        if all.speakingWordsPerMinute == nil { return L("说几句就能算出来", "Dictate a little to see it") }
        guard let speed = month.speakingWordsPerMinute else { return nil }
        return L("本月 \(Int(speed.rounded()))", "\(Int(speed.rounded())) this month")
    }
}

/// The dictations of all time over today's; the month's are the tooltip.
struct DictationsFigure: View {
    let all: UsageTotals
    let today: UsageTotals
    let month: UsageTotals

    var body: some View {
        BandFigure(title: L("听写次数", "Dictations"), value: UsageFormat.count(all.dictations),
                   line: L("今天 \(UsageFormat.count(today.dictations))", "\(UsageFormat.count(today.dictations)) today"))
            .help(L("本月 \(UsageFormat.count(month.dictations))", "\(UsageFormat.count(month.dictations)) this month"))
    }
}

/// What it cost in the time chosen, and how that splits; with a monthly limit, how much of it this month has used.
struct SpendFigure: View {
    @ObservedObject var settings: AppSettings
    let ledger: UsageLedger
    let today: CalendarDay
    let help: String
    @State private var period = SpendPeriod.month

    var body: some View {
        let totals = period.totals(in: ledger, today: today)
        let limit = period == .month ? settings.activeSpendLimit : nil
        let split = limit == nil && totals.cost > 0 ? SpendText.split(totals) : nil
        BandFigure(title: L("花费", "Spend"), value: UsageFormat.spend(totals.cost), line: split) {
            HStack(spacing: Space.xs) {
                SpendPeriodMenu(period: $period)
                HelpTip(text: help, topic: L("花费", "Spend"))
            }
        } under: {
            if let limit {
                LimitBar(spent: totals.cost, limit: limit)
                    .padding(.top, Space.xs)
            }
        }
    }
}

/// Which time a spend counts: today, this month or all of it, as a quiet word with a chevron.
struct SpendPeriodMenu: View {
    @Binding var period: SpendPeriod

    var body: some View {
        Menu {
            Picker(L("花费", "Spend"), selection: $period) {
                ForEach(SpendPeriod.allCases, id: \.self) { Text($0.title).tag($0) }
            }
            .pickerStyle(.inline)
            .labelsHidden()
        } label: {
            Text(period.title)
        }
        .menuStyle(.button)
        .buttonStyle(SheetLinkButtonStyle(glyph: "chevron.down"))
        .menuIndicator(.hidden)
        .fixedSize()
        // The link's height is for the pointer; its line stays a line of text.
        .padding(.vertical, -Space.xs)
        .accessibilityLabel(L("花费", "Spend"))
        .accessibilityValue(period.title)
    }
}

enum SpendText {
    /// "Speech $2.12 · Clean-up $2.55": what the two steps cost of `totals`.
    static func split(_ totals: UsageTotals) -> String {
        L("转写 \(UsageFormat.spend(totals.transcriptionCost)) · 整理 \(UsageFormat.spend(totals.cleanupCost))",
          "Speech \(UsageFormat.spend(totals.transcriptionCost)) · Clean-up \(UsageFormat.spend(totals.cleanupCost))")
    }
}

// MARK: - Recent

/// The log of the last dictations, open on the page: a line each, when it was said, its start, and at the end the mode that ran
/// or how long it took; before the first of an earlier day, that day (`HomeLayout.log`). A click copies one; History has the
/// rest. As Windows' `HomePage.Recent`.
struct RecentLog: View {
    let records: [DictationRecord]
    /// There hasn't been a dictation yet: it says what will stand here.
    var isFirst = false
    let openHistory: () -> Void
    @State private var copiedID: String?
    /// Counts the dictations that ended while the page was open: each brings its line in.
    @State private var arrivals = 0

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            PartHeading(title: L("最近", "Recent"), trailing: SettingsPage.history.title, action: openHistory)
            if records.isEmpty {
                // Where there has been one, History was cleared.
                Text(isFirst ? L("你说过的话会留在这里，点一下就能复制。", "What you dictate is kept here. A click copies it.")
                             : L("还没有听写记录", "No dictations yet"))
                    .textStyle(.rowTitle)
                    .foregroundStyle(Sheet.secondary)
                    .fixedSize(horizontal: false, vertical: true)
                    .frame(minHeight: CGFloat(HomeLayout.entryHeight))
            } else {
                ForEach(lines, id: \.self) { self.row($0) }
            }
        }
        // One that comes back to the top because a newer one was deleted isn't new.
        .onChange(of: records.first?.date ?? .distantPast) { before, now in
            if now > before, !Motion.reduced, !UISnapshots.active { self.arrivals += 1 }
        }
    }

    private var lines: [HomeLayout.LogLine] {
        let calendar = Calendar.current
        let today = calendar.startOfDay(for: Date())
        let days = records.map { record -> Int in
            calendar.dateComponents([.day], from: calendar.startOfDay(for: record.date), to: today).day ?? 0
        }
        return HomeLayout.log(daysAgo: days)
    }

    @ViewBuilder
    private func row(_ line: HomeLayout.LogLine) -> some View {
        if records.indices.contains(line.index) {
            let record = records[line.index]
            if line.isDay {
                Text(RecentStamp.text(of: record.date))
                    .textStyle(.detail)
                    .foregroundStyle(Sheet.secondary)
                    .lineLimit(1)
                    .padding(.bottom, Space.xs)
                    .frame(height: CGFloat(HomeLayout.dayHeight), alignment: .bottomLeading)
            } else {
                RecentRow(record: record, copied: copiedID == record.id) { self.copy(record) }
                    // A new line comes down 8 into its place and fades in. At rest, and once it's there, it is where it belongs.
                    .keyframeAnimator(initialValue: Arrival(), trigger: line.index == 0 ? arrivals : 0) { row, arrival in
                        row.opacity(arrival.opacity).offset(y: arrival.drop)
                    } keyframes: { _ in
                        KeyframeTrack(\.opacity) {
                            MoveKeyframe(0.0)
                            CubicKeyframe(1.0, duration: Self.arrival)
                        }
                        KeyframeTrack(\.drop) {
                            MoveKeyframe(-Space.s)
                            CubicKeyframe(0.0, duration: Self.arrival)
                        }
                    }
            }
        }
    }

    private struct Arrival {
        var opacity: Double = 1
        var drop: CGFloat = 0
    }

    private static let arrival: TimeInterval = 0.2

    private func copy(_ record: DictationRecord) {
        TextInserter.copyToClipboard(record.outputText)
        copiedID = record.id
        // One feedback timing everywhere (WO-20): it holds as long as History's "Copied".
        DispatchQueue.main.asyncAfter(deadline: .now() + Motion.feedback) {
            if self.copiedID == record.id { self.copiedID = nil }
        }
    }
}

/// One view as wide as it likes, up to `width`.
private struct AtMost: Layout {
    let width: CGFloat

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        guard let view = subviews.first else { return .zero }
        let ideal = view.sizeThatFits(.unspecified)
        guard ideal.width > width else { return ideal }
        return CGSize(width: width, height: view.sizeThatFits(ProposedViewSize(width: width, height: nil)).height)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        subviews.first?.place(at: bounds.origin, anchor: .topLeading,
                              proposal: ProposedViewSize(width: bounds.width, height: bounds.height))
    }
}

/// A line of the log. Under the pointer or the keyboard what a click does takes the place of the mode or the length, and
/// "Copied" after it; all three are laid out all the time, so the text beside them never moves.
private struct RecentRow: View {
    let record: DictationRecord
    let copied: Bool
    let copy: () -> Void
    @State private var hovering = false
    @FocusState private var focused: Bool

    /// When it was said, in a column of its own: the longest time of any language ("上午10:50", "12:58 AM") fits.
    private static let time: CGFloat = 64
    /// The most a mode's name takes of its row; longer, it's whole in the tooltip.
    private static let endMost: CGFloat = 160

    var body: some View {
        Button(action: copy) {
            HStack(spacing: Space.s) {
                said
                text
                end.padding(.leading, Space.l)
            }
            .padding(.horizontal, Space.s)
            .frame(maxWidth: .infinity, alignment: .leading)
            .frame(height: CGFloat(HomeLayout.entryHeight))
        }
        .buttonStyle(HoverButtonStyle(cornerRadius: Sheet.controlRadius))
        .focused($focused)
        .onHover { self.hovering = $0 }
        .help(tooltip)
        .accessibilityLabel(record.outputText)
        .accessibilityValue(record.date.shortStamp + ", " + (made ?? record.duration.durationLabel))
        .accessibilityHint(L("点击复制", "Click to copy"))
        // Its hover reaches past the page's edge, where its text stands.
        .padding(.horizontal, -Space.s)
    }

    private var said: some View {
        let time = record.date.appFormatted(time: .shortened)
        return Text(time)
            .textStyle(.detail, numeric: true)
            .foregroundStyle(Sheet.secondary)
            .lineLimit(1)
            .fitProbe(time, .detail, numeric: true)
            .frame(width: Self.time, alignment: .leading)
    }

    private var text: some View {
        let line = record.outputText.asListLine
        return Text(line)
            .textStyle(.rowTitle)
            .foregroundStyle(Sheet.primary)
            .lineLimit(1)
            .truncationMode(.tail)
            // A dictation's start: meant to be cut (WO-72).
            .fitProbe(line, .rowTitle, expected: true)
            .frame(maxWidth: .infinity, alignment: .leading)
    }

    private var end: some View {
        let pointed = hovering || focused
        return ZStack(alignment: .trailing) {
            note.opacity(copied || pointed ? 0 : 1)
            word(L("复制", "Copy")).opacity(pointed && !copied ? 1 : 0)
            word(L("已复制", "Copied")).opacity(copied ? 1 : 0)
        }
        .animation(Motion.reduced ? nil : Motion.quick, value: copied || pointed)
    }

    private var note: some View {
        let words = made ?? record.duration.durationLabel
        return AtMost(width: Self.endMost) {
            Text(words)
                .textStyle(.detail, numeric: true)
                .foregroundStyle(Sheet.secondary)
                .lineLimit(1)
                .truncationMode(.tail)
        }
    }

    private func word(_ text: String) -> some View {
        Text(text)
            .textStyle(.detail)
            .foregroundStyle(Sheet.secondary)
            .lineLimit(1)
            .fixedSize()
            .accessibilityHidden(true)
    }

    private var tooltip: String {
        let copies = L("点击复制", "Click to copy")
        guard let made else { return copies }
        return made + " · " + record.duration.durationLabel + "\n" + copies
    }

    /// The mode that made it, where one ran: one of the speaker's own by its name, or Ask, Edit selection or Translate.
    private var made: String? {
        if record.isCustom { return record.customModeName }
        if record.isAsk { return HomeMode.ask.title }
        if record.isCommand { return HomeMode.editSelection.title }
        return record.translation == nil ? nil : HomeMode.translate.title
    }
}

// MARK: - The strip of modes

/// Home's modes, open on the page: each with its icon at the page's edge, its name and its key under it, the speaker's own that
/// are on after the four of the app. A click opens the mode in Modes. They share the page's width, on as many lines as they need
/// (`HomeLayout.strip`).
struct ModeStrip: View {
    @ObservedObject var settings: AppSettings
    @ObservedObject var navigation: SettingsNavigation
    @Environment(\.settingsLanding) private var landing

    /// One mode: `pane` is what follows `modes/` in its link.
    struct Item: Identifiable {
        let pane: String
        let title: String
        let caption: String
        let symbol: String
        /// The speaker's own: its name may be cut, the app's may not.
        var isOwn = false
        var isOff = false
        var id: String { pane }
    }

    var body: some View {
        let items = self.items
        let need = ModeStripCell.need(items)
        // On the page itself (4.10: no card and no lines; the columns hold them together). The cells' hover reaches past the
        // page's edge, where the first icon stands.
        StripLines(count: items.count, need: need) {
            ForEach(items) { self.cell($0) }
        }
        .padding(.horizontal, -Space.s)
        .modifier(LandingTarget(landing: landsHere ? landing : nil, scrollID: SettingsLanding.sectionScrollID))
        .accessibilityElement(children: .contain)
        .accessibilityLabel(HomeMode.sectionTitle)
    }

    /// A landing on Home's modes, with none of them named.
    private var landsHere: Bool {
        landing?.anchor.page == .home && landing?.anchor.section == HomeMode.sectionTitle && landing?.anchor.row == nil
    }

    private func cell(_ item: Item) -> some View {
        ModeStripCell(item: item) { self.open(item) }
    }

    private func open(_ item: Item) {
        if let anchor = SettingsAnchor.pane("modes/" + item.pane, settings: settings) {
            navigation.land(on: anchor)
        } else {
            navigation.page = .modes
        }
    }

    private var items: [Item] {
        let off = L("关", "Off")
        let key = settings.hotkey.displayName
        let edit = settings.commandModeEnabled ? key + " + " + settings.commandChord.keyCap : off
        let translate = settings.translationEnabled ? key + " + " + settings.translationChord.keyCap : off
        let builtIn = [
            Item(pane: "dictate", title: HomeMode.dictate.title, caption: key, symbol: HomeMode.dictate.symbol),
            Item(pane: "ask", title: HomeMode.ask.title, caption: settings.shortcut(for: .ask)?.displayName ?? HomeMode.setAKey,
                 symbol: HomeMode.ask.symbol),
            Item(pane: "edit", title: HomeMode.editSelection.title, caption: edit, symbol: HomeMode.editSelection.symbol,
                 isOff: !settings.commandModeEnabled),
            Item(pane: "translate", title: HomeMode.translate.title, caption: translate, symbol: HomeMode.translate.symbol,
                 isOff: !settings.translationEnabled),
        ]
        return builtIn + settings.customModes.filter(\.isOn).map { mode in
            Item(pane: mode.id, title: mode.name, caption: self.key(of: mode)?.displayName ?? HomeMode.setAKey,
                 symbol: Self.symbol(of: mode), isOwn: true)
        }
    }

    private func key(of mode: CustomMode) -> Hotkey? {
        guard let slot = settings.slot(of: mode.id), let action = ShortcutAction.customMode(slot) else { return nil }
        return settings.shortcut(for: action)
    }

    /// The icon of one of the speaker's modes.
    private static func symbol(of mode: CustomMode) -> String { ModeIcon.of(mode).symbol }
}

/// One mode of the strip: its icon, its name and its key.
private struct ModeStripCell: View {
    let item: ModeStrip.Item
    let open: () -> Void
    @Environment(\.settingsLanding) private var landing

    private static let icon: CGFloat = 20
    /// The longest name of the speaker's own that widens the cells; a longer one is cut, its whole in the tooltip.
    private static let ownNameMost: CGFloat = 128

    private var landsHere: Bool {
        landing?.anchor.page == .home && landing?.anchor.section == HomeMode.sectionTitle && landing?.anchor.row == item.title
    }

    var body: some View {
        Button(action: open) {
            HStack(spacing: Space.m) {
                Image(systemName: item.symbol)
                    .symbolVariant(.none)
                    .font(.icon(IconSize.medium))
                    .foregroundStyle(Sheet.secondary)
                    .frame(width: Self.icon, height: Self.icon, alignment: .leading)
                    .accessibilityHidden(true)
                VStack(alignment: .leading, spacing: 0) {
                    title.fitProbe(item.title, .rowTitle, expected: item.isOwn)
                    caption.fitProbe(item.caption, .detail)
                }
            }
            .padding(.horizontal, Space.s)
            // No spacer at the end: the gap before it would take what `need` counts for the name.
            .frame(maxWidth: .infinity, minHeight: StripLines.line, alignment: .leading)
        }
        .buttonStyle(HoverButtonStyle(cornerRadius: Sheet.controlRadius))
        .help(item.title + " · " + item.caption)
        .accessibilityLabel(item.title)
        .accessibilityValue(item.caption)
        .accessibilityHint(SettingsPage.modes.title)
        .modifier(LandingTarget(landing: landsHere ? landing : nil, scrollID: SettingsLanding.rowScrollID))
    }

    private var title: some View {
        Text(item.title).textStyle(.rowTitle).foregroundStyle(item.isOff ? Sheet.secondary : Sheet.primary).lineLimit(1)
    }

    private var caption: some View {
        Text(item.caption).textStyle(.detail).foregroundStyle(Sheet.secondary).lineLimit(1)
    }

    /// The cell the longest of the names and keys needs.
    static func need(_ items: [ModeStrip.Item]) -> Double {
        let name = NSFont.systemFont(ofSize: TextStyle.rowTitle.size)
        let small = NSFont.systemFont(ofSize: TextStyle.detail.size)
        func width(_ text: String, _ font: NSFont) -> CGFloat {
            ceil((text as NSString).size(withAttributes: [.font: font]).width)
        }
        let widest = items.map { (item: ModeStrip.Item) -> CGFloat in
            let title = width(item.title, name)
            return max(item.isOwn ? min(ownNameMost, title) : title, width(item.caption, small))
        }.max() ?? 0
        return Double(Space.s + icon + Space.m + widest + Space.s + 2)
    }
}

/// The strip's cells in their lines, each as wide as the rest (`HomeLayout.strip`).
private struct StripLines: Layout {
    let count: Int
    let need: Double

    static let line: CGFloat = 48

    private func fit(_ width: CGFloat) -> HomeLayout.Strip {
        HomeLayout.strip(width: Double(width), modes: count, need: need)
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let width = proposal.width.flatMap { $0.isFinite ? $0 : nil } ?? PageFrame.maxWidth
        let perRow = max(1, fit(width).perRow)
        return CGSize(width: width, height: CGFloat((count + perRow - 1) / perRow) * Self.line)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        guard subviews.count == count else { return }
        let split = fit(bounds.width)
        let cell = CGFloat(split.cell)
        for index in 0..<count {
            let column = index % split.perRow
            let x = bounds.minX + CGFloat(column) * cell
            let y = bounds.minY + CGFloat(index / split.perRow) * Self.line
            subviews[index].place(at: CGPoint(x: x, y: y), anchor: .topLeading,
                                  proposal: ProposedViewSize(width: cell, height: Self.line))
        }
    }
}
