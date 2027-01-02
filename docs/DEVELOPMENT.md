# Development

How to build, test and release OpenTypeless. For what the app does and how to install it, see the [README](../README.md); for why it's built the way it is, see [DESIGN.md](DESIGN.md).

## Build from source

### macOS

Needs Xcode 26+ installed (the Command Line Tools alone are enough to compile, but the build borrows SwiftUI's macro plugin from `/Applications/Xcode.app`).

```bash
git clone https://github.com/Tyler913/OpenTypeless.git
cd OpenTypeless/macos
scripts/create-signing-cert.sh   # optional but recommended, one time
scripts/build-app.sh             # builds, signs and installs /Applications/OpenTypeless.app
```

`create-signing-cert.sh` creates a local code-signing identity. Without it the app is signed ad hoc, and macOS asks for Accessibility and Microphone permission again after every rebuild.

To make the release files instead of installing: `scripts/build-app.sh --package` writes `macos/dist/OpenTypeless-<version>-macOS-arm64.dmg` and `.zip` (`-macOS-x64` on an Intel Mac), ad-hoc signed, and prints their SHA-256.

`build-app.sh` keeps exactly one copy of the app on the machine. It assembles the bundle in a hidden staging folder, moves it into `/Applications`, unregisters stale copies from LaunchServices, and clears outdated privacy entries when the signature changes.

### Windows

Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download). Visual Studio is optional.

```powershell
# from windows\ in a clone of this repository
powershell -ExecutionPolicy Bypass -File scripts\build.ps1            # tests, builds, installs to %LOCALAPPDATA%\Programs\OpenTypeless
powershell -ExecutionPolicy Bypass -File scripts\build.ps1 -Package   # writes windows\dist\OpenTypeless-<version>-windows-x64.zip and -setup.exe
```

`build.ps1` keeps exactly one installed copy: it stops the running app, replaces the install folder, refreshes the Start menu shortcut and launches the new build. Add `-Arch arm64` for Windows on ARM. The installer needs [Inno Setup 6](https://jrsoftware.org/isinfo.php) (`winget install JRSoftware.InnoSetup`); its script is [`windows/installer/OpenTypeless.iss`](../windows/installer/OpenTypeless.iss).

No Windows PC is needed to develop the Windows app: GitHub Actions builds it on every change (see [Continuous integration](#continuous-integration)).

## Repository layout

The repository holds both apps. They share the design, the evaluation sets and the README; each has its own code, tests and build scripts.

```
macos/                      The macOS app (Swift Package)
  Sources/TypelessCore/       Pipeline logic, no UI: chunker, WAV, provider client, retries, clean-up prompt
  Sources/OpenTypeless/       The app: hotkey, recorder, HUD, settings, history, paste, CLI tools
  Tests/                      swift-testing suites
  scripts/                    Build, signing and test scripts
windows/                    The Windows app (.NET solution)
  src/TypelessCore/           The same pipeline logic, ported line by line
  src/OpenTypeless/           The WinUI app: hotkey hook, WASAPI recorder, HUD, tray, settings, history, paste
  src/OpenTypeless.Cli/       Command-line tools (transcribe a file, chunk analysis, prompt evaluation)
  tests/                      xUnit suites
  scripts/                    Build, test and icon scripts
eval/                       Clean-up test sets and the evaluation guide, shared by both apps
i18n/                       UI translations (other than Chinese and English), shared by both apps
docs/DESIGN.md              Architecture and design decisions
docs/DEVELOPMENT.md         Building, testing and releasing (this page)
docs/WINDOWS-PORT.md        How each macOS file and system API maps to Windows
docs/FEATURES.md            Everything the app does, which the README leaves out
scripts/readme/             README pictures: the headlines and the look (drawn by CI)
docs/brand/                 The logo: vector masters and how to use them
scripts/app_marks.py        Takes the mark's small drawings out of the Windows icon, for inside the apps
```

The clean-up prompt (`Prompts.swift` / `Prompts.cs`) is byte-identical in both apps; change both together and check the result with [eval/](../eval/).

## Translations

Every user-facing string is written inline with its Chinese and English text: `L("有新版本 \(version)", "Version \(version) is available")` in Swift, `L($"有新版本 {version}", $"Version {version} is available")` in C#. The other languages live in [`i18n/strings.json`](../i18n/strings.json), keyed by the English text with each interpolation numbered in order:

```json
"Version {0} is available": { "ja": "バージョン {0} が利用可能です", "ko": "버전 {0} 사용 가능", … }
```

Both apps embed the file at build time, and a string with no translation shows in English. A translation may move the placeholders around but must keep every one of them. After adding or changing a string, add its translations and run `python3 i18n/check.py`: it lists missing, unused and malformed entries, and CI runs it on every pull request. To review a language in context, render the UI with `--snapshot-ui` and `--lang ja` (or any other language code).

## Test and debug on macOS

```bash
cd macos
swift build
scripts/test.sh                  # unit tests, including a mock server that injects failures into a 130 s recording
OPENTYPELESS_RANDOM_TIMES=100 scripts/test.sh --filter Random   # the random sequences, a hundred times as many (DESIGN.md §The session)
scripts/perf.sh                  # performance budgets in a release build (audio path, main-thread work); CI runs them too
```

Useful command-line modes of the built binary (from `macos/`):

```bash
# Full pipeline on an audio file; --realtime feeds audio at speaking speed like a live microphone
.build/debug/OpenTypeless --transcribe-file speech.m4a --realtime

# Show where the chunker cuts
.build/debug/OpenTypeless --transcribe-file speech.m4a --chunks-only

# Speech-to-text by the recognizer on this Mac, whatever the settings say (no key; downloads the language's model once)
.build/debug/OpenTypeless --transcribe-file speech.m4a --on-device --no-polish

# What the user waits for (scripts/ci/run_measurements.py does both, with a fake provider and sample data, and makes the table):
# 30 dictations of a short recording, a line of JSON each; the settings window and its pages, into a JSON file
.build/release/OpenTypeless --measure-dictation speech.wav --runs 30
OPENTYPELESS_SUPPORT_DIR=/path/to/sample-data .build/release/OpenTypeless --measure-ui /tmp/ui.json
# The launch and the idle app: launched as usual, ready time and memory, then CPU and wakeups over 60 s with no window
# and 60 s with Settings open; it quits by itself
OPENTYPELESS_SUPPORT_DIR=/path/to/sample-data .build/release/OpenTypeless --measure-idle /tmp/idle.json

# Evaluate clean-up prompts and models (see eval/README.md)
.build/debug/OpenTypeless --eval-polish ../eval/polish-holdout.json --model google/gemini-3.8-flash ...

# Microphone silent or too quiet in some situation (e.g. during a call)? Record a few seconds through the app's recorder
# and the raw capture paths, and compare levels (works on the installed app too: /Applications/OpenTypeless.app/Contents/MacOS/OpenTypeless)
.build/debug/OpenTypeless --mic-probe 4

# A mouse button that can't be recorded? Press the buttons and see what each sends. The terminal needs Accessibility. --simulate presses buttons itself and checks what the app makes of them, as CI does.
/Applications/OpenTypeless.app/Contents/MacOS/OpenTypeless --mouse-probe 20
.build/debug/OpenTypeless --mouse-probe --simulate

# Render the settings pages, menu-bar panel and HUD to PNGs (--live shows them on screen for real Liquid Glass).
# CI's captures use sample history and --demo, which treats permissions as granted.
OPENTYPELESS_SUPPORT_DIR=/path/to/sample-data .build/debug/OpenTypeless --snapshot-ui /tmp/shots --live --demo --dark --lang en
```

## Test and debug on Windows

```powershell
cd windows
dotnet build OpenTypeless.slnx
scripts\test.ps1       # unit tests, including a mock server that injects failures into a 130 s recording
OpenTypeless.exe --mouse-probe probe.txt 20  # which mouse button sends what, into probe.txt (--simulate instead of 20: presses some itself, as CI does)
scripts\perf.ps1       # performance budgets in a Release build (audio path, UI-thread work); CI runs them too
```

Command-line tools (`OpenTypeless.Cli.exe`, shipped next to the app; it uses the app's settings and keys):

```powershell
# Full pipeline on an audio file (WAV, MP3, M4A, WMA, FLAC…); --realtime feeds audio at speaking speed
OpenTypeless.Cli --transcribe-file speech.m4a --realtime

# Show where the chunker cuts
OpenTypeless.Cli --transcribe-file speech.m4a --chunks-only

# What the user waits for (scripts\ci\run_measurements.py does both, with a fake provider and sample data, and makes the table):
# 30 dictations of a short recording, a line of JSON each; the settings window and its pages, into a JSON file
OpenTypeless.Cli --measure-dictation speech.wav --runs 30
OpenTypeless.exe --measure-ui C:\temp\ui.json   # with OPENTYPELESS_DATA_DIR pointing at sample data
OpenTypeless.exe --measure-idle C:\temp\idle.json   # the launch and the idle app, as on macOS; quits by itself

# Evaluate clean-up prompts and models (see eval/README.md)
OpenTypeless.Cli --eval-polish ..\eval\polish-holdout.json --models google/gemini-3.8-flash --out ...

# Render every settings page, the tray panel and the HUD states to PNGs
# (--lang en|zh|ja|… for one language, --demo treats permissions as granted; pair it with OPENTYPELESS_DATA_DIR and sample history)
OpenTypeless --snapshot-ui C:\temp\snapshots
```

Developer environment variables (Windows):

| Variable | Effect |
|---|---|
| `OPENROUTER_API_KEY` | Overrides the stored OpenRouter key. |
| `OPENTYPELESS_DATA_DIR` | Uses another folder for settings and history (handy for tests). |
| `OPENTYPELESS_DEBUG` | Writes hotkey / session / focus events to `debug.log` in the data folder. |
| `OPENTYPELESS_TEST_AUDIO` | Streams a 16 kHz mono WAV in real time instead of the microphone, for end-to-end tests. |

## Contributing

`main` is protected: every change goes through a pull request. Work on a branch, open a pull request into `main`, and merge it once the **CI passed** check is green. It's green with a warning when GitHub had no arm64 Mac for the run and everything else passed, the Intel Mac included (it checks the performance budgets with 2.5 times the limits, and takes no live pictures); a release tag still needs both.

## Continuous integration

GitHub Actions ([`.github/workflows/`](../.github/workflows/)) builds only the app you changed:

| You change | What runs |
|---|---|
| `macos/**` | **macOS build** on an Apple silicon and an Intel runner: the tests, then each one's disk image and zip, checked and launched. |
| `windows/**` | **Windows build** on an x64 and an ARM64 runner: the tests, then each one's portable zip and installer; the installer is run, the app started and uninstalled again. |
| `testdata/**` | Both builds: the shared test cases (word counts, prices, time saved, what each key does to a dictation…) that both test suites read, so the two apps agree. |
| `i18n/**` | Both builds: the translations both apps embed. |
| `eval/**`, `scripts/ci/**` | Both builds, plus the shared validation checks. |
| Only `docs/`, `README*.md` | No platform build; shared checks still run. |

**A pull request, and the push to `main` that merges it, run the quick half**, in about a quarter of an hour: the Apple silicon and the x64 Windows build only (tests and package side by side on the Mac), the pictures of three scenarios (`en-light`, `zh-dark`, `de-light`) instead of nine and the live ones, the dictation, paste, mouse and installer checks, and the Linux tests. **Every night `main` runs everything below** (10:23 UTC, in `ci.yml`), and so does a release tag: the Intel Mac, ARM64 Windows, every picture, the page heap run, the measurements and the soak, for each app changed since the last night that passed. A full run takes four of the five Macs GitHub gives at once for over half an hour, so one after every merge kept pull requests waiting, and the next merge cancelled it. Look at the night's run before a release. To run everything now: **Actions → CI → Run workflow**; on a branch: **Actions → macOS build / Windows build → Run workflow**.

Every CI run checks translations, that both apps carry the same version (and, for a release tag, the tag's), workflow syntax, evaluation fixture structure and packaging templates (**Shared checks**). A macOS prompt change also runs the Windows tests that check prompt parity. Release and package-manager publishing run the same shared checks.

In full, both architectures of both apps must render all settings pages, onboarding steps, the popover, the Scratchpad and eight HUD states in English, Chinese, German and French, light and dark. Every Settings page is captured after resizing one window, as someone dragging it would: laid out wide (1600 × 1000), then at the default size (`settings-<lang>-<page>.png`, 960 × 660), then at the minimum (`narrow-<lang>-<page>.png`, 860 × 540); Home and History are kept wide too (`wide-<lang>-home.png`, `wide-<lang>-history.png`). In the English and German scenarios (not live), the long pages (General, Shortcut, Providers, Vocabulary & Style, Models, Apps) are also captured at the default size scrolled to their end (`bottom-<lang>-<page>.png`, the app's `--bottom`), and each must differ from its `settings-*` picture by a mean grey difference of at least 2.0 at the same size, so a capture that didn't scroll fails; on macOS they are checked to be 660 tall like the default size. Every scenario also captures finding a setting at the default size: `search-<lang>.png`, General behind the sidebar's search holding the start of the Microphone section's title (three letters, two characters in Chinese, Japanese and Korean) with its results (on Windows the `AutoSuggestBox`'s suggestions popup is drawn over the window where it is), and `landed-<lang>.png`, General landed on Preferences › Language (in the middle of the page: far enough down that the page has to scroll to it, not so near the end that centring it is clamped) with its highlight held, which must differ from `settings-<lang>-general.png` as a `bottom-*` picture must and, in the English and German scenarios, from `bottom-<lang>-general.png` the same way, so a landing that only scrolled to the page's end fails (and, on macOS, both are 660 tall). Windows takes the landing first, so its search box is at rest in it, as after a Fix. The live scenarios take both from the real Settings window (WO-26): `search-en.png` is "Mic" typed into the sidebar's search field through the window's field editor while the field has the focus, and `landed-en.png` the window landed on the same row, compared with the live `settings-en-general.png` the same way; either one that can't be taken is left out and reported missing under "Live (best effort)". In the German and French scenarios (not live), the Shortcut page's links are also captured at the minimum size with the disclosure's header and its count at the top (`links-<lang>.png`, the app's `--links`; on Windows the page scrolled to its `Expander`, on macOS the page's scaffold holding the Links section alone, since the grouped form lays out only what it shows), checked against the page's `narrow-*` picture the same way. [`check_snapshots.py`](../scripts/ci/check_snapshots.py) checks their widths, so a capture that ignored the resize fails: on macOS narrow is 860 × the scale (± 2 px) and wide at least 1600 × the scale; on Windows, whose pictures are the area inside the window's frame, narrow is between 836 and 862 × the scale and wide at least 1000 × the scale (a runner's small screen may clamp it; the sizes obtained are in each scenario's `window-sizes.txt`). The live run keeps the default size per page, plus every page at the size the window opens at, 1180 × 760 (`opening-<lang>-<page>.png`, some of them in the README's pictures, best effort), and Home and History also wide and at the minimum, all by resizing the real window (round 9, WO-42). The light scenarios start from an empty data folder and show the first-run pages; the dark ones are given half a year of usage and a few dictations (two of them changed by clean-up, the newest with a 2-second silent `audio.wav`, so History shows Re-transcribe and the recording menu) first, and run with a placeholder `OPENROUTER_API_KEY` that is never sent anywhere ([`run_snapshots.py`](../scripts/ci/run_snapshots.py)), so Home, History and the panel are drawn in use and fully set up. One more scenario, `en-light-used`, is English and light with that same sample data and key, so the pages in use (Home's figures, trend and heatmap, History, the panel's recent list, the Scratchpad) are seen in light as well as dark. Every off-screen scenario also captures Models at the default size with clean-up moved to a provider that has no key (`warning-<lang>-models.png`, Groq, put back afterwards), so the pipeline's warning shows beside a step that is set up; it must be the size of the page's `settings-*` picture. The Windows HUD is drawn on the same 420 × 110 gradient as the macOS one, so the two compare. Missing, blank or corrupt images, crashes and timeouts fail CI; screenshots and failure logs are retained as artifacts, with a contact sheet per scenario (`contact-<scenario>.png`) at the artifact's root for review. The Apple silicon macOS run also captures `en-light-live`, `en-dark-live` and `en-light-used-live` (light, with the sample data, so History and the Scratchpad are seen in use) through the window server: real Liquid Glass, the real menu-bar panel under a status item (`popover-live.png`), and every titled window (Settings, onboarding, the Scratchpad) as the key window of the active app. For that the app runs as a regular app that has finished launching and asks to be active, and waits up to 3 s for each titled window to become key; the check also wants a red close button in every Settings picture. A titled window that isn't key fails CI (a bare binary that is left in the background is first tried again through LaunchServices, `open`). The HUD is borderless and is captured as it is. Anything else that goes wrong with a live run (no window server, a capture that fails, a hang) is reported under "Live (best effort)" in the summary and doesn't fail CI. These are rendering smoke tests, not interaction tests or visual baseline comparisons. After both builds, CI's `screenshots` job also pushes the Apple silicon and x64 pictures to the **`ci-screenshots`** branch (never `main`): one folder per pull request (`pr-<n>`) or branch (`main`), with a `SOURCE.txt` naming the commit and run, as a single commit with no history that keeps the six most recent folders. Read one folder with `git fetch --depth 1 --filter=blob:none origin ci-screenshots` and a sparse checkout of that folder.

Each packaged build also dictates a minute of synthetic speech through its own pipeline (`--transcribe-file --realtime`: the macOS app binary, `OpenTypeless.Cli.exe` from the Windows zip) against a local fake provider ([`scripts/ci/fake_provider.py`](../scripts/ci/fake_provider.py)). The first request fails with 503 and the clean-up streams a few bytes at a time; the transcript and clean-up must come out exactly as spoken. No API key is used and no audio leaves the runner. The recording and the Windows zip sit in folders with spaces and Chinese in their names.

Then, in a full run, macOS arm64 and Windows x64 measure what the user waits for in that same build (WO-208, [`scripts/ci/run_measurements.py`](../scripts/ci/run_measurements.py)): release → request and last token → text over 30 dictations, and Settings, Words, History and a keystroke in the real window with 1,000 words and 5,000 dictations. The table is on the run's summary page, every number in the `measurements-*` artifact, the budgets in [DESIGN.md](DESIGN.md#latency-after-release). It reports only until [`measure-budgets.json`](../scripts/ci/measure-budgets.json) says what the runners take: write a run's **Fenced** values there in place of `null` and the job fails when the app gets 25 % slower.

The Linux pipeline tests run four times: en-US/UTC, de-DE (decimal comma), tr-TR (Turkish casing) and zh-CN/Asia/Shanghai.

Core-library coverage reports are attached to macOS test runs and the Linux .NET test run. They do not measure the native app or prove end-to-end correctness. See the [coverage audit and testing proposal](TESTING-AUDIT.zh-CN.md) for the remaining gaps.

**Default models** ([`models.yml`](../.github/workflows/models.yml), Mondays, or by hand) asks OpenRouter's public list whether the models a new setup starts with are still there and have no end date within 60 days ([`check_models.py`](../scripts/ci/check_models.py) reads the defaults from both apps' source). When it's red, measure a replacement ([eval/README.md](../eval/README.md), "Default model") and change it in both apps. A list that can't be fetched is only a warning.

Download the builds from a run's **Artifacts** section on the Actions tab. **Actions → macOS build / Windows build → Run workflow** starts a build by hand.

**The README's pictures draw themselves.** Every night, and when a push to `main` changes how they're drawn, the `readme` job takes `main`'s newest captures from the `ci-screenshots` branch, sets them like a product page ([`scripts/readme_images.py`](../scripts/readme_images.py): the scenes; [`scripts/readme/`](../scripts/readme): the headlines in nine languages and the look) and puts them on the `readme-pictures` branch, where every README takes them from. A pull request that changes how they're drawn has them as its `readme-pictures` artifact. If a capture is missing, the README keeps the pictures it had and the run says so. To draw them here (Python 3 with Pillow, Chrome, and the fonts Inter and Noto Sans CJK):

```bash
git fetch --depth 1 origin ci-screenshots && mkdir -p /tmp/captures && git archive FETCH_HEAD main | tar -x -C /tmp/captures
python3 scripts/readme_images.py /tmp/captures/main/macos /tmp/captures/main/windows /tmp/readme en
```

What the README says is decided with each change a user would notice: see [CLAUDE.md](../CLAUDE.md). The whole list of features is [FEATURES.md](FEATURES.md).

To release, bump the version in both apps (`macos/scripts/build-app.sh`, `windows/Directory.Build.props`) and push one tag, `1.0.2` (or `V1.0.2`). It builds both apps and creates one **draft** release, "OpenTypeless V1.0.2", with eight files: the macOS disk images and zips for Apple silicon and Intel (signed with the release certificate), and the Windows installers and portable zips for x64 and ARM64. The build fails if any of them is missing or its version doesn't match the tag.

Review the draft and publish it by hand; it becomes the latest release. Installed copies find it within a day: the in-app updater looks for the newest published, non-prerelease release that has a zip for its platform (`OpenTypeless-<version>-macOS-arm64.zip`, `-macOS-x64.zip`, `-windows-x64.zip`, `-windows-arm64.zip`). Copies with **Install automatically** on install it by themselves once it has been out for 24 h; turned back into a draft or deleted before that, it reaches none of them. Mark a release as a pre-release to keep it from being offered. Publishing also updates the [Homebrew tap and WinGet](../packaging/README.md), as does turning a pre-release into a release later.

**macOS release signing (one time).** Every release must be signed with the same certificate: a copy signed with the release certificate only installs an in-app update signed with that same certificate, so a release signed ad hoc or with another certificate would never reach installed copies (and macOS ties Accessibility and Microphone permission to the signature too). Run `macos/scripts/create-release-cert.sh`, keep the `.p12` it writes somewhere private, and add the two repository secrets it prints (`MACOS_SIGNING_CERTIFICATE`, `MACOS_SIGNING_CERTIFICATE_PASSWORD`). Release builds then sign with it. A tag build fails without the secrets, or when the app isn't signed with the certificate whose hash is `RELEASE_CERTIFICATE_LEAF` in [`macos.yml`](../.github/workflows/macos.yml); pull request and manual builds are signed ad hoc.
