// design-tokens: strict
// design-spacing: strict (scripts/ci/test_design_tokens.py: padding and spacing on the 4-pt grid, Space)
import SwiftUI
import TypelessCore

// MARK: - List and detail (4.0, WO-218a; History's before)

/// A list beside what's chosen in it, with a hairline between them; where there's no room for both (`ListDetailLayout`), one at
/// a time: the list, or the detail alone with "‹ History" at its top-left. Then Esc or ⌘[ (and the View menu's Back) show the
/// list again. History's and Modes' frame. Windows: `ListDetail`. As a `plane` (History) the detail is a sheet of paper, the
/// panel's white to the window's top, right and bottom edge, and the list keeps the page's margin by itself.
///
/// The page keeps what's chosen and whether the detail is the one shown (`detailAlone`: set it as a row is clicked), makes the
/// panes from its own width, in a `GeometryReader` (WO-197: a measured one comes a layout late), and gives the list its keys
/// with `ListDetailKeys`. What changes as something is chosen takes `.animation(Motion.choice, value: selected)`.
///
///     GeometryReader { page in
///         let panes = ListDetailFrame.panes(page: page.size.width, list: ListDetailLayout.modes)
///         ListDetail(panes: panes, title: SettingsPage.modes.title, hasChoice: selected != nil, detailAlone: $detailAlone) {
///             ModesList(selected: selected, choose: { id in
///                 self.selected = id
///                 self.detailAlone = true
///             })
///             .modifier(ListDetailKeys(ids: { ids }, selected: selected, focus: $listFocused, move: { self.selected = $0 },
///                                      open: panes.oneAtATime ? { self.detailAlone = true } : nil))
///         } detail: {
///             ModePane(id: selected).padding(.leading, Space.l)
///         }
///     }
struct ListDetail<Items: View, Detail: View>: View {
    let panes: ListDetailLayout.Panes
    /// The page's name, on the way back to the list.
    let title: String
    /// Whether there's something to show in the detail: with nothing chosen the list stays.
    let hasChoice: Bool
    /// While they go one at a time, whether the detail is the one shown.
    @Binding var detailAlone: Bool
    /// The detail stands on a white plane that runs to the window's edges; the page gives no margins then.
    var plane = false
    /// As the way back to the list is taken: what the detail was in the middle of ends.
    var onBack: () -> Void = {}
    @ViewBuilder let list: () -> Items
    @ViewBuilder let detail: () -> Detail

    private var isAlone: Bool { ListDetailFrame.isAlone(panes, detailAlone: detailAlone, hasChoice: hasChoice) }

    var body: some View {
        let alone = isAlone
        ZStack(alignment: .topLeading) {
            if !panes.oneAtATime {
                ListDetailPanes(list: CGFloat(panes.list) + (plane ? Sheet.padding : 0)) {
                    list().padding(.leading, plane ? Sheet.padding : 0)
                    detailPane(alone: false)
                }
            } else if alone {
                detailPane(alone: true)
            } else {
                list().padding(.horizontal, plane ? Sheet.padding : 0)
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        // Esc or ⌘[ (and the View menu's Back) go back to the list while the detail is shown alone.
        .onExitCommand {
            if alone { self.goBack() }
        }
        .background {
            if alone {
                Button { self.goBack() } label: { EmptyView() }
                    .keyboardShortcut("[", modifiers: .command)
                    .opacity(0)
                    .allowsHitTesting(false)
                    .accessibilityHidden(true)
            }
        }
    }

    /// The detail, a hairline down its leading edge that parts it from the list, but for the detail shown alone, which has the
    /// way back at its top-left instead.
    private func detailPane(alone: Bool) -> some View {
        VStack(alignment: .leading, spacing: 0) {
            if alone { back }
            detail()
        }
        // A colour as a background fills past the safe area by itself: under the toolbar too.
        .background(plane ? Sheet.panel : Color.clear)
        .overlay(alignment: .leading) {
            if !alone {
                Rectangle()
                    .fill(Sheet.hairline)
                    .frame(width: 1)
                    .ignoresSafeArea(edges: plane ? .vertical : [])
                    .accessibilityHidden(true)
            }
        }
    }

    private func goBack() {
        onBack()
        detailAlone = false
    }

    private var back: some View {
        Button { self.goBack() } label: {
            Text(verbatim: "‹\u{00A0}" + title)
                .textStyle(.body)
                .foregroundStyle(Sheet.secondary)
                .lineLimit(1)
                .fitProbe("‹\u{00A0}" + title, .body)
        }
        .buttonStyle(.plain)
        .pointerStyle(.link)
        .padding(.horizontal, plane ? Sheet.padding : Space.l)
        .padding(.top, plane ? Space.m : Space.s)
        .accessibilityLabel(title)
    }
}

/// What a page asks of `ListDetail` before it makes one.
enum ListDetailFrame {
    /// The panes for a page `width` wide, its list as wide as `list` says (`ListDetailLayout.history`, `.modes`).
    static func panes(page width: CGFloat, list: ListDetailLayout.ListWidths) -> ListDetailLayout.Panes {
        ListDetailLayout.panes(width: Double(HistoryWidth.panes(page: width)), wide: HistoryWidth.isWide(page: width), list: list)
    }

    /// Whether the detail is shown alone, with the way back: they go one at a time, it's the one asked for, and there is one.
    static func isAlone(_ panes: ListDetailLayout.Panes, detailAlone: Bool, hasChoice: Bool) -> Bool {
        panes.oneAtATime && detailAlone && hasChoice
    }
}

/// The list and the detail side by side, `ListDetailLayout.gap` apart, no card round them (round 9): the list `list` wide, the
/// detail the rest.
private struct ListDetailPanes: Layout {
    var list: CGFloat

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        proposal.replacingUnspecifiedDimensions()
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        guard subviews.count == 2 else { return }
        let gap = CGFloat(ListDetailLayout.gap)
        let list = min(self.list, max(0, bounds.width - gap))
        subviews[0].place(at: CGPoint(x: bounds.minX, y: bounds.minY),
                          proposal: ProposedViewSize(width: list, height: bounds.height))
        subviews[1].place(at: CGPoint(x: bounds.minX + list + gap, y: bounds.minY),
                          proposal: ProposedViewSize(width: max(0, bounds.width - list - gap), height: bounds.height))
    }
}

/// A list's keys once it has the focus (WO-69): ↑/↓ go to the row before or after the one chosen, held at either end, ⌥↑/⌥↓
/// (or ⌘↑/⌘↓, Home/End) to the first or last; Return shows the detail alone where they go one at a time (WO-114). A list's own
/// keys (⌫, Space) go on after it, as History's do. Windows' `ListView` has them by itself, `ListDetail` Return.
struct ListDetailKeys<ID: Hashable>: ViewModifier {
    /// The rows in the list's order, asked for only as a key is pressed.
    let ids: () -> [ID]
    let selected: ID?
    let focus: FocusState<Bool>.Binding
    /// Chooses a row and scrolls it into view.
    let move: (ID) -> Void
    /// While the list and the detail go one at a time: shows the detail.
    var open: (() -> Void)? = nil

    /// The row `offset` from the one chosen, held at either end; the first when none is.
    private func step(_ offset: Int, in ids: [ID]) -> ID? {
        guard let selected, let index = ids.firstIndex(of: selected) else { return ids.first }
        return ids[min(max(index + offset, 0), ids.count - 1)]
    }

    func body(content: Content) -> some View {
        content
            .focusable()
            .focused(focus)
            .focusEffectDisabled()
            .onKeyPress(keys: [.upArrow, .downArrow, .home, .end]) { press in
                let ids = self.ids()
                let toEnd = press.modifiers.contains(.option) || press.modifiers.contains(.command)
                let target: ID?
                switch press.key {
                case .home: target = ids.first
                case .end: target = ids.last
                case .upArrow: target = toEnd ? ids.first : self.step(-1, in: ids)
                default: target = toEnd ? ids.last : self.step(1, in: ids)
                }
                guard let target else { return .ignored }
                self.move(target)
                return .handled
            }
            .onKeyPress(.return, phases: .down) { _ in
                guard self.selected != nil, let open = self.open else { return .ignored }
                open()
                return .handled
            }
    }
}
