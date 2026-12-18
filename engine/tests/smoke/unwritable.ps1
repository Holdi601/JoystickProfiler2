# Every place the engine writes, with folders Windows refuses (dot-sourced by engine_smoke_test.ps1; Run-Engine, Assert-*,
# $tempDir, $engineDir). Real deny rules (icacls, write/append/create denied for this user) on temp folders, never a real
# folder. Two runs walk the user's steps:
#   Documents refused: a new profile and a save there, the DCS export into a refused Saved Games\DCS, the layout pictures,
#                      the kneeboard (DCS folder and a folder of choice), the cockpit PDF, logs in a refused folder.
#   data refused:      JoyPro's data folder (JOYPRO_DATA_DIR) refused: the same steps with writable target folders.
# Each step either works or ends with the plain sentence and the "[engine-write-blocked]" line the app answers with its
# folder question: never a raw Windows message, a stack trace or a crash report.
$uwRoot = Join-Path $tempDir "unwritable"
$uwMe = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
$uwPrevious = @{ Data = $env:JOYPRO_DATA_DIR; Log = $env:JOYPRO_LOG_DIR; Caller = $env:JOYPRO_CALLER }
$uwLocked = New-Object System.Collections.Generic.List[string]
$uwSteps = New-Object System.Collections.Generic.List[string]

function Lock-UwFolder([string]$Folder) {
    New-Item -ItemType Directory -Force -Path $Folder | Out-Null
    icacls $Folder /deny "${uwMe}:(OI)(CI)(W,AD,WD)" | Out-Null
    $uwLocked.Add($Folder)
}

# The step worked, or failed the friendly way.
function Assert-UwFriendly($Result, [string]$Step, [bool]$MustFail = $false) {
    $text = $Result.Output
    Assert-True ($text -notmatch "Crash report" -and $text -notmatch "(?m)^\s+at [A-Za-z]" -and $text -notmatch "Unhandled exception") ("unwritable / " + $Step + ": crash or stack trace: " + $text)
    Assert-True ($text -notmatch "Access to the path .* is denied" -and $text -notmatch "Could not find (a part of the path|file)") ("unwritable / " + $Step + ": raw Windows message instead of the plain sentence: " + $text)
    if ($MustFail) { Assert-True ($Result.ExitCode -ne 0) ("unwritable / " + $Step + ": should have failed: " + $text) }
    if ($Result.ExitCode -ne 0) {
        Assert-Match $text "\[engine-write-blocked\] (access-denied|blocked) " ("unwritable / " + $Step + ": no [engine-write-blocked] line: " + $text)
        Assert-Match $text "(no write permission|Pick another folder)" ("unwritable / " + $Step + ": no plain sentence: " + $text)
        $uwSteps.Add($Step + ": refused, plain message")
    }
    else { $uwSteps.Add($Step + ": worked") }
}

try {
    $env:JOYPRO_CALLER = "gui"
    $uwDevice = "UW Stick {7A7A7A7A-0000-1111-2222-444444444444}"
    $uwFixture = Join-Path $uwRoot "fixture"
    New-Item -ItemType Directory -Force -Path $uwFixture | Out-Null
    $env:JOYPRO_DATA_DIR = Join-Path $uwRoot "data-ok"
    $uwProfile = Join-Path $uwFixture "walk.pr0file"
    $uwAdd = Run-Engine @("--profile", $uwProfile, "relations", "add", "UW TMS Up", "--button", "--node", "DCS:d3010pnilu3010cd16vd1vpnilvu0:F-16C_50", "--device", $uwDevice, "--input", "JOY_BTN1", "--text")
    Assert-True ($uwAdd.ExitCode -eq 0) ("unwritable fixture: relations add failed: " + $uwAdd.Output)
    $uwLayout = Join-Path $uwFixture "stick.callouts.json"
    $uwSheet = Run-Engine @("layout", "callouts", "--model", "vkb-gunfighter-mcg-pro", "--device", $uwDevice, "--save", $uwLayout, "--text")
    Assert-True (Test-Path $uwLayout) ("unwritable fixture: the stick's sheet was not saved: " + $uwSheet.Output)

    # --- Documents refused ---------------------------------------------------------------------------------------------
    $docs = Join-Path $uwRoot "Documents"
    $docsProfile = Join-Path $docs "JoyPro2\profiles\saved.pr0file"
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $docsProfile) | Out-Null
    Copy-Item $uwProfile $docsProfile
    $saved = Join-Path $docs "Saved Games\DCS"
    New-Item -ItemType Directory -Force -Path (Join-Path $saved "Config\Input") | Out-Null
    Lock-UwFolder $docs
    $env:JOYPRO_DATA_DIR = Join-Path $uwRoot "data-docs"
    $env:JOYPRO_LOG_DIR = Join-Path $docs "logs"

    Assert-UwFriendly (Run-Engine @("profile", "new", (Join-Path $docs "JoyPro2\profiles\new.pr0file"))) "Documents: new profile" $true
    Assert-UwFriendly (Run-Engine @("--profile", $docsProfile, "relations", "add", "UW Save", "--button", "--node", "DCS:d3011pnilu3011cd16vd1vpnilvu0:F-16C_50", "--text")) "Documents: save" $true
    Assert-UwFriendly (Run-Engine @("--profile", $uwProfile, "--remap-missing-devices", "false", "dcs", "export", "--path", $saved, "--mode", "add", "--text")) "Documents: DCS export" $true
    Assert-UwFriendly (Run-Engine @("--profile", $uwProfile, "layout", "render", "--path", (Join-Path $docs "JoyPro2\Layouts"), "--device", $uwDevice, "--layout-map", ($uwDevice + "=" + $uwLayout), "--include-planes", "false", "--print-width", "0", "--text")) "Documents: layout pictures" $true
    Assert-UwFriendly (Run-Engine @("--profile", $uwProfile, "layout", "kneeboard", "--saved-games", $saved, "--device", $uwDevice, "--layout-map", ($uwDevice + "=" + $uwLayout), "--text")) "Documents: kneeboard (DCS)" $true
    Assert-UwFriendly (Run-Engine @("--profile", $uwProfile, "layout", "kneeboard", "--target", "folder", "--folder", (Join-Path $docs "Kneeboard"), "--game", "DCS", "--device", $uwDevice, "--layout-map", ($uwDevice + "=" + $uwLayout), "--text")) "Documents: kneeboard (folder)" $true
    if ($script:HasDevGameData) {
        Assert-UwFriendly (Run-Engine @("cockpits", "render", "a-10", "a-10c-ii", "--pdf", (Join-Path $docs "JoyPro2\Cockpits\a10.pdf"), "--scale", "0.5", "--text")) "Documents: cockpit PDF" $true
    }
    # Logs in a refused folder: the command works, logging is best effort.
    $uwLogged = Run-Engine @("--profile", $uwProfile, "profile", "summary")
    Assert-UwFriendly $uwLogged "Documents: logs refused"
    Assert-True ($uwLogged.ExitCode -eq 0) ("unwritable / logs refused: the command must still work: " + $uwLogged.Output)
    Assert-True (@(Get-ChildItem -Recurse -ErrorAction SilentlyContinue -Path $env:JOYPRO_DATA_DIR -Filter "engine-*.txt").Count -eq 0) "unwritable / Documents: a refused write left a crash report"

    # --- Documents refused the way Controlled folder access does it ---------------------------------------------------
    # Windows then says "Could not find file" for the create (a deny rule says "access denied"): the sandbox's
    # JOYPRO_TEST_REFUSE_NOT_FOUND makes the engine's streams below that folder fail like that. Up to 2.7.15 a profile
    # save and the support zip ended in a crash report there.
    $cfa = Join-Path $uwRoot "Documents-cfa"
    $cfaProfile = Join-Path $cfa "JoyPro2\profiles\saved.pr0file"
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $cfaProfile) | Out-Null
    Copy-Item $uwProfile $cfaProfile
    $env:JOYPRO_DATA_DIR = Join-Path $uwRoot "data-cfa"
    $env:JOYPRO_LOG_DIR = $null
    $env:JOYPRO_TEST_REFUSE_NOT_FOUND = $cfa
    try {
        $cfaNew = Run-Engine @("profile", "new", (Join-Path $cfa "JoyPro2\profiles\new.pr0file"))
        Assert-UwFriendly $cfaNew "Controlled folder access: new profile" $true
        Assert-Match $cfaNew.Output "\[engine-write-blocked\] blocked " ("unwritable / Controlled folder access: new profile should say [engine-write-blocked] blocked: " + $cfaNew.Output)
        Assert-UwFriendly (Run-Engine @("--profile", $cfaProfile, "relations", "add", "UW Save", "--button", "--node", "DCS:d3011pnilu3011cd16vd1vpnilvu0:F-16C_50", "--text")) "Controlled folder access: save" $true
        Assert-UwFriendly (Run-Engine @("--profile", $cfaProfile, "--out", (Join-Path $cfa "JoyPro2\Problem Reports\report.zip"), "support", "bundle", "--text")) "Controlled folder access: support zip" $true
        Assert-True (@(Get-ChildItem -Recurse -ErrorAction SilentlyContinue -Path $env:JOYPRO_DATA_DIR -Filter "engine-*.txt").Count -eq 0) "unwritable / Controlled folder access: a refused write left a crash report"
        # The app asks the engine before it suggests a folder: refused there, fine in the data folder.
        $cfaOk = Join-Path $uwRoot "probe-ok"
        $cfaProbe = Run-Engine @("folders", "probe", (Join-Path $cfa "JoyPro2\profiles"), $cfaOk, "--text")
        Assert-True ($cfaProbe.ExitCode -eq 1) ("unwritable / folders probe: one refused folder should give exit code 1: " + $cfaProbe.Output)
        Assert-Match $cfaProbe.Output "(?m)^blocked .*Documents-cfa" ("unwritable / folders probe: the refused folder should say blocked: " + $cfaProbe.Output)
        Assert-Match $cfaProbe.Output ("(?m)^ok " + [regex]::Escape($cfaOk)) ("unwritable / folders probe: the free folder should say ok: " + $cfaProbe.Output)
        Assert-True (Test-Path $cfaOk) "unwritable / folders probe: a missing folder should be made"
        Assert-True (@(Get-ChildItem -Force -Path $cfaOk).Count -eq 0) "unwritable / folders probe: the check file should be gone"
    }
    finally { $env:JOYPRO_TEST_REFUSE_NOT_FOUND = $null }

    # --- data folder refused --------------------------------------------------------------------------------------------
    $data = Join-Path $uwRoot "data-locked"
    New-Item -ItemType Directory -Force -Path $data | Out-Null
    Lock-UwFolder $data
    $env:JOYPRO_DATA_DIR = $data
    $env:JOYPRO_LOG_DIR = $null
    $okOut = Join-Path $uwRoot "out-ok"
    New-Item -ItemType Directory -Force -Path (Join-Path $okOut "Saved Games\DCS\Config\Input") | Out-Null
    $okProfile = Join-Path $okOut "walk.pr0file"
    Copy-Item $uwProfile $okProfile
    Assert-UwFriendly (Run-Engine @("profile", "new", (Join-Path $okOut "new.pr0file"))) "data: new profile"
    Assert-UwFriendly (Run-Engine @("--profile", $okProfile, "relations", "add", "UW Save", "--button", "--node", "DCS:d3011pnilu3011cd16vd1vpnilvu0:F-16C_50", "--text")) "data: save"
    $okSummary = Run-Engine @("--profile", $okProfile, "profile", "summary")
    Assert-Match $okSummary.Output "relations=2" ("unwritable / data: the profile was not saved while the data folder was refused: " + $okSummary.Output)
    Assert-UwFriendly (Run-Engine @("--profile", $okProfile, "--remap-missing-devices", "false", "dcs", "export", "--path", (Join-Path $okOut "Saved Games\DCS"), "--mode", "add", "--text")) "data: DCS export"
    Assert-UwFriendly (Run-Engine @("--profile", $okProfile, "layout", "render", "--path", (Join-Path $okOut "Layouts"), "--device", $uwDevice, "--layout-map", ($uwDevice + "=" + $uwLayout), "--include-planes", "false", "--print-width", "0", "--text")) "data: layout pictures"
    Assert-UwFriendly (Run-Engine @("--profile", $okProfile, "layout", "kneeboard", "--saved-games", (Join-Path $okOut "Saved Games\DCS"), "--device", $uwDevice, "--layout-map", ($uwDevice + "=" + $uwLayout), "--text")) "data: kneeboard"
    Assert-UwFriendly (Run-Engine @("games", "installs")) "data: game detection"
    Assert-UwFriendly (Run-Engine @("games", "install", "set", "DCS", $okOut)) "data: Settings > Games folder" $true
    Write-Host ("Unwritable walk: " + ($uwSteps -join "; "))
}
finally {
    foreach ($folder in $uwLocked) { icacls $folder /remove:d $uwMe 2>$null | Out-Null }
    $env:JOYPRO_DATA_DIR = $uwPrevious.Data
    $env:JOYPRO_LOG_DIR = $uwPrevious.Log
    $env:JOYPRO_CALLER = $uwPrevious.Caller
}
