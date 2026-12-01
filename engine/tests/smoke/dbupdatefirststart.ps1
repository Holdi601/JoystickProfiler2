# db check-updates on a first start (walkthrough 2026-11-29, docs/onboarding.md "Command lists"). Dot-sourced by
# engine_smoke_test.ps1 (Run-Engine, Assert-*, $tempDir, $engineDir, the test sandbox).
# A fresh data folder took the list JoyPro ships as the baseline of every installed game; the next check then said
# "Falcon BMS was updated since its DB was built (callbacks D2D6..., 4.38.1 -> callbacks D2D6..., 4.38.1)" because the
# installed game had callbacks the shipped list lacks. Now:
#  - the first check already says the list lacks commands of the installed game (state game-updated, reason "list",
#    NewCommands), without build ids in the message, and records no build;
#  - "Keep DB" (--accept) stops asking about these commands; a further check is up to date.
# A fake Falcon BMS install (folder set with games install set) with one callback the shipped list does not have.

$fsPreviousData = $env:JOYPRO_DATA_DIR
$fsData = Join-Path $tempDir "dbupdate-firststart\\data"
$fsBms = Join-Path $tempDir "dbupdate-firststart\\Falcon BMS 4.38"
New-Item -Path (Join-Path $fsBms "User\\Config") -ItemType Directory -Force | Out-Null
New-Item -Path $fsData -ItemType Directory -Force | Out-Null
$fsKey = [System.IO.File]::ReadAllText((Join-Path $engineDir "tests\\fixtures\\bms-json\\Config\\BMS - Full.key"))
# (in a flight chapter: the console chapters are the ones the command list reads)
$fsKey = $fsKey.Replace("SimPickle ", "SimSmokeFirstStartNew -1 0 0x30 2 0 0 1 `"STICK: SMOKE FIRST START NEW CALLBACK`"`r`nSimPickle ")
Assert-True ($fsKey.Contains("SimSmokeFirstStartNew")) "dbupdatefirststart: the fixture key file has no SimPickle line."
[System.IO.File]::WriteAllText((Join-Path $fsBms "User\\Config\\BMS - Full.key"), $fsKey, (New-Object System.Text.UTF8Encoding($false)))

function Get-FsBmsState {
    param([string[]]$Extra = @())
    $check = Run-Engine (@("db", "check-updates") + $Extra)
    Assert-True ($check.ExitCode -eq 0) ("dbupdatefirststart: db check-updates failed: " + $check.Output)
    $start = $check.Output.IndexOf('{')
    $json = $check.Output.Substring($start, $check.Output.LastIndexOf('}') - $start + 1) | ConvertFrom-Json
    return @($json.Games | Where-Object { $_.Game -eq "FalconBMS" })[0]
}

try {
    $env:JOYPRO_DATA_DIR = $fsData
    $fsSet = Run-Engine @("games", "install", "set", "FalconBMS", $fsBms)
    Assert-True ($fsSet.ExitCode -eq 0) ("dbupdatefirststart: games install set FalconBMS failed: " + $fsSet.Output)

    $fsFirst = Get-FsBmsState
    Assert-True ($null -ne $fsFirst -and $fsFirst.Installed) "dbupdatefirststart: the fake Falcon BMS must count as installed."
    Assert-True ($fsFirst.State -eq "game-updated" -and $fsFirst.Reason -eq "list") ("the first check must say the shipped list lacks commands of the installed game: " + ($fsFirst | ConvertTo-Json -Compress))
    Assert-True ($fsFirst.NewCommands -ge 1) ("the first check must count the missing commands: " + ($fsFirst | ConvertTo-Json -Compress))
    Assert-True (-not ($fsFirst.Message -match "was updated|callbacks [0-9A-F]{8}|->")) ("no 'updated' and no build ids when the build did not change: " + $fsFirst.Message)
    Assert-True (-not (Test-Path (Join-Path $fsData "GameData\\DB\\FalconBMS\\source-version.txt"))) "an outdated list must not be recorded as the baseline."

    $fsSecond = Get-FsBmsState
    Assert-True ($fsSecond.State -eq "game-updated" -and $fsSecond.Reason -eq "list") ("the second check must say the same (no 'updated'): " + ($fsSecond | ConvertTo-Json -Compress))

    $fsKept = Get-FsBmsState @("--accept", "FalconBMS")
    Assert-True (@("up-to-date", "baseline-recorded") -contains $fsKept.State) ("Keep DB must mark the list as current: " + ($fsKept | ConvertTo-Json -Compress))
    $fsAfter = Get-FsBmsState
    Assert-True ($fsAfter.State -eq "up-to-date") ("after Keep DB the kept missing commands are not asked about again: " + ($fsAfter | ConvertTo-Json -Compress))
}
finally {
    $env:JOYPRO_DATA_DIR = $fsPreviousData
}
