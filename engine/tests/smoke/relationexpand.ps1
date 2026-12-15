# Expand my relations (docs/relation-builder.md#expand, engine relations expand): a profile with the F-16C's relations
# (made by the Setup wizard on the fake pit tests\fixtures\setupwizard\vkb-virpil.tsv, three of them renamed, one with a
# group of its own) expanded to the F/A-18C and to Falcon BMS, and an Elite Dangerous profile expanded to Star Citizen:
# shared functions join the user's relations, his names / groups / binds / modifiers stay, new relations only for
# functions no relation has, on free inputs, nothing of his moved; the plan changes nothing; --skip leaves a line out;
# Apply is one history version; a small HOTAS with a modifier keeps the modifier button free.
# Dot-sourced by engine_smoke_test.ps1 (Run-Engine, Assert-*, $tempDir, $engineDir). Needs the DCS, BMS, Elite and Star
# Citizen game lists.

$exDir = Join-Path $tempDir "relationexpand"
$exData = Join-Path $exDir "data"
New-Item -Path $exData -ItemType Directory -Force | Out-Null
$exPreviousData = $env:JOYPRO_DATA_DIR
$exPreviousDevices = $env:JOYPRO_FAKE_DEVICES
$exPreviousDetection = $env:JOYPRO_INSTALL_DETECTION
$env:JOYPRO_DATA_DIR = $exData
$env:JOYPRO_INSTALL_DETECTION = "off"
$env:JOYPRO_FAKE_DEVICES = Join-Path $engineDir "tests\fixtures\setupwizard\vkb-virpil.tsv"

# name -> "device|input|modifiers|groups" of every relation, and name -> its actions per aircraft other than $skipTarget.
function Get-ExpandState([string]$profilePath, [string]$skipPlane) {
    $file = Join-Path $exDir ("state-" + [Guid]::NewGuid().ToString("N") + ".json")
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
                foreach ($p in $n.Aircraft.PSObject.Properties) { if ($p.Name -ne $skipPlane -and $p.Value) { $keys += ("DCS:" + $n.Id + ":" + $p.Name) } }
            }
            elseif ($n.Game -ne $skipPlane) { $keys += ($n.Game + ":" + $n.Id) }
        }
        $nodes[$rel.Name] = (@($keys | Sort-Object) -join ";")
    }
    Remove-Item $file -Force
    return [PSCustomObject]@{ Binds = $binds; Nodes = $nodes; Count = @($doc.Relations).Count; Doc = $doc }
}

# Apply did exactly what was ticked: every ticked join and new relation.
function Assert-ExpandAppliedTicked([string]$output, [string]$what) {
    $j = [regex]::Match($output, "Relations Joined: (\d+) of (\d+) ticked")
    $c = [regex]::Match($output, "Relations Created: (\d+) of (\d+) ticked")
    Assert-True ($j.Success -and $c.Success) ($what + ": the apply does not say what was ticked: " + $output)
    Assert-True ($j.Groups[1].Value -eq $j.Groups[2].Value -and $c.Groups[1].Value -eq $c.Groups[2].Value) ($what + ": applied is not what was ticked: " + $j.Value + ", " + $c.Value)
}

# A DCS command list under a new aircraft name, every id new (axis 'a' / button 'd' kept), titles and categories kept:
# a module that comes out after this JoyPro (gui test ExpandRelationsRealEngineTests.SyntheticAircraft does the same).
function New-ExpandSyntheticList([string]$source, [string]$target, [int]$seed) {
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

function Assert-ExpandKeptHisRelations($before, $after, [string]$what) {
    foreach ($name in $before.Binds.Keys) {
        Assert-True ($after.Binds.ContainsKey($name)) ($what + ": the relation '" + $name + "' was renamed or removed.")
        Assert-True ($after.Binds[$name] -eq $before.Binds[$name]) ($what + ": the bind, modifiers or groups of '" + $name + "' changed: " + $before.Binds[$name] + " -> " + $after.Binds[$name])
        Assert-True ($after.Nodes[$name] -eq $before.Nodes[$name]) ($what + ": the actions of '" + $name + "' for its other aircraft changed.")
    }
}

try {
    # The user's F-16C profile: the Setup wizard's layout, then his own names and a group of his.
    $exProfile = Join-Path $exDir "f16.pr0file"
    Assert-True ((Run-Engine @("profile", "new", $exProfile)).ExitCode -eq 0) "profile new failed."
    $exPlanFile = Join-Path $exDir "f16-setup.json"
    $exSetup = Run-Engine @("--profile", $exProfile, "setup", "plan", "--games", "DCS", "--only-aircraft", "F-16C_50", "--priorities", "F-16C_50", "--modifiers", "1", "--out-plan", $exPlanFile)
    Assert-True ($exSetup.ExitCode -eq 0) ("setup plan for the F-16 failed: " + $exSetup.Output)
    Assert-True ((Run-Engine @("--profile", $exProfile, "setup", "apply", "--plan", $exPlanFile)).ExitCode -eq 0) "setup apply for the F-16 failed."
    foreach ($pair in @(@("Landing gear up", "My Gear UP"), @("Weapon release", "Pickle"), @("Pitch", "Stick Pitch"))) {
        $exRename = Run-Engine @("--profile", $exProfile, "relations", "rename", $pair[0], $pair[1])
        Assert-True ($exRename.ExitCode -eq 0) ("rename " + $pair[0] + " failed: " + $exRename.Output)
    }
    Assert-True ((Run-Engine @("--profile", $exProfile, "relations", "group", "add", "Pickle", "My weapons")).ExitCode -eq 0) "group add failed."
    $exBase = Join-Path $exDir "f16-base.pr0file"
    Copy-Item $exProfile $exBase -Force
    $exBefore = Get-ExpandState $exProfile "FA-18C_hornet"

    # The plan to the F/A-18C: changes nothing.
    $exF18Plan = Join-Path $exDir "expand-f18.json"
    $exF18 = Run-Engine @("--profile", $exProfile, "relations", "expand", "--target", "DCS:FA-18C_hornet", "--out-plan", $exF18Plan, "--text")
    Assert-True ($exF18.ExitCode -eq 0) ("relations expand to the F/A-18C failed: " + $exF18.Output)
    Assert-Match $exF18.Output "Coverage F/A-18C Hornet[^:]*: important functions 0 -> \d+ of \d+" "the coverage line is missing."
    Assert-True ((Get-FileHash $exProfile).Hash -eq (Get-FileHash $exBase).Hash) "the plan changed the profile."
    $exPlan = [IO.File]::ReadAllText($exF18Plan) | ConvertFrom-Json
    $exJoins = @($exPlan.Lines | Where-Object { $_.Kind -eq "join" -and $_.Selected })
    $exNew = @($exPlan.Lines | Where-Object { $_.Kind -eq "new" -and $_.Selected })
    Assert-True ($exJoins.Count -ge 60) ("only " + $exJoins.Count + " of the F-16's relations got the F/A-18's command.")
    # Shared functions join his relations under his names.
    foreach ($name in @("Pickle", "Stick Pitch", "My Gear UP", "Roll", "Rudder")) {
        Assert-True (@($exJoins | Where-Object { $_.Relation -eq $name -and @($_.Commands | Where-Object { $_.Plane -eq "FA-18C_hornet" }).Count -gt 0 }).Count -eq 1) ("'" + $name + "' did not get the F/A-18's command.")
    }
    foreach ($line in $exJoins) {
        Assert-True ($exBefore.Binds.ContainsKey($line.Relation)) ("a join names a relation the profile does not have: " + $line.Relation)
    }
    # New relations only for what no relation of his has: unique names, a free input, only F/A-18 commands, none joined too.
    $exJoined = @{}
    foreach ($c in @($exJoins | ForEach-Object { $_.Commands })) { $exJoined[$c.Game + ":" + $c.Id + ":" + $c.Plane] = $true }
    foreach ($line in $exNew) {
        Assert-True (-not $exBefore.Binds.ContainsKey($line.Relation)) ("a new relation takes the name of one of his: " + $line.Relation)
        Assert-True ($line.Device -ne "" -and $line.Input -ne "") ("the new relation '" + $line.Relation + "' has no input.")
        foreach ($c in @($line.Commands)) {
            Assert-True ($c.Plane -eq "FA-18C_hornet") ("the new relation '" + $line.Relation + "' has a command of " + $c.Plane)
            Assert-True (-not $exJoined.ContainsKey($c.Game + ":" + $c.Id + ":" + $c.Plane)) ("'" + $c.Title + "' is both joined and new.")
        }
    }
    $exCoverage = @($exPlan.Coverage)[0]
    Assert-True ($exCoverage.ImportantAfter -gt $exCoverage.ImportantBefore -and $exCoverage.ImportantAfter * 10 -ge $exCoverage.ImportantTotal * 8) ("the F/A-18's important functions are covered too little: " + $exCoverage.ImportantAfter + " of " + $exCoverage.ImportantTotal)
    # The essentials of a fighter: trigger, weapon release, countermeasures.
    Assert-True (@($exPlan.Lines | Where-Object { $_.Kind -eq "unplaced" -and $_.Essential -and $_.Function -match "^(trigger|launchweapon|cms_)" }).Count -eq 0) "the F/A-18's trigger, weapon release or countermeasures were not placed."

    # Apply without one join and one new relation: one history version, his relations unchanged.
    $exSkipJoin = @($exJoins | Where-Object { $_.Relation -eq "Rudder" })[0].Id
    $exSkipNew = if ($exNew.Count -gt 0) { $exNew[0].Id } else { "" }
    $exApply = Run-Engine @("--profile", $exProfile, "relations", "expand", "--apply", "--plan-file", $exF18Plan, "--skip", ($exSkipJoin + "," + $exSkipNew), "--text")
    Assert-True ($exApply.ExitCode -eq 0) ("relations expand --apply failed: " + $exApply.Output)
    Assert-ExpandAppliedTicked $exApply.Output "F/A-18C"
    Assert-Match $exApply.Output ("Relations Created: " + [Math]::Max(0, $exNew.Count - 1) + " of " + [Math]::Max(0, $exNew.Count - 1) + " ticked") "not every ticked new relation was created."
    $exAfter = Get-ExpandState $exProfile "FA-18C_hornet"
    Assert-ExpandKeptHisRelations $exBefore $exAfter "F/A-18C"
    Assert-True ($exAfter.Count -eq $exBefore.Count + [Math]::Max(0, $exNew.Count - 1)) ("relations: " + $exBefore.Count + " -> " + $exAfter.Count)
    $exPickle = Run-Engine @("--profile", $exProfile, "relations", "show", "Pickle", "--text")
    Assert-Match $exPickle.Output "aircraft=.*FA-18C_hornet" "'Pickle' has no F/A-18 action after Apply."
    $exRudder = Run-Engine @("--profile", $exProfile, "relations", "show", "Rudder", "--text")
    Assert-NotMatch $exRudder.Output "FA-18C_hornet" "the skipped join into 'Rudder' was applied."
    if ($exSkipNew -ne "") {
        $exSkipped = @($exNew | Where-Object { $_.Id -eq $exSkipNew })[0].Relation
        Assert-True (-not $exAfter.Binds.ContainsKey($exSkipped)) ("the skipped new relation '" + $exSkipped + "' was created.")
    }
    $exConflicts = Run-Engine @("--profile", $exProfile, "relations", "conflicts", "--text")
    Assert-Match $exConflicts.Output "Inputs that do two things: 0" ("the expand made an input do two things: " + $exConflicts.Output)
    $exHistory = Run-Engine @("--profile", $exProfile, "profile", "history", "--text")
    Assert-Match $exHistory.Output "Expand to F/A-18C Hornet" "the apply is not one named history version."
    $exTargets = Run-Engine @("--profile", $exProfile, "relations", "expand", "targets")
    Assert-True ($exTargets.ExitCode -eq 0) ("relations expand targets failed: " + $exTargets.Output)
    $exTargetList = ($exTargets.Output | ConvertFrom-Json).Targets
    Assert-True (@($exTargetList | Where-Object { $_.Key -eq "FA-18C_hornet" -and $_.ProfileActions -gt 30 }).Count -eq 1) "expand targets does not see the F/A-18 in the profile after Apply."
    Assert-True (@($exTargetList | Where-Object { $_.Key -eq "FalconBMS" -and $_.ProfileActions -eq 0 }).Count -eq 1) "expand targets lacks Falcon BMS."

    # The same F-16 profile to Falcon BMS (another game, the same aircraft).
    $exBms = Join-Path $exDir "f16-bms.pr0file"
    Copy-Item $exBase $exBms -Force
    $exBmsBefore = Get-ExpandState $exBms "FalconBMS"
    $exBmsPlanFile = Join-Path $exDir "expand-bms.json"
    $exBmsRun = Run-Engine @("--profile", $exBms, "relations", "expand", "--target", "Falcon BMS", "--out-plan", $exBmsPlanFile, "--text")
    Assert-True ($exBmsRun.ExitCode -eq 0) ("relations expand to Falcon BMS failed: " + $exBmsRun.Output)
    $exBmsPlan = [IO.File]::ReadAllText($exBmsPlanFile) | ConvertFrom-Json
    Assert-True (@($exBmsPlan.Targets) -contains "FalconBMS|FalconBMS") "the target 'Falcon BMS' was not resolved to the game."
    $exBmsJoins = @($exBmsPlan.Lines | Where-Object { $_.Kind -eq "join" -and $_.Selected })
    Assert-True ($exBmsJoins.Count -ge 40) ("only " + $exBmsJoins.Count + " relations got Falcon BMS's command.")
    foreach ($name in @("Pickle", "Stick Pitch", "Roll")) {
        Assert-True (@($exBmsJoins | Where-Object { $_.Relation -eq $name -and @($_.Commands | Where-Object { $_.Game -eq "FalconBMS" }).Count -gt 0 }).Count -eq 1) ("'" + $name + "' did not get Falcon BMS's command.")
    }
    $exBmsApply = Run-Engine @("--profile", $exBms, "relations", "expand", "--apply", "--plan-file", $exBmsPlanFile, "--text")
    Assert-True ($exBmsApply.ExitCode -eq 0) "the Falcon BMS apply failed."
    Assert-ExpandAppliedTicked $exBmsApply.Output "Falcon BMS"
    Assert-ExpandKeptHisRelations $exBmsBefore (Get-ExpandState $exBms "FalconBMS") "Falcon BMS"
    Assert-Match (Run-Engine @("--profile", $exBms, "relations", "conflicts", "--text")).Output "Inputs that do two things: 0" "the Falcon BMS expand made an input do two things."

    # Elite Dangerous -> Star Citizen.
    $exElite = Join-Path $exDir "elite.pr0file"
    Assert-True ((Run-Engine @("profile", "new", $exElite)).ExitCode -eq 0) "profile new (Elite) failed."
    $exElitePlan = Join-Path $exDir "elite-setup.json"
    Assert-True ((Run-Engine @("--profile", $exElite, "setup", "plan", "--games", "EliteDangerous", "--priorities", "EliteDangerous", "--out-plan", $exElitePlan)).ExitCode -eq 0) "setup plan for Elite failed."
    Assert-True ((Run-Engine @("--profile", $exElite, "setup", "apply", "--plan", $exElitePlan)).ExitCode -eq 0) "setup apply for Elite failed."
    $exEliteBefore = Get-ExpandState $exElite "StarCitizen"
    $exScPlanFile = Join-Path $exDir "expand-sc.json"
    $exSc = Run-Engine @("--profile", $exElite, "relations", "expand", "--target", "StarCitizen", "--out-plan", $exScPlanFile, "--text")
    Assert-True ($exSc.ExitCode -eq 0) ("relations expand to Star Citizen failed: " + $exSc.Output)
    $exScPlan = [IO.File]::ReadAllText($exScPlanFile) | ConvertFrom-Json
    $exScJoins = @($exScPlan.Lines | Where-Object { $_.Kind -eq "join" -and $_.Selected })
    Assert-True ($exScJoins.Count -ge 15) ("only " + $exScJoins.Count + " Elite relations got Star Citizen's command.")
    foreach ($line in @($exScPlan.Lines | Where-Object { $_.Kind -eq "new" })) {
        Assert-True (@($line.Commands | Where-Object { $_.Game -ne "StarCitizen" }).Count -eq 0) ("the new relation '" + $line.Relation + "' has a command of another game.")
    }
    $exScApply = Run-Engine @("--profile", $exElite, "relations", "expand", "--apply", "--plan-file", $exScPlanFile, "--text")
    Assert-True ($exScApply.ExitCode -eq 0) "the Star Citizen apply failed."
    Assert-ExpandAppliedTicked $exScApply.Output "Star Citizen"
    Assert-ExpandKeptHisRelations $exEliteBefore (Get-ExpandState $exElite "StarCitizen") "Star Citizen"

    # A small HOTAS with a shift: the modifier button gets no function of its own, the shift stays his.
    $env:JOYPRO_FAKE_DEVICES = Join-Path $engineDir "tests\fixtures\setupwizard\tflight-hotas4.tsv"
    $exSmall = Join-Path $exDir "small.pr0file"
    Assert-True ((Run-Engine @("profile", "new", $exSmall)).ExitCode -eq 0) "profile new (small) failed."
    $exSmallPlan = Join-Path $exDir "small-setup.json"
    Assert-True ((Run-Engine @("--profile", $exSmall, "setup", "plan", "--games", "DCS", "--only-aircraft", "F-16C_50", "--priorities", "F-16C_50", "--modifiers", "1", "--use-all-modifiers", "--out-plan", $exSmallPlan)).ExitCode -eq 0) "setup plan (small) failed."
    Assert-True ((Run-Engine @("--profile", $exSmall, "setup", "apply", "--plan", $exSmallPlan)).ExitCode -eq 0) "setup apply (small) failed."
    $exShift = @(([IO.File]::ReadAllText($exSmallPlan) | ConvertFrom-Json).Modifiers)[0]
    Assert-True ($null -ne $exShift) "the small HOTAS plan made no modifier."
    $exSmallExpand = Join-Path $exDir "expand-small.json"
    $exSmallRun = Run-Engine @("--profile", $exSmall, "relations", "expand", "--target", "FA-18C_hornet", "--out-plan", $exSmallExpand, "--text")
    Assert-True ($exSmallRun.ExitCode -eq 0) ("relations expand (small) failed: " + $exSmallRun.Output)
    Assert-Match $exSmallRun.Output "Modifiers: you use 1" "the user's modifier use was not learned."
    $exOnShift = @((([IO.File]::ReadAllText($exSmallExpand) | ConvertFrom-Json).Lines) | Where-Object { $_.Kind -eq "new" -and $_.Device -eq $exShift.Device -and $_.Input -eq $exShift.Input -and $_.Modifier -eq "" })
    Assert-True ($exOnShift.Count -eq 0) ("a new relation went on the modifier button: " + (@($exOnShift | ForEach-Object { $_.Relation }) -join ", "))

    # Newer than JoyPro (docs/relation-builder.md#new-aircraft): the game-data copy of the DCS lists (what reading the
    # controls writes) with (a) a new aircraft the catalog does not know, every id new, and (b) the F/A-18C after an
    # update that changed every id. Both are planned by the titles: about as many important functions as the F/A-18C
    # today, the same guarantees (his relations unchanged, no conflict, applied = ticked).
    $exNewData = Join-Path $exDir "newer-data"
    $exLists = Join-Path $exNewData "GameData\DB\DCS"
    New-Item -Path $exLists -ItemType Directory -Force | Out-Null
    Copy-Item (Join-Path (Split-Path -Parent $script:EngineExe) "DB\DCS\*") $exLists -Force
    New-ExpandSyntheticList (Join-Path $exLists "FA-18C_hornet.html") (Join-Path $exLists "XF-77_Seahawk.html") 7
    $env:JOYPRO_DATA_DIR = $exNewData
    $env:JOYPRO_FAKE_DEVICES = Join-Path $engineDir "tests\fixtures\setupwizard\vkb-virpil.tsv"
    $exKnownImportant = @($exPlan.Coverage)[0]
    $exNewTargets = (Run-Engine @("--profile", $exBase, "relations", "expand", "targets")).Output | ConvertFrom-Json
    Assert-True (@($exNewTargets.Targets | Where-Object { $_.Key -eq "XF-77_Seahawk" }).Count -eq 1) "the new aircraft is not an expand target."
    foreach ($case in @(@("XF-77_Seahawk", "a new aircraft"), @("FA-18C_hornet", "the F/A-18C with new ids"))) {
        $exCaseProfile = Join-Path $exDir ("newer-" + $case[0] + ".pr0file")
        Copy-Item $exBase $exCaseProfile -Force
        if ($case[0] -eq "FA-18C_hornet") { New-ExpandSyntheticList (Join-Path (Split-Path -Parent $script:EngineExe) "DB\DCS\FA-18C_hornet.html") (Join-Path $exLists "FA-18C_hornet.html") 11 }
        $exCaseBefore = Get-ExpandState $exCaseProfile $case[0]
        $exCasePlanFile = Join-Path $exDir ("newer-" + $case[0] + ".json")
        $exCaseRun = Run-Engine @("--profile", $exCaseProfile, "relations", "expand", "--target", ("DCS:" + $case[0]), "--out-plan", $exCasePlanFile, "--text")
        Assert-True ($exCaseRun.ExitCode -eq 0) ($case[1] + ": the plan failed: " + $exCaseRun.Output)
        $exCasePlan = [IO.File]::ReadAllText($exCasePlanFile) | ConvertFrom-Json
        $exCaseCoverage = @($exCasePlan.Coverage)[0]
        Write-Host ("  expand " + $case[1] + ": important " + $exCaseCoverage.ImportantAfter + "/" + $exCaseCoverage.ImportantTotal + " (F/A-18C today " + $exKnownImportant.ImportantAfter + "/" + $exKnownImportant.ImportantTotal + ")")
        Assert-True ($exCaseCoverage.ImportantTotal * 10 -ge $exKnownImportant.ImportantTotal * 8) ($case[1] + ": only " + $exCaseCoverage.ImportantTotal + " important functions known (F/A-18C: " + $exKnownImportant.ImportantTotal + ").")
        Assert-True ($exCaseCoverage.ImportantAfter * $exKnownImportant.ImportantTotal * 100 -ge $exKnownImportant.ImportantAfter * $exCaseCoverage.ImportantTotal * 90) ($case[1] + ": important functions " + $exCaseCoverage.ImportantAfter + "/" + $exCaseCoverage.ImportantTotal + " vs " + $exKnownImportant.ImportantAfter + "/" + $exKnownImportant.ImportantTotal)
        $exCaseJoins = @($exCasePlan.Lines | Where-Object { $_.Kind -eq "join" -and $_.Selected })
        Assert-True ($exCaseJoins.Count -ge $exJoins.Count * 0.85) ($case[1] + ": only " + $exCaseJoins.Count + " joins (F/A-18C today: " + $exJoins.Count + ").")
        foreach ($name in @("Pickle", "Stick Pitch", "My Gear UP", "Roll", "Rudder")) {
            Assert-True (@($exCaseJoins | Where-Object { $_.Relation -eq $name }).Count -eq 1) ($case[1] + ": '" + $name + "' did not join.")
        }
        $exCaseApply = Run-Engine @("--profile", $exCaseProfile, "relations", "expand", "--apply", "--plan-file", $exCasePlanFile, "--text")
        Assert-True ($exCaseApply.ExitCode -eq 0) ($case[1] + ": the apply failed: " + $exCaseApply.Output)
        Assert-ExpandAppliedTicked $exCaseApply.Output $case[1]
        Assert-ExpandKeptHisRelations $exCaseBefore (Get-ExpandState $exCaseProfile $case[0]) $case[1]
        Assert-Match (Run-Engine @("--profile", $exCaseProfile, "relations", "conflicts", "--text")).Output "Inputs that do two things: 0" ($case[1] + ": the expand made an input do two things.")
    }

    # An aircraft no catalogued one is a copy of: the F-5E's list under a new name, the F-5E itself gone from the lists
    # (the two cases above have the F/A-18C in the catalog, so they find themselves). Sure matches are right and the rest
    # is to check: a title most aircraft use for something else ("Aircraft Bank Left" beside the trim switch, the mouse's
    # cursor axes, "Auto Start") is no match, and nothing JoyPro only guessed is "high" (what the automatic expand applies).
    New-ExpandSyntheticList (Join-Path $exLists "F-5E-3.html") (Join-Path $exLists "XF-90.html") 13
    Remove-Item (Join-Path $exLists "F-5E-3*.html") -Force
    $exOddPlanFile = Join-Path $exDir "newer-XF-90.json"
    $exOddRun = Run-Engine @("--profile", $exBase, "relations", "expand", "--target", "DCS:XF-90", "--out-plan", $exOddPlanFile, "--text")
    Assert-True ($exOddRun.ExitCode -eq 0) ("the unknown aircraft: the plan failed: " + $exOddRun.Output)
    $exOddLines = @(([IO.File]::ReadAllText($exOddPlanFile) | ConvertFrom-Json).Lines | Where-Object { $_.Kind -ne "unplaced" })
    $exOddSure = @($exOddLines | Where-Object { $_.Selected -and $_.Confidence -eq "high" -and -not $_.Conflict })
    $exOddSureTitles = @($exOddSure | ForEach-Object { $_.Commands } | ForEach-Object { $_.Title })
    $exOddTitles = @($exOddLines | ForEach-Object { $_.Commands } | ForEach-Object { $_.Title })
    Write-Host ("  expand an unknown aircraft: " + $exOddSure.Count + " sure, " + ($exOddLines.Count - $exOddSure.Count) + " to check")
    foreach ($title in @("Pitch", "Roll", "Rudder", "Weapon Release Button", "Elevator Trimmer Switch - PULL(CLIMB)")) {
        Assert-True ($exOddSureTitles -contains $title) ("the unknown aircraft: '" + $title + "' is not a sure match: " + ($exOddSureTitles -join "; "))
    }
    foreach ($title in @("Aircraft Bank Left", "Aircraft Bank Right", "TDC Slew Horizontal (mouse)", "TDC Slew Vertical (mouse)", "Auto Start", "Auto Stop")) {
        Assert-True ($exOddSureTitles -notcontains $title) ("the unknown aircraft: '" + $title + "' counts as a sure match.")
    }
    foreach ($title in @("Aircraft Bank Left", "Aircraft Bank Right")) {
        Assert-True ($exOddTitles -notcontains $title) ("the unknown aircraft: '" + $title + "' is matched although the aircraft has a trim switch.")
    }
    Assert-True (@($exOddLines | Where-Object { $_.Confidence -eq "medium" -and $_.Why -match "please check" }).Count -gt 0) "the unknown aircraft: no line says it is to check."
    $env:JOYPRO_DATA_DIR = $exData

    # Wrong input.
    Assert-True ((Run-Engine @("--profile", $exProfile, "relations", "expand", "--target", "No Such Plane 9000")).ExitCode -ne 0) "an unknown target did not fail."
    Assert-True ((Run-Engine @("--profile", $exProfile, "relations", "expand")).ExitCode -ne 0) "relations expand without a target did not fail."
}
finally {
    $env:JOYPRO_DATA_DIR = $exPreviousData
    $env:JOYPRO_FAKE_DEVICES = $exPreviousDevices
    $env:JOYPRO_INSTALL_DETECTION = $exPreviousDetection
}
