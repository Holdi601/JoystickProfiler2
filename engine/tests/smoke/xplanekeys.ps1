# X-Plane keyboard keys ("X-Plane Keys.prf", "<Name> - Keys.prf"; docs/games/xplane.md). Synthetic key lists.
# Dot-sourced by engine_smoke_test.ps1 (Run-Engine, Assert-*, $tempDir, $engineDir).

$xkPreviousFake = $env:JOYPRO_FAKE_DEVICES
$xkPreviousData = $env:JOYPRO_DATA_DIR
$xkPreviousLayout = $env:JOYPRO_TEST_KEYBOARD_LAYOUT
$env:JOYPRO_FAKE_DEVICES = Join-Path $engineDir "tests\fixtures\xplane\devices.tsv"
$env:JOYPRO_DATA_DIR = Join-Path $tempDir "xplane-keys-data"
$env:JOYPRO_TEST_KEYBOARD_LAYOUT = "us"
$xkLatin1 = [System.Text.Encoding]::GetEncoding(28591)
function Get-XkBytes([string]$Path) { return [Convert]::ToBase64String([System.IO.File]::ReadAllBytes($Path)) }
function Get-XkLines([string]$Path) { return @($xkLatin1.GetString([System.IO.File]::ReadAllBytes($Path)) -split "`n") }
function New-XkFolder([string]$Name) {
    $dir = Join-Path $tempDir ("xplane-keys\" + $Name)
    New-Item -Path $dir -ItemType Directory -Force | Out-Null
    $dir = (Get-Item -LiteralPath $dir).FullName
    Copy-Item -Path (Join-Path $engineDir "tests\fixtures\xplane\X-Plane Joystick Settings.prf") -Destination $dir -Force
    # Two commands on one key, a plugin command with a (non-ASCII) description, a key without a name, a line of a newer version.
    $text = @(
        "I", "1005 Version",
        "Escape <NONE> sim/operation/show_menu",
        "G <NONE> sim/flight_controls/landing_gear_toggle",
        "F CTRL sim/operation/fail_system",
        "1 <NONE> sim/flight_controls/flaps_up",
        "2 <NONE> sim/flight_controls/flaps_down",
        "2 <NONE> sim/general/zoom_in",
        "L SHIFT+CTRL sim/lights/landing_lights_toggle",
        "K CTRL MyPlugin/do_it Do it, gr$([char]0xFC)n",
        "Mystery <NONE> sim/lights/nav_lights_toggle",
        "future line"
    ) -join "`n"
    [System.IO.File]::WriteAllBytes((Join-Path $dir "X-Plane Keys.prf"), $xkLatin1.GetBytes($text + "`n"))
    return $dir
}
function Add-XkKey([string]$Profile, [string]$Name, [string]$Command, [string]$Key, [string[]]$Modifiers, [string]$Device = "Keyboard") {
    $xkArgs = @("--profile", $Profile, "relations", "add", $Name, "--node", ("XPlane12:" + $Command), "--device", $Device, "--input", $Key, "--text")
    foreach ($m in @($Modifiers | Where-Object { $_ })) { $xkArgs += @("--reformer", ($m + [char]0xA7 + "Keyboard" + [char]0xA7 + $m + [char]0xA7 + "False")) }
    $r = Run-Engine $xkArgs
    Assert-True ($r.ExitCode -eq 0) ("relations add " + $Name + " failed: " + $r.Output)
}
try {
    $xkDir = New-XkFolder "a"
    $xkPrf = Join-Path $xkDir "X-Plane Joystick Settings.prf"
    $xkKeys = Join-Path $xkDir "X-Plane Keys.prf"
    $xkOriginal = Get-XkBytes $xkKeys
    $xkPrfOriginal = Get-XkBytes $xkPrf

    # The list of the game's keys: current ones, defaults, plugins, menu keys.
    $xkList = Run-Engine @("keys", "uses", "--with-defaults", "--game", "XPlane12", "--path", $xkPrf)
    Assert-True ($xkList.ExitCode -eq 0) ("xplane keys failed: " + $xkList.Output)
    $xkJson = $xkList.Output.Substring($xkList.Output.IndexOf('{')) | ConvertFrom-Json
    $xkUses = @($xkJson.Keys)
    $xkGear = @($xkUses | Where-Object { $_.Action -eq "sim/flight_controls/landing_gear_toggle" })
    Assert-True ($xkGear.Count -eq 1 -and $xkGear[0].Input -eq "G" -and $xkGear[0].IsCurrent -and $xkGear[0].IsDefault -and $xkGear[0].CanChange) ("the gear key should be current and default: " + ($xkGear | ConvertTo-Json -Compress))
    $xkMenu = @($xkUses | Where-Object { $_.Action -eq "sim/operation/show_menu" })[0]
    Assert-True (-not $xkMenu.CanChange) "X-Plane's menu key must not be offered for a change."
    Assert-True (@($xkUses | Where-Object { $_.Action -eq "MyPlugin/do_it" -and $_.Title -match "^Do it" -and -not $_.IsDefault }).Count -eq 1) "a plugin's key should be listed with its description."
    Assert-True (@($xkUses | Where-Object { $_.IsDefault -and -not $_.IsCurrent }).Count -gt 100) "X-Plane's default keys should be listed."

    # Import with keys, export again: nothing changes. Without the switch no key is imported.
    $xkPro = Join-Path $tempDir "xplane-keys.pr0file"
    $xkImport = Run-Engine @("--profile", $xkPro, "xplane12", "import", $xkPrf, "--include-keyboard", "--text")
    Assert-True ($xkImport.ExitCode -eq 0) ("xplane import with keys failed: " + $xkImport.Output)
    $xkBinds = Run-Engine @("--profile", $xkPro, "binds", "list", "--text")
    Assert-Match $xkBinds.Output "Keyboard" ("xplane import --include-keyboard should import keys: " + $xkBinds.Output)
    $xkRound = Run-Engine @("--profile", $xkPro, "xplane12", "export", $xkPrf, "--include-keyboard", "--text")
    Assert-True ($xkRound.ExitCode -eq 0) ("xplane key round trip failed: " + $xkRound.Output)
    Assert-Match $xkRound.Output "key list already matches" ("xplane key round trip should change nothing: " + $xkRound.Output)
    Assert-True ((Get-XkBytes $xkKeys) -eq $xkOriginal) "the xplane key round trip must leave the key list byte-identical."
    $xkPlain = Join-Path $tempDir "xplane-nokeys.pr0file"
    $null = Run-Engine @("--profile", $xkPlain, "xplane12", "import", $xkPrf, "--text")
    $xkPlainBinds = Run-Engine @("--profile", $xkPlain, "binds", "list", "--text")
    Assert-NotMatch $xkPlainBinds.Output "Keyboard" "without --include-keyboard no key may be imported."

    # A profile with keys only: nothing without the switch, nothing in a dry run, then only the profile's lines; the
    # joystick file stays as it is, in every mode.
    $xkDir = New-XkFolder "b"
    $xkPrf = Join-Path $xkDir "X-Plane Joystick Settings.prf"
    $xkKeys = Join-Path $xkDir "X-Plane Keys.prf"
    $xkOwn = Join-Path $tempDir "xplane-keys-own.pr0file"
    Add-XkKey $xkOwn "XK Beacon" "sim/lights/beacon_lights_toggle" "B" @("LeftControl", "LeftShift")
    Add-XkKey $xkOwn "XK Brakes" "sim/flight_controls/speed_brakes_toggle" "NumberPad5" @()
    $xkOff = Run-Engine @("--profile", $xkOwn, "xplane12", "export", $xkPrf, "--text")
    Assert-True ((Get-XkBytes $xkKeys) -eq $xkOriginal) ("keys must stay out while the keyboard is off: " + $xkOff.Output)
    $xkDry = Run-Engine @("--profile", $xkOwn, "xplane12", "export", $xkPrf, "--include-keyboard", "--dry-run", "--text")
    Assert-Match $xkDry.Output "Dry run: 2 line\(s\) of X-Plane's key list would change" ("xplane key dry run: " + $xkDry.Output)
    Assert-True ((Get-XkBytes $xkKeys) -eq $xkOriginal) "an xplane dry run must not write keys."
    $xkWrite = Run-Engine @("--profile", $xkOwn, "xplane12", "export", $xkPrf, "--include-keyboard", "--mode", "clean", "--nuke-untouched-devices", "--text")
    Assert-True ($xkWrite.ExitCode -eq 0) ("xplane key export failed: " + $xkWrite.Output)
    $xkExpected = @(@($xkLatin1.GetString([Convert]::FromBase64String($xkOriginal)) -split "`n" | Where-Object { $_ }) + @("B SHIFT+CTRL sim/lights/beacon_lights_toggle", "Numpad-5 <NONE> sim/flight_controls/speed_brakes_toggle", "")) -join "`n"
    Assert-True (((Get-XkLines $xkKeys) -join "`n") -eq $xkExpected) ("only the profile's lines may be added: " + ((Get-XkLines $xkKeys) -join " / "))
    Assert-True ((Get-XkBytes $xkPrf) -eq $xkPrfOriginal) "a profile with keys only must leave the joystick file as it is, also in clean mode with nuke."
    $xkAgain = Get-XkBytes $xkKeys
    $null = Run-Engine @("--profile", $xkOwn, "xplane12", "export", $xkPrf, "--include-keyboard", "--text")
    Assert-True ((Get-XkBytes $xkKeys) -eq $xkAgain) "a second export must change nothing."
    $xkUndo = Run-Engine @("backups", "list", "--text")
    Assert-Match $xkUndo.Output "Keys\.prf|XPlane|X-Plane" ("the key list should have a backup: " + $xkUndo.Output)

    # The watcher: a key changed in X-Plane is offered. A record of an older version, made without the keys, says nothing
    # about them: none of X-Plane's keys may look new then.
    $xkStatus = Run-Engine @("--profile", $xkOwn, "sync", "status", "--game", "XPlane12", "--path", $xkPrf)
    Assert-Match $xkStatus.Output "X-Plane Keys\.prf" ("the key list should be watched once JoyPro wrote to it: " + $xkStatus.Output)
    $xkInGame = $xkLatin1.GetBytes($xkLatin1.GetString([System.IO.File]::ReadAllBytes($xkKeys)).Replace("Numpad-5 <NONE> sim/flight_controls/speed_brakes_toggle", "Numpad-6 <NONE> sim/flight_controls/speed_brakes_toggle"))
    [System.IO.File]::WriteAllBytes($xkKeys, $xkInGame)
    $xkDiff = Run-Engine @("--profile", $xkOwn, "sync", "diff", "--game", "XPlane12", "--path", $xkPrf)
    $xkChanges = @(($xkDiff.Output.Substring($xkDiff.Output.IndexOf('{')) | ConvertFrom-Json).Changes)
    Assert-True ($xkChanges.Count -eq 1) ("one key changed in X-Plane should be one change: " + $xkDiff.Output)
    $xkRecords = @(Get-ChildItem -LiteralPath $env:JOYPRO_DATA_DIR -Recurse -Filter "XPlane12.json" | Where-Object { [System.IO.File]::ReadAllText($_.FullName) -match "KeysIncluded" })
    Assert-True ($xkRecords.Count -gt 0) "the sync record should say that it holds the keys."
    foreach ($xkRecord in $xkRecords) { [System.IO.File]::WriteAllText($xkRecord.FullName, ([System.IO.File]::ReadAllText($xkRecord.FullName) -replace '"KeysIncluded"\s*:\s*true', '"KeysIncluded":false')) }
    $xkOldDiff = Run-Engine @("--profile", $xkOwn, "sync", "diff", "--game", "XPlane12", "--path", $xkPrf)
    Assert-True (@(($xkOldDiff.Output.Substring($xkOldDiff.Output.IndexOf('{')) | ConvertFrom-Json).Changes).Count -eq 0) ("a record without keys must offer no key changes: " + $xkOldDiff.Output)
    [System.IO.File]::WriteAllBytes($xkKeys, [Convert]::FromBase64String($xkAgain))

    # A key X-Plane uses: left out and listed; with --replace-game-keys taken and listed, both commands of the key go.
    $xkTaken = Join-Path $tempDir "xplane-keys-taken.pr0file"
    Add-XkKey $xkTaken "XK Flaps" "sim/lights/beacon_lights_toggle" "D2" @()
    Add-XkKey $xkTaken "XK Menu" "sim/flight_controls/speed_brakes_toggle" "Escape" @()
    $xkBefore = Get-XkBytes $xkKeys
    $xkKept = Run-Engine @("--profile", $xkTaken, "xplane12", "export", $xkPrf, "--include-keyboard", "--text")
    Assert-True ((Get-XkBytes $xkKeys) -eq $xkBefore) ("a key X-Plane uses must not be taken without --replace-game-keys: " + $xkKept.Output)
    Assert-Match $xkKept.Output "XK Flaps" ("the bind that was left out should be listed: " + $xkKept.Output)
    $xkReplace = Run-Engine @("--profile", $xkTaken, "xplane12", "export", $xkPrf, "--include-keyboard", "--replace-game-keys", "--text")
    $xkText = (Get-XkLines $xkKeys) -join "`n"
    Assert-Match $xkText "(?m)^2 <NONE> sim/lights/beacon_lights_toggle$" ("the key should be taken: " + $xkReplace.Output)
    Assert-NotMatch $xkText "flaps_down|zoom_in" "both commands of the taken key should be gone."
    Assert-Match $xkReplace.Output "was taken from X-Plane's" ("a taken key must be listed: " + $xkReplace.Output)
    Assert-Match $xkText "(?m)^Escape <NONE> sim/operation/show_menu$" "X-Plane's menu key must never be taken."
    Assert-Match $xkText "Do it, gr$([char]0xFC)n" "the plugin's line must keep its bytes."
    Assert-NotMatch $xkText "B SHIFT\+CTRL sim/lights/beacon_lights_toggle" "the key JoyPro wrote for the command before should move."

    # Refused: mouse, a modifier alone, a key without a name in X-Plane, a key whose place differs on a German keyboard.
    $xkBad = Join-Path $tempDir "xplane-keys-bad.pr0file"
    Add-XkKey $xkBad "XK Mouse" "sim/lights/beacon_lights_on" "MOUSE_BTN4" @() "Mouse"
    Add-XkKey $xkBad "XK Bare" "sim/lights/beacon_lights_off" "LeftShift" @()
    Add-XkKey $xkBad "XK Oem" "sim/lights/landing_lights_on" "Oem102" @()
    Add-XkKey $xkBad "XK Zed" "sim/lights/landing_lights_off" "Z" @("RightAlt")
    $xkBefore = Get-XkBytes $xkKeys
    $env:JOYPRO_TEST_KEYBOARD_LAYOUT = "de"
    $xkRefused = Run-Engine @("--profile", $xkBad, "xplane12", "export", $xkPrf, "--include-keyboard", "--text")
    Assert-True ((Get-XkBytes $xkKeys) -eq $xkBefore) ("refused keys must not be written: " + $xkRefused.Output)
    foreach ($xkExpect in @("no mouse buttons", "only together with another key", "no name for the key 'Oem102'", "not certain which key X-Plane would use for 'Z'")) {
        Assert-Match $xkRefused.Output $xkExpect ("missing refusal '" + $xkExpect + "': " + $xkRefused.Output)
    }
    $env:JOYPRO_TEST_KEYBOARD_LAYOUT = "us"
    $xkRight = Run-Engine @("--profile", $xkBad, "xplane12", "export", $xkPrf, "--include-keyboard", "--text")
    Assert-Match ((Get-XkLines $xkKeys) -join "`n") "(?m)^Z ALT sim/lights/landing_lights_off$" ("Z should be written on a US keyboard: " + $xkRight.Output)
    Assert-Match $xkRight.Output "does not tell the left and the right" "the note about left and right modifiers is missing."

    # A control profile has its own list; the global one stays.
    Copy-Item -LiteralPath $xkPrf -Destination (Join-Path $xkDir "Heli - Joysticks.prf")
    [System.IO.File]::WriteAllBytes((Join-Path $xkDir "Heli - Keys.prf"), $xkLatin1.GetBytes("I`r`n1005 Version`r`nG <NONE> sim/flight_controls/landing_gear_toggle"))
    $xkGlobal = Get-XkBytes $xkKeys
    $null = Run-Engine @("--profile", $xkOwn, "xplane12", "export", (Join-Path $xkDir "Heli - Joysticks.prf"), "--include-keyboard", "--text")
    $xkHeli = $xkLatin1.GetString([System.IO.File]::ReadAllBytes((Join-Path $xkDir "Heli - Keys.prf")))
    Assert-True ($xkHeli -eq "I`r`n1005 Version`r`nG <NONE> sim/flight_controls/landing_gear_toggle`r`nB SHIFT+CTRL sim/lights/beacon_lights_toggle`r`nNumpad-5 <NONE> sim/flight_controls/speed_brakes_toggle") ("the control profile's list should get the keys and keep its line ends: " + $xkHeli)
    Assert-True ((Get-XkBytes $xkKeys) -eq $xkGlobal) "the global key list must stay when a control profile is exported."

    # Damaged and missing lists: left alone, with a reason.
    $xkDir = New-XkFolder "c"
    $xkPrf = Join-Path $xkDir "X-Plane Joystick Settings.prf"
    $xkKeys = Join-Path $xkDir "X-Plane Keys.prf"
    foreach ($xkDamage in @("", "not a list", "I`n1005 Version`n$([char]0)$([char]0)$([char]0)garbage")) {
        [System.IO.File]::WriteAllBytes($xkKeys, $xkLatin1.GetBytes($xkDamage))
        $xkBefore = Get-XkBytes $xkKeys
        $xkDamaged = Run-Engine @("--profile", $xkOwn, "xplane12", "export", $xkPrf, "--include-keyboard", "--text")
        Assert-True ((Get-XkBytes $xkKeys) -eq $xkBefore) "a damaged key list must be left as it is."
        Assert-Match $xkDamaged.Output "2 key\(s\) not written" ("a damaged key list should be named: " + $xkDamaged.Output)
    }
    Remove-Item -LiteralPath $xkKeys
    $xkMissing = Run-Engine @("--profile", $xkOwn, "xplane12", "export", $xkPrf, "--include-keyboard", "--text")
    Assert-Match $xkMissing.Output "Start X-Plane once" ("a missing key list should say what to do: " + $xkMissing.Output)
    Assert-True (-not (Test-Path -LiteralPath $xkKeys)) "JoyPro must not make up a key list."
    Write-Host "X-Plane keyboard keys: ok"
}
finally {
    $env:JOYPRO_FAKE_DEVICES = $xkPreviousFake
    $env:JOYPRO_DATA_DIR = $xkPreviousData
    $env:JOYPRO_TEST_KEYBOARD_LAYOUT = $xkPreviousLayout
}
