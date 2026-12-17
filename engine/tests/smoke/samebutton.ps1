# One button, one relation (tester report on 2.7.12: a relation per aircraft for the same button). Dot-sourced by
# engine_smoke_test.ps1 (Run-Engine, Assert-*, $tempDir). Needs the DCS game list (command titles). All files are temp copies.
#   - dcs import of binds made in DCS (no JoyPro name): the aircraft's different commands on one button make one relation;
#     an aircraft's second command on it goes into a second one; the export after it gives DCS the same binds.
#   - sync diff / apply: a new button in three aircraft becomes one new relation, not three.
#   - import of binds a profile with split buttons exported (tester report on 2.7.13: the .jp marks brought the split names
#     back): the split ones become one relation, what a relation with several inputs does already gets no relation beside
#     it, and the user's own split of a button stays.
#   - relations merge-copies: puts such relations of older imports and take-overs together, and leaves the user's own
#     split of a button, another axis tuning and a second command of an aircraft alone.
$sbRoot = Join-Path $tempDir "samebutton"
New-Item -Path $sbRoot -ItemType Directory -Force | Out-Null
$sbUtf8 = New-Object System.Text.UTF8Encoding($false)
$sbPreviousData = $env:JOYPRO_DATA_DIR
$env:JOYPRO_DATA_DIR = Join-Path $sbRoot "data"
$sbStick = "Same Stick {33333333-2222-3333-4444-5555555555AA}"
$sbF16 = "d3011pnilu3011cd16vd-1vpnilvu0"    # F-16C_50: Target Management Switch - Down
function Write-SbDiff([string]$Root, [string]$Plane, [object[]]$Binds) {
    $dir = Join-Path $Root ("Config\Input\" + $Plane + "\joystick")
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $text = "local diff = {`n  [`"keyDiffs`"] = {`n"
    foreach ($b in $Binds) { $text += "    [`"" + $b[0] + "`"] = {`n      [`"added`"] = {`n        [1] = {`n          [`"key`"] = `"" + $b[1] + "`",`n        },`n      },`n      [`"name`"] = `"" + $b[2] + "`",`n    },`n" }
    [System.IO.File]::WriteAllText((Join-Path $dir ($sbStick + ".diff.lua")), $text + "  },`n}`nreturn diff`n", $sbUtf8)
}
function Get-SbRelations([string]$Profile) {
    $file = Join-Path $sbRoot ("rel-" + [Guid]::NewGuid().ToString("N") + ".json")
    $r = Run-Engine @("--auto-add-db-items", "false", "--profile", $Profile, "relations", "export", $file)
    Assert-True ($r.ExitCode -eq 0) ("relations export failed: " + $r.Output)
    return @(([IO.File]::ReadAllText($file) | ConvertFrom-Json).Relations)
}
# "plane|id|input" of every switched-on command, sorted.
function Get-SbCommands([object[]]$Relations) {
    return @($Relations | ForEach-Object { $rel = $_; foreach ($n in @($rel.Nodes)) { foreach ($p in $n.Aircraft.PSObject.Properties) { if ($p.Value) { $p.Name + "|" + $n.Id + "|" + $rel.Bind.JButton + $rel.Bind.JAxis } } } } | Sort-Object)
}
try {
    # ---- import
    $sbSaved = Join-Path $sbRoot "import"
    Write-SbDiff $sbSaved "F-16C_50" @(@($sbF16, "JOY_BTN12", "TMS Down"), @("d_f16_two", "JOY_BTN12", "Second F-16"))
    Write-SbDiff $sbSaved "FA-18C_hornet" @(, @("d_f18", "JOY_BTN12", "Select Gun"))
    Write-SbDiff $sbSaved "A-10C II" @(@("d_a10", "JOY_BTN12", "HOTAS TMS Aft"), @("d_a10_other", "JOY_BTN13", "Other Button"))
    $sbProfile = Join-Path $sbRoot "import.pr0file"
    $sbImport = Run-Engine @("--auto-add-db-items", "false", "--profile", $sbProfile, "dcs", "import", $sbSaved, "--confirm", "false", "--text")
    Assert-True ($sbImport.ExitCode -eq 0) ("dcs import failed: " + $sbImport.Output)
    $sbRel = Get-SbRelations $sbProfile
    Assert-True (@($sbRel | Where-Object { $_.Bind.JButton -eq "JOY_BTN12" }).Count -eq 2) ("one button in three aircraft, one of them with two commands, should be two relations: " + (($sbRel | ForEach-Object { $_.Name + "=" + $_.Bind.JButton }) -join ", "))
    Assert-True ($sbRel.Count -eq 3) "the other button keeps its own relation."
    Assert-SetEquivalent (Get-SbCommands $sbRel) @("F-16C_50|$sbF16|JOY_BTN12", "F-16C_50|d_f16_two|JOY_BTN12", "FA-18C_hornet|d_f18|JOY_BTN12", "A-10C II|d_a10|JOY_BTN12", "A-10C II|d_a10_other|JOY_BTN13") "the import must bring in every command on its button"

    # ---- take-over of a new button in three aircraft
    $sbSync = Join-Path $sbRoot "sync.pr0file"
    $sbGame = Join-Path $sbRoot "sync-saved-games"
    $sbOld = @{ "F-16C_50" = $sbF16; "FA-18C_hornet" = "d_f18"; "A-10C II" = "d_a10" }
    foreach ($plane in $sbOld.Keys) {
        Run-Engine @("--auto-add-db-items", "false", "--profile", $sbSync, "relations", "add", ("Old " + $plane), "--button", "--node", ("DCS:d_old:" + $plane), "--device", $sbStick, "--input", "JOY_BTN1", "--text") | Out-Null
    }
    Assert-True ((Run-Engine @("--auto-add-db-items", "false", "--profile", $sbSync, "dcs", "export", $sbGame, "--text")).ExitCode -eq 0) "dcs export for the take-over failed."
    foreach ($plane in $sbOld.Keys) {
        $binds = @(@("d_old", "JOY_BTN1", "Old"), @($sbOld[$plane], "JOY_BTN33", ("New " + $plane)))
        if ($plane -eq "F-16C_50") { $binds += , @("d_f16_two", "JOY_BTN33", "Second F-16") }
        Write-SbDiff $sbGame $plane $binds
    }
    $sbDiffRun = Run-Engine @("--auto-add-db-items", "false", "--profile", $sbSync, "sync", "diff", "--game", "DCS", "--path", $sbGame)
    $sbLine = @($sbDiffRun.Output -split "`r?`n" | Where-Object { $_.TrimStart().StartsWith("{") }) | Select-Object -First 1
    $sbAdded = @(($sbLine | ConvertFrom-Json).Changes | Where-Object { $_.Kind -eq "added" -and $_.Input -eq "JOY_BTN33" })
    Assert-True ($sbAdded.Count -eq 4) ("sync diff should report the four new binds: " + $sbDiffRun.Output)
    Assert-True (@($sbAdded | ForEach-Object { $_.NewRelationName } | Sort-Object -Unique).Count -eq 2) ("the new binds on one button should share a new relation, the aircraft's second command another: " + (($sbAdded | ForEach-Object { $_.Plane + "=" + $_.NewRelationName }) -join ", "))
    $sbChoices = Join-Path $sbRoot "choices.json"
    [System.IO.File]::WriteAllText($sbChoices, (ConvertTo-Json @{ Choices = @($sbAdded | ForEach-Object { @{ Id = $_.Id; Target = "new"; Name = $_.NewRelationName } }) } -Depth 5), $sbUtf8)
    $sbApply = Run-Engine @("--auto-add-db-items", "false", "--profile", $sbSync, "sync", "apply", "--game", "DCS", "--path", $sbGame, "--choices", $sbChoices)
    Assert-True ($sbApply.ExitCode -eq 0) ("sync apply failed: " + $sbApply.Output)
    $sbNew = @(Get-SbRelations $sbSync | Where-Object { $_.Bind.JButton -eq "JOY_BTN33" })
    Assert-True ($sbNew.Count -eq 2) ("the take-over should make two relations on the new button, not one per aircraft: " + (($sbNew | ForEach-Object { $_.Name }) -join ", "))
    Assert-True ((Get-SbCommands $sbNew).Count -eq 4) "the take-over must bring in all four binds."
    $sbAgain = Run-Engine @("--auto-add-db-items", "false", "--profile", $sbSync, "sync", "diff", "--game", "DCS", "--path", $sbGame, "--text")
    Assert-Match $sbAgain.Output "Changes: 0" "after the take-over nothing is offered again."

    # ---- import of a split profile's own export
    $sbTwin = "Same Stick Two {44444444-2222-3333-4444-5555555555AA}"
    $sbSplit = Join-Path $sbRoot "split.pr0file"
    $sbSplitGame = Join-Path $sbRoot "split-saved-games"
    foreach ($s in @(
        @("My Trigger", "d_t1:F-14;DCS:d_t2:AJS37", $sbStick, "JOY_BTN20"), @("My Trigger (2)", "d_t2:AJS37", $sbTwin, "JOY_BTN20"),
        @("Trim Left", "d_l1:F-14", $sbStick, "JOY_BTN21"), @("Trim Left (2)", "d_l2:AJS37", $sbStick, "JOY_BTN21"), @("Trim Left (3)", "d_l3:M-2000C", $sbStick, "JOY_BTN21"),
        @("A10 - DMS Down", "d_dms:A-10C II", $sbStick, "JOY_BTN22"), @("Radar Elevation Down", "d_radar:F-15C", $sbStick, "JOY_BTN22"))) {
        $add = Run-Engine (@("--auto-add-db-items", "false", "--profile", $sbSplit, "relations", "add", $s[0], "--button") + @(("DCS:" + $s[1]) -split ";" | ForEach-Object { "--node"; $_ }) + @("--device", $s[2], "--input", $s[3], "--text"))
        Assert-True ($add.ExitCode -eq 0) ("relations add " + $s[0] + " failed: " + $add.Output)
    }
    $sbExtra = Run-Engine @("--auto-add-db-items", "false", "--profile", $sbSplit, "binds", "extra", "add", "My Trigger", "--device", $sbTwin, "--input", "JOY_BTN20", "--text")
    Assert-True ($sbExtra.ExitCode -eq 0) ("binds extra add failed: " + $sbExtra.Output)
    $sbSplitBefore = @(Get-SbCommands (Get-SbRelations $sbSplit) | Sort-Object -Unique)
    $sbSplitDry = Run-Engine @("--auto-add-db-items", "false", "--profile", $sbSplit, "relations", "merge-copies", "--dry-run", "--text")
    Assert-Match $sbSplitDry.Output "My Trigger \| Same Stick Two" ("merge-copies should find the copy beside a relation with several inputs: " + $sbSplitDry.Output)
    Assert-True ((Run-Engine @("--auto-add-db-items", "false", "--profile", $sbSplit, "dcs", "export", $sbSplitGame, "--text")).ExitCode -eq 0) "dcs export of the split profile failed."
    $sbBack = Join-Path $sbRoot "split-back.pr0file"
    $sbBackRun = Run-Engine @("--auto-add-db-items", "false", "--profile", $sbBack, "dcs", "import", $sbSplitGame, "--confirm", "false", "--text")
    Assert-True ($sbBackRun.ExitCode -eq 0) ("dcs import of the split profile's export failed: " + $sbBackRun.Output)
    $sbBackRel = Get-SbRelations $sbBack
    $sbBackNames = ($sbBackRel | ForEach-Object { $_.Name + "=" + $_.Bind.JButton }) -join ", "
    Assert-Match $sbBackRun.Output "Relations Of One Button Put Together: [1-9]" "the import should say that it put relations together."
    Assert-True (@($sbBackRel | Where-Object { $_.Bind.JButton -eq "JOY_BTN21" }).Count -eq 1 -and @($sbBackRel | Where-Object { $_.Name -eq "Trim Left" }).Count -eq 1) ("the split trim should come back as one relation with its name: " + $sbBackNames)
    Assert-True (@($sbBackRel | Where-Object { $_.Name -like "My Trigger (*" }).Count -eq 0) ("no numbered copy beside a relation that does the same: " + $sbBackNames)
    Assert-True (@($sbBackRel | Where-Object { $_.Bind.JButton -eq "JOY_BTN22" }).Count -eq 2) ("the user's own split of a button must stay: " + $sbBackNames)
    Assert-SetEquivalent @(Get-SbCommands $sbBackRel | Sort-Object -Unique) $sbSplitBefore "the import must keep every command of every aircraft"

    # ---- names JoyPro 1 wrote: the modifier in front ("IGM§Seat Up")
    $sbOldName = Join-Path $sbRoot "oldnames.pr0file"
    $sbSign = [string][char]0xA7
    foreach ($s in @(@("Seat Up", "d_seat1:F-14"), @("IGM${sbSign}Seat Up", "d_seat2:AJS37"), @("IGM${sbSign}Seat Up (2)", "d_seat3:M-2000C"), @("IGM${sbSign}Boat Switch", "d_boat:F-14"))) {
        $add = Run-Engine @("--auto-add-db-items", "false", "--profile", $sbOldName, "relations", "add", $s[0], "--button", "--node", ("DCS:" + $s[1]), "--device", $sbStick, "--input", "JOY_BTN30", "--text")
        Assert-True ($add.ExitCode -eq 0) ("relations add " + $s[0] + " failed: " + $add.Output)
    }
    Assert-SetEquivalent @(Get-SbRelations $sbOldName | ForEach-Object { $_.Name }) @("Seat Up", "Seat Up (IGM)", "Seat Up (IGM) (2)", "Boat Switch (IGM)") "a name with JoyPro 1's modifier in front is shown as a readable name"

    # The same action with the same modifier on two sticks: the names tell the sticks apart, and a merge keeps both inputs.
    $sbTwo = Join-Path $sbRoot "twosticks.pr0file"
    $sbOther = "FFB-Bridge Pro Joystick {E83D39D0-F4C4-11F1-8001-444553540000}"
    foreach ($s in @(@("Seat Up", "d_seat1:F-14", $sbStick), @("IGM${sbSign}Seat Up", "d_seat1:F-14", $sbOther), @("IGM${sbSign}Seat Up (2)", "d_seat2:AJS37", $sbOther))) {
        $add = Run-Engine @("--auto-add-db-items", "false", "--profile", $sbTwo, "relations", "add", $s[0], "--button", "--node", ("DCS:" + $s[1]), "--device", $s[2], "--input", "JOY_BTN21", "--text")
        Assert-True ($add.ExitCode -eq 0) ("relations add " + $s[0] + " failed: " + $add.Output)
    }
    $sbNames = @(Get-SbRelations $sbTwo | ForEach-Object { $_.Name })
    Assert-SetEquivalent $sbNames @("Seat Up", "Seat Up (FFB-Bridge Pro Joystick)", "Seat Up (FFB-Bridge Pro Joystick) (2)") "the same action on a second stick is named after the stick"
    Assert-True ((Run-Engine @("--profile", $sbTwo, "relations", "group", "add", $sbNames[0], "Cockpit")).ExitCode -eq 0) "group add failed."
    $sbJoin = Run-Engine (@("--auto-add-db-items", "false", "--profile", $sbTwo, "relations", "mass", "merge", "Seat Up") + @($sbNames | ForEach-Object { "--relation"; $_ }) + @("--text"))
    Assert-True ($sbJoin.ExitCode -eq 0) ("relations mass merge failed: " + $sbJoin.Output)
    $sbJoined = @(Get-SbRelations $sbTwo)
    Assert-True ($sbJoined.Count -eq 1 -and $sbJoined[0].Name -eq "Seat Up" -and $sbJoined[0].Bind.Joystick -eq $sbStick -and @($sbJoined[0].Bind.ExtraBinds).Count -eq 1 -and @($sbJoined[0].Bind.ExtraBinds)[0].Joystick -eq $sbOther) ("merging the same action of two sticks must keep both inputs: " + ($sbJoined | ConvertTo-Json -Depth 8 -Compress))
    Assert-True (@($sbJoined[0].Groups) -contains "Cockpit") "merging relations must keep their groups."

    # ---- clean-up
    $sbClean = Join-Path $sbRoot "clean.pr0file"
    $sbSetup = @(
        @("Hat Up", "d_one:F-14", "JOY_BTN5"), @("Hat Up (2)", "d_two:AJS37", "JOY_BTN5"), @("Hat Up (3)", "d_three:F-14", "JOY_BTN5"), @("Hat Up (4)", "d_four:M-2000C", "JOY_BTN5"),
        @("Target Management Switch - Down", ($sbF16 + ":F-16C_50"), "JOY_BTN5"),
        @("A10 - DMS Down", "d_dms:A-10C II", "JOY_BTN9"), @("Radar Elevation Down", "d_radar:F-15C", "JOY_BTN9"),
        @("Hat Up (5)", "d_five:F-15E", "JOY_BTN6"),
        @("Kneeboard previous", "d_knee:F-14", "JOY_BTN49"), @("End mission", "d51pnilunilcdnilvdnilvpnilvunil:UiLayer", "JOY_BTN49"))
    foreach ($s in $sbSetup) {
        $add = Run-Engine @("--auto-add-db-items", "false", "--profile", $sbClean, "relations", "add", $s[0], "--button", "--node", ("DCS:" + $s[1]), "--device", $sbStick, "--input", $s[2], "--text")
        Assert-True ($add.ExitCode -eq 0) ("relations add " + $s[0] + " failed: " + $add.Output)
    }
    foreach ($s in @(@("Knob", "a_one:F-14", "0"), @("Knob (2)", "a_two:AJS37", "0.2"), @("Knob (3)", "a_three:M-2000C", "0"))) {
        Run-Engine @("--auto-add-db-items", "false", "--profile", $sbClean, "relations", "add", $s[0], "--axis", "--node", ("DCS:" + $s[1]), "--device", $sbStick, "--input", "JOY_Z", "--text") | Out-Null
        if ($s[2] -ne "0") { Run-Engine @("--auto-add-db-items", "false", "--profile", $sbClean, "binds", "set", $s[0], "--curvature", $s[2], "--text") | Out-Null }
    }
    $sbBefore = Get-SbCommands (Get-SbRelations $sbClean)
    $sbDry = Run-Engine @("--auto-add-db-items", "false", "--profile", $sbClean, "relations", "merge-copies", "--dry-run", "--text")
    Assert-Match $sbDry.Output "Families: 2 \(dry run" ("merge-copies should find the hat and the knob: " + $sbDry.Output)
    $sbMerge = Run-Engine @("--auto-add-db-items", "false", "--profile", $sbClean, "relations", "merge-copies", "--text")
    Assert-True ($sbMerge.ExitCode -eq 0) ("relations merge-copies failed: " + $sbMerge.Output)
    $sbAfter = Get-SbRelations $sbClean
    # 'Hat Up' takes (2), (4) and the one named after a DCS command; (3) is a second command of the F-14 and stays.
    Assert-SetEquivalent @($sbAfter | ForEach-Object { $_.Name }) @("Hat Up", "Hat Up (3)", "Hat Up (5)", "A10 - DMS Down", "Radar Elevation Down", "Knob", "Knob (2)", "Kneeboard previous", "End mission") "merge-copies must keep the user's split button, another button, another tuning, an aircraft's second command and a UI layer command"
    Assert-SetEquivalent (Get-SbCommands $sbAfter) $sbBefore "merge-copies must keep every command of every aircraft on its input"
    Assert-Match (Run-Engine @("--auto-add-db-items", "false", "--profile", $sbClean, "relations", "merge-copies", "--dry-run", "--text")).Output "Families: 0" "merge-copies must have nothing left to do."
}
finally {
    $env:JOYPRO_DATA_DIR = $sbPreviousData
}
