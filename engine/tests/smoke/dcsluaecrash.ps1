# luae.exe crashes during the headless DCS refresh (2.7.7, a tester's log: 0xC0000005 in about one run in ten, an aircraft
# and DCS's default profiles crashed three times each and the whole command list update failed). Dot-sourced by
# engine_smoke_test.ps1 (Run-Engine, Assert-*, $tempDir, $engineDir). A fake DCS install with the stand-in luae.exe
# (tests\fixtures\fake-luae) that crashes on purpose (FAKE_LUAE_CRASH_*), five aircraft, four runs at once:
# - every crash code is repeated (0xC0000005, 0xC000041D, 0xC0000374), up to five runs per aircraft;
# - the repeats run one at a time (a run crashes while another runs: the refresh still reads everything);
# - the folders a run writes into are made beforehand (DCS's lfs.mkdir started cmd.exe, and luae.exe crashed after it);
# - an aircraft (or the default profiles) that crashes every time keeps its previous list, the refresh succeeds with one
#   warning (KeptPrevious) and does not mark the DB current; nothing read at all still fails;
# - the clean refresh repeats crashed runs the same way.

$lcDir = Join-Path $tempDir "dcsluaecrash"
$lcInstall = Join-Path $lcDir "dcs-install"
$lcSaved = Join-Path $lcDir "saved-games"
$lcRoot = Join-Path $lcDir "joypro"
New-Item -Path (Join-Path $lcInstall "bin"), (Join-Path $lcSaved "Config\Input"), (Join-Path $lcRoot "DB\DCS"), (Join-Path $lcRoot "CleanProfile\DCS"), (Join-Path $lcRoot "KeyboardCleanProfile\DCS") -ItemType Directory -Force | Out-Null

$lcCsc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
Assert-True (Test-Path $lcCsc) "dcsluaecrash: the .NET Framework compiler (csc.exe) is needed for the fake luae.exe: $lcCsc"
$lcLuae = Join-Path $lcInstall "bin\luae.exe"
& $lcCsc /nologo /target:exe ("/out:" + $lcLuae) (Join-Path $engineDir "tests\fixtures\fake-luae\FakeLuae.cs") | Out-Host
Assert-True (($LASTEXITCODE -eq 0) -and (Test-Path $lcLuae)) "dcsluaecrash: building the fake luae.exe failed."
[System.IO.File]::WriteAllText((Join-Path $lcInstall "autoupdate.cfg"), "{`r`n `"version`": `"2.9.99.1`",`r`n `"arch`": `"x86_64`"`r`n}`r`n")

$lcModules = [ordered]@{ "ModA" = @("Alpha-1"); "ModB" = @("Bravo-2", "Bravo-2 Gunner"); "ModC" = @("Charlie-3"); "ModD" = @("Delta-4") }
foreach ($module in $lcModules.Keys) {
    $moduleDir = Join-Path $lcInstall ("Mods\aircraft\" + $module)
    $profiles = @()
    foreach ($unit in $lcModules[$module]) {
        $joystick = Join-Path $moduleDir ("Input\" + $unit + "\joystick")
        New-Item -Path $joystick -ItemType Directory -Force | Out-Null
        Set-Content -Path (Join-Path $joystick "default.lua") -Value "return {}" -Encoding ASCII
        $profiles += "    [`"$unit`"] = current_mod_path .. '/Input/$unit',"
    }
    $entry = "declare_plugin(`"$module`", {`r`n  InputProfiles = {`r`n" + ($profiles -join "`r`n") + "`r`n  },`r`n})`r`n"
    [System.IO.File]::WriteAllText((Join-Path $moduleDir "entry.lua"), $entry)
}
$lcUnits = @("Alpha-1", "Bravo-2", "Bravo-2 Gunner", "Charlie-3", "Delta-4")
$lcIdArgs = @("dcs", "refresh", "id", "--path", $lcSaved, "--install-path", $lcInstall, "--headless-lua", "true", "--launch", "false", "--keep-running", "false", "--ocr", "false", "--confirm", "false")
$lcCleanArgs = @("dcs", "refresh", "clean", "--path", $lcSaved, "--install-path", $lcInstall, "--headless-lua", "true", "--launch", "false", "--keep-running", "false", "--ocr", "false", "--confirm", "false")
$lcVariables = @("FAKE_LUAE_CRASH_CODES", "FAKE_LUAE_CRASH_UNITS", "FAKE_LUAE_CRASH_TIMES", "FAKE_LUAE_STATE", "FAKE_LUAE_CRASH_RATE", "FAKE_LUAE_CRASH_SEED",
    "FAKE_LUAE_CRASH_WHEN_PARALLEL", "FAKE_LUAE_CRASH_ON_MKDIR", "FAKE_LUAE_RUN_LOG", "FAKE_LUAE_DELAY_MS", "JOYPRO_DCS_LUA_WORKERS", "JOYPRO_DCS_LUA_CHUNK", "JOYPRO_DATA_DIR", "JOYPRO_LOG_DIR", "JOYPRO_LOG_LEVEL")
$lcPrevious = @{}
foreach ($variable in $lcVariables) { $lcPrevious[$variable] = [Environment]::GetEnvironmentVariable($variable) }

function Reset-LcCase {
    param([string]$Case)
    foreach ($variable in $lcVariables) { if ($variable -like "FAKE_LUAE_*") { [Environment]::SetEnvironmentVariable($variable, $null) } }
    $env:JOYPRO_DCS_LUA_WORKERS = "4"
    $env:JOYPRO_DCS_LUA_CHUNK = "1"
    $env:FAKE_LUAE_DELAY_MS = "20"
    $env:JOYPRO_DATA_DIR = Join-Path $lcDir ("data-" + $Case)
    $env:JOYPRO_LOG_DIR = Join-Path $lcDir ("logs-" + $Case)
    $env:JOYPRO_LOG_LEVEL = "Debug"
    $env:FAKE_LUAE_RUN_LOG = Join-Path $lcDir ("runs-" + $Case + ".txt")
    $env:FAKE_LUAE_STATE = Join-Path $lcDir ("state-" + $Case)
    Remove-Item -Path $env:FAKE_LUAE_RUN_LOG -Force -ErrorAction SilentlyContinue
}

# The runs the fake luae.exe logged: Mode, Units (DEFAULTS = DCS's default profiles), Code, Others (runs at once besides it).
function Get-LcRuns {
    $runs = @()
    if (Test-Path $env:FAKE_LUAE_RUN_LOG) {
        foreach ($line in (Get-Content -Path $env:FAKE_LUAE_RUN_LOG)) {
            $parts = $line -split '\|'
            if ($parts.Count -ge 4) { $runs += [PSCustomObject]@{ Mode = $parts[0]; Units = @($parts[1] -split ',' | Where-Object { $_ }); Code = [int64]$parts[2]; Others = [int]$parts[3] } }
        }
    }
    return ,$runs
}

function Get-LcJson {
    param([string]$Text)
    $start = $Text.IndexOf("{")
    $end = $Text.LastIndexOf("}")
    Assert-True (($start -ge 0) -and ($end -gt $start)) ("dcsluaecrash: no JSON in the output: " + $Text)
    return $Text.Substring($start, $end - $start + 1) | ConvertFrom-Json
}

function Get-LcLog {
    $text = ""
    if (Test-Path $env:JOYPRO_LOG_DIR) {
        foreach ($file in (Get-ChildItem -Path $env:JOYPRO_LOG_DIR -Recurse -File -Filter "*.log")) { $text += [System.IO.File]::ReadAllText($file.FullName) }
    }
    return $text
}

$lcLists = $null
Push-Location $lcRoot
try {
    # ---- A. Every crash code is repeated: each aircraft's first three runs crash (0xC0000005, 0xC000041D, 0xC0000374) ----
    Reset-LcCase "codes"
    $env:FAKE_LUAE_CRASH_TIMES = "3"
    $env:FAKE_LUAE_CRASH_CODES = "C0000005,C000041D,C0000374"
    $lcLists = Join-Path $env:JOYPRO_DATA_DIR "GameData\DB\DCS"
    $lcA = Run-Engine $lcIdArgs
    Assert-True ($lcA.ExitCode -eq 0) ("dcsluaecrash A: a refresh whose runs crash three times each must still succeed: " + $lcA.Output)
    foreach ($unit in $lcUnits) {
        Assert-True (Test-Path (Join-Path $lcLists ($unit + ".html"))) ("dcsluaecrash A: the command list of " + $unit + " should be written after its crashes.")
    }
    $lcARuns = Get-LcRuns
    foreach ($code in @(-1073741819, -1073740771, -1073740940)) {
        Assert-True (@($lcARuns | Where-Object { $_.Code -eq $code }).Count -ge 1) ("dcsluaecrash A: the crash code " + $code + " should have been repeated: " + ($lcARuns | Out-String))
    }
    foreach ($unit in $lcUnits) {
        $mine = @($lcARuns | Where-Object { $_.Units -contains $unit })
        Assert-True ($mine.Count -eq 4) ("dcsluaecrash A: " + $unit + " should run four times (three crashes, then it works), not " + $mine.Count + ".")
    }
    # The repeats of the crashed runs come one at a time.
    $lcARepeats = @($lcARuns | Select-Object -Skip 6)
    Assert-True (@($lcARepeats | Where-Object { $_.Code -eq 0 -and $_.Others -gt 0 }).Count -eq 0) ("dcsluaecrash A: the repeated runs must run one at a time: " + ($lcARuns | Out-String))
    $lcAJson = Get-LcJson $lcA.Output
    Assert-True (@($lcAJson.KeptPrevious).Count -eq 0) ("dcsluaecrash A: nothing should keep its previous list: " + $lcA.Output)
    $lcALog = Get-LcLog
    Assert-Match $lcALog "luae\.exe ID run '[^']+' \(1 aircraft, attempt 2, 1 at once, -?\d+ MB free\) took \d+ ms, exit code -1073740771 = crash 0xC000041D" ("dcsluaecrash A: the log should name the attempt, the runs at once, the free memory and the crash code: " + $lcALog)
    Assert-Match $lcALog "attempt 1, 4 at once" "dcsluaecrash A: the first runs should log the four runs at once."

    # ---- B. A run crashes while another runs (a PC under pressure): the repeats run one at a time and all are read ----
    Reset-LcCase "parallel"
    $env:FAKE_LUAE_CRASH_WHEN_PARALLEL = "1"
    $lcLists = Join-Path $env:JOYPRO_DATA_DIR "GameData\DB\DCS"
    $lcB = Run-Engine $lcIdArgs
    Assert-True ($lcB.ExitCode -eq 0) ("dcsluaecrash B: runs that crash only side by side must be read one after the other: " + $lcB.Output)
    foreach ($unit in $lcUnits) {
        Assert-True (Test-Path (Join-Path $lcLists ($unit + ".html"))) ("dcsluaecrash B: the command list of " + $unit + " should be written by the serial repeat.")
    }
    $lcBRuns = Get-LcRuns
    Assert-True (@($lcBRuns | Where-Object { $_.Code -ne 0 }).Count -ge 2) ("dcsluaecrash B: the runs side by side should have crashed: " + ($lcBRuns | Out-String))
    Assert-True (@($lcBRuns | Where-Object { $_.Code -eq 0 -and $_.Others -gt 0 }).Count -eq 0) ("dcsluaecrash B: no run may work while another runs: " + ($lcBRuns | Out-String))
    Assert-True (@((Get-LcJson $lcB.Output).KeptPrevious).Count -eq 0) ("dcsluaecrash B: nothing should keep its previous list: " + $lcB.Output)

    # ---- C. The folders a run writes into are made beforehand: a run that has to make one crashes (as DCS's lfs.mkdir
    #      with cmd.exe did), so no run may crash ----
    Reset-LcCase "mkdir"
    $env:FAKE_LUAE_CRASH_ON_MKDIR = "1"
    $lcC = Run-Engine $lcIdArgs
    Assert-True ($lcC.ExitCode -eq 0) ("dcsluaecrash C: the ID refresh with made folders failed: " + $lcC.Output)
    $lcCRuns = Get-LcRuns
    Assert-True (@($lcCRuns | Where-Object { $_.Code -ne 0 }).Count -eq 0) ("dcsluaecrash C: the ID runs must find their folders made (no cmd.exe, no crash): " + ($lcCRuns | Out-String))
    $lcCClean = Run-Engine $lcCleanArgs
    Assert-True ($lcCClean.ExitCode -eq 0) ("dcsluaecrash C: the clean refresh with made folders failed: " + $lcCClean.Output)
    Assert-True (@((Get-LcRuns) | Where-Object { $_.Code -ne 0 }).Count -eq 0) ("dcsluaecrash C: the clean runs must find their folders made: " + ((Get-LcRuns) | Out-String))

    # ---- D. One aircraft crashes every time: the others are read, it keeps its previous list, one warning, exit 0 ----
    Reset-LcCase "partial"
    $lcLists = Join-Path $env:JOYPRO_DATA_DIR "GameData\DB\DCS"
    New-Item -Path $lcLists -ItemType Directory -Force | Out-Null
    $lcPreviousList = "<html><body><table><tr><td>JOY_BTN2</td><td>Bravo-2 previous</td><td>Weapons</td></tr></table></body></html>"
    [System.IO.File]::WriteAllText((Join-Path $lcLists "Bravo-2.html"), $lcPreviousList)
    $env:FAKE_LUAE_CRASH_UNITS = "Bravo-2"
    $env:FAKE_LUAE_CRASH_CODES = "C0000374"
    $lcD = Run-Engine $lcIdArgs
    Assert-True ($lcD.ExitCode -eq 0) ("dcsluaecrash D: one aircraft that cannot be read must not fail the update: " + $lcD.Output)
    foreach ($unit in ($lcUnits | Where-Object { $_ -ne "Bravo-2" })) {
        Assert-True (Test-Path (Join-Path $lcLists ($unit + ".html"))) ("dcsluaecrash D: the command list of " + $unit + " should be written.")
    }
    Assert-True ([System.IO.File]::ReadAllText((Join-Path $lcLists "Bravo-2.html")) -eq $lcPreviousList) "dcsluaecrash D: Bravo-2 must keep its previous command list."
    $lcDJson = Get-LcJson $lcD.Output
    Assert-SetEquivalent @($lcDJson.KeptPrevious) @("Bravo-2") "dcsluaecrash D: KeptPrevious should name the aircraft that kept its list."
    Assert-True (@($lcDJson.Errors).Count -eq 0) ("dcsluaecrash D: a partial update has no errors: " + $lcD.Output)
    Assert-True (@($lcDJson.Warnings | Where-Object { $_ -like "1 aircraft keeps its previous DCS data, the next update tries again: Bravo-2." }).Count -eq 1) ("dcsluaecrash D: one short warning should name it: " + $lcD.Output)
    Assert-True (@((Get-LcRuns) | Where-Object { $_.Units -contains "Bravo-2" }).Count -eq 5) ("dcsluaecrash D: a crashing aircraft gets five runs: " + ((Get-LcRuns) | Out-String))
    # The DB is not marked current (DbUpdateCheck's stamp), so the next update tries Bravo-2 again.
    Assert-True (-not (Test-Path (Join-Path $lcLists "source-version.txt"))) "dcsluaecrash D: a partial update must not mark the DB current."
    $lcDText = Run-Engine ($lcIdArgs + @("--text"))
    Assert-True ($lcDText.ExitCode -eq 0) ("dcsluaecrash D: the text output of a partial update failed: " + $lcDText.Output)
    Assert-Match $lcDText.Output "Kept Previous: Bravo-2" "dcsluaecrash D: the text output should name the aircraft that kept its list."

    # ---- E. DCS's default profiles crash every time: the aircraft are read, the default profiles keep theirs ----
    Reset-LcCase "defaults"
    $env:FAKE_LUAE_CRASH_UNITS = "DEFAULTS"
    $lcLists = Join-Path $env:JOYPRO_DATA_DIR "GameData\DB\DCS"
    $lcE = Run-Engine $lcIdArgs
    Assert-True ($lcE.ExitCode -eq 0) ("dcsluaecrash E: the default profiles that cannot be read must not fail the update: " + $lcE.Output)
    foreach ($unit in $lcUnits) {
        Assert-True (Test-Path (Join-Path $lcLists ($unit + ".html"))) ("dcsluaecrash E: the command list of " + $unit + " should be written.")
    }
    Assert-SetEquivalent @((Get-LcJson $lcE.Output).KeptPrevious) @("DCS default profiles") "dcsluaecrash E: KeptPrevious should name DCS's default profiles."
    Assert-True (@((Get-LcRuns) | Where-Object { $_.Units -contains "DEFAULTS" }).Count -eq 5) ("dcsluaecrash E: the default profiles get five runs: " + ((Get-LcRuns) | Out-String))

    # ---- F. Nothing can be read: the update fails as before ----
    Reset-LcCase "all"
    $env:FAKE_LUAE_CRASH_UNITS = ($lcUnits -join "|")
    $lcF = Run-Engine $lcIdArgs
    Assert-True ($lcF.ExitCode -ne 0) ("dcsluaecrash F: a refresh that read no aircraft must fail: " + $lcF.Output)
    Assert-Match $lcF.Output "0xC0000005 \(access violation\)" ("dcsluaecrash F: the error should name the crash: " + $lcF.Output)

    # ---- G. Random crashes (30 % of the runs, three codes): the update always succeeds, every aircraft is read or kept ----
    Reset-LcCase "random"
    $env:FAKE_LUAE_CRASH_RATE = "0.3"
    $env:FAKE_LUAE_CRASH_SEED = [string](Get-Random -Minimum 1 -Maximum 100000)
    $env:FAKE_LUAE_CRASH_CODES = "C0000005,C000041D,C0000374"
    Write-Host ("dcsluaecrash G: seed " + $env:FAKE_LUAE_CRASH_SEED)
    $lcLists = Join-Path $env:JOYPRO_DATA_DIR "GameData\DB\DCS"
    $lcG = Run-Engine $lcIdArgs
    Assert-True ($lcG.ExitCode -eq 0) ("dcsluaecrash G: random crashes must not fail the update (seed " + $env:FAKE_LUAE_CRASH_SEED + "): " + $lcG.Output)
    $lcGKept = @((Get-LcJson $lcG.Output).KeptPrevious)
    foreach ($unit in $lcUnits) {
        Assert-True ((Test-Path (Join-Path $lcLists ($unit + ".html"))) -or ($lcGKept -contains $unit)) ("dcsluaecrash G: " + $unit + " should be read or kept (seed " + $env:FAKE_LUAE_CRASH_SEED + ").")
    }

    # ---- H. The clean refresh repeats crashed runs too (three crashes per aircraft, then it works) ----
    Reset-LcCase "clean"
    $env:FAKE_LUAE_CRASH_TIMES = "3"
    $lcH = Run-Engine $lcCleanArgs
    Assert-True ($lcH.ExitCode -eq 0) ("dcsluaecrash H: a clean refresh whose runs crash three times must succeed: " + $lcH.Output)
    $lcClean = Join-Path $env:JOYPRO_DATA_DIR "GameData\CleanProfile\DCS"
    foreach ($unit in $lcUnits) {
        Assert-True (Test-Path (Join-Path $lcClean ($unit + ".cf"))) ("dcsluaecrash H: the clean profile of " + $unit + " should be written after its crashes.")
    }
    Assert-NotMatch $lcH.Output "skipped" ("dcsluaecrash H: repeated runs that work skip nothing: " + $lcH.Output)
    Assert-True (@((Get-Process -Name "luae" -ErrorAction SilentlyContinue) | Where-Object { $_.Path -eq $lcLuae }).Count -eq 0) "dcsluaecrash: no luae.exe of the test may be left running."
}
finally {
    Pop-Location
    foreach ($variable in $lcVariables) { [Environment]::SetEnvironmentVariable($variable, $lcPrevious[$variable]) }
}
