# One key, one identity (docs/export.md "Keyboard keys"). Dot-sourced by engine_smoke_test.ps1 (Run-Engine, Assert-*,
# $tempDir, $engineDir). A profile can hold a key as DirectInput names it (NumberPad1, LeftControl), as DCS does (Num1,
# LCtrl) or as an old recorder did (NumPad1, LControl): every game that writes keys must get the same file from all three.
#   1. Every game with a keyboard fixture: the imported keyboard binds are put on five keys, spelled three ways; the three
#      exports are byte-identical and none skips a key for its name.
#   2. The key names IL-2 and Star Citizen use themselves (key_prior, key_capital, pgup, np_add); a profile of JoyPro 2.7
#      that calls IL-2's Print Screen "ScrollLock" keeps the game's key_sysrq.
#   3. The check: one key in two spellings (and modifiers in another order) is one input; a warning ignored under the one
#      spelling stays ignored.
$ksDir = Join-Path $tempDir "key-spelling"
New-Item -ItemType Directory -Force -Path $ksDir | Out-Null
$ksUtf8 = New-Object System.Text.UTF8Encoding($false)
$ksS = [string][char]0xA7
$ksFixtures = Join-Path $engineDir "tests\fixtures"
$ksPreviousDevices = $env:JOYPRO_FAKE_DEVICES
$ksKeys = @(
    @{ dx = "NumberPad1"; dcs = "Num1"; old = "NumPad1" },
    @{ dx = "Equals"; dcs = "="; old = "Equals" },
    @{ dx = "D5"; dcs = "5"; old = "D5" },
    @{ dx = "LeftBracket"; dcs = "["; old = "LBracket" },
    @{ dx = "Backspace"; dcs = "Back"; old = "Back" },
    @{ dx = "PageUp"; dcs = "PageUp"; old = "Prior" }
)
$ksCtrl = @{ dx = "LeftControl"; dcs = "LCtrl"; old = "LControl" }

function New-KsProfile([object[]]$Rows, [string]$Path) {
    $doc = @{ Relations = @{}; Binds = @{} }
    foreach ($row in $Rows) {
        $doc.Relations[$row.Name] = @{ NAME = $row.Name; ISAXIS = $false; Groups = @(); NODES = @(@{ ID = $row.Id; Game = $row.Game; AIRCRAFT = @{ $row.Plane = $true } }) }
        $doc.Binds[$row.Name] = @{ Joystick = "Keyboard"; JAxis = ""; JButton = $row.Key; AllReformers = @($row.Reformers | Where-Object { $_ }); Curvature = @(0.0); AdditionalImportInfo = ""; AliasJoystick = "" }
    }
    [System.IO.File]::WriteAllText($Path, ($doc | ConvertTo-Json -Depth 10), $ksUtf8)
}

try {
    # ---- 1. every game with a keyboard fixture
    $ksGames = @(
        @{ Game = "x4"; Fixture = "x4"; File = "1234\inputmap.xml"; Devices = "bms\devices.tsv" },
        @{ Game = "elite"; Fixture = "elite"; File = "Custom.4.2.binds"; Devices = "bms\devices.tsv" },
        @{ Game = "fsx"; Fixture = "fsx"; File = "Microsoft\FSX\Controls\Standard.XML"; Devices = "fsx\devices.tsv"; Ctrl = $true },
        @{ Game = "il21946"; Fixture = "il21946"; File = "game\Users\doe\settings.ini"; Devices = "il21946\devices.tsv"; Ctrl = $true },
        @{ Game = "il2codblitz"; Fixture = "il2cod"; File = "blitz\confUser.ini"; Devices = "il2cod\devices.tsv"; Ctrl = $true },
        @{ Game = "il2korea"; Fixture = "il2korea"; File = "input\general.actions"; Devices = "il2korea\devices.tsv"; Ctrl = $true },
        @{ Game = "vtolvr"; Fixture = "vtolvr"; Config = "byoj"; File = "byoj\BYOJ_FA26B.xml"; Devices = "vtolvr\devices.tsv" },
        @{ Game = "warthunder"; Fixture = "warthunder"; File = "machine.blk"; Devices = "warthunder\devices.tsv"; Ctrl = $true },
        @{ Game = "bf6"; Fixture = "battlefield"; File = "PROFSAVEbf6mp_profile"; Devices = "vjoy\devices.tsv" },
        @{ Game = "fotg"; Fixture = "fotg"; File = "kn_portable\HardLightProductions\FreeSpaceOpen\data\players\Smoke.json"; Devices = "nuclearoption\devices.tsv" }
    )
    foreach ($ksGame in $ksGames) {
        # What the engine gets: the file, or the folder of a game that keeps several.
        $ksConfig = if ($ksGame.Config) { $ksGame.Config } else { $ksGame.File }
        $env:JOYPRO_FAKE_DEVICES = Join-Path $ksFixtures $ksGame.Devices
        $ksRoot = Join-Path $ksDir $ksGame.Game
        $ksImportCopy = Join-Path $ksRoot "import"
        New-Item -ItemType Directory -Force -Path $ksRoot | Out-Null
        Copy-Item -Recurse -Path (Join-Path $ksFixtures $ksGame.Fixture) -Destination $ksImportCopy
        $ksProfile = Join-Path $ksRoot "import.pr0file"
        $ksImport = Run-Engine @("--profile", $ksProfile, $ksGame.Game, "import", (Join-Path $ksImportCopy $ksConfig), "--include-keyboard", "--replace", "--text")
        Assert-True ($ksImport.ExitCode -eq 0) ($ksGame.Game + " import for the key spellings failed: " + $ksImport.Output)
        # The imported button actions (each once), put on the test keys.
        $ksRelations = @(((Run-Engine @("--profile", $ksProfile, "relations", "list")).Output | ConvertFrom-Json).Relations | Where-Object { -not $_.IsAxis -and $_.Nodes.Count } |
            Group-Object { $_.Nodes[0].Id } | ForEach-Object { $_.Group[0] } | Sort-Object Name | Select-Object -First $ksKeys.Count)
        Assert-True ($ksRelations.Count -gt 0) ($ksGame.Game + ": the fixture must have button binds.")
        $ksHash = @{}
        foreach ($ksSpelling in @("dx", "dcs", "old")) {
            $ksRows = @()
            for ($ksI = 0; $ksI -lt $ksRelations.Count; $ksI++) {
                $ksHeld = @()
                if ($ksGame.Ctrl -and $ksI -eq 0) { $ksHeld = @("Ctrl" + $ksS + "Keyboard" + $ksS + $ksCtrl[$ksSpelling] + $ksS + "False") }
                $ksRows += @{ Name = $ksRelations[$ksI].Name; Id = $ksRelations[$ksI].Nodes[0].Id; Game = $ksRelations[$ksI].Nodes[0].Game; Plane = $ksRelations[$ksI].Nodes[0].Game; Key = $ksKeys[$ksI][$ksSpelling]; Reformers = $ksHeld }
            }
            $ksVariant = Join-Path $ksRoot ($ksSpelling + ".pr0file")
            New-KsProfile $ksRows $ksVariant
            $ksTarget = Join-Path $ksRoot "target"
            if (Test-Path $ksTarget) { Remove-Item -Recurse -Force $ksTarget }
            Copy-Item -Recurse -Path (Join-Path $ksFixtures $ksGame.Fixture) -Destination $ksTarget
            $ksExport = Run-Engine @("--profile", $ksVariant, $ksGame.Game, "export", (Join-Path $ksTarget $ksConfig), "--include-keyboard", "--mode", "merge-overwrite", "--text")
            Assert-True ($ksExport.ExitCode -eq 0) ($ksGame.Game + " export (" + $ksSpelling + ") failed: " + $ksExport.Output)
            Assert-NotMatch $ksExport.Output "has no .*(key code|name|DirectInput code)|unknown key" ($ksGame.Game + " (" + $ksSpelling + ") must know every key: " + $ksExport.Output)
            $ksHash[$ksSpelling] = [Convert]::ToBase64String([System.IO.File]::ReadAllBytes((Join-Path $ksTarget $ksGame.File)))
        }
        Assert-True ($ksHash["dx"] -ne [Convert]::ToBase64String([System.IO.File]::ReadAllBytes((Join-Path $ksImportCopy $ksGame.File)))) ($ksGame.Game + ": the new keys must be in the file.")
        Assert-True ($ksHash["dx"] -ceq $ksHash["dcs"]) ($ksGame.Game + ": DCS's key names must give the same file as DirectInput's.")
        Assert-True ($ksHash["dx"] -ceq $ksHash["old"]) ($ksGame.Game + ": the old recorder's key names must give the same file as DirectInput's.")
    }

    # ---- 2. IL-2's and Star Citizen's own names
    $env:JOYPRO_FAKE_DEVICES = Join-Path $ksFixtures "roundtrip\il2-devices.tsv"
    $ksIl2 = Join-Path $ksDir "il2"
    $ksIl2Input = Join-Path $ksIl2 "data\input"
    New-Item -ItemType Directory -Force -Path $ksIl2Input | Out-Null
    $ksHead = "// Input map preset.`r`n`r`n&actions = action, command, invert|`r`n"
    $ksIl2Expected = [ordered]@{ "PageUp" = "key_prior"; "PageDown" = "key_next"; "CapsLock" = "key_capital"; "PrintScreen" = "key_sysrq"; "Scroll" = "key_scroll"; "Num1" = "key_numpad1"; "Enter" = "key_return"; "OEM102" = "key_oem_102" }
    $ksRows = @()
    foreach ($ksKey in $ksIl2Expected.Keys) { $ksRows += @{ Name = "IL2 $ksKey"; Id = "rpc_smoke_$($ksKey.ToLowerInvariant())"; Game = "IL2Game"; Plane = "IL2Game"; Key = $ksKey } }
    $ksRows += @{ Name = "IL2 Old Screenshot"; Id = "screenshot"; Game = "IL2Game"; Plane = "IL2Game"; Key = "ScrollLock" }
    $ksIl2Profile = Join-Path $ksDir "il2.pr0file"
    New-KsProfile $ksRows $ksIl2Profile
    [System.IO.File]::WriteAllText((Join-Path $ksIl2Input "global.actions"), ($ksHead + "screenshot, key_sysrq, 0|`r`n"), $ksUtf8)
    $ksIl2Export = Run-Engine @("--profile", $ksIl2Profile, "il2", "export", $ksIl2, "--mode", "merge", "--text")
    Assert-True ($ksIl2Export.ExitCode -eq 0) ("il2 export of the key names failed: " + $ksIl2Export.Output)
    $ksIl2Text = [System.IO.File]::ReadAllText((Join-Path $ksIl2Input "global.actions"))
    foreach ($ksKey in $ksIl2Expected.Keys) {
        Assert-Match $ksIl2Text ("(?m)^rpc_smoke_" + $ksKey.ToLowerInvariant() + "\s*,\s*" + $ksIl2Expected[$ksKey] + "\s*,") ("IL-2 names " + $ksKey + " " + $ksIl2Expected[$ksKey] + ": " + $ksIl2Text)
    }
    Assert-Match $ksIl2Text "(?m)^screenshot\s*,\s*key_sysrq\s*,\s*0\|" ("a 2.7 profile that calls Print Screen ScrollLock keeps the game's key: " + $ksIl2Text)
    Assert-NotMatch $ksIl2Text "(?m)^screenshot\s*,\s*key_scroll" "the screenshot key must not move to Scroll Lock."

    # Star Citizen: a synthetic actionmaps.xml; the names are those of the game's own defaultProfile.xml.
    $env:JOYPRO_FAKE_DEVICES = Join-Path $ksFixtures "roundtrip\starcitizen-devices.tsv"
    $ksSc = Join-Path $ksDir "sc\default"
    New-Item -ItemType Directory -Force -Path $ksSc | Out-Null
    Copy-Item -Path (Join-Path $ksFixtures "roundtrip\starcitizen\actionmaps.xml") -Destination $ksSc
    $ksScExpected = [ordered]@{ "PageUp" = "pgup"; "PageDown" = "pgdn"; "Back" = "backspace"; "Num+" = "np_add"; "NumberPadMinus" = "np_subtract"; "Num1" = "np_1"; "LCtrl" = "lctrl"; "[" = "lbracket"; "Esc" = "escape" }
    $ksCatalogBefore = if (Test-Path $starCitizenDbCatalogPath) { [System.IO.File]::ReadAllBytes($starCitizenDbCatalogPath) } else { $null }
    $ksActions = (1..$ksScExpected.Count | ForEach-Object { '   <action name="v_smoke' + $_ + '"><!--Smoke ' + $_ + '//false--></action>' }) -join "`n"
    [System.IO.File]::WriteAllText($starCitizenDbCatalogPath, "<ActionMaps>`n <ActionProfiles version=`"1`" optionsVersion=`"2`" rebindVersion=`"2`" profileName=`"joypro_generated`">`n  <actionmap name=`"spaceship_movement`">`n$ksActions`n  </actionmap>`n </ActionProfiles>`n</ActionMaps>`n", $ksUtf8)
    $ksRows = @()
    $ksI = 0
    foreach ($ksKey in $ksScExpected.Keys) { $ksI++; $ksRows += @{ Name = "SC $ksI"; Id = "spaceship_movement|v_smoke$ksI"; Game = "StarCitizen"; Plane = "StarCitizen"; Key = $ksKey } }
    $ksScProfile = Join-Path $ksDir "sc.pr0file"
    New-KsProfile $ksRows $ksScProfile
    $ksScExport = Run-Engine @("--profile", $ksScProfile, "starcitizen", "export", $ksSc, "--mode", "merge", "--include-keyboard", "true", "--prefer-local-order", "false", "--text")
    Assert-True ($ksScExport.ExitCode -eq 0) ("starcitizen export of the key names failed: " + $ksScExport.Output)
    $ksScText = [System.IO.File]::ReadAllText((Join-Path $ksSc "actionmaps.xml"))
    $ksI = 0
    foreach ($ksKey in $ksScExpected.Keys) {
        $ksI++
        Assert-Match $ksScText ('(?s)<action name="v_smoke' + $ksI + '">\s*<rebind input="kb1_' + $ksScExpected[$ksKey] + '"') ("Star Citizen names " + $ksKey + " " + $ksScExpected[$ksKey] + ": " + $ksScText)
    }

    # ---- 3. the check: one key in two spellings
    $ksCtrlDx = "LeftControl" + $ksS + "Keyboard" + $ksS + "LeftControl" + $ksS + "False"
    $ksShiftDx = "LeftShift" + $ksS + "Keyboard" + $ksS + "LeftShift" + $ksS + "False"
    $ksCheck = Join-Path $ksDir "check.pr0file"
    New-KsProfile @(
        @{ Name = "Check A"; Id = "smoke_a"; Game = "X4"; Plane = "X4"; Key = "Num1"; Reformers = @($ksCtrlDx, $ksShiftDx) },
        @{ Name = "Check B"; Id = "smoke_b"; Game = "X4"; Plane = "X4"; Key = "NumberPad1"; Reformers = @($ksShiftDx, $ksCtrlDx) },
        @{ Name = "Check C"; Id = "smoke_c"; Game = "X4"; Plane = "X4"; Key = "NumberPad2"; Reformers = @($ksShiftDx, $ksCtrlDx) }
    ) $ksCheck
    $ksValidate = Run-Engine @("--profile", $ksCheck, "--load-corrections", "false", "profile", "validate", "--text")
    Assert-Match $ksValidate.Output "found in multiple Relation: .*Check A, Check B" ("the check must find one key in two spellings: " + $ksValidate.Output)
    Assert-NotMatch $ksValidate.Output "found in multiple Relation: .*Check C" "another key is no conflict."
    $ksConflicts = (Run-Engine @("--profile", $ksCheck, "--load-corrections", "false", "relations", "conflicts")).Output | ConvertFrom-Json
    $ksKeep = Run-Engine @("--profile", $ksCheck, "--load-corrections", "false", "relations", "conflicts", "--keep-both", "--keys", [string]$ksConflicts.InputConflicts[0].Key)
    Assert-True ($ksKeep.ExitCode -eq 0) ("ignoring the warning failed: " + $ksKeep.Output)
    $ksSpell = Run-Engine @("--profile", $ksCheck, "--load-corrections", "false", "binds", "set", "Check A", "--device", "Keyboard", "--input", "NumPad1", "--modifier", "LCtrl", "--modifier", "LShift", "--text")
    Assert-True ($ksSpell.ExitCode -eq 0) ("binds set with the other spelling failed: " + $ksSpell.Output)
    $ksAgain = (Run-Engine @("--profile", $ksCheck, "--load-corrections", "false", "relations", "conflicts")).Output | ConvertFrom-Json
    Assert-True (@($ksAgain.InputConflicts).Count -eq 0 -and $ksAgain.KeptCount -eq 1) "a warning ignored under one spelling stays ignored under the other."
}
finally {
    if ($null -ne $ksCatalogBefore) { [System.IO.File]::WriteAllBytes($starCitizenDbCatalogPath, $ksCatalogBefore) } elseif ($ksActions) { Remove-Item -LiteralPath $starCitizenDbCatalogPath -ErrorAction SilentlyContinue }
    $env:JOYPRO_FAKE_DEVICES = $ksPreviousDevices
}
