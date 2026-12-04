# Self-evolution loop

An experiment: a group of agents that research, score, improve and re-score OpenTypeless, and talk to each other
through the files in this folder (the "blackboard") and through messages relayed by the orchestrator.

## Roles

| Agent | Writes | Reads |
| --- | --- | --- |
| **Scout: market** | `research/competitors.md` | the web, the README, DESIGN.md |
| **Scout: design** | `research/ui-audit.md` | every UI snapshot, the design-system code, competitors' UI |
| **Scout: engineering** | `research/code-audit.md` | the whole codebase |
| **Judge** | `scorecard.md`, `work-orders/WO-*.md`, `reviews/WO-*.md` | everything |
| **Worker** | code, tests, `reports/WO-*.md` | its work order, the code |
| **Orchestrator** | pushes the branch, runs CI, relays messages | everything |

## The loop

1. The three scouts research in parallel and write their reports.
2. The Judge reads the whole repository and the reports, then scores every dimension 1–10 (conservatively: a 10 is
   better than anything on the market, a 5 is "on par with the average competitor"), with the evidence for each score.
3. The Judge writes work orders for the dimensions with the most to gain: what is wrong, what "done" looks like, the
   files involved, the acceptance tests, and the expected effect on the score.
4. A Worker implements a work order, tests it, and writes a report: what changed, where, why, how it was tested, and
   the expected effect.
5. The orchestrator pushes, runs the macOS and Windows builds in CI (which also render every UI page to PNG), and hands
   the screenshots back.
6. The Judge reviews the report **and reads the actual diff and code** (a report is a claim, the code is the
   evidence), looks at the screenshots, and either accepts (re-scoring the dimension) or sends it back with specific
   findings. Back to step 4 until accepted.

## Ground rules

- Byte-identical prompts on both platforms stay byte-identical (`Prompts.swift` / `Prompts.cs`, checked by SHA-256).
- Every new user-facing string gets its eight translations in `i18n/strings.json`; `python3 i18n/check.py` passes.
- `dotnet test windows/tests/TypelessCore.Tests` passes on Linux. Swift and WinUI can't build in this container: they
  are built by CI, and a red build is a rejected work order.
- No feature is removed to make a score go up.
