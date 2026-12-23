# Round 20b judge: 3.22.0, both apps (draft, being written)

Findings so far, before the scores: no release blocker found. Windows: Scratchpad preview clipped without "…"
(`ScratchpadWindow.cs:676`), docked action bar cuts the last line (`HistoryPage.cs` `_dockBar`), Paste misaligned in the
banner (`MissingKeysBanner.cs` `LayOut`), `BoundedList.Add` re-filters every row for each row added.
Both: starters always shown, "New mode" makes a blank one, a mode can't know the speaker's name.
