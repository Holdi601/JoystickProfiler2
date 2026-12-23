# Auto Assign's combination matrix in short (docs/auto-assign.md#combination-matrix) and Lay out with AI
# (docs/layout-with-ai.md) on fake device sets with the shipped device and function catalogs:
# - setup plan + setup check on a small stick + throttle, a pit with a take-off panel and two MFDs, two sticks for space
#   and a small set with a mode switch (phase layers on): every check passes, MFD keys in OSB order, a panel label for
#   its own function, the mode switch makes a phase layer;
# - relations auto-assign --phase-layers on on a profile the plan made;
# - arrange ask / apply / prefs: the phrases, a preview, one history version, the kept preferences used again.
# Dot-sourced by engine_smoke_test.ps1 (Run-Engine, Assert-*, $tempDir, $engineDir). Needs the DCS game list.

$amDir = Join-Path $tempDir "autoassignmatrix"
$amData = Join-Path $amDir "data"
New-Item -Path $amData -ItemType Directory -Force | Out-Null
$amPreviousData = $env:JOYPRO_DATA_DIR
$amPreviousDevices = $env:JOYPRO_FAKE_DEVICES
$env:JOYPRO_DATA_DIR = $amData
$amFixtures = Join-Path $engineDir "tests\fixtures\autoassign-matrix"

try {
    foreach ($amSet in @("stick-throttle", "pit-panels-mfds", "space-dual-sticks", "mode-switch-small")) {
        $env:JOYPRO_FAKE_DEVICES = Join-Path $amFixtures ($amSet + ".tsv")
        $amPlanFile = Join-Path $amDir ($amSet + ".json")
        $amArgs = @("setup", "plan", "--games", "DCS,StarCitizen", "--priorities", "F-16C_50>FA-18C_hornet|A-10C II>AH-64D_BLK_II_PLT|UH-1H>StarCitizen", "--modifiers", "1", "--prefer-fewer", "--realism", "0.3", "--out-plan", $amPlanFile, "--text")
        if ($amSet -eq "mode-switch-small") { $amArgs += @("--phase-layers", "on") }
        # The space set's gear / flaps case below needs an aircraft that wastes buttons. Which one does depends on the whole
        # fleet: with the F-104G in it the planner takes one shift button less and none does. So this set plans without it.
        $amLists = Join-Path $amData "GameData\DB\DCS"
        if ($amSet -eq "space-dual-sticks") {
            New-Item -Path $amLists -ItemType Directory -Force | Out-Null
            Copy-Item (Join-Path (Split-Path -Parent $script:EngineExe) "DB\DCS\*") $amLists -Force
            Remove-Item (Join-Path $amLists "F-104G.html") -Force
        }
        elseif (Test-Path $amLists) { Remove-Item $amLists -Recurse -Force }
        $amPlan = Run-Engine $amArgs
        Assert-True ($amPlan.ExitCode -eq 0) ("setup plan failed for " + $amSet + ": " + $amPlan.Output)
        $amCheck = Run-Engine @("setup", "check", "--plan", $amPlanFile, "--text")
        Assert-True ($amCheck.ExitCode -eq 0) ("setup check failed for " + $amSet + ": " + $amCheck.Output)
        Assert-Match $amCheck.Output "(?m)^Checks: all passed" ("a plan of " + $amSet + " broke a rule: " + $amCheck.Output)
        if ($amSet -eq "stick-throttle") {
            # A plan that breaks a rule (two functions of the same aircraft on one button): setup check ends with 1.
            $amJson = Get-Content -Path $amPlanFile -Raw | ConvertFrom-Json
            $amButtons = @($amJson.Relations | Where-Object { -not $_.IsAxis -and $_.Input -match '^JOY_BTN\d+$' -and [string]::IsNullOrEmpty($_.Modifier) -and [string]::IsNullOrEmpty($_.Phase) })
            Assert-True ($amButtons.Count -ge 2) "the stick-throttle plan has fewer than two plain button binds."
            $amButtons[1].Input = $amButtons[0].Input
            $amButtons[1].Device = $amButtons[0].Device
            $amBadPlan = Join-Path $amDir "stick-throttle-conflict.json"
            [System.IO.File]::WriteAllText($amBadPlan, ($amJson | ConvertTo-Json -Depth 30))
            $amBadCheck = Run-Engine @("setup", "check", "--plan", $amBadPlan, "--text")
            Assert-True ($amBadCheck.ExitCode -eq 1) ("setup check must end with exit code 1 when a rule fails. Output: " + $amBadCheck.Output)
            Assert-NotMatch $amBadCheck.Output "(?m)^Checks: all passed" ("the plan with two functions on one button passed: " + $amBadCheck.Output)
        }
        if ($amSet -eq "space-dual-sticks") {
            # (2.7.8) Aircraft outside the list got the gear / flaps on one input there, and the freed buttons went to more
            # important functions - never one half of a pair (rudder trim left without right, gunsight range - without +).
            $amSpace = Get-Content -Path $amPlanFile -Raw | ConvertFrom-Json
            $amBare = { param($n) ($n -replace '\s*\[[^\]]*\]$', '' -replace '\s*\(\d+\)$', '').Trim() }
            $amSwap = @{ "left" = "right"; "right" = "left"; "up" = "down"; "down" = "up"; "+" = "-"; "-" = "+"; "increase" = "decrease"; "decrease" = "increase"; "on" = "off"; "off" = "on" }
            $amLocal = @($amSpace.Relations | Where-Object { $_.Device -and $_.Reason -match "on one input; " })
            Assert-True ($amLocal.Count -gt 0) "the space set made no gear / flaps toggle for the aircraft that wasted buttons."
            foreach ($amRel in $amLocal) {
                $amWords = @((& $amBare $amRel.Name) -split ' ')
                for ($amI = 0; $amI -lt $amWords.Count; $amI++) {
                    if (-not $amSwap.ContainsKey($amWords[$amI].ToLowerInvariant())) { continue }
                    $amOther = @($amWords); $amOther[$amI] = $amSwap[$amWords[$amI].ToLowerInvariant()]; $amOther = $amOther -join ' '
                    foreach ($amPlane in @($amRel.Aircraft)) {
                        $amKnown = @($amSpace.Relations | Where-Object { (& $amBare $_.Name) -eq $amOther -and @($_.Aircraft) -contains $amPlane })
                        if ($amKnown.Count -eq 0) { continue }
                        Assert-True (@($amKnown | Where-Object { $_.Device }).Count -gt 0) ("half a pair for " + $amPlane + ": " + $amRel.Name + " without " + $amOther)
                    }
                }
            }
        }
        if ($amSet -eq "pit-panels-mfds") {
            Assert-Match $amPlan.Output "JOY_BTN\d+ \(mfd\.left\.osb\.T1\) => Left display button T1" "the left MFD's T1 key did not get the left MFD's T1 function."
            Assert-Match $amPlan.Output "`"LDG GEAR UP`"\) => Landing gear up" "gear up did not follow the take-off panel's label."
            Assert-NotMatch $amPlan.Output "\(mfd\.(left|right)\.osb\.[TBLR]\d+\) => (?!MFD__|(Left|Right) display button )" "an MFD key got a function that is no MFD function."
        }
        if ($amSet -eq "mode-switch-small") {
            Assert-Match $amPlan.Output "phase layer\(s\) on a mode switch" "--phase-layers on made no phase layer on the Bravo's toggle switch (the X56's toggles spring back)."
            Assert-Match $amPlan.Output "\[phase layer: Air to (air|ground)\]" "the plan does not name the phase of its layer."
        }
    }

    # The user's own binds kept (engine\tests\fixtures\dcs-own-binds: the F-16's "TRIM NOSE UP" on hat up, the gun on the
    # trigger's first detent): the trim set is built the same way round around it (nose down on hat down, for every aircraft)
    # and the plan's nose up of the other aircraft joins the kept relation - no second relation of one function on one input.
    $env:JOYPRO_FAKE_DEVICES = Join-Path $amFixtures "stick-throttle-pedals.tsv"
    $amOwnProfile = Join-Path $amDir "own-binds.pr0file"
    $amOwnImport = Run-Engine @("--profile", $amOwnProfile, "dcs", "import", (Join-Path $engineDir "tests\fixtures\dcs-own-binds"), "--text")
    Assert-True ($amOwnImport.ExitCode -eq 0) ("dcs import of the own-binds fixture failed: " + $amOwnImport.Output)
    $amOwnPlanFile = Join-Path $amDir "own-binds-plan.json"
    $amOwnPlan = Run-Engine @("--profile", $amOwnProfile, "setup", "plan", "--games", "DCS", "--priorities", "F-16C_50>FA-18C_hornet>Mi-24P_pilot", "--modifiers", "0", "--prefer-fewer", "--realism", "0.5", "--out-plan", $amOwnPlanFile, "--text")
    Assert-True ($amOwnPlan.ExitCode -eq 0) ("setup plan with kept own binds failed: " + $amOwnPlan.Output)
    $amOwnCheck = Run-Engine @("setup", "check", "--plan", $amOwnPlanFile, "--text")
    Assert-Match $amOwnCheck.Output "(?m)^Checks: all passed" ("the plan around the user's own binds broke a rule: " + $amOwnCheck.Output)
    $amOwnJson = Get-Content -Path $amOwnPlanFile -Raw | ConvertFrom-Json
    $amNoseDown = @($amOwnJson.Relations | Where-Object { $_.Function -eq "trim_nosedown" -and $_.Control -eq "stick.hat.trim.down" -and @($_.Aircraft) -contains "F-16C_50" })
    Assert-True ($amNoseDown.Count -eq 1) "with the user's own nose up kept on hat up, the F-16's trim nose down must go on hat down."
    Assert-True (@($amOwnJson.Relations | Where-Object { $_.Function -eq "trimnoseup" -and $_.Control -eq "stick.hat.trim.down" }).Count -eq 0) "trim nose up must not stand on hat down next to the user's own nose up on hat up."
    foreach ($amSame in @($amOwnJson.Relations | Where-Object { $_.Device -and $_.Input -and $_.Function } | Group-Object { $_.Device + "|" + $_.Input + "|" + $_.Modifier + "|" + $_.Function } | Where-Object { $_.Count -gt 1 })) {
        Assert-True (@($amSame.Group | Where-Object { $_.Kept }).Count -eq 0 -or @($amSame.Group | Where-Object { -not $_.Kept }).Count -eq 0) ("a kept relation and a new one share one function on one input: " + (($amSame.Group | ForEach-Object { $_.Name }) -join ", "))
    }

    # Auto Assign with phase layers on a profile the plan made.
    $env:JOYPRO_FAKE_DEVICES = Join-Path $amFixtures "mode-switch-small.tsv"
    $amProfile = Join-Path $amDir "mode-switch.pr0file"
    $amApply = Run-Engine @("--profile", $amProfile, "setup", "apply", "--plan", (Join-Path $amDir "mode-switch-small.json"), "--text")
    Assert-True ($amApply.ExitCode -eq 0) ("setup apply failed: " + $amApply.Output)
    $amAuto = Run-Engine @("--profile", $amProfile, "relations", "auto-assign", "--overwrite", "--no-style", "--phase-layers", "on", "--dry-run", "--text")
    Assert-True ($amAuto.ExitCode -eq 0) ("relations auto-assign --phase-layers on failed: " + $amAuto.Output)
    Assert-Match $amAuto.Output "JoyPro Mode A2(A|G) = Bravo Throttle Quadrant" "Auto Assign made no phase layer on the throttle's mode switch."
    $amBadPhase = Run-Engine @("--profile", $amProfile, "relations", "auto-assign", "--phase-layers", "sometimes", "--dry-run")
    Assert-True ($amBadPhase.ExitCode -ne 0) "relations auto-assign accepted --phase-layers sometimes."

    # Auto Assign with a game controller as the only flying device (docs/gamepad-layout.md): the bumpers are the shifts
    # and the controller table holds (gun on Menu, throttle on A / B, the TDC on LB + right stick); --pad-layout classic
    # keeps the earlier result, a wrong value is refused.
    $amNoDevices = Join-Path $amDir "no-devices.tsv"
    [System.IO.File]::WriteAllText($amNoDevices, "# JoyPro device`tVID`tPID`tHID product string`taxes`tbuttons`thats`r`n", (New-Object System.Text.UTF8Encoding($false)))
    $env:JOYPRO_FAKE_DEVICES = $amNoDevices
    $amPadPlanFile = Join-Path $amDir "pad-plan.json"
    $amPadPlan = Run-Engine @("setup", "plan", "--games", "DCS", "--only-aircraft", "F-16C_50,FA-18C_hornet", "--add-device", "microsoft-xbox-controller", "--out-plan", $amPadPlanFile, "--text")
    Assert-True ($amPadPlan.ExitCode -eq 0) ("setup plan with an Xbox controller failed: " + $amPadPlan.Output)
    $amPadProfile = Join-Path $amDir "pad.pr0file"
    $amPadApply = Run-Engine @("--profile", $amPadProfile, "setup", "apply", "--plan", $amPadPlanFile, "--text")
    Assert-True ($amPadApply.ExitCode -eq 0) ("setup apply of the Xbox plan failed: " + $amPadApply.Output)
    $amPadAuto = Run-Engine @("--profile", $amPadProfile, "--confirm-corrections", "false", "--confirm-device-remap", "false", "relations", "auto-assign", "--overwrite", "--no-style",
        "--add-device", "microsoft-xbox-controller", "--dry-run", "--text")
    Assert-True ($amPadAuto.ExitCode -eq 0) ("relations auto-assign with an Xbox controller failed: " + $amPadAuto.Output)
    Assert-Match $amPadAuto.Output "Modifiers: JoyPro Shift 1 = [^;\r\n]*Button 6; JoyPro Shift 2 = [^;\r\n]*Button 5" "Auto Assign: the Xbox bumpers (RB, LB) must be the shifts."
    Assert-Match $amPadAuto.Output "Fire gun => [^\r\n]*JOY_BTN8 \(stick\.base\.button\.2" "Auto Assign: the gun on Menu (controller layout)."
    Assert-Match $amPadAuto.Output "Throttle up \(button\) => [^\r\n]*JOY_BTN2 \(stick\.button\.thumb\.2" "Auto Assign: throttle up on B (controller layout)."
    Assert-Match $amPadAuto.Output "TDC slew left/right => [^\r\n]*JOY_RX \+ JoyPro Shift 2" "Auto Assign: the TDC on the left bumper + right stick (controller layout)."
    $amPadBad = Run-Engine @("--profile", $amPadProfile, "relations", "auto-assign", "--pad-layout", "fancy", "--dry-run")
    Assert-True ($amPadBad.ExitCode -ne 0) "relations auto-assign accepted --pad-layout fancy."

    # Lay out with AI: understood phrases, a preview, apply in one history version, the preferences kept and used again.
    $env:JOYPRO_FAKE_DEVICES = Join-Path $amFixtures "stick-throttle.tsv"
    $amLayoutProfile = Join-Path $amDir "layout.pr0file"
    $amProposal = Join-Path $amDir "proposal.json"
    $amAsk = Run-Engine @("--profile", $amLayoutProfile, "arrange", "ask", "trim on the hat, curves softer for helis, no modifiers", "--llm", "off", "--games", "DCS,StarCitizen", "--add-missing", "--proposal", $amProposal, "--text")
    Assert-True ($amAsk.ExitCode -eq 0) ("arrange ask failed: " + $amAsk.Output)
    Assert-Match $amAsk.Output "\[new\] Every aircraft: trim on the hat\." "arrange ask did not understand 'trim on the hat'."
    Assert-Match $amAsk.Output "\[new\] Helicopters: softer curves for pitch, roll \(curvature \+0\.15\)\." "arrange ask did not understand 'curves softer for helis'."
    Assert-Match $amAsk.Output "\[new\] No modifier buttons\." "arrange ask did not understand 'no modifiers'."
    Assert-Match $amAsk.Output "(?m)^  - tuning \| Pitch \[plane:DCS:UH-1H\]" "arrange ask made no softer pitch curve for the UH-1H."
    Assert-NotMatch $amAsk.Output "(?m)^  - tuning \| Pitch \[plane:DCS:F-16C_50\]" "arrange ask softened a jet's curve."
    Assert-NotMatch $amAsk.Output "\+ JoyPro Shift" "arrange ask used a modifier although the words said no modifiers."
    $amApplyLayout = Run-Engine @("--profile", $amLayoutProfile, "arrange", "apply", "--proposal", $amProposal, "--skip", "tuning:Pitch|plane:DCS:UH-1H", "--text")
    Assert-True ($amApplyLayout.ExitCode -eq 0) ("arrange apply failed: " + $amApplyLayout.Output)
    Assert-Match $amApplyLayout.Output "(?m)^Binds Set: [1-9]" "arrange apply set no bind."
    $amHistory = Run-Engine @("--profile", $amLayoutProfile, "profile", "history", "--text")
    Assert-Match $amHistory.Output "Lay out with AI: \d+ binds" "arrange apply made no history version of its own."
    $amTuning = Run-Engine @("--profile", $amLayoutProfile, "binds", "tuning", "show", "Pitch", "--text")
    Assert-Match $amTuning.Output "plane:DCS:Ka-50 III: .*cv=0\.15" "arrange apply did not set the helicopter curve."
    Assert-NotMatch $amTuning.Output "plane:DCS:UH-1H:" "arrange apply set a curve that was skipped."
    $amPrefs = Run-Engine @("--profile", $amLayoutProfile, "arrange", "prefs", "--text")
    Assert-Match $amPrefs.Output "(?m)^Saved preferences: 3" "arrange apply did not keep the three preferences."
    $amAgain = Run-Engine @("--profile", $amLayoutProfile, "arrange", "ask", "--llm", "off", "--games", "DCS,StarCitizen", "--text")
    Assert-Match $amAgain.Output "\[saved\] Every aircraft: trim on the hat\." "the kept preferences were not used again."
    Assert-Match $amAgain.Output "(?m)^Changes: 0 binds, 0 splits, 1 axis curves" "the kept preferences did not give the same layout again (only the skipped curve is left)."
    $amRemove = Run-Engine @("--profile", $amLayoutProfile, "arrange", "prefs", "remove", "modifiers", "--text")
    Assert-Match $amRemove.Output "(?m)^Saved preferences: 2" "arrange prefs remove did not forget the preference."
    $amEmpty = Run-Engine @("--profile", (Join-Path $amDir "empty.pr0file"), "arrange", "ask", "--llm", "off")
    Assert-True ($amEmpty.ExitCode -ne 0) "arrange ask without words and without kept preferences did not fail."
}
finally {
    $env:JOYPRO_DATA_DIR = $amPreviousData
    $env:JOYPRO_FAKE_DEVICES = $amPreviousDevices
}
