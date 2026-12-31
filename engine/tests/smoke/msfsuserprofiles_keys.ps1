# MSFS 2020/2024 keyboard and mouse keys (docs/games/msfs.md "Keyboard and mouse"). Synthetic profiles in the sims' own
# formats, stand-in user folders (JOYPRO_TEST_MSFS_HOME) and a stand-in install with a keyboard preset.
# Dot-sourced by engine_smoke_test.ps1 after msfsuserprofiles.ps1 (Run-Engine, Assert-*, New-MupWgsStore, $tempDir, $engineDir).

$mkPrevious = @{ Home = $env:JOYPRO_TEST_MSFS_HOME; Data = $env:JOYPRO_DATA_DIR; Detection = $env:JOYPRO_INSTALL_DETECTION; Layout = $env:JOYPRO_TEST_KEYBOARD_LAYOUT; Fake = $env:JOYPRO_FAKE_DEVICES }
$mkDir = Join-Path $tempDir "mk"
$mkUtf8 = New-Object System.Text.UTF8Encoding($false)

function New-MkCombo([string]$Tag, [int[]]$Codes) { return "`t`t`t<$Tag>`n" + (($Codes | ForEach-Object { "`t`t`t`t<KEY Information=`"k$_`">$_</KEY>`n" }) -join "") + "`t`t`t</$Tag>`n" }
function New-MkAction([string]$Name, [object[]]$Combos, [bool]$Sim2024, [int]$Flag = 2) {
    $attrs = if ($Sim2024) { " ValueEvent=`"0.000000`" Delay=`"0.000000`" Flag=`"$Flag`"" } else { " Flag=`"$Flag`"" }
    if (@($Combos).Count -eq 0) { return "`t`t<Action ActionName=`"$Name`"$attrs/>`n" }
    $text = "`t`t<Action ActionName=`"$Name`"$attrs>`n" + (New-MkCombo "Primary" $Combos[0])
    if (@($Combos).Count -gt 1) { $text += New-MkCombo "Secondary" $Combos[1] }
    return $text + "`t`t</Action>`n"
}
function New-MkProfile([string]$Friendly, [string]$Device, [bool]$Sim2024, [string]$Category, [string]$Contexts) {
    $product = if ($Device -eq "Mouse") { "14221" } else { "34891" }
    $text = "<?xml version=`"1.0`" encoding=`"UTF-8`"?>`n<Version Num=`"$(if ($Sim2024) { '-1' } else { '2553' })`"/>`n<FriendlyName PlatformAvailability=`"1`" Locked=`"false`">$Friendly</FriendlyName>`n"
    $text += "<Device DeviceName=`"$Device`" GUID=`"{0}`" ProductID=`"$product`" CompositeID=`"0`"$(if ($Sim2024) { ' HWVer="1.0.0.0"' })>`n"
    if ($Category) { $text += "`t<AircraftInfo CategoryName=`"$Category`"/>`n" }
    return $text + $Contexts + "</Device>`n"
}
function New-MkContext([string]$Name, [string[]]$Actions) { return "`t<Context ContextName=`"$Name`">`n" + ($Actions -join "") + "`t</Context>`n" }
function Get-MkHash([string]$Path) { return (Get-FileHash -LiteralPath $Path).Hash }
function Get-MkCodes([string]$Path, [string]$Action) {
    $m = [regex]::Match([System.IO.File]::ReadAllText($Path), "(?s)<Action ActionName=`"$Action`"[^>]*?(?:/>|[^/]>(.*?)</Action>)")
    if (-not $m.Success) { return $null }
    return ([regex]::Matches($m.Groups[1].Value, ">(\d+)</KEY>|(<Secondary>)") | ForEach-Object { if ($_.Groups[2].Success) { "/" } else { $_.Groups[1].Value } }) -join " "
}
function Add-MkKey([string]$Profile, [string]$Name, [string]$Node, [string]$Key, [string[]]$Modifiers, [string]$Device = "Keyboard") {
    $mkArgs = @("--profile", $Profile, "relations", "add", $Name, "--node", $Node, "--device", $Device, "--input", $Key, "--text")
    foreach ($m in @($Modifiers | Where-Object { $_ })) { $mkArgs += @("--reformer", ($m + [char]0xA7 + "Keyboard" + [char]0xA7 + $m + [char]0xA7 + "False")) }
    $r = Run-Engine $mkArgs
    Assert-True ($r.ExitCode -eq 0) ("relations add " + $Name + " failed: " + $r.Output)
}

# profile_00 (the sim's records) with the keyboard: one record per aircraft, general and category slot.
function Get-MkNode([string]$Hash, [byte[]]$Payload) {
    $h = [byte[]](0..7 | ForEach-Object { [Convert]::ToByte($Hash.Substring($_ * 2, 2), 16) })
    return , [byte[]]($h + [BitConverter]::GetBytes([int](12 + $Payload.Length)) + $Payload)
}
function Get-MkContainer([string]$Hash, [object[]]$Children) {
    $ms = New-Object System.IO.MemoryStream
    $count = [BitConverter]::GetBytes([int]$Children.Count)
    $ms.Write($count, 0, 4)
    foreach ($child in $Children) { $ms.Write([byte[]]$child, 0, ([byte[]]$child).Length) }
    return , (Get-MkNode $Hash $ms.ToArray())
}
function Get-MkText([string]$Hash, [string]$Text) { return , (Get-MkNode $Hash ([byte[]]([System.Text.Encoding]::ASCII.GetBytes($Text) + [byte]0))) }
function Get-MkFields([string]$Preset, [int]$Product = 0x884B) {
    return @(
        (Get-MkNode "c5e29153ab70ce33" ([BitConverter]::GetBytes([int]15))), (Get-MkNode "9c6a107054980963" ([BitConverter]::GetBytes([int]$Product))),
        (Get-MkText "e494a07827809546" "{0}"), $(if ($Preset) { Get-MkText "e5374a443ee0986e" $Preset } else { Get-MkNode "e5374a443ee0986e" ([byte[]]@(0)) })
    )
}
function New-MkRecords([object[]]$Records) {
    $list = @(foreach ($r in $Records) {
        $mkProduct = if ($r.Product) { $r.Product } else { 0x884B }
        , (Get-MkContainer "82547a6384e0e31a" (@(Get-MkFields "" $mkProduct) + @((Get-MkText "6ef48b11820c125d" $r.Aircraft), (Get-MkContainer "ae7f5b37a56a781c" (Get-MkFields $r.General $mkProduct)),
            (Get-MkContainer "8b57821791389404" (@(Get-MkFields $r.Airplane $mkProduct) + @(, (Get-MkText "dd0e07ae6ad0a4fc" "AIRPLANE")))))))
    })
    $tree = Get-MkContainer "94438d991bb0815f" @((Get-MkNode "4794bad805765141" ([BitConverter]::GetBytes([int]0))), (Get-MkContainer "a9281cff465213e7" $list))
    return , [byte[]]($tree + [byte[]](1, 2, 3, 4, 5))
}

try {
    $env:JOYPRO_INSTALL_DETECTION = "off"
    $env:JOYPRO_TEST_KEYBOARD_LAYOUT = "us"
    $env:JOYPRO_DATA_DIR = Join-Path $mkDir "data"
    $env:JOYPRO_FAKE_DEVICES = Join-Path $engineDir "tests\fixtures\xplane\devices.tsv"

    # --- MSFS 2020: one keyboard profile with every context, only the bound functions listed.
    $env:JOYPRO_TEST_MSFS_HOME = Join-Path $mkDir "h20"
    $mk20 = Join-Path $mkDir "h20\Steam\userdata\42\1250410\remote"
    New-Item -Path $mk20 -ItemType Directory -Force | Out-Null
    $null = New-Item -Path (Join-Path $mkDir "h20\Roaming\Microsoft Flight Simulator") -ItemType Directory -Force
    $null = Run-Engine @("games", "install", "set", "MSFS2020", (Join-Path $mkDir "h20\Roaming\Microsoft Flight Simulator"), "--text")
    $mk20File = Join-Path $mk20 "inputprofile_1000000001"
    $mk20Text = New-MkProfile "Smoke Keys" "Keyboard" $false "" (
        (New-MkContext "AIRCRAFT" @((New-MkAction "KEY_GEAR_TOGGLE" @(@(71), @(162, 71)) $false), (New-MkAction "KEY_FLAPS_UP" @(, @(117)) $false), (New-MkAction "KEY_TOGGLE_NAV_LIGHTS" @(, @(18, 78)) $false), (New-MkAction "KEY_PARKING_BRAKES" @(, @(65, 66)) $false))) +
        (New-MkContext "PLANE" @(, (New-MkAction "KEY_TOGGLE_BEACON_LIGHTS" @(, @(160, 72)) $false))) +
        (New-MkContext "MENU" @(, (New-MkAction "KEY_MENU_SR_BACK" @(, @(27)) $false))))
    [System.IO.File]::WriteAllText($mk20File, $mk20Text, $mkUtf8)
    $mk20Before = Get-MkHash $mk20File

    $mkPro = Join-Path $mkDir "rt.pr0file"
    $mkImport = Run-Engine @("--profile", $mkPro, "msfs2020", "import", $mk20, "--include-keyboard", "--text")
    Assert-True ($mkImport.ExitCode -eq 0) ("msfs2020 key import failed: " + $mkImport.Output)
    foreach ($mkExpect in @("KEY_GEAR_TOGGLE <- Keyboard G", "KEY_FLAPS_UP <- Keyboard F6", "KEY_TOGGLE_BEACON_LIGHTS <- Keyboard .*H")) { Assert-Match $mkImport.Output $mkExpect ("missing " + $mkExpect + ": " + $mkImport.Output) }
    Assert-NotMatch $mkImport.Output "KEY_PARKING_BRAKES <-|KEY_MENU_SR_BACK <-" "two ordinary keys together and menu keys must not be imported."
    $mkRound = Run-Engine @("--profile", $mkPro, "msfs2020", "export", $mk20, "--include-keyboard", "--text")
    Assert-True ($mkRound.ExitCode -eq 0) ("msfs2020 key round trip failed: " + $mkRound.Output)
    Assert-Match $mkRound.Output "already matches" ("the round trip should change nothing: " + $mkRound.Output)
    Assert-True ((Get-MkHash $mk20File) -eq $mk20Before) "the msfs2020 key round trip must leave the file byte-identical."

    # New keys: a listed function gets a second key, an unlisted one its place in a known context; a taken key stays.
    # (Without the ownership of the import: an imported key counts as JoyPro's and would move.)
    Remove-Item -LiteralPath (Join-Path $env:JOYPRO_DATA_DIR "Ownership") -Recurse -Force
    $mkOwn = Join-Path $mkDir "own.pr0file"
    Add-MkKey $mkOwn "MK Flaps" "MSFS2020:KEY_FLAPS_UP" "NumberPad5" @("LeftControl", "LeftShift")
    Add-MkKey $mkOwn "MK Taken" "MSFS2020:KEY_TOGGLE_BEACON_LIGHTS" "G" @()
    Add-MkKey $mkOwn "MK Mouse" "MSFS2020:KEY_FLAPS_DOWN" "MOUSE_BTN4" @() "Mouse"
    $mkOff = Run-Engine @("--profile", $mkOwn, "msfs2020", "export", $mk20, "--text")
    Assert-True ((Get-MkHash $mk20File) -eq $mk20Before) ("keys must stay out while the keyboard is off: " + $mkOff.Output)
    $mkDry = Run-Engine @("--profile", $mkOwn, "msfs2020", "export", $mk20, "--include-keyboard", "--dry-run", "--text")
    Assert-Match $mkDry.Output "Dry run: 1 function\(s\) of your keyboard profile" ("msfs2020 key dry run: " + $mkDry.Output)
    Assert-True ((Get-MkHash $mk20File) -eq $mk20Before) "a dry run must not write."
    $mkWrite = Run-Engine @("--profile", $mkOwn, "msfs2020", "export", $mk20, "--include-keyboard", "--mode", "clean", "--nuke-untouched-devices", "--text")
    Assert-True ($mkWrite.ExitCode -eq 0) ("msfs2020 key export failed: " + $mkWrite.Output)
    Assert-True ((Get-MkCodes $mk20File "KEY_FLAPS_UP") -eq "117 / 162 160 101") ("flaps up should keep F6 and get Ctrl+Shift+Num 5: " + (Get-MkCodes $mk20File "KEY_FLAPS_UP"))
    Assert-Match ([System.IO.File]::ReadAllText($mk20File)) '<KEY Information="Num 5">101</KEY>' "the key should have MSFS 2020's text."
    Assert-True ((Get-MkCodes $mk20File "KEY_GEAR_TOGGLE") -eq "71 / 162 71" -and (Get-MkCodes $mk20File "KEY_TOGGLE_BEACON_LIGHTS") -eq "160 72") "every other key must stay."
    Assert-Match $mkWrite.Output "MK Taken" "the taken key should be listed."
    Assert-Match $mkWrite.Output "no mouse profile of your own" ("a missing mouse profile should be named: " + $mkWrite.Output)
    # Only the block of the changed function differs.
    $mkRest = { param([string]$T) [regex]::Replace($T, '(?s)<Action ActionName="KEY_FLAPS_UP".*?</Action>', "") }
    Assert-True ((& $mkRest ([System.IO.File]::ReadAllText($mk20File))) -eq (& $mkRest $mk20Text)) "everything but the changed function must keep its bytes."

    # The user chose to replace the sim's keys: the key moves over and is listed.
    $mkReplace = Run-Engine @("--profile", $mkOwn, "msfs2020", "export", $mk20, "--include-keyboard", "--replace-game-keys", "--text")
    Assert-True ((Get-MkCodes $mk20File "KEY_TOGGLE_BEACON_LIGHTS") -eq "160 72 / 71" -and (Get-MkCodes $mk20File "KEY_GEAR_TOGGLE") -eq "162 71") ("G should have moved from the gear to the beacon: " + $mkReplace.Output)
    Assert-Match $mkReplace.Output "was taken from" "the taken key must be listed."
    # A key changed in JoyPro takes the place of its earlier one.
    $mkMoved = Join-Path $mkDir "moved.pr0file"
    Add-MkKey $mkMoved "MK Flaps" "MSFS2020:KEY_FLAPS_UP" "NumberPad6" @()
    $null = Run-Engine @("--profile", $mkMoved, "msfs2020", "export", $mk20, "--include-keyboard", "--text")
    Assert-True ((Get-MkCodes $mk20File "KEY_FLAPS_UP") -eq "117 / 102") ("the key should have moved: " + (Get-MkCodes $mk20File "KEY_FLAPS_UP"))

    # Both places full, a key without a known code, a German keyboard, a modifier on the mouse.
    Remove-Item -LiteralPath (Join-Path $env:JOYPRO_DATA_DIR "Ownership") -Recurse -Force
    $mkBad = Join-Path $mkDir "bad.pr0file"
    Add-MkKey $mkBad "MK Full" "MSFS2020:KEY_TOGGLE_BEACON_LIGHTS" "F9" @()
    Add-MkKey $mkBad "MK Oem" "MSFS2020:KEY_FLAPS_DOWN" "Oem102" @()
    Add-MkKey $mkBad "MK Zed" "MSFS2020:KEY_PARKING_BRAKES" "Z" @("LeftAlt")
    Add-MkKey $mkBad "MK MouseMod" "MSFS2020:KEY_GEAR_TOGGLE" "MOUSE_BTN5" @("LeftAlt") "Mouse"
    $env:JOYPRO_TEST_KEYBOARD_LAYOUT = "de"
    $mk20Before = Get-MkHash $mk20File
    $mkRefused = Run-Engine @("--profile", $mkBad, "msfs2020", "export", $mk20, "--include-keyboard", "--text")
    Assert-True ((Get-MkHash $mk20File) -eq $mk20Before) ("refused keys must not be written: " + $mkRefused.Output)
    foreach ($mkExpect in @("both places of the function hold other keys", "does not know the MSFS code of the key 'Oem102'", "not certain which key the sim would use for 'Z'", "a mouse button cannot have a key as modifier")) {
        Assert-Match $mkRefused.Output $mkExpect ("missing '" + $mkExpect + "': " + $mkRefused.Output)
    }
    $env:JOYPRO_TEST_KEYBOARD_LAYOUT = "us"

    # Several keyboard profiles: none is written until the user names one. A damaged one is left alone.
    $mk20Second = Join-Path $mk20 "inputprofile_1000000002"
    [System.IO.File]::WriteAllText($mk20Second, $mk20Text.Replace("Smoke Keys", "Second Keys"), $mkUtf8)
    $mkFirst = Get-MkHash $mk20File; $mkSecond = Get-MkHash $mk20Second
    $mkSeveral = Run-Engine @("--profile", $mkOwn, "msfs2020", "export", $mk20, "--include-keyboard", "--text")
    Assert-True ((Get-MkHash $mk20File) -eq $mkFirst -and (Get-MkHash $mk20Second) -eq $mkSecond) "with several keyboard profiles none may be written."
    Assert-Match $mkSeveral.Output "which of your keyboard profiles" ("several profiles should be named: " + $mkSeveral.Output)
    $mkPicked = Run-Engine @("--profile", $mkOwn, "msfs2020", "export", $mk20, "--include-keyboard", "--game-profile", "Second Keys", "--text")
    Assert-True ((Get-MkHash $mk20File) -eq $mkFirst -and (Get-MkHash $mk20Second) -ne $mkSecond) ("only the named profile may be written: " + $mkPicked.Output)
    Remove-Item -LiteralPath $mk20Second
    [System.IO.File]::WriteAllText($mk20File, $mk20Text.Substring(0, $mk20Text.IndexOf("KEY_TOGGLE_NAV_LIGHTS") + 40), $mkUtf8)
    $mkCut = Get-MkHash $mk20File
    $mkDamaged = Run-Engine @("--profile", $mkOwn, "msfs2020", "export", $mk20, "--include-keyboard", "--text")
    Assert-True ((Get-MkHash $mk20File) -eq $mkCut) "a cut profile must be left as it is."
    Assert-Match $mkDamaged.Output "is damaged, JoyPro left it as it is" ("a damaged profile should be named: " + $mkDamaged.Output)

    # --- MSFS 2024 on Steam: the sim's records name the profile in use; every function is listed.
    $mkHome = Join-Path $mkDir "h24"
    $env:JOYPRO_TEST_MSFS_HOME = $mkHome
    $mkRemote = Join-Path $mkHome "Steam\userdata\42\2537590\remote"
    $mkRoaming = Join-Path $mkHome "Roaming\Microsoft Flight Simulator 2024"
    New-Item -Path $mkRemote, (Join-Path $mkRoaming "Packages\Community2024") -ItemType Directory -Force | Out-Null
    [System.IO.File]::WriteAllText((Join-Path $mkRoaming "UserCfg.opt"), 'InstalledPackagesPath "' + (Join-Path $mkRoaming "Packages") + '"')
    $mkInstall = Join-Path $mkDir "install24"
    $mkPresets = Join-Path $mkInstall "Packages\fs-input-profiles\InputProfiles\Categories\Airplane"
    New-Item -Path $mkPresets -ItemType Directory -Force | Out-Null
    [System.IO.File]::WriteAllText((Join-Path $mkPresets "Keyboard_2024_Planes.xml"), "<?xml version=`"1.0`" encoding=`"utf-8`"?>`r`n<DefaulftInput Primary=`"1`" PlatformAvailability=`"ALL`">`r`n  <Version Num=`"1`" />`r`n  <Device DeviceName=`"Keyboard 2024 Planes`" GUID=`"884b96c3-56ef-11d1-bc8c-00a0c91405dd`" ProductID=`"884B`" CompositeID=`"0`" HWVer=`"1.0.0.0`">`r`n    <Context ContextName=`"AIRCRAFT`">`r`n      <Action ActionName=`"KEY_GEAR_TOGGLE`" Flag=`"2`" ValueEvent=`"0`">`r`n        <Primary>`r`n          <KEY Information=`"G`">71</KEY>`r`n        </Primary>`r`n      </Action>`r`n    </Context>`r`n  </Device>`r`n</DefaulftInput>`r`n")
    $null = Run-Engine @("games", "install", "set", "MSFS2024", $mkInstall, "--text")
    $mkPlanes = { param([string]$Name) New-MkProfile $Name "Keyboard" $true "AIRPLANE" (New-MkContext "AIRCRAFT" @((New-MkAction "KEY_GEAR_TOGGLE" @(, @(72)) $true), (New-MkAction "KEY_FLAPS_UP" @() $true), (New-MkAction "KEY_TOGGLE_NAV_LIGHTS" @() $true 32770))) }
    $mkA = Join-Path $mkRemote "inputprofile_2000000001"
    $mkB = Join-Path $mkRemote "inputprofile_2000000002"
    [System.IO.File]::WriteAllText($mkA, (& $mkPlanes "Cessna Keys"), $mkUtf8)
    [System.IO.File]::WriteAllText($mkB, (& $mkPlanes "Unused Keys"), $mkUtf8)
    $mk00 = Join-Path $mkRemote "profile_00"
    [System.IO.File]::WriteAllBytes($mk00, (New-MkRecords @(@{ Aircraft = "asobo-aircraft-c172sp-as1000"; General = "keyboard_2024_transversal.xml"; Airplane = "inputprofile_2000000001" })))
    $mk00Before = Get-MkHash $mk00
    $mkBBefore = Get-MkHash $mkB

    # The list of keys: the default and the user's own.
    $mkList = Run-Engine @("keys", "uses", "--with-defaults", "--game", "MSFS2024")
    Assert-True ($mkList.ExitCode -eq 0) ("msfs2024 keys failed: " + $mkList.Output)
    $mkGear = @(($mkList.Output.Substring($mkList.Output.IndexOf('{')) | ConvertFrom-Json).Keys | Where-Object { $_.Action -eq "KEY_GEAR_TOGGLE" })
    Assert-True (@($mkGear | Where-Object { $_.Input -eq "G" -and $_.IsDefault -and -not $_.IsCurrent }).Count -eq 1 -and @($mkGear | Where-Object { $_.Input -eq "H" -and $_.IsCurrent -and -not $_.IsDefault }).Count -eq 1) ("the gear should have G by default and H now: " + ($mkGear | ConvertTo-Json -Compress))

    $mk24 = Join-Path $mkDir "p24.pr0file"
    Add-MkKey $mk24 "MK24 Flaps" "MSFS2024:KEY_FLAPS_UP" "Y" @("RightControl")
    Add-MkKey $mk24 "MK24 Lights" "MSFS2024:KEY_TOGGLE_NAV_LIGHTS" "Z" @()
    $env:JOYPRO_TEST_KEYBOARD_LAYOUT = "de"
    $mk24Write = Run-Engine @("--profile", $mk24, "msfs2024", "export", "--include-keyboard", "--text")
    Assert-True ($mk24Write.ExitCode -eq 0) ("msfs2024 key export failed: " + $mk24Write.Output)
    Assert-True ((Get-MkCodes $mkA "KEY_FLAPS_UP") -eq "163 89") ("MSFS 2024 keeps the place of a key, so Y is written on a German keyboard too: " + $mk24Write.Output)
    Assert-True ((Get-MkCodes $mkA "KEY_TOGGLE_NAV_LIGHTS") -eq "") "an action that does not follow the layout must not get a key whose place is not certain."
    Assert-True ((Get-MkHash $mkB) -eq $mkBBefore -and (Get-MkHash $mk00) -eq $mk00Before) "the unused profile and the sim's records must stay."
    Assert-NotMatch $mk24Write.Output "import file of|import files written|binds are in the import" "keys have no import files."
    Assert-True (@(Get-ChildItem -LiteralPath (Join-Path $mkRoaming "Packages\Community2024") -Recurse -Filter "*eyboard*").Count -eq 0) "JoyPro must never make a keyboard preset."
    $mkAgain = Get-MkHash $mkA
    $null = Run-Engine @("--profile", $mk24, "msfs2024", "export", "--include-keyboard", "--text")
    Assert-True ((Get-MkHash $mkA) -eq $mkAgain) "a second export must change nothing."
    $env:JOYPRO_TEST_KEYBOARD_LAYOUT = "us"
    $mk24Import = Run-Engine @("--profile", (Join-Path $mkDir "i24.pr0file"), "msfs2024", "import", "--include-keyboard", "--text")
    Assert-Match $mk24Import.Output "KEY_FLAPS_UP <- Keyboard .*Y" ("the written key should be read back: " + $mk24Import.Output)
    Assert-Match $mk24Import.Output "'Cessna Keys'" "the profile in use should be read."
    Assert-NotMatch $mk24Import.Output "'Unused Keys' \(Keyboard" "a profile the sim does not use must not be read."

    # Two own profiles, one per aircraft: both get the key. Then the default preset in use: nothing is written, with a hint.
    [System.IO.File]::WriteAllBytes($mk00, (New-MkRecords @(
        @{ Aircraft = "asobo-aircraft-c172sp-as1000"; General = "keyboard_2024_transversal.xml"; Airplane = "inputprofile_2000000001" },
        @{ Aircraft = "asobo-aircraft-bonanza-g36"; General = "keyboard_2024_transversal.xml"; Airplane = "inputprofile_2000000002" })))
    $null = Run-Engine @("--profile", $mk24, "msfs2024", "export", "--include-keyboard", "--text")
    Assert-True ((Get-MkCodes $mkB "KEY_FLAPS_UP") -eq "163 89") "every own profile the sim uses should get the key."
    [System.IO.File]::WriteAllText($mkA, (& $mkPlanes "Cessna Keys"), $mkUtf8)
    [System.IO.File]::WriteAllBytes($mk00, (New-MkRecords @(@{ Aircraft = "asobo-aircraft-c172sp-as1000"; General = "keyboard_2024_transversal.xml"; Airplane = "keyboard_2024_planes.xml" })))
    $mkABefore = Get-MkHash $mkA
    $mkDefault = Run-Engine @("--profile", $mk24, "msfs2024", "export", "--include-keyboard", "--text")
    Assert-True ((Get-MkHash $mkA) -eq $mkABefore) "a profile the sim does not use must stay."
    Assert-Match $mkDefault.Output "does not change the sim's default keyboard profile" ("the hint for an own profile is missing: " + $mkDefault.Output)

    # The Microsoft Store save.
    $mkStore = Join-Path $mkDir "store"
    $env:JOYPRO_TEST_MSFS_HOME = $mkStore
    $mkCache = Join-Path $mkStore "Local\Packages\Microsoft.Limitless_8wekyb3d8bbwe"
    New-Item -Path (Join-Path $mkCache "LocalCache\Packages\Community2024") -ItemType Directory -Force | Out-Null
    [System.IO.File]::WriteAllText((Join-Path $mkCache "LocalCache\UserCfg.opt"), 'InstalledPackagesPath "' + (Join-Path $mkCache "LocalCache\Packages") + '"')
    $mkUser = New-MupWgsStore (Join-Path $mkCache "SystemAppData\wgs") "Microsoft.Limitless_8wekyb3d8bbwe" @(
        @{ Name = "inputprofile_2000000001"; Blobs = @(@{ Name = "data"; Bytes = $mkUtf8.GetBytes((& $mkPlanes "Store Keys")) }) },
        @{ Name = "profile_00"; Blobs = @(@{ Name = "data"; Bytes = (New-MkRecords @(@{ Aircraft = "asobo-aircraft-c172sp-as1000"; General = "keyboard_2024_transversal.xml"; Airplane = "inputprofile_2000000001" })) }) }) -Synced
    $mkStoreWrite = Run-Engine @("--profile", $mk24, "msfs2024", "export", "--include-keyboard", "--text")
    $mkStoreText = (Get-ChildItem -LiteralPath $mkUser -Recurse -File | ForEach-Object { [System.IO.File]::ReadAllText($_.FullName) }) -join "`n"
    Assert-True ($mkStoreText -match '(?s)KEY_FLAPS_UP.{0,250}>163</KEY>\s*<KEY Information="y">89<') ("the Store save should get the key: " + $mkStoreWrite.Output)
    Write-Host "MSFS keyboard and mouse keys: ok"
    # ---- keyboard and mouse (docs/keyboard-and-mouse-tests.md) ----------------------------------------------------------
    . (Join-Path $engineDir "tests\lib\keyboardmouse.ps1")
    $mkKm = @{
        Devices = "xplane\devices.tsv"; Stick = "Smoke Stick {11111111-2222-3333-4444-555555555555}"; KeyNote = $true
        Actions = @("KEY_FLAPS_UP", "KEY_FLAPS_DOWN", "KEY_TOGGLE_NAV_LIGHTS", "KEY_TOGGLE_TAXI_LIGHTS")
        Foreign = @("KEY_KM_UNKNOWN", ">186</KEY>"); Env = @{ JOYPRO_TEST_MSFS_HOME = { Join-Path $script:kmRoot "target" } }
    }
    $mkRows = { param([bool]$Sim2024) @((New-MkAction "KEY_GEAR_TOGGLE" @(, @(71)) $Sim2024), (New-MkAction "KEY_TOGGLE_BEACON_LIGHTS" @(, @(160, 72)) $Sim2024), (New-MkAction "KEY_KM_UNKNOWN" @(, @(162, 186)) $Sim2024)) +
        @("KEY_FLAPS_UP", "KEY_FLAPS_DOWN", "KEY_TOGGLE_NAV_LIGHTS", "KEY_TOGGLE_TAXI_LIGHTS" | ForEach-Object { New-MkAction $_ @() $Sim2024 }) }
    Test-KmGame ($mkKm + @{
        Id = "MSFS2020"; Cmd = "msfs2020"; Config = "Steam\userdata\42\1250410\remote"
        Setup = {
            param($dir)
            $remote = Join-Path $dir "Steam\userdata\42\1250410\remote"
            $roaming = Join-Path $dir "Roaming\Microsoft Flight Simulator"
            New-Item -Path $remote, $roaming -ItemType Directory -Force | Out-Null
            Copy-Item (Join-Path $engineDir "tests\fixtures\msfs\remote\inputprofile_0000000001") $remote
            [System.IO.File]::WriteAllText((Join-Path $remote "inputprofile_1000000001"), (New-MkProfile "Smoke Keys" "Keyboard" $false "" (New-MkContext "AIRCRAFT" (& $mkRows $false))), $mkUtf8)
            [System.IO.File]::WriteAllText((Join-Path $remote "inputprofile_1000000002"), (New-MkProfile "Smoke Mouse" "Mouse" $false "" (New-MkContext "AIRCRAFT" @("KEY_TOGGLE_NAV_LIGHTS", "KEY_TOGGLE_TAXI_LIGHTS" | ForEach-Object { New-MkAction $_ @() $false }))), $mkUtf8)
            Run-Engine @("games", "install", "set", "MSFS2020", $roaming, "--text") | Out-Null
        }
    })
    Test-KmGame ($mkKm + @{
        Id = "MSFS2024"; ImportOffMayFail = $true; NoStickFile = $true; Cmd = "msfs2024"; Config = "Steam\userdata\42\2537590\remote"
        Setup = {
            param($dir)
            $remote = Join-Path $dir "Steam\userdata\42\2537590\remote"
            $roaming = Join-Path $dir "Roaming\Microsoft Flight Simulator 2024"
            New-Item -Path $remote, (Join-Path $roaming "Packages\Community2024") -ItemType Directory -Force | Out-Null
            [System.IO.File]::WriteAllText((Join-Path $roaming "UserCfg.opt"), 'InstalledPackagesPath "' + (Join-Path $script:kmRoot "target\Roaming\Microsoft Flight Simulator 2024\Packages") + '"')
            [System.IO.File]::WriteAllText((Join-Path $remote "inputprofile_2000000001"), (New-MkProfile "Cessna Keys" "Keyboard" $true "AIRPLANE" (New-MkContext "AIRCRAFT" (& $mkRows $true))), $mkUtf8)
            [System.IO.File]::WriteAllText((Join-Path $remote "inputprofile_2000000002"), (New-MkProfile "Cessna Mouse" "Mouse" $true "AIRPLANE" (New-MkContext "AIRCRAFT" @("KEY_TOGGLE_NAV_LIGHTS", "KEY_TOGGLE_TAXI_LIGHTS" | ForEach-Object { New-MkAction $_ @() $true }))), $mkUtf8)
            [System.IO.File]::WriteAllBytes((Join-Path $remote "profile_00"), (New-MkRecords @(@{ Aircraft = "asobo-aircraft-c172sp-as1000"; General = "keyboard_2024_transversal.xml"; Airplane = "inputprofile_2000000001" }, @{ Aircraft = "asobo-aircraft-c172sp-as1000"; General = "mouse_2024_transversal.xml"; Airplane = "inputprofile_2000000002"; Product = 0x378D })))
        }
    })
}
finally {
    $env:JOYPRO_TEST_MSFS_HOME = $mkPrevious.Home
    $env:JOYPRO_DATA_DIR = $mkPrevious.Data
    $env:JOYPRO_INSTALL_DETECTION = $mkPrevious.Detection
    $env:JOYPRO_TEST_KEYBOARD_LAYOUT = $mkPrevious.Layout
    $env:JOYPRO_FAKE_DEVICES = $mkPrevious.Fake
}
