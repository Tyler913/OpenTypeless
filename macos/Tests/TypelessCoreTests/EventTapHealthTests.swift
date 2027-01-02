import Testing
@testable import TypelessCore

@Suite struct EventTapHealthTests {
    @Test func accessIsWhatTheSystemSaysAboutEveryApp() {
        // Before macOS 27.3 there's only trusted or not.
        #expect(InputAccess(trusted: true, allApps: nil) == .full)
        #expect(InputAccess(trusted: false, allApps: nil) == .none)
        // From then on "trusted" may mean a few chosen apps.
        #expect(InputAccess(trusted: true, allApps: false) == .chosenApps)
        #expect(InputAccess(trusted: true, allApps: true) == .full)
        #expect(InputAccess(trusted: false, allApps: true) == .none)
    }

    @Test func withoutThePermissionTheTapGoesWhateverItsState() {
        for isEnabled in [true, false] {
            #expect(EventTapHealth.step(access: .none, madeWith: .full, isEnabled: isEnabled) == .remove)
            #expect(EventTapHealth.step(access: .none, madeWith: .chosenApps, isEnabled: isEnabled) == .remove)
        }
    }

    @Test func aTapThatIsOffIsTurnedOnAndMadeAgainIfThatFails() {
        #expect(EventTapHealth.step(access: .full, madeWith: .full, isEnabled: true) == .leave)
        #expect(EventTapHealth.step(access: .full, madeWith: .full, isEnabled: false) == .enable)
        #expect(EventTapHealth.afterEnabling(isEnabled: true) == .leave)
        #expect(EventTapHealth.afterEnabling(isEnabled: false) == .rebuild)
    }

    @Test func aTapMadeForChosenAppsIsMadeAgainOnceEveryAppIsAllowed() {
        #expect(EventTapHealth.step(access: .full, madeWith: .chosenApps, isEnabled: true) == .rebuild)
        #expect(EventTapHealth.step(access: .chosenApps, madeWith: .full, isEnabled: true) == .rebuild)
        #expect(EventTapHealth.step(access: .chosenApps, madeWith: .chosenApps, isEnabled: true) == .leave)
    }
}
