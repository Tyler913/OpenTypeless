param($Exe, $Out)
New-Item -ItemType Directory -Force $Out | Out-Null
$gflags = "${env:ProgramFiles(x86)}\Windows Kits\10\Debuggers\x64\gflags.exe"
$cdb = "${env:ProgramFiles(x86)}\Windows Kits\10\Debuggers\x64\cdb.exe"
foreach ($heap in 'off', 'full') {
  foreach ($v in 'none', 'today', 'border', 'border-nc', 'swallow', 'swallow-raw', 'context-menu', 'rest-first', 'extend') {
    $dir = Join-Path $Out $heap; New-Item -ItemType Directory -Force $dir | Out-Null
    if ($heap -eq 'full') { & $gflags /p /enable Probe.exe /full | Out-Null } else { & $gflags /p /disable Probe.exe | Out-Null }
    Remove-Item "$dir\hwnd.txt" -ErrorAction SilentlyContinue
    $p = Start-Process $Exe -ArgumentList $v, $dir -PassThru; $null = $p.Handle
    $until = (Get-Date).AddSeconds(60)
    while (-not (Test-Path "$dir\hwnd.txt") -and -not $p.HasExited -and (Get-Date) -lt $until) { Start-Sleep -Milliseconds 200 }
    $uia = ''
    if (Test-Path "$dir\hwnd.txt") {
      $uia = powershell -NoProfile -Command "Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes; `$e = [Windows.Automation.AutomationElement]::FromHandle([IntPtr][long](Get-Content '$dir\hwnd.txt')); (`$e.FindAll('Subtree', [Windows.Automation.Condition]::TrueCondition) | ForEach-Object { `$_.Current.ControlType.ProgrammaticName + ':' + `$_.Current.Name }) -join '; '" 2>&1
    }
    if (-not $p.WaitForExit(60000)) { $p.Kill(); $code = 'hung' } else { $code = '0x{0:X8}' -f $p.ExitCode }
    $last = (Get-Content "$dir\$v.txt" -Tail 1 -ErrorAction SilentlyContinue)
    Write-Output "== $heap $v : exit $code, last: $last"
    if ($heap -eq 'off') { Get-Content "$dir\$v.txt" -ErrorAction SilentlyContinue; Write-Output "  uia: $uia" }
  }
}
& $gflags /p /disable Probe.exe | Out-Null
exit 0
