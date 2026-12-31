# Keyboard and mouse in every game, part 5 (engine\tests\lib\keyboardmouse.ps1; docs/keyboard-and-mouse-tests.md): IL-2,
# Star Citizen and DCS World, which have export commands of their own. Dot-sourced by engine_smoke_test.ps1.
. (Join-Path $engineDir "tests\lib\keyboardmouse.ps1")

Test-KmGame @{
    Id = "IL2Game"; Cmd = "il2"; Fixture = "roundtrip\il2"; Config = ""; Devices = "roundtrip\il2-devices.tsv"; Stick = "Test Stick {00000000-0000-0000-0000-000000000000}"
    Actions = @("rpc_gear_up", "rpc_gear_down", "rpc_landing_lights", "rpc_canopy"); NoWheel = $true; StickModifier = $true
    ExportOn = @(); ExportOff = @("--include-keyboard", "false"); ImportOn = @(); ImportOff = @(); ImportsKeysAlways = $true
    Foreign = @("chattofriendly,", "key_rcontrol+key_return", "key_lshift+mouse_axis_z", "mouse_b1+mouse_axis_y")
    Setup = {
        param($dir)
        $file = Join-Path $dir "data\input\global.actions"
        # (CRLF and the device names as the game writes them.)
        foreach ($f in @(Get-ChildItem (Join-Path $dir "data\input") -File)) { [System.IO.File]::WriteAllText($f.FullName, ([System.IO.File]::ReadAllText($f.FullName) -replace "`r?`n", "`r`n").Replace("0,00000000-0000-0000-0000-000000000000,Test Stick|", "0,%2200000000-0000-0000-0000000000000000%22,Test%20Stick|")) }
        [System.IO.File]::WriteAllText($file, [System.IO.File]::ReadAllText($file).TrimEnd() + "`r`nflaps,                                            key_f,                                            0| // Flaps`r`nhook,                                             key_lcontrol+key_h,                               0| // Hook")
    }
}
$kmScCatalog = {
    param($dir)
    $names = @("v_km1", "v_km2", "v_km3", "v_km4", "v_kmgear", "v_kmflaps")
    $actions = ($names | ForEach-Object { '   <action name="' + $_ + '"><!--Smoke ' + $_ + '//false--></action>' }) -join "`n"
    $folder = Join-Path $env:JOYPRO_DATA_DIR "GameData\DB\StarCitizen"
    New-Item -ItemType Directory -Force -Path $folder | Out-Null
    [System.IO.File]::WriteAllText((Join-Path $folder "AllBinds.xml"), "<ActionMaps>`n <ActionProfiles version=`"1`" optionsVersion=`"2`" rebindVersion=`"2`" profileName=`"joypro_generated`">`n  <actionmap name=`"spaceship_movement`">`n$actions`n  </actionmap>`n </ActionProfiles>`n</ActionMaps>`n", $kmUtf8)
    $file = Join-Path $dir "actionmaps.xml"
    Remove-Item -LiteralPath (Join-Path $dir "catalog.xml") -ErrorAction SilentlyContinue
    [System.IO.File]::WriteAllText($file, [System.IO.File]::ReadAllText($file).Replace("  </actionmap>`n  <actionmap name=`"player`">", "   <action name=`"v_kmgear`">`n    <rebind input=`"kb1_g`"/>`n   </action>`n   <action name=`"v_kmflaps`">`n    <rebind input=`"kb1_lctrl+f`"/>`n   </action>`n  </actionmap>`n  <actionmap name=`"player`">"))
}
Test-KmGame @{
    Id = "StarCitizen"; Cmd = "starcitizen"; Fixture = "roundtrip\starcitizen"; Config = ""; Devices = "roundtrip\starcitizen-devices.tsv"; Stick = "Test Stick {11111111-1111-1111-1111-111111111111}"
    Actions = @("spaceship_movement|v_km1", "spaceship_movement|v_km2", "spaceship_movement|v_km3", "spaceship_movement|v_km4"); KeyNote = $true
    ExportOn = @("--include-keyboard", "true", "--prefer-local-order", "false"); ExportOff = @("--include-keyboard", "false", "--prefer-local-order", "false")
    ImportOn = @("--include-keyboard", "true"); ImportOff = @("--include-keyboard", "false")
    Foreign = @('mo1_mouse1', 'type="gamepad" instance="1"', 'name="attack1"')
    Setup = $kmScCatalog
}

# DCS: a Saved Games folder and the default keys of a test aircraft. DCS World itself takes a key the profile uses away
# from its default (up to 2.7 and later alike): without an answer the profile gets the key, "keep" leaves it to DCS.
Test-KmGame @{
    Id = "DCS"; Cmd = "dcs"; Config = ""; Devices = "xplane\devices.tsv"; Stick = "Smoke Stick {11111111-2222-3333-4444-555555555555}"; Plane = "KmTest"
    Actions = @("d1", "d2", "d5", "d6"); NoMouse = $true; KeyNote = $true; Unanswered = "replace"; StickModifier = $true
    ExportOn = @("--keep-keyboard-defaults", "false"); ExportOff = @("--keep-keyboard-defaults", "true")
    ImportOn = @("--include-keyboard", "true"); ImportOff = @("--include-keyboard", "false")
    Foreign = @('["key"] = "F12"', '["name"] = "KmUnknown"')
    Setup = {
        param($dir)
        $folder = Join-Path $env:JOYPRO_DATA_DIR "GameData\KeyboardCleanProfile\DCS"
        New-Item -ItemType Directory -Force -Path $folder | Out-Null
        $rows = @(@("d3", "Gear", "G", ""), @("d4", "Hook", "H", "LCtrl"), @("d7", "Flaps", "F", "")) | ForEach-Object {
            $held = if ($_[3]) { ", [`"reformers`"] = { [1] = `"" + $_[3] + "`", }" } else { "" }
            "`t`t[`"" + $_[0] + "`"] = { [`"name`"] = `"" + $_[1] + "`", [`"removed`"] = { [1] = { [`"key`"] = `"" + $_[2] + "`"" + $held + ", }, }, }," }
        [System.IO.File]::WriteAllText((Join-Path $folder "KmTest.cf"), "local diff = {`n`t[`"keyDiffs`"] = {`n" + ($rows -join "`n") + "`n`t},`n}`nreturn diff`n", $kmUtf8)
        # Keys the user set in DCS: one of the same aircraft, one of an aircraft the profile has nothing for.
        foreach ($plane in @("KmTest", "KmOther")) {
            New-Item -ItemType Directory -Force -Path (Join-Path $dir "Config\Input\$plane\keyboard") | Out-Null
            [System.IO.File]::WriteAllText((Join-Path $dir "Config\Input\$plane\keyboard\Keyboard.diff.lua"), "local diff = {`n`t[`"keyDiffs`"] = {`n`t`t[`"d9`"] = {`n`t`t`t[`"added`"] = {`n`t`t`t`t[1] = {`n`t`t`t`t`t[`"key`"] = `"F12`",`n`t`t`t`t},`n`t`t`t},`n`t`t`t[`"name`"] = `"KmUnknown`",`n`t`t},`n`t},`n}`nreturn diff`n", $kmUtf8)
        }
    }
}
