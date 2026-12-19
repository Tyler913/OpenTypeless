# 自循环改动日志 (self-improvement loop log)

Started Dec 19, 2026 at Tyler's request: score the app, fix, re-score, add features, keep going. Each round below lists
its score, what changed, the version it became and the PR.

Version rule (Tyler, Dec 19): a small bug fix is a patch (3.0.x); a new feature, or UI fixes and polish, is a minor
(3.x.0); a complete UI rebuild is a major (x.0.0).

Baseline: 3.0.1 (main `d0017b6`).

## Round 13 (plan)

Owner's notes of Dec 19:

1. Blocks that "show all / show more" grow without bound and break the page's proportions. Providers' add list (it
   could hold 10 000 providers) is the clearest case.
2. Many small UI bugs, which can't be seen without using the app.
3. History "What clean-up changed" gives up on long dictations ("too long to compare"); a few thousand characters
   should still compare.
4. Better looks overall (structure and detail), performance, accuracy, LLM output quality, and features other
   dictation apps have that are worth doing.

Orders:

- WO-50: long dictations compare in History (both cores, shared fixture).
- WO-51: bounded lists: no block grows without limit (both apps).
- Judge 13a: score 3.0.1 from the code and the CI pictures, list the next orders.
