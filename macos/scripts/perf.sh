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
#
# WO-176: OPENTYPELESS_PERF_SCALE multiplies every budget (1 when unset). The budgets are Apple silicon's; CI's Intel
# runner measures with 2.5, and the table says so.
set -e
cd "$(dirname "$0")/../PerfBench"
scale="${OPENTYPELESS_PERF_SCALE:-1}"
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

# The table's limits are the ones checked, already multiplied.
heading="macOS performance budgets ($(uname -m))" note=""
expected=150
if awk -v scale="$scale" 'BEGIN { exit !(scale + 0 > 1) }'; then
    heading="$heading, limits x $scale"
    note="These limits are the real budgets times $scale, for slower hardware. Only the Apple silicon run checks the real ones."
    expected="$(awk -v scale="$scale" 'BEGIN { printf "%d", 150 * scale }')"
fi
table="$(awk -F'\t' 'BEGIN { print "| Check | Time | Budget | |"; print "|---|--:|--:|---|" }
    { printf "| %s | %.1f ms | %d ms | %s |\n", $1, $2, $3, ($2 <= $3 ? "ok" : "OVER BUDGET") }' "$report")"
printf '\n%s\n%s\n' "$heading" "$table"
[[ -z "$note" ]] || printf '%s\n' "$note"
if [[ -n "$GITHUB_STEP_SUMMARY" ]]; then
    printf '### %s\n\nRelease build: %d s (under %d s expected).\n\n%s\n\n%s\n' "$heading" "$build" "$expected" "$table" "$note" >> "$GITHUB_STEP_SUMMARY"
fi
if [[ -n "$GITHUB_ACTIONS" ]]; then
    awk -F'\t' '$2 > $3 { printf "::error title=Over its performance budget::%s: %.1f ms (budget %d ms)\n", $1, $2, $3 }' "$report"
    (( build <= expected )) || printf '::warning title=Slow performance build::release build: %d s (expected under %d s)\n' "$build" "$expected"
fi
exit $result
