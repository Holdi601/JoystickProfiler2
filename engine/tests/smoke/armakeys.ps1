# Arma 3 and Arma 2 / OA: keyboard keys, mouse buttons and wheel steps in the player profile. Dot-sourced by
# engine_smoke_test.ps1 (Run-Engine, Assert-*, $tempDir, $engineDir). Synthetic profiles; the default keys come from a
# synthetic Arma 3 folder (bin.pbo with a binarized config.bin in the shape of the game's).

$akPreviousData = $env:JOYPRO_DATA_DIR
$akPreviousFake = $env:JOYPRO_FAKE_DEVICES
$env:JOYPRO_FAKE_DEVICES = Join-Path $engineDir "tests\fixtures\wardogs\devices.tsv"
$env:JOYPRO_DATA_DIR = Join-Path $tempDir "arma-keys-data"
$akDir = Join-Path $tempDir "arma-keys"
New-Item -Path (Join-Path $akDir "game\Dta") -ItemType Directory -Force | Out-Null

function Write-AkZ([System.IO.BinaryWriter]$W, [string]$Text) { $W.Write([System.Text.Encoding]::ASCII.GetBytes($Text)); $W.Write([byte]0) }
function Write-AkArray([System.IO.BinaryWriter]$W, [object[]]$Values) {
    $W.Write([byte]$Values.Count)
    foreach ($value in $Values) {
        if ($value -is [string]) { $W.Write([byte]0); Write-AkZ $W $value }
        elseif ($value -is [int]) { $W.Write([byte]2); $W.Write([int]$value) }
        else { $W.Write([byte]3); Write-AkArray $W @($value) }
    }
}
function New-AkGame([string]$Path) {
    $ms = New-Object System.IO.MemoryStream
    $w = New-Object System.IO.BinaryWriter($ms)
    $w.Write([byte[]](0, 0x72, 0x61, 0x50)); $w.Write([int]0); $w.Write([int]8); $w.Write([int]0)
    foreach ($class in @("CfgDefaultKeysPresets", "Default", "Mappings")) {
        Write-AkZ $w ""; $w.Write([byte]1); $w.Write([byte]0); Write-AkZ $w $class; $w.Write([int]($ms.Position + 4))
    }
    Write-AkZ $w ""; $w.Write([byte]5)
    $w.Write([byte]2); Write-AkZ $w "launchCM"; Write-AkArray $w @(46)
    $w.Write([byte]2); Write-AkZ $w "flapsDown"; Write-AkArray $w @(37, "256+0x25")
    $w.Write([byte]2); Write-AkZ $w "fire"; Write-AkArray $w @(, @(29, 65536))
    $w.Write([byte]2); Write-AkZ $w "zoomIn"; Write-AkArray $w @("(0x00100000  + 4)")
    $w.Write([byte]2); Write-AkZ $w "carLinearLeft"; Write-AkArray $w @("STICK_AXIS+8+0")
    $w.Flush()
    $data = $ms.ToArray()
    $pboStream = New-Object System.IO.MemoryStream
    $p = New-Object System.IO.BinaryWriter($pboStream)
    Write-AkZ $p "config.bin"; $p.Write([int]0); $p.Write([int]$data.Length); $p.Write([int]0); $p.Write([int]0); $p.Write([int]$data.Length)
    Write-AkZ $p ""; foreach ($i in 1..5) { $p.Write([int]0) }
    $p.Write([byte[]]$data); $p.Flush()
    [System.IO.File]::WriteAllBytes((Join-Path $Path "Dta\bin.pbo"), $pboStream.ToArray())
}
function New-AkRelation([string]$Profile, [string]$Name, [string]$Node, [string]$Device, [string]$Key, [string]$Held) {
    $akArgs = @("--profile", $Profile, "relations", "add", $Name, "--node", $Node, "--device", $Device, "--input", $Key, "--text")
    if ($Held) { $akArgs += @("--reformer", "$Held$([char]0xA7)Keyboard$([char]0xA7)$Held$([char]0xA7)False") }
    $akAdded = Run-Engine $akArgs
    Assert-True ($akAdded.ExitCode -eq 0) ("relations add " + $Name + " failed: " + $akAdded.Output)
}

try {
    New-AkGame (Join-Path $akDir "game")
    Assert-True ((Run-Engine @("games", "install", "set", "Arma3", (Join-Path $akDir "game"), "--text")).ExitCode -eq 0) "games install set Arma3 failed."
    $akFile = Join-Path $akDir "Keys.Arma3Profile"
    # LaunchCM and FlapsDown have no line (the game uses its defaults); MoveForward is on foot, Fire is outside JoyPro's list.
    $akText = @("version=2;", "keyMoveForward[]={17,200};", "keyFire[]={487653376};", "keyHeliCyclicForward[]={17,200,196873,1048579};", "keyHeliCyclicBack[]={196865};", "keyHeliForward[]={17};",
        "keyAutoHover[]={45,301};", "keyLandGear[]={34};", "keyEject[]={303};", "keyHeliWheelsBrake[]={-1659699183};", "keyNextWeapon[]={33};", "keyHeliRopeAction[]={19};", "keyFlapsUp[]={486539302};",
        "class JoysticksList", "{", "`tclass Joystick1", "`t{", "`t`tguid=`"11111111-2222-3333-4444-555555555555`";", "`t`tname=`"Smoke Stick`";", "`t`toffset=256;", "`t`tisXInput=0;", "`t`tmode=`"Custom`";", "`t};", "};", "") -join "`r`n"
    [System.IO.File]::WriteAllText($akFile, $akText)

    # The game's keys: current and default, combinations, contexts.
    $akKeys = Run-Engine @("keys", "uses", "--with-defaults", "--game", "Arma3", "--path", $akFile, "--text")
    Assert-True ($akKeys.ExitCode -eq 0) ("arma3 keys failed: " + $akKeys.Output)
    foreach ($akExpected in @("(?m)^  - MoveForward.* <- Keyboard W \[current\] Not in aircraft fixed", "(?m)^  - Fire.* <- Mouse LeftControl \+ MOUSE_BTN1 \[current, default\] fixed",
        "(?m)^  - AutoHover.* <- Keyboard X \(2x\) \[current\] Helicopter", "(?m)^  - HeliWheelsBrake.* <- Keyboard RightControl \+ W \[current\] Helicopter",
        "(?m)^  - FlapsUp.* <- Keyboard LeftControl \+ L \[current\]", "(?m)^  - LaunchCM.* <- Keyboard C \[current, default\]", "(?m)^  - FlapsDown.* <- Keyboard K \(2x\) \[current, default\]",
        "(?m)^  - ZoomIn.* <- Mouse MOUSE_WHEEL_UP \[current, default\]")) {
        Assert-Match $akKeys.Output $akExpected ("arma3 keys should hold " + $akExpected + ": " + $akKeys.Output)
    }
    Assert-NotMatch $akKeys.Output "does not know" "joystick defaults are no unknown keys."

    # Import with keys and export again: nothing changes (an old profile's combination form stays as well).
    $akPro = Join-Path $akDir "import.pr0file"
    $akImport = Run-Engine @("--profile", $akPro, "arma3", "import", $akFile, "--include-keyboard", "--text")
    Assert-True ($akImport.ExitCode -eq 0) ("arma3 import with keys failed: " + $akImport.Output)
    Assert-Match $akImport.Output "2 key\(s\) of Arma 3 not read: double taps" ("the import should say which keys it left out: " + $akImport.Output)
    $akRound = Run-Engine @("--profile", $akPro, "arma3", "export", $akFile, "--include-keyboard", "--text")
    Assert-Match $akRound.Output "already matches" ("arma3 key round trip should change nothing: " + $akRound.Output)
    Assert-True ([System.IO.File]::ReadAllText($akFile) -eq $akText) "the arma3 key round trip must leave the profile byte-identical."
    # A moved key: the old one goes, everything else of the line stays.
    $akGear = @((Run-Engine @("--profile", $akPro, "relations", "list", "--text")).Output -split "`r?`n" | Where-Object { $_ -match "Keyboard::G " })[0].Split("|")[0].Trim()
    $akSet = Run-Engine @("--profile", $akPro, "binds", "set", $akGear, "--device", "Keyboard", "--input", "F7", "--text")
    Assert-True ($akSet.ExitCode -eq 0) ("binds set failed: " + $akSet.Output)
    Run-Engine @("--profile", $akPro, "arma3", "export", $akFile, "--include-keyboard", "--text") | Out-Null
    Assert-True ([System.IO.File]::ReadAllText($akFile) -eq $akText.Replace("keyLandGear[]={34};", "keyLandGear[]={65};")) ("a moved key should replace the imported one, in its line only: " + [System.IO.File]::ReadAllText($akFile))

    # A new profile on a file JoyPro never saw: the game's own keys stay, JoyPro's are added.
    [System.IO.File]::WriteAllText($akFile, $akText)
    Remove-Item -LiteralPath ($akFile + ".joypro.json"), ($akFile + ".joypro-meta.json") -Force
    $akOwn = Join-Path $akDir "own.pr0file"
    New-AkRelation $akOwn "AK Gear" "Arma3:LandGear" "Keyboard" "F8" ""
    New-AkRelation $akOwn "AK Hover" "Arma3:AutoHover" "Keyboard" "H" "LeftShift"
    New-AkRelation $akOwn "AK Eject" "Arma3:Eject" "Mouse" "MOUSE_BTN4" "RightControl"
    New-AkRelation $akOwn "AK CM" "Arma3:LaunchCM" "Mouse" "MOUSE_WHEEL_DOWN" ""
    New-AkRelation $akOwn "AK Flaps" "Arma3:FlapsUp" "Keyboard" "L" "LeftControl"
    $akOff = Run-Engine @("--profile", $akOwn, "arma3", "export", $akFile, "--text")
    Assert-True ([System.IO.File]::ReadAllText($akFile) -eq $akText) ("keys must stay out while the keyboard is off: " + $akOff.Output)
    $akDry = Run-Engine @("--profile", $akOwn, "arma3", "export", $akFile, "--include-keyboard", "--dry-run", "--text")
    Assert-Match $akDry.Output "Dry run: 4 key line\(s\)" ("arma3 key dry run: " + $akDry.Output)
    Assert-True ([System.IO.File]::ReadAllText($akFile) -eq $akText -and -not (Test-Path ($akFile + ".joypro.json"))) "an arma3 dry run must not write keys."
    $akWrite = Run-Engine @("--profile", $akOwn, "arma3", "export", $akFile, "--mode", "clean", "--include-keyboard", "--text")
    Assert-True ($akWrite.ExitCode -eq 0) ("arma3 key export failed: " + $akWrite.Output)
    # LShift+H = 0x2A130023; RCtrl+mouse 4 = 0x9D110003; LaunchCM had no line: its default C is kept.
    $akWanted = $akText.Replace("keyLandGear[]={34};", "keyLandGear[]={34,66};").Replace("keyAutoHover[]={45,301};", "keyAutoHover[]={45,301,705888291};").Replace("keyEject[]={303};", "keyEject[]={303,-1659830269};").Replace("keyFlapsUp[]={486539302};", "keyFlapsUp[]={486539302};`r`nkeyLaunchCM[]={46,1048581};")
    Assert-True ([System.IO.File]::ReadAllText($akFile) -eq $akWanted) ("arma3 key export wrote something else: " + [System.IO.File]::ReadAllText($akFile))
    $akAgain = Run-Engine @("--profile", $akOwn, "arma3", "export", $akFile, "--mode", "clean", "--include-keyboard", "--text")
    Assert-Match $akAgain.Output "already matches" ("a second arma3 key export should change nothing: " + $akAgain.Output)

    # Keys the game uses: on foot and in the other vehicle they are no conflict, in the same aircraft they are.
    $akBefore = [System.IO.File]::ReadAllText($akFile)
    $akTaken = Join-Path $akDir "taken.pr0file"
    New-AkRelation $akTaken "AK Taken" "Arma3:HeliRopeAction" "Keyboard" "X" ""
    $akSkip = Run-Engine @("--profile", $akTaken, "arma3", "export", $akFile, "--include-keyboard", "--text")
    Assert-True ([System.IO.File]::ReadAllText($akFile) -eq $akBefore) ("a key the game uses must not be taken without being asked: " + $akSkip.Output)
    $akTake = Run-Engine @("--profile", $akTaken, "arma3", "export", $akFile, "--include-keyboard", "--replace-game-keys", "--text")
    Assert-Match $akTake.Output "'AK Taken' \(HeliRopeAction\) took X from .*\(AutoHover\)" ("the export should list the function that lost its key: " + $akTake.Output)
    $akAfter = [System.IO.File]::ReadAllText($akFile)
    Assert-Match $akAfter "(?m)^keyAutoHover\[\]=\{301,705888291\};" "only the taken key should leave the line."
    Assert-Match $akAfter "(?m)^keyHeliRopeAction\[\]=\{19,45\};" "the taken key should be added to the action's own."
    $akNoConflict = Join-Path $akDir "other.pr0file"
    New-AkRelation $akNoConflict "AK Plane" "Arma3:HeliForward" "Keyboard" "H" "LeftShift"
    New-AkRelation $akNoConflict "AK Trim" "Arma3:HelicopterTrimOn" "Keyboard" "F9" ""
    New-AkRelation $akNoConflict "AK Axis" "Arma3:Axis.PlaneRoll" "Keyboard" "F10" ""
    $akOther = Run-Engine @("--profile", $akNoConflict, "arma3", "export", $akFile, "--include-keyboard", "--text")
    Assert-Match ([System.IO.File]::ReadAllText($akFile)) "(?m)^keyHeliForward\[\]=\{17,705888291\};" ("a helicopter key is no conflict for a plane key: " + $akOther.Output)
    Assert-Match $akOther.Output "\(HelicopterTrimOn\): the profile has no line for this action" ("without a line and a known default the key must be refused: " + $akOther.Output)
    Assert-Match $akOther.Output "bind AirBankLeft and AirBankRight instead" ("a key on an axis must be refused: " + $akOther.Output)

    # Arma 2: a combination has no type byte; a held key with the wheel is not known and refused.
    $akOa = Join-Path $akDir "Keys.ArmA2OAProfile"
    [System.IO.File]::WriteAllText($akOa, "version=2;`r`nkeyLandGear[]={-1660944350};`r`nkeyLandGearUp[]={-1660944350};`r`nkeyFlapsUp[]={-1660944346};`r`nkeyFlapsDown[]={-1660944347};`r`n")
    $akOaPro = Join-Path $akDir "oa.pr0file"
    New-AkRelation $akOaPro "OA Up" "Arma2OA:FlapsUp" "Keyboard" "F8" "LeftAlt"
    New-AkRelation $akOaPro "OA Down" "Arma2OA:FlapsDown" "Mouse" "MOUSE_WHEEL_UP" "LeftAlt"
    New-AkRelation $akOaPro "OA Gear" "Arma2OA:LandGear" "Mouse" "MOUSE_BTN3" "LeftAlt"
    $akOaOut = Run-Engine @("--profile", $akOaPro, "arma2oa", "export", $akOa, "--include-keyboard", "--text")
    Assert-Match $akOaOut.Output "\(FlapsDown\): .*no known form for a held key with the mouse wheel" ("Arma 2 must refuse a held key with the wheel: " + $akOaOut.Output)
    # LAlt+F8 = 0x38000042, LAlt+middle button = 0x38110002
    Assert-True ([System.IO.File]::ReadAllText($akOa) -eq "version=2;`r`nkeyLandGear[]={-1660944350,940638210};`r`nkeyLandGearUp[]={-1660944350};`r`nkeyFlapsUp[]={-1660944346,939524162};`r`nkeyFlapsDown[]={-1660944347};`r`n") ("arma2oa key export wrote something else: " + [System.IO.File]::ReadAllText($akOa))
}
finally {
    $env:JOYPRO_FAKE_DEVICES = $akPreviousFake
    $env:JOYPRO_DATA_DIR = $akPreviousData
}
