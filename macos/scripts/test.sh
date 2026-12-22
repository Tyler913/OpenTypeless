#!/bin/zsh
# Runs the TypelessCore test suite (swift-testing; works with the Command Line Tools toolchain): every test target,
# TypelessCoreTests and TypelessCorePerfTests, whose budgets are skipped without OPENTYPELESS_PERF (scripts/perf.sh sets
# it, in a release build).
set -e
cd "$(dirname "$0")/.."
swift test "$@"
