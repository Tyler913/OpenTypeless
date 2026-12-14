"""flicker_report.py (WO-36): a steady burst is steady, a blinking one is flagged, and nothing missing raises."""
import csv
import io
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

from PIL import Image

import flicker_report
import run_snapshots


def write_burst(folder, levels, states=(), open_=1, size=(44, 132)):
    """A burst of frames of flat grey at `levels` (one frame each, 16 ms apart), and its CSV files."""
    folder.mkdir(parents=True, exist_ok=True)
    with (folder / "frames.csv").open("w", newline="", encoding="utf-8") as file:
        writer = csv.writer(file)
        writer.writerow(["open", "index", "t_ms", "file", "width", "height"])
        for index, level in enumerate(levels):
            name = f"open{open_}-{index:03d}.png"
            Image.new("RGBA", size, (level, level, level, 255)).save(folder / name)
            writer.writerow([open_, index, index * 16, name, *size])
    with (folder / "states.csv").open("w", newline="", encoding="utf-8") as file:
        writer = csv.writer(file)
        writer.writerow(["open", "t_ms", *flicker_report.STATE_FIELDS])
        for t, key in states:
            writer.writerow([open_, t, 1, 1, key, "NSWindow", -1, 1, 0, 0])
    (folder / "burst.log").write_text("mode: WO-36\nopen 1: before the click\n", encoding="utf-8")


class FlickerReportChecks(unittest.TestCase):
    def test_a_steady_open_with_one_activation_is_steady(self):
        with tempfile.TemporaryDirectory() as directory:
            folder = Path(directory) / "flicker"
            write_burst(folder, [40] * 5 + [60] * 20, states=((0, 0), (80, 1)))
            analysis = flicker_report.analyze(folder)
            self.assertEqual(len(analysis[1]["swings"]), 1)
            self.assertEqual(analysis[1]["reversals"], 0)
            # The state at each frame is the last change at or before it.
            self.assertEqual(analysis[1]["frames"][4]["state"]["key"], "0")
            self.assertEqual(analysis[1]["frames"][5]["state"]["key"], "1")
            lines = flicker_report.report("en-dark-flicker", folder, Path(directory) / "strip.png")
            text = "\n".join(lines)
            self.assertIn("**steady**", text)
            self.assertIn("mode: WO-36", text)
            self.assertIn("key 0→1", text)
            self.assertTrue((Path(directory) / "strip.png").is_file())
            self.assertTrue((folder / "analysis.csv").is_file())

    def test_a_blinking_sidebar_is_flagged(self):
        with tempfile.TemporaryDirectory() as directory:
            folder = Path(directory) / "flicker"
            write_burst(folder, [40, 40, 70, 40, 70, 40, 40, 70, 40, 40])
            analysis = flicker_report.analyze(folder)
            self.assertGreaterEqual(len(analysis[1]["swings"]), 6)
            self.assertGreaterEqual(analysis[1]["reversals"], 2)
            text = "\n".join(flicker_report.report("x", folder, Path(directory) / "strip.png"))
            self.assertIn("flicker suspected", text)
            with Image.open(Path(directory) / "strip.png") as strip:
                # A swing is outlined in red.
                self.assertIn(flicker_report.SWING_OUTLINE, {strip.getpixel((x, y)) for x in range(strip.width)
                                                             for y in range(0, strip.height, 4)})

    def test_a_selection_moving_is_not_a_swing(self):
        with tempfile.TemporaryDirectory() as directory:
            folder = Path(directory) / "flicker"
            folder.mkdir()
            base = Image.new("RGBA", (44, 132), (40, 40, 40, 255))
            moved = base.copy()
            moved.paste((80, 80, 80, 255), (4, 40, 40, 46))  # one row's soft fill, a few % of the sidebar
            base.save(folder / "a.png")
            moved.save(folder / "b.png")
            (folder / "frames.csv").write_text("open,index,t_ms,file,width,height\n1,0,0,a.png,44,132\n"
                                               "1,1,16,b.png,44,132\n", encoding="utf-8")
            self.assertEqual(flicker_report.analyze(folder)[1]["swings"], [])

    def test_nothing_written_is_a_line_not_an_error(self):
        with tempfile.TemporaryDirectory() as directory:
            folder = Path(directory) / "missing"
            lines = flicker_report.report("en-dark-flicker", folder, Path(directory) / "strip.png")
            self.assertIn("no frames or states were written", "\n".join(lines))
            self.assertFalse((Path(directory) / "strip.png").exists())


class FlickerRunChecks(unittest.TestCase):
    def test_flicker_runs_only_when_asked_and_never_fail_the_run(self):
        for flags in ((), ("--flicker",)):
            with tempfile.TemporaryDirectory() as directory:
                out = Path(directory) / "snapshots"
                executable = Path(directory) / "app"
                executable.touch()
                commands = []

                def run(command, env=None, **_):
                    commands.append((command, env))
                    if "--flicker" in command:
                        return subprocess.CompletedProcess(command, 1)  # a failed burst is only reported
                    return subprocess.CompletedProcess(command, 0)

                with patch.object(sys, "argv", ["run_snapshots.py", str(executable), str(out), *flags]), \
                        patch.object(run_snapshots.subprocess, "run", side_effect=run), \
                        patch.object(run_snapshots, "check", return_value=[]), \
                        patch("sys.stdout", new_callable=io.StringIO), \
                        patch.dict("os.environ", {"GITHUB_STEP_SUMMARY": ""}):
                    run_snapshots.main()
                bursts = [(c, e) for c, e in commands if "--flicker" in c]
                summary = (out / "summary.md").read_text(encoding="utf-8")
                if not flags:
                    self.assertEqual(bursts, [])
                    self.assertNotIn("Sidebar flicker burst", summary)
                    continue
                self.assertEqual([Path(c[2]).name for c, _ in bursts], [run[0] for run in run_snapshots.FLICKER_RUNS])
                legacy = {Path(c[2]).name: e.get(run_snapshots.FLICKER_LEGACY[0]) for c, e in bursts}
                self.assertEqual(legacy, {"en-dark-flicker": None, "en-dark-flicker-legacy": "legacy",
                                          "en-light-flicker": None})
                self.assertIn("Sidebar flicker burst (report only)", summary)
                self.assertIn("- app exited with 1", summary)
                self.assertIn("no frames or states were written", summary)


if __name__ == "__main__":
    unittest.main()
