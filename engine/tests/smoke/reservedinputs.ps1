# Inputs reserved for other programs (engine EngineReservedInputs, docs/reserved-inputs.md). Dot-sourced by
# engine_smoke_test.ps1 (Run-Engine, Assert-*, $tempDir, $engineDir).
#   1. the list: set, rename, list, remove, a missing and a damaged file, the profile file never changes.
#   2. no reservation (no file, an empty list, one of a device that is not here): the very same setup plan and Auto Assign.
#   3. setup plan and Auto Assign leave reserved inputs free: no function, no shift button, no mode switch; a new shift
#      button does not take the name of the profile's modifier on a reserved button.
#   4. the check: a bind and a modifier on a reserved input, ignored and shown again, binding by hand still works.
#   5. devices replace moves the reservations to the matching inputs, keeps the ones without a match and says so, and
#      never puts a bind on an input reserved on the new device.
#   6. a device with a new ID: the automatic remap never writes the list.   7. the profile's own OpenKneeboard binds.
# Parts 2 and 3 need the DCS game list.
$riDir = Join-Path $tempDir "reserved-inputs"
$riData = Join-Path $riDir "data"
New-Item -ItemType Directory -Force -Path $riData | Out-Null
$riFile = Join-Path $riData "reserved-inputs.json"
$riUtf8 = New-Object System.Text.UTF8Encoding($false)
$riPrevious = @{ Data = $env:JOYPRO_DATA_DIR; Devices = $env:JOYPRO_FAKE_DEVICES }
$env:JOYPRO_DATA_DIR = $riData
$riFixtures = Join-Path $engineDir "tests\fixtures\autoassign-matrix"
$riStick = "X56 Rhino Stick {a5a5a5a5-0000-0000-0000-000000000022}"
$riBravo = "Bravo Throttle Quadrant {a5a5a5a5-0000-0000-0000-000000000024}"

function Get-RiJson([string[]]$Arguments) {
    $out = Join-Path $riDir ("result-" + [Guid]::NewGuid().ToString("N") + ".json")
    $run = Run-Engine (@("--load-corrections", "false", "--remap-missing-devices", "false", "--out", $out) + $Arguments)
    Assert-True ($run.ExitCode -eq 0) ("engine " + ($Arguments -join " ") + " failed: " + $run.Output)
    return ([System.IO.File]::ReadAllText($out) | ConvertFrom-Json)
}

function Set-RiReserved([string]$Device, [string]$InputId, [string]$Program) {
    $run = Run-Engine @("devices", "reserve", "set", $Device, $InputId, "--program", $Program, "--text")
    Assert-True ($run.ExitCode -eq 0) ("devices reserve set " + $InputId + " failed: " + $run.Output)
}

try {
    $env:JOYPRO_FAKE_DEVICES = Join-Path $riFixtures "mode-switch-small.tsv"

    # ---- 1. the list
    Assert-True (@((Get-RiJson @("devices", "reserve", "list")).Reserved).Count -eq 0) "a missing file is an empty list."
    Assert-True (-not (Test-Path $riFile)) "listing wrote a file."
    Set-RiReserved "X56 Rhino Stick" "17" "OpenKneeboard"
    Set-RiReserved $riStick "JOY_BTN_POV1_U" "VoiceAttack"
    Set-RiReserved $riStick "JOY_RX" "   "
    $riList = @((Get-RiJson @("devices", "reserve", "list")).Reserved)
    Assert-True ($riList.Count -eq 3) ("three reservations expected: " + ($riList | ConvertTo-Json -Compress))
    Assert-True (@($riList | Where-Object { $_.Input -eq "JOY_BTN17" -and $_.Program -eq "OpenKneeboard" -and $_.Device -eq $riStick -and $_.Connected }).Count -eq 1) "button 17 is not reserved for OpenKneeboard."
    Assert-True (@($riList | Where-Object { $_.Input -eq "JOY_RX" -and $_.Program -eq "Other program" }).Count -eq 1) "an axis without a program name is not reserved for 'Other program'."
    Set-RiReserved $riStick "JOY_BTN17" "Buttkicker software"
    Assert-True (@((Get-RiJson @("devices", "reserve")).Reserved | Where-Object { $_.Input -eq "JOY_BTN17" -and $_.Program -eq "Buttkicker software" }).Count -eq 1) "setting an input again did not rename its program."
    Assert-True ((Run-Engine @("devices", "reserve", "set", $riStick, "banana")).ExitCode -ne 0) "an unknown input was accepted."
    Assert-True ((Run-Engine @("devices", "reserve", "set", "No Such Stick", "3")).ExitCode -ne 0) "an unknown device was accepted."
    Assert-True ((Run-Engine @("devices", "reserve", "remove", $riStick, "JOY_BTN3")).ExitCode -ne 0) "removing what is not reserved did not say so."
    Get-RiJson @("devices", "reserve", "remove", $riStick, "JOY_BTN17") | Out-Null
    Assert-True (@((Get-RiJson @("devices", "reserve")).Reserved).Count -eq 2) "remove did not take one away."
    Get-RiJson @("devices", "reserve", "remove", $riStick, "--all") | Out-Null
    Assert-True (@((Get-RiJson @("devices", "reserve")).Reserved).Count -eq 0) "remove --all left something."
    # A damaged file: nothing is reserved, said; the next change keeps a copy and writes a good one.
    [System.IO.File]::WriteAllText($riFile, "{ this is no list", $riUtf8)
    $riDamaged = Get-RiJson @("devices", "reserve", "list")
    Assert-True (@($riDamaged.Reserved).Count -eq 0 -and (@($riDamaged.Warnings) -join " ") -match "damaged") "a damaged list was not reported."
    Assert-True ([System.IO.File]::ReadAllText($riFile) -eq "{ this is no list") "reading changed the damaged file."
    Set-RiReserved $riStick "JOY_BTN17" "OpenKneeboard"
    Assert-True (@(Get-ChildItem $riData -Filter "reserved-inputs.json.damaged-*").Count -eq 1) "the damaged list was not kept."
    Assert-True (@((Get-RiJson @("devices", "reserve")).Reserved).Count -eq 1) "the list is not usable after a damaged file."
    Assert-True (-not (Test-Path ($riFile + ".tmp"))) "a temporary file was left behind."

    if (-not (Skip-WithoutGameData "reserved inputs: setup plan and Auto Assign")) {
        # ---- 2. no reservation: the same plan
        # (a few aircraft: seconds; the phase layers on the throttle's mode switch need the whole fleet: a minute per plan)
        $riPlanArgs = @("setup", "plan", "--games", "DCS", "--only-aircraft", "F-16C_50,FA-18C_hornet", "--priorities", "F-16C_50>FA-18C_hornet", "--modifiers", "1", "--prefer-fewer", "--phase-layers", "on", "--realism", "0.3")
        Remove-Item $riFile
        $riPlain = Join-Path $riDir "plain.json"
        Assert-True ((Run-Engine ($riPlanArgs + @("--out-plan", $riPlain))).ExitCode -eq 0) "setup plan failed."
        [System.IO.File]::WriteAllText($riFile, '{"Version":1,"Reserved":[]}', $riUtf8)
        $riEmpty = Join-Path $riDir "empty.json"
        Run-Engine ($riPlanArgs + @("--out-plan", $riEmpty)) | Out-Null
        Assert-True ([System.IO.File]::ReadAllText($riPlain) -eq [System.IO.File]::ReadAllText($riEmpty)) "an empty list changed the setup plan."
        [System.IO.File]::WriteAllText($riFile, '{"Version":1,"Reserved":[{"Device":"Another Stick {a5a5a5a5-0000-0000-0000-0000000000ff}","Input":"JOY_BTN6","Program":"OpenKneeboard"}]}', $riUtf8)
        $riOther = Join-Path $riDir "other.json"
        Run-Engine ($riPlanArgs + @("--out-plan", $riOther)) | Out-Null
        Assert-True ([System.IO.File]::ReadAllText($riPlain) -eq [System.IO.File]::ReadAllText($riOther)) "a reservation of another device changed the setup plan."
        Assert-NotMatch ([System.IO.File]::ReadAllText($riPlain)) "`"Reserved`"" "a plan without reservations names them."

        # ---- the whole fleet from here on
        Remove-Item $riFile
        $riPlanArgs = @("setup", "plan", "--games", "DCS", "--priorities", "F-16C_50>FA-18C_hornet", "--modifiers", "1", "--prefer-fewer", "--phase-layers", "on", "--realism", "0.3")
        Assert-True ((Run-Engine ($riPlanArgs + @("--out-plan", $riPlain))).ExitCode -eq 0) "setup plan failed."
        $riProfile = Join-Path $riDir "reserved.pr0file"
        Assert-True ((Run-Engine @("--profile", $riProfile, "setup", "apply", "--plan", $riPlain, "--text")).ExitCode -eq 0) "setup apply failed."
        $riAutoArgs = @("--profile", $riProfile, "relations", "auto-assign", "--overwrite", "--no-style", "--phase-layers", "on", "--dry-run")
        $riAutoPlain = (Run-Engine ($riAutoArgs + @("--text"))).Output
        [System.IO.File]::WriteAllText($riFile, '{"Version":1,"Reserved":[]}', $riUtf8)
        Assert-True ((Run-Engine ($riAutoArgs + @("--text"))).Output -eq $riAutoPlain) "an empty list changed Auto Assign."

        # ---- 3. what the plan used is reserved now: both shift buttons, the mode switch (one position), a hat direction, a button
        $riPlan = [System.IO.File]::ReadAllText($riPlain) | ConvertFrom-Json
        $riShift = @($riPlan.Modifiers | Where-Object { $_.Name -eq "JoyPro Shift 1" })[0]
        $riMode = @($riPlan.Modifiers | Where-Object { $_.Name -like "JoyPro Mode *" })[0]
        $riUsed = @($riPlan.Relations | Where-Object { $_.Device -eq $riStick -and -not $_.IsAxis -and -not $_.Modifier })
        $riHat = @($riUsed | Where-Object { $_.Control -like "stick.hat.*" } | ForEach-Object { $_.Input })[0]
        $riButton = @($riUsed | Where-Object { $_.Control -notlike "stick.hat.*" } | ForEach-Object { $_.Input })[0]
        Assert-True ($riShift -and $riMode -and $riHat -and $riButton) "the plain plan has no shift, mode switch, hat and button to reserve."
        $riHash = (Get-FileHash $riProfile).Hash
        Set-RiReserved $riShift.Device $riShift.Input "OpenKneeboard"
        Set-RiReserved $riMode.Device $riMode.Input "VoiceAttack"
        Set-RiReserved $riStick $riHat "VoiceAttack"
        Set-RiReserved $riStick $riButton "OpenKneeboard"
        Assert-True ((Get-FileHash $riProfile).Hash -eq $riHash) "reserving an input changed the profile."
        $riTaken = @(($riShift.Device + "|" + $riShift.Input), ($riMode.Device + "|" + $riMode.Input), ($riStick + "|" + $riHat), ($riStick + "|" + $riButton))
        $riFreeFile = Join-Path $riDir "free.json"
        $riFreeRun = Run-Engine ($riPlanArgs + @("--out-plan", $riFreeFile, "--text"))
        Assert-True ($riFreeRun.ExitCode -eq 0) ("setup plan with reserved inputs failed: " + $riFreeRun.Output)
        Assert-Match $riFreeRun.Output "Left free for other programs: .*OpenKneeboard" "the plan does not say what it left free."
        $riFree = [System.IO.File]::ReadAllText($riFreeFile) | ConvertFrom-Json
        $riWrong = @($riFree.Relations | Where-Object { $_.Device -and $riTaken -contains ($_.Device + "|" + $_.Input) })
        Assert-True ($riWrong.Count -eq 0) ("the plan uses reserved inputs: " + (@($riWrong | ForEach-Object { $_.Name + " " + $_.Input }) -join ", "))
        Assert-True (@($riFree.Modifiers | Where-Object { $riTaken -contains ($_.Device + "|" + $_.Input) }).Count -eq 0) "the plan uses a reserved input as a modifier."
        Assert-True (@($riFree.Modifiers | Where-Object { $_.Device -eq $riMode.Device -and $_.Control -like "panel.toggle.1.*" }).Count -eq 0) "a switch with a reserved position became the mode switch."
        Assert-True (@($riFree.Modifiers).Count -gt 0 -and @($riFree.Relations | Where-Object { $_.Device }).Count -gt 50) "the plan with reserved inputs placed next to nothing."
        Assert-True (@($riFree.Inputs | Where-Object { $_.Reserved }).Count -eq 4) "the plan does not mark the reserved inputs."

        # The profile has "JoyPro Shift 1" on the reserved button: its binds stay, a new shift gets another name.
        $riKeptFile = Join-Path $riDir "kept.json"
        Assert-True ((Run-Engine (@("--profile", $riProfile) + $riPlanArgs + @("--out-plan", $riKeptFile))).ExitCode -eq 0) "setup plan on the profile failed."
        $riKept = [System.IO.File]::ReadAllText($riKeptFile) | ConvertFrom-Json
        Assert-True (@($riKept.Modifiers | Where-Object { $_.Name -eq $riShift.Name -or $_.Name -eq $riMode.Name }).Count -eq 0) "a new modifier has the name of the profile's modifier on a reserved input."
        Assert-True (@($riKept.Relations | Where-Object { $_.Kept -and $_.Device -eq $riStick -and $_.Input -eq $riButton }).Count -gt 0) "the user's bind on a reserved button was not kept."
        $riAuto = Get-RiJson ($riAutoArgs)
        $riAutoText = (Run-Engine ($riAutoArgs + @("--text"))).Output
        Assert-Match $riAutoText "Left free for other programs" "Auto Assign does not say what it left free."
        $riAssigned = @($riAuto.Assignments)
        Assert-True ($riAssigned.Count -gt 20) ("Auto Assign placed only " + $riAssigned.Count + ".")
        Assert-True (@($riAssigned | Where-Object { $riTaken -contains ($_.Device + "|" + $_.Input) }).Count -eq 0) "Auto Assign uses a reserved input."
        foreach ($riName in @($riShift.Name, $riMode.Name)) {
            Assert-NotMatch $riAutoText ("(?m)^\s*-?\s*" + [regex]::Escape($riName) + " = ") ("Auto Assign gave a new modifier the name " + $riName + " of the profile's one on a reserved input.")
        }

        # The profile's "JoyPro Mode A2A" and "A2G" are on reserved buttons, the mode switch itself is free: the new layers
        # ("JoyPro Mode A2A 2") are phase layers like the ones with the plain name, and running Auto Assign again uses the
        # same modifiers again instead of making "... 3". (A bind of each keeps the old modifiers in the profile.)
        $riFileBefore = [System.IO.File]::ReadAllText($riFile)
        [System.IO.File]::WriteAllText($riFile, ('{"Version":1,"Reserved":[{"Device":"' + $riBravo + '","Input":"JOY_BTN90","Program":"OpenKneeboard"},{"Device":"' + $riBravo + '","Input":"JOY_BTN91","Program":"OpenKneeboard"}]}'), $riUtf8)
        $riTwice = Join-Path $riDir "twice.pr0file"
        $riRenamed = Join-Path $riDir "renamed.pr0file"
        # (this set of games gives Auto Assign functions for the phase layers)
        $riPhaseArgs = @("setup", "plan", "--games", "DCS,StarCitizen", "--priorities", "F-16C_50>FA-18C_hornet|A-10C II>AH-64D_BLK_II_PLT|UH-1H>StarCitizen", "--modifiers", "1", "--prefer-fewer", "--realism", "0.3", "--phase-layers", "on")
        $riPhasePlan = Join-Path $riDir "phase.json"
        Assert-True ((Run-Engine ($riPhaseArgs + @("--out-plan", $riPhasePlan))).ExitCode -eq 0) "setup plan with phase layers failed."
        $riMoved = [System.IO.File]::ReadAllText($riPhasePlan)
        foreach ($riPair in @(@("A2A", "JOY_BTN90"), @("A2G", "JOY_BTN91"))) { $riMoved = [regex]::Replace($riMoved, '("Name":\s*"JoyPro Mode ' + $riPair[0] + '",\s*"Device":\s*"[^"]*",\s*"Input":\s*")[^"]+', ('${1}' + $riPair[1])) }
        Assert-Match $riMoved "JOY_BTN9[01]" "the plan's phase modifiers were not moved for the test."
        foreach ($riOld in @(@($riTwice, "JoyPro Mode"), @($riRenamed, "Older Mode"))) {
            $riMovedPlan = $riOld[0] + ".json"
            [System.IO.File]::WriteAllText($riMovedPlan, $riMoved.Replace("JoyPro Mode", $riOld[1]), $riUtf8)
            $riMovedApply = Run-Engine @("--profile", $riOld[0], "setup", "apply", "--plan", $riMovedPlan, "--text")
            Assert-True ($riMovedApply.ExitCode -eq 0) ("setup apply of the moved plan failed: " + $riMovedApply.Output)
        }
        $riS = [string][char]0xA7
        # (binds of a device that is not connected stay, and so do the old modifiers)
        foreach ($riOld in @(@($riTwice, "JoyPro Mode"), @($riRenamed, "Older Mode"))) {
            foreach ($riPair in @(@("A2A", "JOY_BTN90"), @("A2G", "JOY_BTN91"))) {
                Run-Engine @("--profile", $riOld[0], "relations", "add", ("Old " + $riPair[0]), "--button", "--node", ("DCS:ri_old_" + $riPair[0] + ":F-16C_50"), "--device", "Stick In The Drawer {a5a5a5a5-0000-0000-0000-0000000000fd}", "--input", "JOY_BTN1") | Out-Null
                $riOldMod = Run-Engine @("--profile", $riOld[0], "binds", "set", ("Old " + $riPair[0]), "--modifier", ($riOld[1] + " " + $riPair[0] + $riS + $riBravo + $riS + $riPair[1] + $riS + "True"), "--text")
                Assert-True ($riOldMod.ExitCode -eq 0) ("binds set --modifier failed: " + $riOldMod.Output)
            }
        }
        $riAutoRest = @($riAutoArgs | Select-Object -Skip 2)
        $riNumbered = Get-RiJson (@("--profile", $riTwice) + $riAutoRest)
        Assert-True (@($riNumbered.Assignments | Where-Object { $_.Modifier -match "^JoyPro Mode A2[AG] 2$" }).Count -gt 0) ("no numbered phase layer: " + (@($riNumbered.ModifiersUsed) -join "; "))
        $riPlainNames = Get-RiJson (@("--profile", $riRenamed) + $riAutoRest)
        $riShape = { param($Rows) (@($Rows | ForEach-Object { $_.Relation + "|" + $_.Device + "|" + $_.Input + "|" + ($_.Modifier -replace "(A2[AG]) \d+$", '$1') } | Sort-Object) -join "`n") }
        Assert-True ((& $riShape @($riNumbered.Assignments)) -eq (& $riShape @($riPlainNames.Assignments))) "a numbered phase layer takes other functions than one with the plain name."
        $riNames = @()
        foreach ($riRound in 1..3) {
            $riAgainRun = Run-Engine (@("--profile", $riTwice) + @($riAutoRest | Where-Object { $_ -ne "--dry-run" }) + @("--text"))
            Assert-True ($riAgainRun.ExitCode -eq 0) ("Auto Assign failed: " + $riAgainRun.Output)
            $riNames += (@((Get-RiJson @("--profile", $riTwice, "binds", "list")).Binds | ForEach-Object { $_.AllReformers } | Where-Object { $_ -like "JoyPro Mode *" } | Sort-Object -Unique) -join "`n")
        }
        Assert-True ($riNames[0] -match "JoyPro Mode A2[AG] 2") ("Auto Assign did not save its new phase layer: " + $riNames[0])
        Assert-True ($riNames[1] -eq $riNames[0] -and $riNames[2] -eq $riNames[0]) ("Auto Assign made one more modifier for the same button: " + $riNames[2])
        # (the setup plan on that profile names them the same way)
        $riPlanTwice = Join-Path $riDir "twice.json"
        Assert-True ((Run-Engine (@("--profile", $riTwice) + $riPhaseArgs + @("--out-plan", $riPlanTwice))).ExitCode -eq 0) "setup plan on the numbered profile failed."
        Assert-True (@(([System.IO.File]::ReadAllText($riPlanTwice) | ConvertFrom-Json).Modifiers | Where-Object { $_.Name -match " 3$" }).Count -eq 0) "the setup plan made one more modifier for the same button."
        [System.IO.File]::WriteAllText($riFile, $riFileBefore, $riUtf8)

        # The check on that profile: the binds and the modifier.
        $riConf = Get-RiJson @("--profile", $riProfile, "relations", "conflicts")
        $riShiftUse = @($riConf.ReservedInputs | Where-Object { $_.Input -eq $riShift.Input -and $_.Device -eq $riShift.Device })
        Assert-True ($riShiftUse.Count -eq 1 -and @($riShiftUse[0].Modifiers) -contains $riShift.Name) "the check does not name the modifier on a reserved button."
    }

    # ---- 4. the check, ignored, shown again, by hand
    [System.IO.File]::WriteAllText($riFile, '{"Version":1,"Reserved":[{"Device":"' + $riStick + '","Input":"JOY_BTN17","Program":"OpenKneeboard"}]}', $riUtf8)
    $riHand = Join-Path $riDir "hand.pr0file"
    $riAdd = Run-Engine @("--profile", $riHand, "relations", "add", "Gear", "--button", "--node", "DCS:ri_gear:F-16C_50", "--device", $riStick, "--input", "JOY_BTN17", "--text")
    Assert-True ($riAdd.ExitCode -eq 0) ("binding a reserved button by hand was refused: " + $riAdd.Output)
    $riCheck = Run-Engine @("--profile", $riHand, "--load-corrections", "false", "--text", "profile", "validate", "--fail-on-warnings", "false")
    Assert-Match $riCheck.Output "Button 17 on X56 Rhino Stick is reserved for OpenKneeboard, but Gear uses it" ("validate does not warn: " + $riCheck.Output)
    $riUse = @((Get-RiJson @("--profile", $riHand, "relations", "conflicts")).ReservedInputs)
    Assert-True ($riUse.Count -eq 1 -and (@($riUse[0].Relations) -join ",") -eq "Gear") "relations conflicts does not list the reserved button."
    $riIgnored = Get-RiJson @("--profile", $riHand, "relations", "conflicts", "--ignore", "--keys", [string]$riUse[0].Key)
    Assert-True (@($riIgnored.ReservedInputs).Count -eq 0 -and $riIgnored.KeptCount -eq 1) "--ignore did not hide the reserved button."
    $riQuiet = Run-Engine @("--profile", $riHand, "--load-corrections", "false", "--text", "profile", "validate", "--fail-on-warnings", "false")
    Assert-NotMatch $riQuiet.Output "is reserved for" "validate still names the ignored reserved button."
    Run-Engine @("--profile", $riHand, "relations", "add", "Hook", "--button", "--node", "DCS:ri_hook:F-16C_50", "--device", $riStick, "--input", "JOY_BTN17") | Out-Null
    $riAgain = @((Get-RiJson @("--profile", $riHand, "relations", "conflicts")).ReservedInputs)
    Assert-True ($riAgain.Count -eq 1 -and $riAgain[0].ShownAgain -and (@($riAgain[0].NowAlsoIn) -join ",") -eq "Hook") "one more relation on the ignored button did not show it again."
    Get-RiJson @("--profile", $riHand, "relations", "conflicts", "--ignore", "--keys", [string]$riUse[0].Key) | Out-Null
    $riForgot = Get-RiJson @("--profile", $riHand, "relations", "conflicts", "--forget-kept", "--keys", [string]$riUse[0].Key)
    Assert-True (@($riForgot.ReservedInputs).Count -eq 1 -and $riForgot.KeptCount -eq 0) "--forget-kept did not show it again."

    # ---- 5. devices replace: Warthog stick -> VKB grip
    $riWarthog = "Joystick - HOTAS Warthog {AAAAAAAA-0000-0000-0000-000000000001}"
    $riVkb = "VKB-Sim Gunfighter Modern Combat Pro Twist {BBBBBBBB-0000-0000-0000-000000000001}"
    $riFake = Join-Path $riDir "replace-devices.tsv"
    [System.IO.File]::WriteAllText($riFake, ($riVkb + "`t231D`t0125`tVKB-Sim Gunfighter Modern Combat Pro Twist`tX,Y,Z,RX,RY,RZ,SLIDER1`t128`t2`r`n"), $riUtf8)
    $env:JOYPRO_FAKE_DEVICES = $riFake
    $riItems = @(@("JOY_BTN7", "OpenKneeboard"), @("JOY_BTN200", "VoiceAttack"), @("JOY_BTN1", "Soundboard")) | ForEach-Object { '{"Device":"' + $riWarthog + '","Input":"' + $_[0] + '","Program":"' + $_[1] + '"}' }
    [System.IO.File]::WriteAllText($riFile, '{"Version":1,"Reserved":[' + ($riItems -join ",") + ']}', $riUtf8)
    $riReplace = Join-Path $riDir "replace.pr0file"
    Run-Engine @("--profile", $riReplace, "--remap-missing-devices", "false", "relations", "add", "WH Release", "--button", "--node", "DCS:ri_rel:F-16C_50", "--device", $riWarthog, "--input", "JOY_BTN2") | Out-Null
    $riBefore = [System.IO.File]::ReadAllText($riFile)
    $riPreview = Get-RiJson @("--profile", $riReplace, "devices", "replace", $riWarthog, $riVkb, "--dry-run")
    $riTms = @($riPreview.Mappings | Where-Object { $_.OldInput -eq "JOY_BTN7" })
    Assert-True ($riTms.Count -eq 1 -and $riTms[0].Reserved -eq "OpenKneeboard" -and $riTms[0].NewInput) ("the preview does not map the reserved button: " + ($riPreview.Mappings | ConvertTo-Json -Compress))
    Assert-True ([System.IO.File]::ReadAllText($riFile) -eq $riBefore) "the preview changed the list."
    $riRelease = @($riPreview.Mappings | Where-Object { $_.OldInput -eq "JOY_BTN2" })[0]
    # The new device's own reservation on the matching input: the bind goes elsewhere or stays.
    [System.IO.File]::WriteAllText($riFile, '{"Version":1,"Reserved":[' + ($riItems -join ",") + ',{"Device":"' + $riVkb + '","Input":"' + $riRelease.NewInput + '","Program":"OpenKneeboard"}]}', $riUtf8)
    $riPreview2 = Get-RiJson @("--profile", $riReplace, "devices", "replace", $riWarthog, $riVkb, "--dry-run")
    Assert-True (@($riPreview2.Mappings | Where-Object { $_.NewInput -eq $riRelease.NewInput }).Count -eq 0) "devices replace maps onto an input reserved on the new device."
    [System.IO.File]::WriteAllText($riFile, $riBefore, $riUtf8)
    $riDone = Run-Engine @("--profile", $riReplace, "devices", "replace", $riWarthog, $riVkb, "--map", "JOY_BTN200=none", "--text")
    Assert-True ($riDone.ExitCode -eq 0) ("devices replace failed: " + $riDone.Output)
    Assert-Match $riDone.Output "Reserved for OpenKneeboard: .* of the new device" "devices replace does not say where the reservation went."
    Assert-Match $riDone.Output "Reserved for VoiceAttack: .* has no matching input on the new device" "devices replace does not name the reservation that stays."
    $riAfter = @((Get-RiJson @("devices", "reserve")).Reserved)
    Assert-True (@($riAfter | Where-Object { $_.Device -eq $riVkb -and $_.Input -eq $riTms[0].NewInput -and $_.Program -eq "OpenKneeboard" }).Count -eq 1) "the reservation did not move to the matching input."
    Assert-True (@($riAfter | Where-Object { $_.Device -eq $riWarthog -and $_.Input -eq "JOY_BTN200" }).Count -eq 1 -and $riAfter.Count -eq 3) "a reservation without a match did not stay."
    # A list that cannot be written is said (devices exchange), and the profile's exchange still happens.
    $riSwap = Join-Path $riDir "swap.pr0file"
    Run-Engine @("--profile", $riSwap, "--remap-missing-devices", "false", "relations", "add", "Swap Me", "--button", "--node", "DCS:ri_swap:F-16C_50", "--device", $riWarthog, "--input", "JOY_BTN2") | Out-Null
    $riSaved = [System.IO.File]::ReadAllText($riFile)
    Set-ItemProperty $riFile -Name IsReadOnly -Value $true
    try { $riLocked = Run-Engine @("--profile", $riSwap, "--remap-missing-devices", "false", "devices", "exchange", $riWarthog, $riVkb, "--text") }
    finally { Set-ItemProperty $riFile -Name IsReadOnly -Value $false }
    Assert-Match $riLocked.Output "The list of reserved inputs could not be saved" ("devices exchange hides that the list was not written: " + $riLocked.Output)
    Assert-NotMatch $riLocked.Output "Still reserved on the old device" "devices exchange gives a wrong reason for a list that could not be written."
    Assert-True ([System.IO.File]::ReadAllText($riFile) -eq $riSaved) "the list changed although it could not be written."
    # Taking the device out of the profile leaves the list alone.
    Assert-True ((Run-Engine @("--profile", $riReplace, "devices", "remove", $riVkb, "--text")).ExitCode -eq 0) "devices remove failed."
    Assert-True (@((Get-RiJson @("devices", "reserve")).Reserved).Count -eq 3) "devices remove deleted reservations."

    # ---- 6. a device that comes back under a new ID: the automatic remap changes the profile only (Undo brings that back),
    # never the PC's list; the reserved button is found by the device's name.
    $riOldId = "Bravo Throttle Quadrant {CCCCCCCC-0000-0000-0000-000000000001}"
    $riNewId = "Bravo Throttle Quadrant {CCCCCCCC-0000-0000-0000-000000000002}"
    [System.IO.File]::WriteAllText($riFake, ($riNewId + "`t294B`t1901`tBravo Throttle Quadrant`tX,Y,Z`t48`t0`r`n"), $riUtf8)
    $riList = '{"Version":1,"Reserved":[{"Device":"' + $riOldId + '","Input":"JOY_BTN5","Program":"VoiceAttack"}]}'
    [System.IO.File]::WriteAllText($riFile, $riList, $riUtf8)
    foreach ($riWay in @("command", "opening")) {
        $riBack = Join-Path $riDir ("back-" + $riWay + ".pr0file")
        # (opening remaps profiles saved with other game lists: one without their stamp)
        if ($riWay -eq "command") { Run-Engine @("--profile", $riBack, "--remap-missing-devices", "false", "relations", "add", "Flaps", "--button", "--node", "DCS:ri_flaps:F-16C_50", "--device", $riOldId, "--input", "JOY_BTN5") | Out-Null }
        else { [System.IO.File]::WriteAllText($riBack, ('{"Relations":{"Flaps":{"NAME":"Flaps","ISAXIS":false,"Groups":[],"NODES":[{"ID":"ri_flaps","Game":"DCS","AIRCRAFT":{"F-16C_50":true}}]}},"Binds":{"Flaps":{"Joystick":"' + $riOldId + '","JButton":"JOY_BTN5","JAxis":""}}}'), $riUtf8) }
        if ($riWay -eq "command") { $riRemap = Run-Engine @("--profile", $riBack, "--remap-missing-devices", "false", "devices", "auto-remap", "--text") }
        else { $riRemap = Run-Engine @("--confirm-corrections", "false", "--confirm-device-remap", "false", "--correction-report", (Join-Path $riDir "remap.txt"), "profile", "load", $riBack); $riRemap.Output += [System.IO.File]::ReadAllText((Join-Path $riDir "remap.txt")) }
        Assert-True ($riRemap.ExitCode -eq 0 -and $riRemap.Output.Contains($riNewId)) ("the device with the new ID was not taken (" + $riWay + "): " + $riRemap.Output)
        Assert-True ([System.IO.File]::ReadAllText($riFile) -eq $riList) ("the automatic remap (" + $riWay + ") changed the PC's list of reserved inputs.")
    }
    Assert-Match (Run-Engine @("--profile", (Join-Path $riDir "back-command.pr0file"), "--load-corrections", "false", "--text", "profile", "validate", "--fail-on-warnings", "false")).Output "is reserved for VoiceAttack, but Flaps uses it" "the reservation is not found for the device with its new ID."

    # ---- 7. a bind for OpenKneeboard in the profile reserves its button without the PC's list: listed with where it comes from.
    [System.IO.File]::WriteAllText($riFile, '{"Version":1,"Reserved":[]}', $riUtf8)
    $riOwn = Join-Path $riDir "own.pr0file"
    Run-Engine @("--profile", $riOwn, "relations", "add", "Next page", "--button", "--node", "OpenKneeboard:NEXT_PAGE", "--device", $riNewId, "--input", "JOY_BTN7") | Out-Null
    Run-Engine @("--profile", $riOwn, "relations", "add", "Gear", "--button", "--node", "DCS:ri_gear:F-16C_50", "--device", $riNewId, "--input", "JOY_BTN7") | Out-Null
    $riOwnList = @((Get-RiJson @("--profile", $riOwn, "devices", "reserve", "list")).Reserved)
    Assert-True ($riOwnList.Count -eq 1 -and $riOwnList[0].FromProfile -and $riOwnList[0].Input -eq "JOY_BTN7" -and $riOwnList[0].Program -eq "OpenKneeboard" -and (@($riOwnList[0].Owners) -join ",") -eq "Next page" -and (@($riOwnList[0].Relations) -join ",") -eq "Gear") ("devices reserve list misses the profile's own reservation: " + ($riOwnList | ConvertTo-Json -Compress))
    Assert-Match (Run-Engine @("--profile", $riOwn, "devices", "reserve", "list", "--text")).Output "OpenKneeboard \| set by the bind Next page" "the text list does not say where the reservation comes from."
    $riByProfile = @((Get-RiJson @("--profile", $riOwn, "binds", "list")).ReservedByProfile)
    Assert-True ($riByProfile.Count -eq 1 -and $riByProfile[0].Device -eq $riNewId -and (@($riByProfile[0].Relations) -join ",") -eq "Next page") "binds list does not name the profile's own reservations."
    $riOwnUse = @((Get-RiJson @("--profile", $riOwn, "relations", "conflicts")).ReservedInputs)
    Assert-True ($riOwnUse.Count -eq 1 -and (@($riOwnUse[0].Owners) -join ",") -eq "Next page") "the check does not name the bind that reserves the button."
    Set-RiReserved $riNewId "JOY_BTN7" "OpenKneeboard"
    $riBothLists = @((Get-RiJson @("--profile", $riOwn, "devices", "reserve", "list")).Reserved)
    Assert-True ($riBothLists.Count -eq 1 -and -not $riBothLists[0].FromProfile -and (@($riBothLists[0].Owners) -join ",") -eq "Next page") "an input on the list and bound in the profile is not one entry with its bind."
}
finally {
    $env:JOYPRO_DATA_DIR = $riPrevious.Data
    $env:JOYPRO_FAKE_DEVICES = $riPrevious.Devices
}
