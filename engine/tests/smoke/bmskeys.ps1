# Falcon BMS keyboard keys: BMS 4.38.2 keeps them in JSON\KeyboardBindings_<aircraft>.json, older versions in
# "BMS - Auto.key". Dot-sourced by engine_smoke_test.ps1 (Run-Engine, Assert-*, $tempDir, $engineDir). Synthetic files,
# laid out like the launcher's; the command list comes from the stock key files of fixtures\bms-json.

function New-BkRow([int]$Line, [string]$Callback, [string]$Text, $Key, [int]$Flags, [int]$Chord, [int]$ChordFlags, [int]$Visible, [string]$Kind) {
    $keyText = if ($null -eq $Key) { "null" } else { [string]$Key }
    return @"
    {
      "source_line_number": $Line,
      "callback_name": "$Callback",
      "description": "$Text",
      "category_name": "6. MISCELLANEOUS",
      "section_name": "",
      "sound_id": -1,
      "key_scancode": $keyText,
      "key_modifier_flags": $Flags,
      "chord_scancode": $Chord,
      "chord_modifier_flags": $ChordFlags,
      "unused": 0,
      "visibility": $Visible,
      "row_kind": "$Kind",
      "is_modified": false
    }
"@.Replace("`r`n", "`n")
}
function Write-BkKeyboard([string]$Path, [string]$Aircraft, [string]$Stock, [string[]]$Rows) {
    $text = "{`n  `"schema_version`": 2,`n  `"binding_type`": `"keyboard`",`n  `"aircraft_profile`": `"$Aircraft`",`n  `"source_catalog_path`": `"C:\\Falcon BMS\\User\\Config\\$Stock`",`n  `"rows`": [`n" + ($Rows -join ",`n") + "`n  ]`n}`n"
    [System.IO.File]::WriteAllText($Path, $text.Replace("`n", "`r`n"), (New-Object System.Text.UTF8Encoding($false)))
}
function Get-BkRow([string]$Path, [string]$Callback) { return @(([System.IO.File]::ReadAllText($Path) | ConvertFrom-Json).rows | Where-Object { $_.callback_name -eq $Callback })[0] }
function Get-BkBase64([string]$Path) { return [Convert]::ToBase64String([System.IO.File]::ReadAllBytes($Path)) }

$previousBkFake = $env:JOYPRO_FAKE_DEVICES
$previousBkData = $env:JOYPRO_DATA_DIR
$env:JOYPRO_FAKE_DEVICES = Join-Path $engineDir "tests\\fixtures\\bms\\devices.tsv"
$env:JOYPRO_DATA_DIR = Join-Path $tempDir "bms-keys-data"
try {
    $bkConfig = Join-Path $tempDir "bms-keys\\Falcon BMS 4.38\\User\\Config"
    New-Item -Path $bkConfig -ItemType Directory -Force | Out-Null
    $bkConfig = (Get-Item -LiteralPath $bkConfig).FullName
    Copy-Item -Path (Join-Path $engineDir "tests\\fixtures\\bms-json\\Config\\*") -Destination $bkConfig -Recurse -Force
    $bk16 = Join-Path $bkConfig "JSON\\KeyboardBindings_F-16.json"
    $bk15 = Join-Path $bkConfig "JSON\\KeyboardBindings_F-15ABCD.json"
    Write-BkKeyboard $bk16 "F-16" "BMS - Full.key" @(
        (New-BkRow 1 "SimDoNothing" "BMS - Full" $null 0 0 0 -1 "CategoryHeader"),
        (New-BkRow 4 "SimHookToggle" "GEAR: HOOK Switch - Toggle" 37 2 0 0 1 "EditableCallback"),
        (New-BkRow 7 "SimTriggerFirstDetent" "STICK: FIRST TRIGGER DETENT" 53 2 0 0 1 "EditableCallback"),
        (New-BkRow 8 "SimPickle" "STICK: WEAPON RELEASE (Pickle)" 57 0 0 0 1 "EditableCallback"),
        (New-BkRow 9 "SimDMSUp" "STICK: DMS Up" 46 0 46 4 1 "EditableCallback"),
        (New-BkRow 10 "SimHotasPinkyShift" "STICK: PINKY SWITCH (DX SHIFT)" $null 0 0 0 1 "EditableCallback"),
        (New-BkRow 13 "TimeAccelerate" "SIM: Time Acceleration - Toggle 2x" 15 0 0 0 1 "EditableCallback"),
        (New-BkRow 14 "SimDoNothing" "RADIO: Tower menu" 20 0 0 0 0 "LockedCallback")
    )
    Write-BkKeyboard $bk15 "F-15ABCD" "BMS - Full-F15ABCD.key" @(
        (New-BkRow 4 "SimF15BitReset" "BIT: RCALL/RSET Switch - RSET (Reset)" $null 0 0 0 1 "EditableCallback"),
        (New-BkRow 7 "SimHookToggle" "HOOK: Switch - Toggle" 37 2 0 0 1 "EditableCallback")
    )
    $bkOriginal16 = Get-BkBase64 $bk16
    $bkOriginal15 = Get-BkBase64 $bk15
    Run-Engine @("bms", "refresh-db", $bkConfig, "--text") | Out-Null

    # The list of the game's keys: names, modifiers, chords and fixed keys.
    $bkKeys = Run-Engine @("keys", "uses", "--with-defaults", "--game", "FalconBMS", "--path", $bkConfig, "--text")
    Assert-True ($bkKeys.ExitCode -eq 0) ("bms keys failed: " + $bkKeys.Output)
    Assert-Match $bkKeys.Output "GEAR: HOOK Switch - Toggle" ("bms keys should list the hook key: " + $bkKeys.Output)
    Assert-Match $bkKeys.Output "RADIO: Tower menu" "bms keys should list keys BMS does not let the user change."
    Assert-Match $bkKeys.Output "after LeftAlt \+ C" ("bms keys should name the key pressed first: " + $bkKeys.Output)

    # Import with keys, export again: nothing changes.
    $bkPro = Join-Path $tempDir "bms-keys.pr0file"
    $bkImport = Run-Engine @("--profile", $bkPro, "bms", "import", $bkConfig, "--include-keyboard", "--text")
    Assert-True ($bkImport.ExitCode -eq 0) ("bms import with keys failed: " + $bkImport.Output)
    $bkRound = Run-Engine @("--profile", $bkPro, "bms", "export", $bkConfig, "--include-keyboard", "--text")
    Assert-Match $bkRound.Output "The BMS keyboard files already match" ("bms key round trip should change nothing: " + $bkRound.Output)
    Assert-True ((Get-BkBase64 $bk16) -eq $bkOriginal16 -and (Get-BkBase64 $bk15) -eq $bkOriginal15) "the bms key round trip must leave the keyboard files byte-identical."

    # A profile with keys only. Without --include-keyboard nothing is written.
    $bkOwn = Join-Path $tempDir "bms-keys-own.pr0file"
    Run-Engine @("--profile", $bkOwn, "relations", "add", "BK Trigger", "--node", "FalconBMS:SimTriggerFirstDetent", "--device", "Keyboard", "--input", "F5", "--reformer", "LShift$([char]0xA7)Keyboard$([char]0xA7)LeftShift$([char]0xA7)False", "--text") | Out-Null
    Run-Engine @("--profile", $bkOwn, "relations", "add", "BK Pinky", "--node", "FalconBMS:SimHotasPinkyShift", "--device", "Keyboard", "--input", "NumberPad1", "--text") | Out-Null
    $bkOff = Run-Engine @("--profile", $bkOwn, "bms", "export", $bkConfig, "--text")
    Assert-True ((Get-BkBase64 $bk16) -eq $bkOriginal16) ("keys must stay out of the BMS files while the keyboard is off: " + $bkOff.Output)
    $bkDry = Run-Engine @("--profile", $bkOwn, "bms", "export", $bkConfig, "--include-keyboard", "--dry-run", "--text")
    Assert-Match $bkDry.Output "Dry run: 1 BMS keyboard file\(s\) would change" ("bms key dry run: " + $bkDry.Output)
    Assert-True ((Get-BkBase64 $bk16) -eq $bkOriginal16) "a bms dry run must not write keys."
    $bkWrite = Run-Engine @("--profile", $bkOwn, "bms", "export", $bkConfig, "--include-keyboard", "--text")
    Assert-True ($bkWrite.ExitCode -eq 0) ("bms key export failed: " + $bkWrite.Output)
    $bkTrigger = Get-BkRow $bk16 "SimTriggerFirstDetent"
    Assert-True ($bkTrigger.key_scancode -eq 63 -and $bkTrigger.key_modifier_flags -eq 1 -and $bkTrigger.is_modified -eq $true) ("the trigger should have Shift+F5 (63) and be marked as changed: " + $bkWrite.Output)
    Assert-True ((Get-BkRow $bk16 "SimHotasPinkyShift").key_scancode -eq 79) "a function without a key should get numpad 1 (79)."
    $bkHook = Get-BkRow $bk16 "SimHookToggle"
    Assert-True ($bkHook.key_scancode -eq 37 -and $bkHook.key_modifier_flags -eq 2 -and $bkHook.is_modified -eq $false) "other BMS keys must stay."
    Assert-True ((Get-BkRow $bk16 "SimDMSUp").chord_scancode -eq 46) "a key with a first key (chord) must stay."
    Assert-True ((Get-BkBase64 $bk15) -eq $bkOriginal15) "an aircraft file without the bound functions must stay byte-identical."

    # A key the game uses for another function: left out and listed; taken only on request; a key outside JoyPro's list never.
    $bkTaken = Join-Path $tempDir "bms-keys-taken.pr0file"
    Run-Engine @("--profile", $bkTaken, "relations", "add", "BK Pinky", "--node", "FalconBMS:SimHotasPinkyShift", "--device", "Keyboard", "--input", "Space", "--text") | Out-Null
    $bkBefore = Get-BkBase64 $bk16
    $bkSkip = Run-Engine @("--profile", $bkTaken, "bms", "export", $bkConfig, "--include-keyboard", "--text")
    Assert-True ((Get-BkBase64 $bk16) -eq $bkBefore) ("a key the game uses must not be taken without being asked: " + $bkSkip.Output)
    Assert-Match $bkSkip.Output "STICK: WEAPON RELEASE \(Pickle\)" ("the export should name the function that has the key: " + $bkSkip.Output)
    $bkTake = Run-Engine @("--profile", $bkTaken, "bms", "export", $bkConfig, "--include-keyboard", "--replace-game-keys", "--text")
    Assert-Match $bkTake.Output "took the key Space from 'STICK: WEAPON RELEASE \(Pickle\)'" ("the export should list the function that lost its key: " + $bkTake.Output)
    Assert-True ($null -eq (Get-BkRow $bk16 "SimPickle").key_scancode -and (Get-BkRow $bk16 "SimHotasPinkyShift").key_scancode -eq 57) "--replace-game-keys should move the key."
    foreach ($bkFixed in @("Tab", "T")) {
        $bkFixedPro = Join-Path $tempDir ("bms-keys-fixed-" + $bkFixed + ".pr0file")
        Run-Engine @("--profile", $bkFixedPro, "relations", "add", "BK Pinky", "--node", "FalconBMS:SimHotasPinkyShift", "--device", "Keyboard", "--input", $bkFixed, "--text") | Out-Null
        $bkBefore = Get-BkBase64 $bk16
        $bkFixedOut = Run-Engine @("--profile", $bkFixedPro, "bms", "export", $bkConfig, "--include-keyboard", "--replace-game-keys", "--text")
        Assert-True ((Get-BkBase64 $bk16) -eq $bkBefore) ("a key of a function outside JoyPro's list must never be taken (" + $bkFixed + "): " + $bkFixedOut.Output)
    }

    # Mouse buttons are not in the BMS key files.
    $bkMouse = Join-Path $tempDir "bms-keys-mouse.pr0file"
    Run-Engine @("--profile", $bkMouse, "relations", "add", "BK Mouse", "--node", "FalconBMS:SimPickle", "--device", "Mouse", "--input", "MOUSE_BTN4", "--text") | Out-Null
    $bkMouseOut = Run-Engine @("--profile", $bkMouse, "bms", "export", $bkConfig, "--include-keyboard", "--text")
    Assert-Match $bkMouseOut.Output "keeps no mouse buttons" ("a mouse button must be refused for BMS: " + $bkMouseOut.Output)

    # A damaged or unknown keyboard file is refused, not repaired.
    foreach ($bkBad in @("cut", "schema")) {
        $bkText = [System.IO.File]::ReadAllText($bk16)
        $bkBadText = if ($bkBad -eq "cut") { $bkText.Substring(0, $bkText.Length - 40) } else { $bkText.Replace('"schema_version": 2', '"schema_version": 3') }
        [System.IO.File]::WriteAllText($bk16, $bkBadText, (New-Object System.Text.UTF8Encoding($false)))
        $bkBadOut = Run-Engine @("--profile", $bkOwn, "bms", "export", $bkConfig, "--include-keyboard", "--text")
        Assert-True ($bkBadOut.ExitCode -ne 0) ("an export into a damaged keyboard file must fail (" + $bkBad + "): " + $bkBadOut.Output)
        Assert-Match $bkBadOut.Output "Keyboard keys not written" "the refusal should say that the keys were not written."
        Assert-True ([System.IO.File]::ReadAllText($bk16) -eq $bkBadText) "a damaged keyboard file must be left alone."
        [System.IO.File]::WriteAllText($bk16, $bkText, (New-Object System.Text.UTF8Encoding($false)))
    }

    # ---- BMS up to 4.38.1: BMS - Auto.key ------------------------------------------------------------------------------
    $bkOld = Join-Path $tempDir "bms-keys-old\\Falcon BMS 4.38\\User\\Config"
    New-Item -Path $bkOld -ItemType Directory -Force | Out-Null
    Copy-Item -Path (Join-Path $engineDir "tests\\fixtures\\bms\\Config\\*") -Destination $bkOld -Recurse -Force
    $bkFull = Join-Path $bkOld "BMS - Full.key"
    Copy-Item -Path (Join-Path $engineDir "tests\\fixtures\\bms-json\\Config\\BMS - Full.key") -Destination $bkFull -Force
    $bkFullBefore = Get-BkBase64 $bkFull
    $bkNoAuto = Run-Engine @("--profile", $bkOwn, "bms", "export", $bkOld, "--include-keyboard", "--text")
    Assert-Match $bkNoAuto.Output "Start BMS once through its launcher" ("without BMS - Auto.key the export should say what to do: " + $bkNoAuto.Output)
    $bkAuto = Join-Path $bkOld "BMS - Auto.key"
    $bkAutoText = "# made by the launcher`nSimHookToggle 310 0 0x25 2 0 0 1 `"GEAR: HOOK Switch - Toggle`"`nSimTriggerFirstDetent -1 0 0x35 2 0 0 1 `"STICK: FIRST TRIGGER DETENT`"`nSimHotasPinkyShift -1 0 0xFFFFFFFF 0 0 0 1 `"STICK: PINKY SWITCH (DX SHIFT)`"`nSimPickle -1 -1 -2 0 0x0 0`n"
    [System.IO.File]::WriteAllText($bkAuto, $bkAutoText)
    $bkOldOut = Run-Engine @("--profile", $bkOwn, "bms", "export", $bkOld, "--include-keyboard", "--text")
    Assert-True ($bkOldOut.ExitCode -eq 0) ("bms key export into BMS - Auto.key failed: " + $bkOldOut.Output)
    $bkExpected = $bkAutoText.Replace("SimTriggerFirstDetent -1 0 0x35 2 0 0 1", "SimTriggerFirstDetent -1 0 0x3F 1 0 0 1").Replace("SimHotasPinkyShift -1 0 0xFFFFFFFF", "SimHotasPinkyShift -1 0 0x4F")
    Assert-True ([System.IO.File]::ReadAllText($bkAuto) -eq $bkExpected) ("only the two bound lines of BMS - Auto.key should change: " + [System.IO.File]::ReadAllText($bkAuto))
    Assert-True ((Get-BkBase64 $bkFull) -eq $bkFullBefore) "the stock key file must never change."
    # ---- keyboard and mouse (docs/keyboard-and-mouse-tests.md) ----------------------------------------------------------
    . (Join-Path $engineDir "tests\lib\keyboardmouse.ps1")
    Test-KmGame @{
        Id = "FalconBMS"; Cmd = "bms"; Fixture = "bms-json"; Config = "Config"; Devices = "bms\devices.tsv"; Stick = "Smoke Stick {11111111-2222-3333-4444-555555555555}"
        Actions = @("SimTriggerFirstDetent", "SimPickle", "SimTriggerSecondDetent", "SimHotasPinkyShift"); NoMouse = $true; KeyNote = $true
        Foreign = @('"callback_name": "KmUnknown"', '"row_kind": "LockedCallback"')
        Setup = {
            param($dir)
            Write-BkKeyboard (Join-Path $dir "Config\JSON\KeyboardBindings_F-16.json") "F-16" "BMS - Full.key" @(
                (New-BkRow 1 "SimDoNothing" "BMS - Full" $null 0 0 0 -1 "CategoryHeader"),
                (New-BkRow 4 "SimHookToggle" "GEAR: HOOK Switch - Toggle" 37 2 0 0 1 "EditableCallback"),
                (New-BkRow 7 "SimTriggerFirstDetent" "STICK: FIRST TRIGGER DETENT" $null 0 0 0 1 "EditableCallback"),
                (New-BkRow 8 "SimPickle" "STICK: WEAPON RELEASE (Pickle)" $null 0 0 0 1 "EditableCallback"),
                (New-BkRow 9 "SimDMSUp" "STICK: DMS Up" 46 0 46 4 1 "EditableCallback"),
                (New-BkRow 10 "TimeAccelerate" "SIM: Time Acceleration - Toggle 2x" 15 0 0 0 1 "EditableCallback"),
                (New-BkRow 12 "KmUnknown" "A function of a newer BMS" 21 0 0 0 1 "EditableCallback"),
                (New-BkRow 14 "SimDoNothing" "RADIO: Tower menu" 20 0 0 0 0 "LockedCallback")
            )
        }
    }
}
finally {
    $env:JOYPRO_FAKE_DEVICES = $previousBkFake
    $env:JOYPRO_DATA_DIR = $previousBkData
}
