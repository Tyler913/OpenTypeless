#!/bin/zsh
# Runs the TypelessCore test suite (swift-testing; works with the Command Line Tools toolchain): every test target,
# TypelessCoreTests and TypelessCorePerfTests, whose budgets are skipped without OPENTYPELESS_PERF (scripts/perf.sh sets
# it, in a release build).
#
# In two runs of one build. swift-testing starts every test at once, and on CI's 4-core Intel runner the CPU-heavy ones
# kept the thread pool so busy for the first half minute that a fake server's instant answer missed its 10 s deadline
# (3.21.0's first run). So the suites that talk to a fake server and measure or limit the wait run after the rest, by
# themselves, with the limits they always had. With --enable-code-coverage the two runs' coverage is merged. A --filter
# or --skip of your own runs once, as you asked.
cd "$(dirname "$0")/.."

for argument in "$@"; do
    if [[ $argument == --filter* || $argument == --skip* ]]; then
        exec swift test "$@"
    fi
done

timed='\.(CustomModeRunTests|EarlyPolishTests|HedgedPolishTests|OfflineFallbackTests|PipelineTests|ProfileModeRunTests|ProvidersTests|QualityTests|RaceBillingTests|RetryTests|SegmentedPolishTests|TranscriptionLatencyTests|UsageTests|VocabularyHintsTests|VoiceActivityTests)(/|$)'
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
result=0

swift test "$@" --skip "$timed" || result=$?

# `swift test` empties the coverage folder as it starts, so the first run's profile is put aside.
report=""
if [[ " $* " == *" --enable-code-coverage "* ]]; then
    report="$(swift test --show-codecov-path)"
    cp "${report:h}/default.profdata" "$work/rest.profdata" || result=1
fi

swift test "$@" --skip-build --filter "$timed" 2>&1 | tee "$work/timed.log"
(( pipestatus[1] )) && result=1
# A renamed suite would otherwise leave this run empty, and passing.
if ! grep -qE 'Test run with [1-9][0-9]+ tests' "$work/timed.log"; then
    echo "error: the timed suites didn't run (see the list in scripts/test.sh)"
    result=1
fi

if [[ -n $report && -f "$work/rest.profdata" ]]; then
    profile="${report:h}/default.profdata"
    bundle=("${report:h:h}"/*PackageTests.xctest(N))
    xcrun llvm-profdata merge -sparse "$work/rest.profdata" "$profile" -o "$work/both.profdata" &&
        xcrun llvm-cov export -instr-profile "$work/both.profdata" \
            "${bundle[1]}/Contents/MacOS/${bundle[1]:t:r}" > "$work/both.json" &&
        cp "$work/both.json" "$report" || result=1
fi
exit $result
