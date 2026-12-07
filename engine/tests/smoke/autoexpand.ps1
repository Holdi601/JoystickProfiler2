# Automatic expand (docs/relation-builder.md#automatic-expand, engine relations expand auto / targets --known): a sandbox DCS
# install (fake folder, two modules) and an F-16C + F/A-18C profile laid out by the Setup wizard on the fake pit
# tests\fixtures\setupwizard\vkb-virpil.tsv (three relations renamed, a group of his). The first look writes the baseline
# (nothing is new). Then a game update: a new module the function catalog does not know (XF-77, its command list from the
# game, every id new: EngineCatalogFallback) and new commands of the F-16C (commands the F/A-18C has). The look says what
# is new, the automatic expand applies the sure lines (his relations keep names, binds, groups; nothing else of the
# aircraft is touched), leaves the rest in a review plan, the overlay map has the new aircraft's binds, and one undo
# gives the profile back byte for byte. A second look finds nothing new. Falcon BMS installed later: the game is
# expanded too. Nothing is written into a game folder (the sandbox).
# Dot-sourced by engine_smoke_test.ps1 (Run-Engine, Assert-*, $tempDir, $engineDir). Needs the DCS and BMS game lists.

$aeDir = Join-Path $tempDir "autoexpand"
$aeData = Join-Path $aeDir "data"
New-Item -Path $aeData -ItemType Directory -Force | Out-Null
$aePrevious = @{ Data = $env:JOYPRO_DATA_DIR; Devices = $env:JOYPRO_FAKE_DEVICES; Detection = $env:JOYPRO_INSTALL_DETECTION; Kb = $env:JOYPRO_DEVICE_KB; Installed = $env:JOYPRO_TEST_ASSUME_INSTALLED }
$env:JOYPRO_DATA_DIR = $aeData
$env:JOYPRO_INSTALL_DETECTION = "off"
# (the smoke counts every game as installed; here only the fake installs are, so a later install is new)
$env:JOYPRO_TEST_ASSUME_INSTALLED = $null
$env:JOYPRO_DEVICE_KB = ""
$env:JOYPRO_FAKE_DEVICES = Join-Path $engineDir "tests\fixtures\setupwizard\vkb-virpil.tsv"

function Get-AeJson([string]$text) {
    $start = $text.IndexOf('{')
    $end = $text.LastIndexOf('}')
    Assert-True ($start -ge 0 -and $end -gt $start) ("autoexpand: no JSON in the output: " + $text)
    return $text.Substring($start, $end - $start + 1) | ConvertFrom-Json
}

# A module folder of the fake DCS install (entry.lua with the input profile name JoyPro's lists use).
function New-AeModule([string]$install, [string]$folder, [string]$plane, [string]$name) {
    $module = Join-Path $install ("Mods\aircraft\" + $folder)
    New-Item -Path $module -ItemType Directory -Force | Out-Null
    [IO.File]::WriteAllText((Join-Path $module "entry.lua"), "declare_plugin(`"" + $folder + "`", {`r`n  displayName = _(`"" + $name + "`"),`r`n  InputProfiles = {`r`n    [`"" + $plane + "`"] = current_mod_path .. '/Input/" + $plane + "',`r`n  },`r`n})`r`n")
}

# name -> "device|input|modifiers|groups" and name -> the actions of every aircraft but $skipPlane.
function Get-AeState([string]$profilePath, [string[]]$skipPlanes) {
    $file = Join-Path $aeDir ("state-" + [Guid]::NewGuid().ToString("N") + ".json")
    $r = Run-Engine @("--profile", $profilePath, "relations", "export", $file)
    Assert-True ($r.ExitCode -eq 0) ("relations export failed: " + $r.Output)
    $doc = [IO.File]::ReadAllText($file) | ConvertFrom-Json
    $binds = @{}
    $nodes = @{}
    foreach ($rel in @($doc.Relations)) {
        $b = $rel.Bind
        $binds[$rel.Name] = if ($null -eq $b) { "|||" + (@($rel.Groups) -join ",") } else { [string]$b.Joystick + "|" + [string]$b.JAxis + [string]$b.JButton + "|" + (@($b.AllReformers) -join "+") + "|" + (@($rel.Groups) -join ",") }
        $keys = @()
        foreach ($n in @($rel.Nodes)) {
            if ($n.Game -eq "DCS") {
                foreach ($p in $n.Aircraft.PSObject.Properties) { if ($skipPlanes -notcontains $p.Name -and $p.Value) { $keys += ("DCS:" + $n.Id + ":" + $p.Name) } }
            }
            elseif ($skipPlanes -notcontains $n.Game) { $keys += ($n.Game + ":" + $n.Id) }
        }
        $nodes[$rel.Name] = (@($keys | Sort-Object) -join ";")
    }
    Remove-Item $file -Force
    return [PSCustomObject]@{ Binds = $binds; Nodes = $nodes; Count = @($doc.Relations).Count; Doc = $doc }
}

# A DCS command list under a new aircraft name, every id new (relationexpand.ps1 New-ExpandSyntheticList).
function New-AeSyntheticList([string]$source, [string]$target, [int]$seed) {
    $random = New-Object System.Random $seed
    $used = @{}
    $moved = @{}
    $text = [regex]::Replace([IO.File]::ReadAllText($source), "<td>([ad][0-9a-z-]+)</td>(\s*</tr>)", {
        param($m)
        $id = $m.Groups[1].Value
        if (-not $moved.ContainsKey($id)) {
            do { $fresh = $id.Substring(0, 1) + $random.Next(70000, 99999) + "pnilunilcd" + $random.Next(60, 99) + "vd1vpnilvunil" } while ($used.ContainsKey($fresh))
            $used[$fresh] = $true
            $moved[$id] = $fresh
        }
        "<td>" + $moved[$id] + "</td>" + $m.Groups[2].Value
    })
    [IO.File]::WriteAllText($target, $text)
}

try {
    # The game lists as reading the controls writes them (<data>\GameData\DB\DCS) and a fake DCS install with the F-16C
    # and the F/A-18C.
    $aeLists = Join-Path $aeData "GameData\DB\DCS"
    New-Item -Path $aeLists -ItemType Directory -Force | Out-Null
    Copy-Item (Join-Path (Split-Path -Parent $script:EngineExe) "DB\DCS\*") $aeLists -Force
    $aeInstall = Join-Path $aeDir "DCS World"
    New-Item -Path (Join-Path $aeInstall "bin") -ItemType Directory -Force | Out-Null
    [IO.File]::WriteAllText((Join-Path $aeInstall "bin\DCS.exe"), "")
    New-AeModule $aeInstall "F-16C" "F-16C_50" "F-16C Viper"
    New-AeModule $aeInstall "FA-18C" "FA-18C_hornet" "F/A-18C Hornet"
    $aeSet = Run-Engine @("games", "install", "set", "DCS", $aeInstall)
    Assert-True ($aeSet.ExitCode -eq 0) ("games install set DCS failed: " + $aeSet.Output)

    # The user's profile: the F-16C and the F/A-18C by the Setup wizard, his names and a group of his.
    $aeProfile = Join-Path $aeDir "pilot.pr0file"
    Assert-True ((Run-Engine @("profile", "new", $aeProfile)).ExitCode -eq 0) "profile new failed."
    $aeSetupPlan = Join-Path $aeDir "setup.json"
    $aeSetup = Run-Engine @("--profile", $aeProfile, "setup", "plan", "--games", "DCS", "--only-aircraft", "F-16C_50,FA-18C_hornet", "--priorities", "F-16C_50,FA-18C_hornet", "--modifiers", "1", "--out-plan", $aeSetupPlan)
    Assert-True ($aeSetup.ExitCode -eq 0) ("setup plan failed: " + $aeSetup.Output)
    Assert-True ((Run-Engine @("--profile", $aeProfile, "setup", "apply", "--plan", $aeSetupPlan)).ExitCode -eq 0) "setup apply failed."
    foreach ($pair in @(@("Landing gear up", "My Gear UP"), @("Weapon release", "Pickle"), @("Pitch", "Stick Pitch"))) {
        Assert-True ((Run-Engine @("--profile", $aeProfile, "relations", "rename", $pair[0], $pair[1])).ExitCode -eq 0) ("rename " + $pair[0] + " failed.")
    }
    Assert-True ((Run-Engine @("--profile", $aeProfile, "relations", "group", "add", "Pickle", "My weapons")).ExitCode -eq 0) "group add failed."
    $aeKnown = Join-Path $aeDir "known.json"

    # The first look: the baseline, nothing is new (the F/A-18C is in the profile, nothing else installed).
    $aeLook = Run-Engine @("--profile", $aeProfile, "relations", "expand", "targets", "--known", $aeKnown)
    Assert-True ($aeLook.ExitCode -eq 0) ("targets --known failed: " + $aeLook.Output)
    $aeLookJson = Get-AeJson $aeLook.Output
    Assert-True ($aeLookJson.AutoExpand.Baseline -eq $true) "the first look did not write the baseline."
    Assert-True (Test-Path $aeKnown) "the baseline file is missing."
    Assert-True (@($aeLookJson.AutoExpand.Changes).Count -eq 0) "the baseline found something new."
    $aeKnownDoc = [IO.File]::ReadAllText($aeKnown) | ConvertFrom-Json
    Assert-True (@($aeKnownDoc.Installed) -contains "DCS|F-16C_50") ("the baseline lacks the installed F-16C: " + (@($aeKnownDoc.Installed) -join ", "))
    Assert-True (@($aeKnownDoc.Targets | Where-Object { $_.Target -eq "DCS|F-16C_50" -and @($_.Ids).Count -gt 500 }).Count -eq 1) "the baseline lacks the F-16C's command ids."
    $aeKnownStamp = (Get-Item $aeKnown).LastWriteTimeUtc
    $aeAgain = Get-AeJson (Run-Engine @("--profile", $aeProfile, "relations", "expand", "targets", "--known", $aeKnown)).Output
    Assert-True ($aeAgain.AutoExpand.Baseline -eq $false -and @($aeAgain.AutoExpand.Changes).Count -eq 0) "the second look found something new."
    Assert-True ((Get-Item $aeKnown).LastWriteTimeUtc -eq $aeKnownStamp) "a look with nothing new rewrote the file."

    # The game update: the F-16C gets twelve commands the F/A-18C has (new ids), and a new module XF-77 arrives (installed,
    # its list read; the function catalog does not know it).
    $aeF16List = Join-Path $aeLists "F-16C_50.html"
    $aeHornet = [IO.File]::ReadAllText((Join-Path $aeLists "FA-18C_hornet.html"))
    $aeWanted = @("Wheel Brake Left", "Wheel Brake Right", "Launch Bar Control Switch - EXTEND", "Launch Bar Control Switch - RETRACT", "Wing Fold Control Handle - FOLD", "Wing Fold Control Handle - SPREAD",
        "Select Gun", "Select Sidewinder", "Select AMRAAM", "T/O TRIM Button", "Fuel Dump Switch - ON/OFF", "Pilot Salute")
    $aeRandom = New-Object System.Random 5
    $aeNewIds = @()
    $aeRows = ""
    foreach ($m in [regex]::Matches($aeHornet, "(\s*<tr>\s*<td>[^<]*</td>\s*<td>([^<]*)</td>\s*<td>[^<]*</td>\s*<td>)([ad][0-9a-z.-]+)(</td>\s*</tr>)")) {
        if ($aeWanted -notcontains $m.Groups[2].Value) { continue }
        $old = $m.Groups[3].Value
        $fresh = if ($old.StartsWith("a")) { "a" + $aeRandom.Next(7000, 9999) + "cdnil" } else { "d" + $aeRandom.Next(70000, 99999) + "pnilunilcd" + $aeRandom.Next(60, 99) + "vd1vpnilvunil" }
        $aeNewIds += $fresh
        $aeRows += $m.Groups[1].Value + $fresh + $m.Groups[4].Value
    }
    Assert-True ($aeNewIds.Count -eq 12) ("the F/A-18C rows for the F-16C update: " + $aeNewIds.Count)
    $aeF16Text = [IO.File]::ReadAllText($aeF16List)
    $aeEnd = $aeF16Text.LastIndexOf("</table>")
    [IO.File]::WriteAllText($aeF16List, $aeF16Text.Substring(0, $aeEnd) + $aeRows.TrimStart("`r", "`n") + "`r`n    " + $aeF16Text.Substring($aeEnd))
    New-AeSyntheticList (Join-Path $aeLists "FA-18C_hornet.html") (Join-Path $aeLists "XF-77_Seahawk.html") 7
    New-AeModule $aeInstall "XF-77" "XF-77_Seahawk" "XF-77 Seahawk"

    # The look says what is new and leaves the file for the automatic expand.
    $aeLook = Get-AeJson (Run-Engine @("--profile", $aeProfile, "relations", "expand", "targets", "--known", $aeKnown)).Output
    $aeChanges = @($aeLook.AutoExpand.Changes)
    Assert-True (@($aeChanges | Where-Object { $_.Target -eq "DCS|XF-77_Seahawk" -and $_.Kind -eq "new-target" }).Count -eq 1) ("the new module was not noticed: " + ($aeChanges | ConvertTo-Json -Compress -Depth 4))
    $aeF16Change = @($aeChanges | Where-Object { $_.Target -eq "DCS|F-16C_50" -and $_.Kind -eq "new-commands" })
    Assert-True ($aeF16Change.Count -eq 1 -and $aeF16Change[0].Count -eq 12) ("the F-16C's new commands were not noticed: " + ($aeChanges | ConvertTo-Json -Compress -Depth 4))
    Assert-True ($aeChanges.Count -eq 2) ("more than the update was found new: " + (@($aeChanges | ForEach-Object { $_.Target }) -join ", "))
    Assert-True ((Get-Item $aeKnown).LastWriteTimeUtc -eq $aeKnownStamp) "the look recorded the new things before the automatic expand ran."

    # The automatic expand: one history version, his relations unchanged, the sure lines applied, the rest open.
    $aeBefore = Get-AeState $aeProfile @("XF-77_Seahawk", "F-16C_50")
    $aeBeforeF16 = Get-AeState $aeProfile @("XF-77_Seahawk", "FA-18C_hornet")
    $aeHashBefore = (Get-FileHash $aeProfile).Hash
    $aeRun = Run-Engine @("--profile", $aeProfile, "--history-note", "Automatic expand", "relations", "expand", "auto", "--known", $aeKnown)
    Assert-True ($aeRun.ExitCode -eq 0) ("relations expand auto failed: " + $aeRun.Output)
    $aeResult = Get-AeJson $aeRun.Output
    Assert-True ($aeResult.Changed -eq $true -and $aeResult.Baseline -eq $false) "the automatic expand changed nothing."
    $aeXf = @($aeResult.Targets | Where-Object { $_.Target -eq "DCS|XF-77_Seahawk" })[0]
    $aeF16 = @($aeResult.Targets | Where-Object { $_.Target -eq "DCS|F-16C_50" })[0]
    Write-Host ("  autoexpand: XF-77 placed " + $aeXf.Placed + ", joined " + $aeXf.Joined + ", created " + $aeXf.Created + ", to check " + $aeXf.ToCheck + ", not placed " + $aeXf.NotPlaced + "; F-16C placed " + $aeF16.Placed + ", to check " + $aeF16.ToCheck)
    Assert-True ($aeXf.Placed -ge 60 -and $aeXf.Joined -ge 50) ("too little of the XF-77 was placed: " + ($aeXf | ConvertTo-Json -Compress))
    Assert-True ($aeResult.Games -contains "DCS") "the result does not name DCS for the export."
    $aeAfter = Get-AeState $aeProfile @("XF-77_Seahawk", "F-16C_50")
    foreach ($name in $aeBefore.Binds.Keys) {
        Assert-True ($aeAfter.Binds.ContainsKey($name)) ("the relation '" + $name + "' was renamed or removed.")
        Assert-True ($aeAfter.Binds[$name] -eq $aeBefore.Binds[$name]) ("the bind, modifiers or groups of '" + $name + "' changed: " + $aeBefore.Binds[$name] + " -> " + $aeAfter.Binds[$name])
        Assert-True ($aeAfter.Nodes[$name] -eq $aeBefore.Nodes[$name]) ("the actions of '" + $name + "' for its other aircraft changed.")
    }
    # His relations got the new aircraft on their own inputs (Pickle stays on the stick, the gear on his button).
    foreach ($name in @("Pickle", "Stick Pitch", "My Gear UP", "Roll")) {
        Assert-Match (Run-Engine @("--profile", $aeProfile, "relations", "show", $name, "--text")).Output "aircraft=.*XF-77_Seahawk" ("'" + $name + "' did not get the XF-77's command.")
    }
    # The F-16C: only its new commands joined anything; nothing else of the F-16C moved.
    $aeAfterF16 = Get-AeState $aeProfile @("XF-77_Seahawk", "FA-18C_hornet")
    foreach ($name in $aeAfterF16.Nodes.Keys) {
        $was = if ($aeBeforeF16.Nodes.ContainsKey($name)) { @($aeBeforeF16.Nodes[$name] -split ";" | Where-Object { $_ -like "DCS:*:F-16C_50" }) } else { @() }
        $now = @($aeAfterF16.Nodes[$name] -split ";" | Where-Object { $_ -like "DCS:*:F-16C_50" })
        foreach ($key in $was) { Assert-True ($now -contains $key) ("'" + $name + "' lost its F-16C action " + $key) }
        foreach ($key in $now) {
            if ($was -contains $key) { continue }
            $id = $key.Substring(4, $key.Length - 4 - ":F-16C_50".Length)
            Assert-True ($aeNewIds -contains $id) ("'" + $name + "' got an F-16C action that is not one of the new commands: " + $key)
        }
    }
    # What is open is in the review plan: nothing of it was applied, and nothing sure was left open.
    if ($aeXf.ReviewPlan) {
        Assert-True (Test-Path $aeXf.ReviewPlan) "the review plan is missing."
        $aeReview = [IO.File]::ReadAllText($aeXf.ReviewPlan) | ConvertFrom-Json
        Assert-True (@($aeReview.Lines).Count -eq @($aeXf.Open).Count) "the review plan does not hold the open lines."
        foreach ($line in @($aeReview.Lines)) {
            Assert-True (-not ($line.Kind -ne "unplaced" -and $line.Selected -and $line.Confidence -eq "high" -and [string]::IsNullOrEmpty($line.Conflict))) ("a sure line was left open: " + $line.Relation)
            if ($line.Kind -eq "new") { Assert-True (-not $aeAfter.Binds.ContainsKey($line.Relation)) ("an open new relation was created: " + $line.Relation) }
        }
    }
    Assert-Match (Run-Engine @("--profile", $aeProfile, "relations", "conflicts", "--text")).Output "Inputs that do two things: 0" "the automatic expand made an input do two things."
    Assert-Match (Run-Engine @("--profile", $aeProfile, "profile", "history", "--text")).Output "change\s+Automatic expand" "the automatic expand is not one named history version."

    # The new aircraft's layouts: the overlay / HUD map has its binds, the cheat sheet of the stick is drawn.
    $aeOverlay = Run-Engine @("--profile", $aeProfile, "overlay", "map", "--plane", "XF-77_Seahawk", "--text")
    Assert-True ([int]([regex]::Match($aeOverlay.Output, "Buttons: (\d+)").Groups[1].Value) -ge 20) ("the overlay map of the XF-77 has too few binds: " + $aeOverlay.Output.Substring(0, [Math]::Min(300, $aeOverlay.Output.Length)))
    $aeStick = "VKB-Sim Gunfighter Modern Combat Pro Twist {5e7b0c10-0000-0000-0000-000000000001}"
    $aeSuggest = Run-Engine @("layout", "suggest", "--device", $aeStick, "--apply", "false", "--text")
    $aeLayout = [regex]::Match($aeSuggest.Output, "Layout: (.+\.layout)").Groups[1].Value.Trim()
    Assert-True ($aeLayout.Length -gt 0 -and (Test-Path $aeLayout)) ("no layout for the stick: " + $aeSuggest.Output)
    $aeSheets = Join-Path $aeDir "sheets"
    $aeRender = Run-Engine @("--profile", $aeProfile, "layout", "render", "--device", $aeStick, "--layout-map", ($aeStick + "=" + $aeLayout), "--game", "DCS", "--plane", "XF-77_Seahawk",
        "--include-overview", "false", "--include-planes", "true", "--path", $aeSheets, "--text")
    Assert-True ($aeRender.ExitCode -eq 0) ("the XF-77's cheat sheet failed: " + $aeRender.Output)
    Assert-True (@(Get-ChildItem -Path $aeSheets -Recurse -Filter "*.png" | Where-Object { $_.FullName -match "XF-77" -and $_.Length -gt 1000 }).Count -ge 1) "no cheat sheet of the XF-77 was drawn."

    # Nothing new on the next look; the new aircraft is in the profile now.
    $aeLook = Get-AeJson (Run-Engine @("--profile", $aeProfile, "relations", "expand", "targets", "--known", $aeKnown)).Output
    Assert-True (@($aeLook.AutoExpand.Changes).Count -eq 0) ("the next look found something new again: " + (@($aeLook.AutoExpand.Changes | ForEach-Object { $_.Target }) -join ", "))
    Assert-True (@($aeLook.NewTargets) -notcontains "DCS|XF-77_Seahawk") "the XF-77 is still new after the automatic expand."

    # One undo gives the profile back byte for byte. The profile load of the run switched the new aircraft on in the
    # relations whose commands it shares ("Updated to the new command lists", a step of its own before the expand):
    # one undo takes back the expand, the next one that step.
    $aeUndo = Run-Engine @("--profile", $aeProfile, "profile", "history", "undo", "--text")
    Assert-True ($aeUndo.ExitCode -eq 0) ("undo failed: " + $aeUndo.Output)
    $aeHashUndone = (Get-FileHash $aeProfile).Hash
    if ($aeHashUndone -ne $aeHashBefore) {
        Assert-Match (Run-Engine @("--profile", $aeProfile, "profile", "history", "--text")).Output "Undo: Updated to the new command lists" "the undo did not give the profile back as it was before the automatic expand."
        Assert-True ((Run-Engine @("--profile", $aeProfile, "profile", "history", "undo", "--text")).ExitCode -eq 0) "the second undo failed."
        Assert-True ((Get-FileHash $aeProfile).Hash -eq $aeHashBefore) "the undo did not give the profile back byte for byte."
        Assert-True ((Run-Engine @("--profile", $aeProfile, "profile", "history", "redo", "--text")).ExitCode -eq 0) "the redo failed."
        Assert-True ((Get-FileHash $aeProfile).Hash -eq $aeHashUndone) "the redo did not give the command-list step back."
    }
    # (taken back stays taken back: the automatic expand does not do it again)
    $aeAgain = Get-AeJson (Run-Engine @("--profile", $aeProfile, "relations", "expand", "auto", "--known", $aeKnown)).Output
    Assert-True (@($aeAgain.Changes).Count -eq 0 -and $aeAgain.Changed -eq $false) "the automatic expand did the undone expand again."
    Assert-True ((Get-FileHash $aeProfile).Hash -eq $aeHashUndone) "a run with nothing new changed the profile."

    # Another game: Falcon BMS installed later (fake folder) is expanded too.
    $aeBms = Join-Path $aeDir "Falcon BMS 4.38"
    New-Item -Path (Join-Path $aeBms "Bin\x64") -ItemType Directory -Force | Out-Null
    [IO.File]::WriteAllText((Join-Path $aeBms "Bin\x64\Falcon BMS.exe"), "")
    [IO.File]::WriteAllText((Join-Path $aeBms "Launcher.exe"), "")
    Assert-True ((Run-Engine @("games", "install", "set", "FalconBMS", $aeBms)).ExitCode -eq 0) "games install set FalconBMS failed."
    $aeLook = Get-AeJson (Run-Engine @("--profile", $aeProfile, "relations", "expand", "targets", "--known", $aeKnown)).Output
    Assert-True (@($aeLook.AutoExpand.Changes | Where-Object { $_.Target -eq "FalconBMS|FalconBMS" -and $_.Kind -eq "new-target" }).Count -eq 1) "the newly installed Falcon BMS was not noticed."
    $aeBmsBefore = Get-AeState $aeProfile @("FalconBMS")
    $aeBmsRun = Get-AeJson (Run-Engine @("--profile", $aeProfile, "relations", "expand", "auto", "--known", $aeKnown)).Output
    $aeBmsTarget = @($aeBmsRun.Targets | Where-Object { $_.Target -eq "FalconBMS|FalconBMS" })[0]
    Write-Host ("  autoexpand: Falcon BMS placed " + $aeBmsTarget.Placed + ", to check " + $aeBmsTarget.ToCheck + ", not placed " + $aeBmsTarget.NotPlaced)
    Assert-True ($aeBmsTarget.Placed -ge 30) ("too little of Falcon BMS was placed: " + ($aeBmsTarget | ConvertTo-Json -Compress))
    $aeBmsAfter = Get-AeState $aeProfile @("FalconBMS")
    foreach ($name in $aeBmsBefore.Binds.Keys) {
        Assert-True ($aeBmsAfter.Binds[$name] -eq $aeBmsBefore.Binds[$name] -and $aeBmsAfter.Nodes[$name] -eq $aeBmsBefore.Nodes[$name]) ("Falcon BMS: '" + $name + "' changed.")
    }
    Assert-Match (Run-Engine @("--profile", $aeProfile, "relations", "show", "Pickle", "--text")).Output "FalconBMS" "'Pickle' did not get Falcon BMS's command."

    # --baseline: the file as the games are now, the profile untouched.
    $aeHash = (Get-FileHash $aeProfile).Hash
    $aeBase = Get-AeJson (Run-Engine @("--profile", $aeProfile, "relations", "expand", "auto", "--baseline")).Output
    Assert-True ($aeBase.Baseline -eq $true -and (Test-Path $aeBase.Known)) "relations expand auto --baseline wrote no file."
    Assert-True ($aeBase.Known -like (Join-Path $aeData "AutoExpand\*")) ("the default file is not in the JoyPro data folder: " + $aeBase.Known)
    Assert-True ((Get-FileHash $aeProfile).Hash -eq $aeHash) "--baseline changed the profile."
    Assert-True ((Run-Engine @("--profile", $aeProfile, "relations", "expand", "auto", "--what")).ExitCode -ne 0) "an unknown argument did not fail."
    Write-Host "  autoexpand: ok"
}
finally {
    $env:JOYPRO_DATA_DIR = $aePrevious.Data
    $env:JOYPRO_FAKE_DEVICES = $aePrevious.Devices
    $env:JOYPRO_INSTALL_DETECTION = $aePrevious.Detection
    $env:JOYPRO_DEVICE_KB = $aePrevious.Kb
    $env:JOYPRO_TEST_ASSUME_INSTALLED = $aePrevious.Installed
}
