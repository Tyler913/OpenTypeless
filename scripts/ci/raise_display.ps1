# Raises the Windows runner's display before the UI snapshots (WO-55). GitHub's Windows runners start at 1024 × 768,
# which held the settings window's "wide" pictures to about 1028 × 779, under the two columns' width, so Windows'
# two-column settings pages (which the app opens into at 1180 × 760) were never pictured.
#
# Tries each size in turn through ChangeDisplaySettings (Set-DisplayResolution exists only on Windows Server, and not on
# the ARM64 runner's client Windows), stops at the first the display accepts, and logs the size obtained, on the run's
# summary page too. Never fails the step: UISnapshots.cs also lets the window grow past the screen, and
# check_snapshots.py reports a wide picture that still isn't wide.
$ErrorActionPreference = 'Continue'

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

public static class SnapshotDisplay
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion;
        public short dmDriverVersion;
        public short dmSize;
        public short dmDriverExtra;
        public int dmFields;
        public int dmPositionX;
        public int dmPositionY;
        public int dmDisplayOrientation;
        public int dmDisplayFixedOutput;
        public short dmColor;
        public short dmDuplex;
        public short dmYResolution;
        public short dmTTOption;
        public short dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel;
        public int dmPelsWidth;
        public int dmPelsHeight;
        public int dmDisplayFlags;
        public int dmDisplayFrequency;
        public int dmICMMethod;
        public int dmICMIntent;
        public int dmMediaType;
        public int dmDitherType;
        public int dmReserved1;
        public int dmReserved2;
        public int dmPanningWidth;
        public int dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettings(string deviceName, int modeNum, ref DEVMODE devMode);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int ChangeDisplaySettings(ref DEVMODE devMode, int flags);

    private const int ENUM_CURRENT_SETTINGS = -1;
    private const int DM_PELSWIDTH = 0x80000;
    private const int DM_PELSHEIGHT = 0x100000;
    private const int CDS_UPDATEREGISTRY = 0x01;

    private static DEVMODE Current()
    {
        var mode = new DEVMODE();
        mode.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
        EnumDisplaySettings(null, ENUM_CURRENT_SETTINGS, ref mode);
        return mode;
    }

    public static string Size()
    {
        var mode = Current();
        return mode.dmPelsWidth + " x " + mode.dmPelsHeight;
    }

    /// <summary>0 when the display took the size (DISP_CHANGE_SUCCESSFUL), else ChangeDisplaySettings' code.</summary>
    public static int Set(int width, int height)
    {
        var mode = Current();
        mode.dmPelsWidth = width;
        mode.dmPelsHeight = height;
        mode.dmFields = DM_PELSWIDTH | DM_PELSHEIGHT;
        return ChangeDisplaySettings(ref mode, CDS_UPDATEREGISTRY);
    }
}
'@

$before = [SnapshotDisplay]::Size()
$lines = @("Display before: $before")
# Wide enough for the 1600 × 1000 window and its frame first; smaller ones still hold the 1180 × 760 window.
foreach ($size in @(@(1920, 1200), @(1920, 1080), @(1680, 1050), @(1600, 1200), @(1440, 900), @(1280, 1024))) {
    $code = [SnapshotDisplay]::Set($size[0], $size[1])
    $lines += "Asked for $($size[0]) x $($size[1]): $(if ($code -eq 0) { 'accepted' } else { "refused ($code)" })"
    if ($code -eq 0) { break }
}
Start-Sleep -Seconds 2
$after = [SnapshotDisplay]::Size()
$lines += "Display for the UI snapshots: $after"
$lines | ForEach-Object { Write-Output $_ }
if ($env:GITHUB_STEP_SUMMARY) {
    $text = "### Windows display for the UI snapshots`n`n" + (($lines | ForEach-Object { "- $_" }) -join "`n") + "`n"
    Add-Content -Path $env:GITHUB_STEP_SUMMARY -Value $text -Encoding utf8
}
exit 0
