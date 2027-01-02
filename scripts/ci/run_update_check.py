#!/usr/bin/env python3
"""Have the packaged app take a whole update by itself, from a release list on this computer.

    run_update_check.py <OpenTypeless.app or the folder with OpenTypeless.exe> <its zip> <output dir>

The app given is the new version. A copy of it that says it's 0.0.1 is the old one, and a release list served on 127.0.0.1
(OPENTYPELESS_UPDATE_FEED) offers the new one's zip, out for two days. Four runs, each as if opened at login:

  off     Install automatically as it comes, off: the update is downloaded and nothing is installed.
  on      The new version takes the old one's place, opens without a window, and the settings are as they were.
  fails   The old version can't be moved away: it stays and opens again, and after the second time isn't tried any more.
  newer   The new version needs a macOS or Windows that doesn't exist yet: it's downloaded once, isn't installed, and isn't
          downloaded again by the next launch.
"""
import argparse
import hashlib
import http.server
import json
import os
from pathlib import Path
import plistlib
import shutil
import subprocess
import sys
import threading
import time

BUNDLE_ID = "local.opentypeless.app"
OLD = "0.0.1"
# The check comes 10 s after the launch; then the download, the unpacking and the swap.
INSTALL_SECONDS = 150
# An install that can't move the old folder gives up after 10 s on Windows, and the launch after it tries once more.
FAIL_SECONDS = 240
WINDOWS = sys.platform == "win32"

# The Assembly table's row holds the version after a 4-byte hash algorithm: four 16-bit numbers.
SET_VERSION = r"""
$ErrorActionPreference = 'Stop'
$file = $args[0]
$bytes = [IO.File]::ReadAllBytes($file)
$pe = [Reflection.PortableExecutable.PEReader]::new([IO.MemoryStream]::new($bytes))
$reader = [Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
$table = [Reflection.Metadata.Ecma335.MetadataReaderExtensions]::GetTableMetadataOffset($reader, [Reflection.Metadata.Ecma335.TableIndex]::Assembly)
$at = $pe.PEHeaders.MetadataStartOffset + $table + 4
$numbers = $args[1].Split('.')
for ($i = 0; $i -lt 4; $i++) {
  $number = if ($i -lt $numbers.Count) { [uint16]$numbers[$i] } else { [uint16]0 }
  [BitConverter]::GetBytes($number).CopyTo($bytes, $at + 2 * $i)
}
[IO.File]::WriteAllBytes($file, $bytes)
"""

WINDOWS_OF = """
import CoreGraphics
let pids = Set(CommandLine.arguments.dropFirst().compactMap { Int($0) })
let all = CGWindowListCopyWindowInfo([.optionOnScreenOnly], kCGNullWindowID) as? [[String: Any]] ?? []
for window in all where pids.contains(window[kCGWindowOwnerPID as String] as? Int ?? 0) && window[kCGWindowLayer as String] as? Int == 0 {
    print(window[kCGWindowBounds as String] ?? "?")
}
"""


def version_of(zip_name):
    """("4.13.0", "windows-x64") from OpenTypeless-4.13.0-windows-x64.zip."""
    version, platform = zip_name.removeprefix("OpenTypeless-").removesuffix(".zip").split("-", 1)
    return version, platform


def release_list(zip_path, base_url, now=None):
    """What GitHub would say of one release, out for two days."""
    version, _ = version_of(zip_path.name)
    published = time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime((now or time.time()) - 48 * 3600))
    return [{"tag_name": version, "name": f"OpenTypeless V{version}", "body": "An update under test.", "draft": False, "prerelease": False,
             "html_url": f"{base_url}/{version}", "published_at": published,
             "assets": [{"name": zip_path.name, "size": zip_path.stat().st_size, "browser_download_url": f"{base_url}/{zip_path.name}",
                         "digest": "sha256:" + hashlib.sha256(zip_path.read_bytes()).hexdigest()}]}]


def needing_newer(new, folder, zip_name):
    """A zip of the new version that says it needs macOS 99, or Windows build 99.0.19041."""
    changed, zip_path = folder / "newer" / new.name, folder / zip_name
    changed.parent.mkdir()
    if WINDOWS:
        shutil.copytree(new, changed)
        file = changed / "OpenTypeless.dll"
        says, instead = ("Needs Windows " + number for number in ("10.0.19041.0", "99.0.19041.0"))
        before = file.read_bytes()
        # The version details are UTF-16; the assembly's own copy of the comment isn't, and isn't read.
        after = before.replace(says.encode("utf-16-le"), instead.encode("utf-16-le"))
        if after == before:
            raise SystemExit(f"OpenTypeless.dll doesn't say \"{says}\" in its version details")
        file.write_bytes(after)
        shutil.make_archive(str(zip_path.with_suffix("")), "zip", changed.parent, changed.name)
    else:
        subprocess.run(["ditto", str(new), str(changed)], check=True)
        info = changed / "Contents/Info.plist"
        values = plistlib.loads(info.read_bytes())
        values["LSMinimumSystemVersion"] = "99.0"
        info.write_bytes(plistlib.dumps(values))
        subprocess.run(["codesign", "--force", "--sign", "-", "--preserve-metadata=entitlements", str(changed)], check=True)
        subprocess.run(["ditto", "-c", "-k", "--keepParent", str(changed), str(zip_path)], check=True)
    return zip_path


class Feed:
    """The release list and the zip, on 127.0.0.1; `asked` is what was asked for."""

    def __init__(self, zip_path):
        feed = self
        self.asked = []

        class Handler(http.server.BaseHTTPRequestHandler):
            def do_GET(self):
                feed.asked.append(self.path)
                if self.path == "/releases.json":
                    body = json.dumps(release_list(zip_path, feed.url)).encode()
                elif self.path == f"/{zip_path.name}":
                    body = zip_path.read_bytes()
                else:
                    return self.send_error(404)
                self.send_response(200)
                self.send_header("Content-Length", str(len(body)))
                self.end_headers()
                self.wfile.write(body)

            def log_message(self, *_):
                pass

        self.server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), Handler)
        self.url = f"http://127.0.0.1:{self.server.server_port}"
        threading.Thread(target=self.server.serve_forever, daemon=True).start()


def start(command, env):
    """Starts the app, and waits for it in the background: one that quit but was never waited for still counts as running
    on macOS (a zombie), and the install waits for it in vain."""
    process = subprocess.Popen(command, env=dict(os.environ, **env), stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    threading.Thread(target=process.wait, daemon=True).start()


class Mac:
    settings_kept = "typingWordsPerMinute"

    def __init__(self, new, folder):
        self.app = folder / "Applications" / "OpenTypeless.app"
        self.data = folder / "data"
        self.app.parent.mkdir(parents=True)
        subprocess.run(["ditto", str(new), str(self.app)], check=True)
        info = self.app / "Contents/Info.plist"
        values = plistlib.loads(info.read_bytes())
        values["CFBundleShortVersionString"] = OLD
        info.write_bytes(plistlib.dumps(values))
        subprocess.run(["codesign", "--force", "--sign", "-", "--preserve-metadata=entitlements", str(self.app)], check=True)
        subprocess.run(["defaults", "delete", BUNDLE_ID], check=False, capture_output=True)

    def version(self):
        try:
            return plistlib.loads((self.app / "Contents/Info.plist").read_bytes())["CFBundleShortVersionString"]
        except FileNotFoundError:
            return None  # between the two moves

    def set(self, values):
        for key, value in values.items():
            kind = ["-bool", "YES" if value else "NO"] if isinstance(value, bool) else ["-int", str(value)]
            subprocess.run(["defaults", "write", BUNDLE_ID, key, *kind], check=True)

    def get(self, key):
        told = subprocess.run(["defaults", "read", BUNDLE_ID, key], capture_output=True, text=True, check=False)
        return told.stdout.strip() if told.returncode == 0 else None

    def launch(self, env):
        # The copy that opens after the swap comes from `open`, which hands on launchd's environment, not ours.
        for key, value in env.items():
            subprocess.run(["launchctl", "setenv", key, value], check=True)
        start([str(self.app / "Contents/MacOS/OpenTypeless")], env)

    def pids(self):
        told = subprocess.run(["pgrep", "-f", str(self.app / "Contents/MacOS/OpenTypeless")], capture_output=True, text=True, check=False)
        return [int(line) for line in told.stdout.split()]

    def open_windows(self):
        script = self.data.parent / "windows.swift"
        script.write_text(WINDOWS_OF, encoding="utf-8")
        return subprocess.run(["swift", str(script), *map(str, self.pids())], capture_output=True, text=True, check=True).stdout.splitlines()

    def hold(self):
        # Moving it away is denied, writing to it isn't.
        subprocess.run(["chmod", "+a", "everyone deny delete", str(self.app)], check=True)

    def release(self):
        subprocess.run(["chmod", "-N", str(self.app)], check=True)

    def stop(self):
        for pid in self.pids():
            subprocess.run(["kill", "-9", str(pid)], check=False)
        for key in ("OPENTYPELESS_UPDATE_FEED", "OPENTYPELESS_SUPPORT_DIR", "OPENTYPELESS_DEBUG"):
            subprocess.run(["launchctl", "unsetenv", key], check=False)


class Windows:
    settings_kept = "typingWordsPerMinute"

    def __init__(self, new, folder):
        self.app = folder / "程序 Programs" / "OpenTypeless"
        self.data = folder / "data"
        self.held = None
        shutil.copytree(new, self.app)
        script = folder / "version.ps1"
        script.write_text(SET_VERSION, encoding="utf-8")
        subprocess.run(["pwsh", "-NoProfile", "-File", str(script), str(self.app / "OpenTypeless.dll"), OLD], check=True)
        # The old copy is told from the new one by its own assembly, whose file version still says the new one's.
        self.old = hashlib.sha256((self.app / "OpenTypeless.dll").read_bytes()).hexdigest()
        self.new_version = None

    def version(self):
        try:
            same = hashlib.sha256((self.app / "OpenTypeless.dll").read_bytes()).hexdigest() == self.old
        except OSError:
            return None
        return OLD if same else self.new_version

    def set(self, values):
        self.data.mkdir(parents=True, exist_ok=True)
        (self.data / "settings.json").write_text(json.dumps(values), encoding="utf-8")

    def get(self, key):
        for _ in range(20):
            try:
                value = json.loads((self.data / "settings.json").read_text(encoding="utf-8-sig")).get(key)
                return None if value is None else str(value)
            except (OSError, ValueError):
                time.sleep(0.25)
        return None

    def launch(self, env):
        start([str(self.app / "OpenTypeless.exe"), "--autostart"], env)

    def pids(self):
        told = subprocess.run(["pwsh", "-NoProfile", "-Command",
                               "Get-Process OpenTypeless -ErrorAction SilentlyContinue | ForEach-Object { \"$($_.Id)|$($_.Path)\" }"],
                              capture_output=True, text=True, encoding="utf-8", errors="replace", check=False)
        # By the folder's last part: the console's code page may not hold the rest.
        return [int(line.split("|")[0]) for line in told.stdout.splitlines()
                if line.rstrip().lower().endswith("\\opentypeless\\opentypeless.exe") and "\\updates\\" not in line.lower()]

    def open_windows(self):
        import ctypes
        from ctypes import wintypes
        user32, pids, found = ctypes.windll.user32, set(self.pids()), []

        @ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
        def each(window, _):
            pid = wintypes.DWORD()
            user32.GetWindowThreadProcessId(window, ctypes.byref(pid))
            title = ctypes.create_unicode_buffer(200)
            user32.GetWindowTextW(window, title, 200)
            if pid.value in pids and user32.IsWindowVisible(window) and title.value:
                found.append(title.value)
            return True

        user32.EnumWindows(each, 0)
        return found

    def hold(self):
        # A file open without letting it be deleted keeps its folder from being renamed.
        self.held = open(self.app / "OpenTypeless.dll", "rb")

    def release(self):
        self.held.close()

    def stop(self):
        for pid in self.pids():
            subprocess.run(["taskkill", "/F", "/PID", str(pid)], check=False, capture_output=True)


def log_of(data, debug=False):
    """The app's log; `debug`: Windows' debug.log too, which has the exceptions, and the log's lines again."""
    return "".join(file.read_text(encoding="utf-8", errors="replace") for file in sorted(data.rglob("*.log"))
                   if debug or file.name != "debug.log")


def wait_for(what, seconds):
    deadline = time.monotonic() + seconds
    while time.monotonic() < deadline:
        if what():
            return True
        time.sleep(1)
    return False


def run(name, new, zip_path, output):
    """One of the four; everything that went wrong."""
    folder = output / name
    shutil.rmtree(folder, ignore_errors=True)
    folder.mkdir(parents=True)
    version, _ = version_of(zip_path.name)
    app = (Windows if WINDOWS else Mac)(new, folder)
    app.new_version = version
    app.data.mkdir(parents=True, exist_ok=True)
    if name == "newer":
        zip_path = needing_newer(new, folder, zip_path.name)
    feed = Feed(zip_path)
    errors = []
    values = {"didShowOnboarding": True, "didEnableLaunchAtLoginByDefault": True, app.settings_kept: 123}
    if name != "off":
        values["autoInstallUpdates"] = True
    app.set(values)
    if name == "fails":
        app.hold()
    try:
        env = {"OPENTYPELESS_UPDATE_FEED": f"{feed.url}/releases.json", "OPENTYPELESS_DEBUG": "1",
               "OPENTYPELESS_DATA_DIR" if WINDOWS else "OPENTYPELESS_SUPPORT_DIR": str(app.data)}
        app.launch(env)
        if name == "off":
            if not wait_for(lambda: f"/{zip_path.name}" in feed.asked, 60):
                errors.append("the update was never downloaded")
            time.sleep(25)
            if app.version() != OLD:
                errors.append("it was installed with the switch off")
            if not app.pids():
                errors.append("the app isn't running")
            if "by itself" in log_of(app.data):
                errors.append("the log speaks of an install by itself")
        elif name == "on":
            if not wait_for(lambda: f"updated to {version} by itself" in log_of(app.data), INSTALL_SECONDS):
                errors.append("it wasn't installed, or the new version never opened")
            else:
                time.sleep(15)
                if app.version() != version:
                    errors.append(f"the app is {app.version()}, not {version}")
                if len(app.pids()) != 1:
                    errors.append(f"{len(app.pids())} copies are running")
                if windows := app.open_windows():
                    errors.append(f"a window opened: {windows}")
                if "after an update that installed by itself: no window" not in log_of(app.data):
                    errors.append("it didn't open as after an update")
                if app.get("silentlyUpdatedTo") != version:
                    errors.append("Home has nothing to say about it")
                if (kept := app.get(app.settings_kept)) != "123":
                    errors.append(f"a setting went from 123 to {kept}")
        elif name == "newer":
            if not wait_for(lambda: f"{version} needs {'Windows' if WINDOWS else 'macOS'} 99.0" in log_of(app.data), 90):
                errors.append("the log doesn't say that it needs a newer system")
            # Saved a moment later.
            if not wait_for(lambda: ":99.0" in (app.get("updatesNeedingNewerSystem") or ""), 15):
                errors.append("what it needs isn't remembered")
            app.stop()
            time.sleep(3)
            looked = feed.asked.count("/releases.json")
            app.launch(env)
            if not wait_for(lambda: feed.asked.count("/releases.json") > looked, 60):
                errors.append("the next launch didn't look for updates")
            time.sleep(20)
            if (times := feed.asked.count(f"/{zip_path.name}")) != 1:
                errors.append(f"it was downloaded {times} times, not once")
            if app.version() != OLD:
                errors.append("it was installed though it can't run here")
            if len(app.pids()) != 1:
                errors.append(f"{len(app.pids())} copies are running")
            if "by itself" in log_of(app.data):
                errors.append("the log speaks of an install by itself")
        else:
            if not wait_for(lambda: app.get("silentUpdateFailures") == f"{version}:2", FAIL_SECONDS):
                errors.append(f"failures: {app.get('silentUpdateFailures')}, not {version}:2")
            time.sleep(35)
            if app.version() != OLD:
                errors.append("it was installed though it couldn't be moved")
            if len(app.pids()) != 1:
                errors.append(f"{len(app.pids())} copies are running after it failed")
            if (tries := log_of(app.data).count(f"installing {version} by itself")) != 2:
                errors.append(f"it was tried {tries} times, not twice")
    finally:
        app.stop()
        if name == "fails":
            app.release()
        feed.server.shutdown()
    if errors:
        print("\n".join(log_of(app.data, debug=True).splitlines()[-150:]) or "no log")
        print("asked for:", feed.asked)
    return errors


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("app", type=Path)
    parser.add_argument("zip", type=Path)
    parser.add_argument("output", type=Path)
    options = parser.parse_args()
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    failed = False
    for name in ("off", "on", "fails", "newer"):
        errors = run(name, options.app.resolve(), options.zip.resolve(), options.output.resolve())
        failed = failed or bool(errors)
        print(f"{'✗' if errors else '✓'} {name}" + "".join(f"\n    {error}" for error in errors), flush=True)
        for error in errors:
            print(f"::error title=Update by itself ({name})::{error}")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
