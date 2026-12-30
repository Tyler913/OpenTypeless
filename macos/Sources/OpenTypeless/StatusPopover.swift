import AppKit
import Combine
import SwiftUI

/// The menu-bar popover.
///
/// The SwiftUI content is measured and the popover pinned to that size *before* it is shown, and the
/// hosting controller never resizes it on its own. Letting NSHostingController grow the popover while it
/// was already on screen made it re-anchor mid-animation: it ended up shifted off the status item,
/// with its top pushed past the top of the screen. What it shows can still change while it's open (a dictation
/// fails, an update arrives, a permission is granted), so once it has finished opening it's measured again then.
@MainActor
final class StatusPopover: NSObject, NSPopoverDelegate {
    private let popover = NSPopover()
    private let host: NSHostingController<MenuPopoverView>
    private weak var button: NSStatusBarButton?
    /// Shown and done animating in, so a new size can't knock it off the status item.
    private var settled = false
    private var changes: AnyCancellable?
    static let width: CGFloat = 340

    var isShown: Bool { popover.isShown }
    var window: NSWindow? { host.view.window }

    init(rootView: MenuPopoverView) {
        host = NSHostingController(rootView: rootView)
        super.init()
        // The live line's clock (round 9): it starts with each recording, open or not.
        PanelClock.shared.follow(rootView.controller)
        host.sizingOptions = []
        popover.behavior = .transient
        popover.animates = true
        popover.contentViewController = host
        popover.delegate = self
        // Everything the popover shows. A dictation updates its record several times, so a burst is measured once.
        changes = Publishers.MergeMany(
            rootView.controller.objectWillChange.map { _ in () }.eraseToAnyPublisher(),
            rootView.settings.objectWillChange.map { _ in () }.eraseToAnyPublisher(),
            rootView.history.objectWillChange.map { _ in () }.eraseToAnyPublisher(),
            rootView.updater.objectWillChange.map { _ in () }.eraseToAnyPublisher(),
            rootView.permissions.objectWillChange.map { _ in () }.eraseToAnyPublisher(),
            rootView.usage.objectWillChange.map { _ in () }.eraseToAnyPublisher()
        )
        // Closed, there's nothing to fit, and opening measures it anyway: no debounce timer for each change all day.
        .filter { [weak self] _ in self?.popover.isShown == true }
        .debounce(for: .milliseconds(100), scheduler: RunLoop.main)
        .sink { [weak self] in self?.refit() }
    }

    func show(from button: NSStatusBarButton) {
        self.button = button
        PermissionsMonitor.shared.setWatching(true, by: .popover)
        PanelFrontApp.shared.setShown(true)
        popover.contentSize = fittingSize()
        // Its fade back, after `closeAtOnce` turned it off.
        popover.animates = true
        popover.show(relativeTo: button.bounds, of: button, preferredEdge: .minY)
        host.view.window?.makeKey()
    }

    func close() {
        popover.performClose(nil)
    }

    /// Gone at once, with no fade (WO-28), before the settings window opens: a popover fading out still has its window
    /// on screen, and key, so the settings window's sidebar was drawn as inactive, active and inactive again while the
    /// two windows passed the key status between them.
    func closeAtOnce() {
        guard popover.isShown else { return }
        popover.animates = false
        popover.close()
    }

    func popoverDidShow(_ notification: Notification) {
        settled = true
        refit()
    }

    func popoverDidClose(_ notification: Notification) {
        settled = false
        PermissionsMonitor.shared.setWatching(false, by: .popover)
        PanelFrontApp.shared.setShown(false)
    }

    /// Grows or shrinks the open popover to its content, so a banner that appears doesn't push the footer out of it.
    private func refit() {
        guard settled, popover.isShown else { return }
        let size = fittingSize()
        if size != popover.contentSize { popover.contentSize = size }
    }

    private func fittingSize() -> NSSize {
        let size = host.sizeThatFits(in: NSSize(width: Self.width, height: 10_000))
        // Never taller than the space under the menu bar of the screen the icon is on.
        let screen = button?.window?.screen ?? NSScreen.main
        let maxHeight = (screen?.visibleFrame.height ?? 900) - 40
        return NSSize(width: Self.width, height: min(ceil(size.height), maxHeight))
    }
}
