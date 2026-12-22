#!/bin/zsh
# Runs the performance budgets (Tests/TypelessCorePerfTests/PerformanceTests.swift) in a release build, like the app's, and
# prints each timing next to its budget. On GitHub Actions the table also goes to the run's summary page, and a check
# over its budget is flagged on the run page.
#
# WO-117: the budgets are a test target of their own, so the release build optimises only them and TypelessCore; the big
# TypelessCoreTests target is built without optimisation in release (Package.swift). The build is timed on its own
# line ("release build: 118 s") and in the summary. Arguments go to `swift test`.
set -e
cd "$(dirname "$0")/.."
report="$(mktemp)"
trap 'rm -f "$report"' EXIT

# `swift build` doesn't make TypelessCore testable in release by itself, as `swift test` does: -enable-testing does, for
# the perf target's @testable import. SwiftPM links every test target into the one test bundle, so all are built.
start=$SECONDS
swift build -c release --build-tests -Xswiftc -enable-testing
build=$(( SECONDS - start ))
printf 'release build: %d s\n' "$build"

# Only the perf target has a suite called PerformanceTests (the filter that has always found it).
result=0
OPENTYPELESS_PERF=1 OPENTYPELESS_PERF_REPORT="$report" swift test -c release --skip-build --filter PerformanceTests "$@" || result=$?
# A filter or a build that finds no budget would otherwise pass with an empty table.
if [[ ! -s "$report" ]]; then
    echo "::error title=No performance budget measured::the perf suite ran no budget (filter or build)"
    result=1
fi

table="$(awk -F'\t' 'BEGIN { print "| Check | Time | Budget | |"; print "|---|--:|--:|---|" }
    { printf "| %s | %.1f ms | %d ms | %s |\n", $1, $2, $3, ($2 <= $3 ? "ok" : "OVER BUDGET") }' "$report")"
printf '\n%s\n' "$table"
if [[ -n "$GITHUB_STEP_SUMMARY" ]]; then
    printf '### macOS performance budgets\n\nRelease build: %d s (under 150 s expected).\n\n%s\n' "$build" "$table" >> "$GITHUB_STEP_SUMMARY"
fi
if [[ -n "$GITHUB_ACTIONS" ]]; then
    awk -F'\t' '$2 > $3 { printf "::error title=Over its performance budget::%s: %.1f ms (budget %d ms)\n", $1, $2, $3 }' "$report"
    (( build <= 150 )) || printf '::warning title=Slow performance build::release build: %d s (expected under 150 s)\n' "$build"
fi
exit $result
