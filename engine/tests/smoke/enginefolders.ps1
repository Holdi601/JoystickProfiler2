# The engine's own folder and refused writes (engine/CoreMainStructure.cs, engine/JoyProLocations.cs, docs/installs.md
# "When JoyPro cannot write its folders"). Dot-sourced by engine_smoke_test.ps1 (Run-Engine, Assert-*, $tempDir).
# 2.7.6 kept the engine's last-profile files in Documents\JoyPro (JoyPro 1's folder): it read JoyPro 1's last.pr0file as
# "the last profile" when the app gave no profile (the setup wizard then thought DCS's binds were in the new user's
# profile and never asked about them), and a Documents folder Windows protects stopped every save.
#  1. The last-profile files are in <data>\Engine; an engine the app started (JOYPRO_CALLER=gui) without --profile has no
#     profile, the command line still goes on with the last one.
#  2. A folder the engine may not write: a plain message and "[engine-write-blocked]", no crash report.
#  3. The engine's own folder unwritable: the profile is saved all the same.
$efData = Join-Path $tempDir "enginefolders-data"
$efProfile = Join-Path $tempDir "enginefolders\with-relation.pr0file"
$efPrevious = @{ Data = $env:JOYPRO_DATA_DIR; Caller = $env:JOYPRO_CALLER }
$efLocked = Join-Path $tempDir "enginefolders-locked"
$efMe = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
try {
    $env:JOYPRO_DATA_DIR = $efData
    $env:JOYPRO_CALLER = $null
    $efAdd = Run-Engine @("--profile", $efProfile, "relations", "add", "Folder check", "--button", "--node", "DCS:enginefolders:F-16C_50")
    Assert-True ($efAdd.ExitCode -eq 0) "enginefolders: relations add failed: $($efAdd.Output)"
    Assert-True (Test-Path (Join-Path $efData "Engine\engine.meta.json")) "enginefolders: the engine's meta file is not in <data>\Engine."
    Assert-True (-not (Test-Path (Join-Path $efData "engine.meta.json"))) "enginefolders: the engine's meta file is still in the data folder's top."

    $efCli = Run-Engine @("profile", "summary")
    Assert-Match $efCli.Output "relations=1" "enginefolders: the command line without --profile should go on with the last profile."

    $env:JOYPRO_CALLER = "gui"
    $efGui = Run-Engine @("profile", "summary")
    Assert-Match $efGui.Output "relations=0" "enginefolders: an engine the app started without --profile must not load the last profile (2.7.6: JoyPro 1's last.pr0file)."
    $env:JOYPRO_CALLER = $null

    # A folder the engine may not write (a deny rule on a temp folder): a plain message, the marker, no crash report.
    New-Item -ItemType Directory -Force -Path $efLocked | Out-Null
    icacls $efLocked /deny "${efMe}:(OI)(CI)(W,AD,WD)" | Out-Null
    $efBlocked = Run-Engine @("profile", "new", (Join-Path $efLocked "sub\p.pr0file"))
    Assert-True ($efBlocked.ExitCode -ne 0) "enginefolders: a profile in a folder the engine may not write should fail."
    Assert-Match $efBlocked.Output "\[engine-write-blocked\] access-denied " "enginefolders: a refused write should say [engine-write-blocked] access-denied."
    Assert-Match $efBlocked.Output "no write permission" "enginefolders: a refused write should say why in plain words."
    Assert-True ($efBlocked.Output -notmatch "Crash report:" -and $efBlocked.Output -notmatch "at System\.IO\.") "enginefolders: a refused write is not a crash (no stack trace, no crash report): $($efBlocked.Output)"
    icacls $efLocked /remove:d $efMe | Out-Null

    # The engine's own folder may not be written: best effort, the profile is saved all the same.
    $efEngineFolder = Join-Path $efData "Engine"
    icacls $efEngineFolder /deny "${efMe}:(OI)(CI)(W,AD,WD)" | Out-Null
    $efStill = Run-Engine @("--profile", $efProfile, "relations", "add", "Folder check 2", "--button", "--node", "DCS:enginefolders2:F-16C_50")
    icacls $efEngineFolder /remove:d $efMe | Out-Null
    Assert-True ($efStill.ExitCode -eq 0) "enginefolders: an unwritable engine folder must not stop a save: $($efStill.Output)"
    $env:JOYPRO_CALLER = $null
    $efAfter = Run-Engine @("--profile", $efProfile, "profile", "summary")
    Assert-Match $efAfter.Output "relations=2" "enginefolders: the profile was not saved while the engine folder was locked."
}
finally {
    icacls $efLocked /remove:d $efMe 2>$null | Out-Null
    icacls (Join-Path $efData "Engine") /remove:d $efMe 2>$null | Out-Null
    $env:JOYPRO_DATA_DIR = $efPrevious.Data
    $env:JOYPRO_CALLER = $efPrevious.Caller
}
