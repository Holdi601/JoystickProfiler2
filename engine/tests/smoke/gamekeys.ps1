# Keys and mouse buttons of the profile against the game's own (docs/keyboard-and-mouse.md; GameKeyCheck). Dot-sourced by
# engine_smoke_test.ps1 (Run-Engine, Assert-*, $tempDir, $engineDir). Checks:
#   1. X4 (a file with every slot): "keys check" names the game's function on a key of the profile; without an answer the
#      export keeps the game's key and lists the bind; replace, move (also onto a key in use) and keep; an answer is kept
#      in the profile; "Only add" never displaces; clean never clears a key the profile does not bind; a key JoyPro wrote
#      moves with the profile.
#   2. DCS: a default key of an aircraft: replaced as ever without an answer (and listed), kept with keep, moved with move.
#   3. Ignoring a line, showing it again.
$gkDir = Join-Path $tempDir "game-keys"
New-Item -ItemType Directory -Force -Path $gkDir | Out-Null
$gkUtf8 = New-Object System.Text.UTF8Encoding($false)
$gkPrevious = @{ Data = $env:JOYPRO_DATA_DIR; Devices = $env:JOYPRO_FAKE_DEVICES; Detection = $env:JOYPRO_INSTALL_DETECTION }
$env:JOYPRO_DATA_DIR = Join-Path $gkDir "data"
$env:JOYPRO_FAKE_DEVICES = Join-Path $engineDir "tests\fixtures\bms\devices.tsv"
$env:JOYPRO_INSTALL_DETECTION = "off"
$gkProfile = Join-Path $gkDir "keys.pr0file"

function Invoke-Gk([string[]]$Arguments) {
    $run = Run-Engine (@("--profile", $gkProfile) + $Arguments)
    Assert-True ($run.ExitCode -eq 0) ("engine " + ($Arguments -join " ") + " failed: " + $run.Output)
    return $run.Output
}
function Get-GkCheck([string]$Game, [string]$Path, [string[]]$More = @()) { return (Invoke-Gk (@("keys", "check", "--game", $Game, "--path", $Path) + $More)) | ConvertFrom-Json }

try {
    # ---- 1. X4: boost is on Tab, travel mode on Shift+1
    $gkX4 = Join-Path $gkDir "inputmap.xml"
    $gkX4Source = Join-Path $engineDir "tests\fixtures\x4\1234\inputmap.xml"
    Copy-Item $gkX4Source $gkX4
    Invoke-Gk @("relations", "add", "GK Fire", "--button", "--node", "X4:INPUT_STATE_FIRE_PRIMARY_WEAPON", "--device", "Keyboard", "--input", "Tab", "--text") | Out-Null
    $gkCheck = Get-GkCheck "x4" $gkX4
    Assert-True (@($gkCheck.Conflicts).Count -eq 1) ("x4: Tab is boost's key: " + ($gkCheck | ConvertTo-Json -Depth 6))
    $gkRow = $gkCheck.Conflicts[0]
    Assert-True ($gkRow.GameActionId -like "*INPUT_STATE_BOOST*" -and $gkRow.Relation -eq "GK Fire" -and $gkRow.Effect -eq "keep" -and $gkRow.Answer -eq "" -and $gkRow.CanReplace) ("x4: the row must name boost and keep it: " + ($gkRow | ConvertTo-Json))
    # The list of the keyboard on the Layout page says the same as the check.
    $gkUses = (Invoke-Gk @("keys", "uses", "--game", "x4", "--path", $gkX4)) | ConvertFrom-Json
    $gkTab = @($gkUses.Uses | Where-Object { $_.Input -eq "Tab" -and @($_.Modifiers).Count -eq 0 })
    Assert-True ($gkTab.Count -eq 1 -and $gkTab[0].Action -like "*INPUT_STATE_BOOST*" -and @($gkTab[0].Conflicts) -contains "GK Fire" -and $gkTab[0].Effect -eq "keep" -and $gkTab[0].Relation -eq "") ("x4 uses: " + ($gkTab | ConvertTo-Json -Depth 4))
    $gkTravel = @($gkUses.Uses | Where-Object { $_.Action -like "*TOGGLE_TRAVEL_MODE*" -and @($_.Modifiers) -contains "LeftShift" })
    Assert-True ($gkTravel.Count -eq 1 -and $gkTravel[0].Input -eq "D1" -and @($gkTravel[0].Conflicts).Count -eq 0) ("x4 uses, travel mode: " + ($gkTravel | ConvertTo-Json -Depth 4))

    function Get-GkX4([string]$Mode = "merge", [string[]]$More = @(), [switch]$Same) {
        if (-not $Same) { Copy-Item $gkX4Source $gkX4 -Force }
        $script:gkOut = Invoke-Gk (@("x4", "export", $gkX4, "--include-keyboard", "--mode", $Mode, "--text") + $More)
        return [System.IO.File]::ReadAllText($gkX4)
    }
    $gkBoost = 'INPUT_STATE_BOOST" source="INPUT_SOURCE_KEYBOARD" code="INPUT_KEYCODE_TAB"'
    $gkFire = 'INPUT_STATE_FIRE_PRIMARY_WEAPON" source="INPUT_SOURCE_KEYBOARD" code="INPUT_KEYCODE_TAB"'
    foreach ($gkMode in @("merge", "merge-overwrite", "clean", "add")) {
        $gkText = Get-GkX4 $gkMode
        Assert-Match $gkText $gkBoost ("x4 " + $gkMode + ": the game keeps its key while the user has not decided.")
        Assert-NotMatch $gkText $gkFire ("x4 " + $gkMode + ": the bind on it is not written.")
        Assert-Match $gkText 'TOGGLE_TRAVEL_MODE" source="INPUT_SOURCE_KEYBOARD" code="INPUT_KEYCODE_1_SHIFT"' ("x4 " + $gkMode + ": keys the profile does not bind stay.")
        Assert-Match $script:gkOut "GK Fire" ("x4 " + $gkMode + ": the export must list the bind it left out: " + $script:gkOut)
    }
    $gkText = Get-GkX4 "merge" @("--replace-game-keys")
    Assert-True ($gkText -notmatch $gkBoost -and $gkText -match $gkFire) "x4 --replace-game-keys gives the key to the profile."

    Invoke-Gk @("keys", "choose", "--game", "x4", "--path", $gkX4Source, "--key", $gkRow.Key, "--choice", "replace", "--text") | Out-Null
    $gkText = Get-GkX4 "merge"
    $gkTab = @(((Invoke-Gk @("keys", "uses", "--game", "x4", "--path", $gkX4)) | ConvertFrom-Json).Uses | Where-Object { $_.Input -eq "Tab" })
    Assert-True ($gkTab.Count -eq 1 -and $gkTab[0].Relation -eq "GK Fire" -and @($gkTab[0].Conflicts).Count -eq 0) ("x4 uses after the export: Tab is the profile's own bind: " + ($gkTab | ConvertTo-Json -Depth 4))
    Assert-True ($gkText -notmatch $gkBoost -and $gkText -match $gkFire) "x4: the answer 'replace' is kept in the profile and used by the export."
    Assert-Match $script:gkOut "has lost this key" ("x4: a function that lost its key must be named: " + $script:gkOut)
    $gkText = Get-GkX4 "add"
    Assert-True ($gkText -match $gkBoost -and $gkText -notmatch $gkFire) "x4: only add never takes a key from the game."

    $gkBad = Run-Engine @("--profile", $gkProfile, "keys", "choose", "--game", "x4", "--path", $gkX4Source, "--key", $gkRow.Key, "--choice", "move", "--to", "LeftShift+1", "--text")
    Assert-True ($gkBad.ExitCode -ne 0) ("x4: a key the game uses is no place to move to: " + $gkBad.Output)
    Invoke-Gk @("keys", "choose", "--game", "x4", "--path", $gkX4Source, "--key", $gkRow.Key, "--choice", "move", "--to", "K", "--text") | Out-Null
    $gkText = Get-GkX4 "merge"
    Assert-True ($gkText -match $gkFire -and $gkText -match 'INPUT_STATE_BOOST" source="INPUT_SOURCE_KEYBOARD" code="INPUT_KEYCODE_K"' -and $gkText -notmatch $gkBoost) ("x4: boost must be on K, fire on Tab: " + $script:gkOut + $gkText)
    # A second export of the same: nothing left to ask, nothing changes.
    $gkAgain = Get-GkX4 "merge" -Same
    Assert-True ($gkAgain -ceq $gkText) "x4: the second export after a move changes nothing."
    Assert-True (@((Get-GkCheck "x4" $gkX4).Conflicts).Count -eq 0) "x4: after the move the key is free."

    Invoke-Gk @("keys", "choose", "--game", "x4", "--path", $gkX4Source, "--key", $gkRow.Key, "--choice", "keep", "--text") | Out-Null
    $gkText = Get-GkX4 "merge" @("--replace-game-keys")
    Assert-True ($gkText -match $gkBoost -and $gkText -notmatch $gkFire) "x4: an answer counts more than --replace-game-keys."

    # A key JoyPro wrote moves with the profile (merge-overwrite), the game's stays.
    Invoke-Gk @("binds", "set", "GK Fire", "--device", "Keyboard", "--input", "J", "--text") | Out-Null
    $gkText = Get-GkX4 "merge"
    Assert-Match $gkText 'FIRE_PRIMARY_WEAPON" source="INPUT_SOURCE_KEYBOARD" code="INPUT_KEYCODE_J"' "x4: a free key is written."
    Invoke-Gk @("binds", "set", "GK Fire", "--device", "Keyboard", "--input", "L", "--text") | Out-Null
    $gkText = Get-GkX4 "merge-overwrite" -Same
    Assert-True ($gkText -match 'FIRE_PRIMARY_WEAPON" source="INPUT_SOURCE_KEYBOARD" code="INPUT_KEYCODE_L"' -and $gkText -notmatch "INPUT_KEYCODE_J" -and $gkText -match $gkBoost) ("x4: the key JoyPro wrote goes, the game's keys stay: " + $gkText)

    # ---- 3. ignore and show
    Invoke-Gk @("binds", "set", "GK Fire", "--device", "Keyboard", "--input", "Tab", "--text") | Out-Null
    Invoke-Gk @("keys", "ignore", "--game", "x4", "--path", $gkX4Source, "--key", $gkRow.Key, "--text") | Out-Null
    $gkCheck = Get-GkCheck "x4" $gkX4Source
    Assert-True (@($gkCheck.Conflicts).Count -eq 0 -and $gkCheck.IgnoredCount -eq 1) "an ignored line is only counted."
    Assert-True (@((Get-GkCheck "x4" $gkX4Source @("--include-ignored")).Conflicts).Count -eq 1) "--include-ignored lists it."
    Invoke-Gk @("keys", "show", "--key", $gkRow.Key, "--text") | Out-Null
    Assert-True (@((Get-GkCheck "x4" $gkX4Source).Conflicts).Count -eq 1) "keys show brings the line back."

    # ---- 2. DCS: Gear has G, Hook LCtrl+H by default
    $gkClean = Join-Path $env:JOYPRO_DATA_DIR "GameData\KeyboardCleanProfile\DCS"
    New-Item -ItemType Directory -Force -Path $gkClean | Out-Null
    [System.IO.File]::WriteAllText((Join-Path $gkClean "KbTest.cf"), @'
local diff = {
	["keyDiffs"] = {
		["d1"] = { ["name"] = "Gear", ["removed"] = { [1] = { ["key"] = "G", }, }, },
		["d2"] = { ["name"] = "Flaps", ["removed"] = { [1] = { ["key"] = "F", }, }, },
		["d3"] = { ["name"] = "Hook", ["removed"] = { [1] = { ["key"] = "H", ["reformers"] = { [1] = "LCtrl", }, }, }, },
	},
}
return diff
'@, $gkUtf8)
    $gkProfile = Join-Path $gkDir "dcs.pr0file"
    Invoke-Gk @("relations", "add", "GK Flaps", "--button", "--node", "DCS:d2:KbTest", "--device", "Keyboard", "--input", "G", "--text") | Out-Null
    $gkDcs = Join-Path $gkDir "saved"
    New-Item -ItemType Directory -Force -Path (Join-Path $gkDcs "Config\Input") | Out-Null
    function Get-GkDcs {
        $script:gkOut = Invoke-Gk @("dcs", "export", $gkDcs, "--mode", "merge-overwrite", "--keep-keyboard-defaults", "false", "--text")
        $file = Join-Path $gkDcs "Config\Input\KbTest\keyboard\Keyboard.diff.lua"
        if (Test-Path $file) { return [System.IO.File]::ReadAllText($file) } else { return "" }
    }
    $gkCheck = Get-GkCheck "dcs" $gkDcs
    Assert-True (@($gkCheck.Conflicts).Count -eq 1 -and $gkCheck.Conflicts[0].GameAction -eq "Gear" -and $gkCheck.Conflicts[0].IsDefault -and $gkCheck.Conflicts[0].Effect -eq "replace") ("dcs: G is Gear's default key: " + ($gkCheck | ConvertTo-Json -Depth 6))
    function Get-GkDcsUse([string]$Input_) { return @(((Invoke-Gk @("keys", "uses", "--game", "dcs", "--path", $gkDcs, "--aircraft", "KbTest")) | ConvertFrom-Json).Uses | Where-Object { $_.Input -eq $Input_ }) }
    $gkG = @(Get-GkDcsUse "G")
    Assert-True ($gkG.Count -eq 1 -and $gkG[0].Title -eq "Gear" -and $gkG[0].IsDefault -and @($gkG[0].Conflicts) -contains "GK Flaps" -and $gkG[0].Effect -eq "replace") ("dcs uses: " + ($gkG | ConvertTo-Json -Depth 4))
    Assert-True (@(Get-GkDcsUse "H")[0].Modifiers[0] -eq "LeftControl") "dcs uses: Hook with Ctrl."
    $gkText = Get-GkDcs
    $gkG = @(Get-GkDcsUse "G")
    Assert-True (@($gkG | Where-Object { $_.Relation -eq "GK Flaps" }).Count -eq 1 -and @($gkG | Where-Object { $_.Title -eq "Gear" -and $_.Effect -eq "replace" }).Count -eq 1) ("dcs uses after the export: the bind and the function that lost the key: " + ($gkG | ConvertTo-Json -Depth 4))
    Assert-Match $gkText '\["d2"\][\s\S]*?\["added"\][\s\S]*?\["key"\]\s*=\s*"G"' "dcs: without an answer the profile gets the key, as ever."
    Assert-Match $script:gkOut "G: DCS used it for 'Gear', now 'GK Flaps'.*\(KbTest\)" ("dcs: the displaced default is listed: " + $script:gkOut)
    $gkKey = $gkCheck.Conflicts[0].Key
    Invoke-Gk @("keys", "choose", "--game", "dcs", "--path", $gkDcs, "--key", $gkKey, "--choice", "move", "--to", "LeftAlt+G", "--text") | Out-Null
    foreach ($gkRound in 1..2) {
        $gkText = Get-GkDcs
        Assert-Match $gkText '\["d1"\][\s\S]*?\["added"\][\s\S]*?\["key"\]\s*=\s*"G"[\s\S]*?"LAlt"' ("dcs: Gear moves to LAlt+G (export " + $gkRound + "): " + $gkText)
        Assert-True ([regex]::Matches($gkText, '"LAlt"').Count -eq 1) ("dcs: the moved key is there once: " + $gkText)
    }
    Invoke-Gk @("keys", "choose", "--game", "dcs", "--path", $gkDcs, "--key", $gkKey, "--choice", "keep", "--text") | Out-Null
    $gkText = Get-GkDcs
    Assert-NotMatch $gkText '\["d2"\][\s\S]*?\["added"\][\s\S]*?\["key"\]\s*=\s*"G"' ("dcs: with keep the profile's key is not written: " + $gkText)
    Assert-Match $script:gkOut "GK Flaps" ("dcs: the bind that stays out is listed: " + $script:gkOut)
    Write-Host "Game key smoke checks passed."
}
finally {
    $env:JOYPRO_DATA_DIR = $gkPrevious.Data
    $env:JOYPRO_FAKE_DEVICES = $gkPrevious.Devices
    $env:JOYPRO_INSTALL_DETECTION = $gkPrevious.Detection
}
