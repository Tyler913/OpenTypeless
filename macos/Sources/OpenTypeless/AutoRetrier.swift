import Combine
import Foundation
import TypelessCore

/// Has failed dictations, and files, transcribed by themselves once the network or the provider is back. `AutoRetry` decides
/// which, when and how often; `SessionController.recover` does it, `FileTranscriber.resume` for a file. This only asks again
/// whenever the answer may have changed: a dictation or a file ended, the network changed, the screen was unlocked, or the
/// time it gave has come.
@MainActor
final class AutoRetrier {
    private unowned let controller: SessionController
    private let history = HistoryStore.shared
    private var started = false
    private var timer: Timer?
    private var networkBackAt = Date()
    /// Since when no dictation is under way; nil while one is.
    private var freeSince: Date?
    /// Transcribed by themselves and not told yet.
    private var recovered = 0
    private var observations: Set<AnyCancellable> = []

    init(controller: SessionController) { self.controller = controller }

    /// At launch, once: those of the last day that failed before the app quit count too. Never for a controller made only
    /// to measure or to take pictures.
    func start() {
        guard !started else { return }
        started = true
        networkBackAt = Date()
        freeSince = Date()
        controller.$state.removeDuplicates().dropFirst().sink { [weak self] state in
            self?.freeSince = state == .idle ? Date() : nil
            guard state == .idle else { return }
            // The entry's last save comes after the session is idle again.
            DispatchQueue.main.async { self?.consider() }
        }
        .store(in: &observations)
        history.$records.receive(on: DispatchQueue.main).sink { [weak self] _ in
            guard let self, self.controller.isRecovering else { return }
            self.controller.stopRecoveryIfDeleted()
            if !self.controller.isRecovering { self.consider() }
        }
        .store(in: &observations)
        // Once the user's own turn at the entry has begun.
        controller.recoveryGaveWay = { [weak self] in DispatchQueue.main.async { self?.consider() } }
        history.whenLoaded { [weak self] in self?.consider() }
    }

    func networkChanged() {
        networkBackAt = Date()
        consider()
    }

    /// Asks `AutoRetry` what to do now, and does it or comes back when it says.
    func consider() {
        timer?.invalidate()
        timer = nil
        guard started, history.isLoaded, !controller.isRecovering else { return }
        let now = Date()
        // Not free, though no dictation is under way. Nobody says when that's over, so it's asked.
        if controller.redoing || controller.triesOnDevice { return ask(again: now.addingTimeInterval(AutoRetry.quiet)) }
        let waiting = entries(now: now)
        let over = UsageStore.shared.monthlySpend.map { SpendLimit.level(spent: $0.spent, limit: $0.limit) == .reached } ?? false
        let decision = AutoRetry.next(waiting.map { AutoRetry.Entry(date: $0.date, mark: $0.mark, isFile: $0.isFile) }, now: now, AutoRetry.Conditions(
            networkDown: controller.speechNeedsNetwork && NetworkStatus.shared.isDown, networkBackAt: networkBackAt,
            freeSince: freeSince, overLimit: over))
        if case let .run(index) = decision, controller.canRecover {
            if waiting[index].isFile {
                // Alongside dictating, as any file: a dictation that waits needn't wait for it too.
                history.records.first { $0.id == waiting[index].id }.map(controller.files.resume)
                return consider()
            }
            controller.recover(waiting[index].id) { [weak self] recovered in
                guard let self else { return }
                if recovered { self.recovered += 1 }
                self.consider()
            }
            return
        }
        var next: Date?
        if case let .wait(date) = decision { next = date }
        // One is due and can't start: no key is set, say. Nobody says when that's over.
        if case .run = decision { next = now.addingTimeInterval(60) }
        if recovered > 0, let freeSince, !controller.isLocked {
            // Not between two dictations that follow each other.
            let calm = freeSince.addingTimeInterval(AutoRetry.quiet)
            if calm <= now {
                controller.hud.showWhenFree(.recovered(recovered), autoHideAfter: 3)
                recovered = 0
            } else {
                next = min(next ?? calm, calm)
            }
        }
        if let next { ask(again: next) }
    }

    private func ask(again date: Date) {
        timer = Timer.scheduledTimer(withTimeInterval: max(date.timeIntervalSinceNow, 0.1), repeats: false) { [weak self] _ in
            MainActor.assumeIsolated { self?.consider() }
        }
    }

    /// The failed dictations and files Re-transcribe could run that say time can mend it; a file only once no other is being
    /// transcribed. History is newest first, so only the last day's are looked at, and only theirs looked for on disk.
    private func entries(now: Date) -> [(id: String, date: Date, mark: AutoRetry.Mark, isFile: Bool)] {
        let filesBusy = controller.files.isBusy
        return history.records.prefix { now.timeIntervalSince($0.date) < AutoRetry.maxAge }.compactMap { record in
            guard record.status == .failed, let mark = record.failure, !(record.isFile && filesBusy), !record.isRequest, record.hasAudio,
                  // What it has so far may be more than such a recording holds: the user's to decide.
                  record.finalText.isEmpty || !record.isRecordingCutShort else { return nil }
            return (id: record.id, date: record.date, mark: mark, isFile: record.isFile)
        }
    }
}
