#!/bin/zsh
# Runs the performance budgets (PerfBench/Tests/PerformanceTests/PerformanceTests.swift) in a release build, like the
# app's, and prints each timing next to its budget. On GitHub Actions the table also goes to the run's summary page, and
# a check over its budget is flagged on the run page.
#
# WO-128: the budgets are built in the bench package (PerfBench/Package.swift), which depends on the main package's
# TypelessCore library by path, so the release build compiles only TypelessCore and the budgets: not the app's SwiftUI
# target and not TypelessCoreTests, which `swift build -c release --build-tests` in the main package built too (about
# 253 s in 3.18.0, against a 150 s target). The build is timed on its own line ("release build: 118 s") and in the
# summary. Arguments go to `swift test`. scripts/test.sh still runs the same suite in debug, in the main package.
set -e
cd "$(dirname "$0")/../PerfBench"
report="$(mktemp)"
trap 'rm -f "$report"' EXIT

# No -enable-testing: the budgets use TypelessCore's public API (no @testable import).
start=$SECONDS
swift build -c release --build-tests
build=$(( SECONDS - start ))
printf 'release build: %d s\n' "$build"

# The bench's one suite (the filter that has always found it).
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
