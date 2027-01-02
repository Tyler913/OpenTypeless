import Testing
@testable import TypelessCore

@Suite struct SecureInputWatchTests {
    @Test func aPasswordTypedIsNotMentioned() {
        var watch = SecureInputWatch()
        #expect(watch.look(isHeld: false, now: 0) == nil)
        #expect(watch.look(isHeld: true, now: 3) == nil)
        // A look for another reason (a wake) right after the last one.
        #expect(watch.look(isHeld: true, now: 3.1) == nil)
        #expect(watch.look(isHeld: false, now: 6) == nil)
        #expect(watch.summary(now: 6) == "not held now")
    }

    @Test func itsStartAndEndAreSaidOnceWithHowLong() {
        var watch = SecureInputWatch()
        #expect(watch.look(isHeld: true, now: 100) == nil)
        #expect(watch.look(isHeld: true, now: 103) == "another app holds Secure Input: keys may not reach the shortcut")
        #expect(watch.look(isHeld: true, now: 106) == nil)
        #expect(watch.summary(now: 107) == "held by another app for 7 s now, 1 time since launch (7 s in all)")
        #expect(watch.look(isHeld: false, now: 160) == "another app let go of Secure Input after 60 s")
        #expect(watch.look(isHeld: false, now: 163) == nil)
        #expect(watch.summary(now: 163) == "not held now, 1 time since launch (60 s in all)")
    }

    @Test func theNextTimeCountsFromItsOwnStart() {
        var watch = SecureInputWatch()
        for now in [0.0, 3, 6] { _ = watch.look(isHeld: true, now: now) }
        _ = watch.look(isHeld: false, now: 9)
        #expect(watch.look(isHeld: true, now: 1000) == nil)
        #expect(watch.look(isHeld: true, now: 1003) != nil)
        #expect(watch.summary(now: 1010) == "held by another app for 10 s now, 2 times since launch (19 s in all)")
        #expect(watch.look(isHeld: false, now: 1020) == "another app let go of Secure Input after 20 s")
        #expect(watch.summary(now: 2000) == "not held now, 2 times since launch (29 s in all)")
    }

    @Test func theReportHasItsLineOnlyWhereThereIsSuchAThing() {
        var input = Diagnostics.Input()
        #expect(!Diagnostics.report(input).contains("Secure Input"))
        input.secureInput = SecureInputWatch().summary(now: 0)
        #expect(Diagnostics.report(input).contains("\nSecure Input: not held now\n"))
    }
}
