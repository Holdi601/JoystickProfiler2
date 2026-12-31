# Keyboard and mouse in every game, part 4 (engine\tests\lib\keyboardmouse.ps1; docs/keyboard-and-mouse-tests.md): Arma and
# X-Plane, whose key lists JoyPro reads and writes with the mouse. (Falcon BMS: bmskeys.ps1, MSFS:
# msfsuserprofiles_keys.ps1, which build their files.) Dot-sourced by engine_smoke_test.ps1.
. (Join-Path $engineDir "tests\lib\keyboardmouse.ps1")
$kmStickName = "Smoke Stick {11111111-2222-3333-4444-555555555555}"

Test-KmGame @{
    Id = "Arma3"; Cmd = "arma3"; Fixture = "arma3"; Config = "Smoke.Arma3Profile"; Devices = "wardogs\devices.tsv"; Stick = $kmStickName
    Actions = @("HeliTrimLeft", "HeliTrimRight", "Eject", "LandGear")
    Foreign = @("keyFire[]={65536};", "keyReloadMagazine[]={19,131330};", "viewDistance=1600;", "keyKmUnknown[]={65537};")
    Setup = { param($dir) $file = Join-Path $dir "Smoke.Arma3Profile"; [System.IO.File]::WriteAllText($file, [System.IO.File]::ReadAllText($file).Replace("keyFire[]=", "keyKmUnknown[]={65537};`nkeyHeliTrimLeft[]={};`nkeyHeliTrimRight[]={};`nkeyEject[]={};`nkeyLandGear[]={};`nkeyFire[]=")) }
}
foreach ($kmArma in @(@("Arma2", "arma2", "Smoke.ArmA2Profile"), @("Arma2OA", "arma2oa", "Smoke.ArmA2OAProfile"))) {
    $kmArmaFile = $kmArma[2]
    Test-KmGame @{
        Id = $kmArma[0]; Cmd = $kmArma[1]; Fixture = "arma2"; Config = $kmArmaFile; Devices = "wardogs\devices.tsv"; Stick = $kmStickName
        Actions = @("Headlights", "NightVision", "Eject", "GetOut")
        Foreign = @("keyFire[]={487653376};", "keyMoveForward[]={17,200};", "keyWalkRunTemp[]={42};")
        # (The wheel is the action menu's in Arma 2; here it is free.)
        Setup = { param($dir) $file = Join-Path $dir $kmArmaFile; [System.IO.File]::WriteAllText($file, ([System.IO.File]::ReadAllText($file) -replace "keyPrevAction\[\]=\{[^}]*\}", "keyPrevAction[]={}")) }
    }
}
foreach ($kmXp in @(@("XPlane12", "xplane12"), @("XPlane11", "xplane11"))) {
    Test-KmGame @{
        Id = $kmXp[0]; Cmd = $kmXp[1]; Fixture = "xplane"; Config = "X-Plane Joystick Settings.prf"; Devices = "xplane\devices.tsv"; Stick = $kmStickName
        Actions = @("sim/lights/beacon_lights_toggle", "sim/flight_controls/speed_brakes_toggle", "sim/lights/strobe_lights_toggle", "sim/lights/taxi_lights_toggle"); NoMouse = $true; KeyNote = $true
        Foreign = @("MyPlugin/do_it Do it", "Mystery <NONE>", "future line")
        Setup = {
            param($dir)
            $text = @("I", "1005 Version", "Escape <NONE> sim/operation/show_menu", "G <NONE> sim/flight_controls/landing_gear_toggle", "1 <NONE> sim/flight_controls/flaps_up", "2 <NONE> sim/flight_controls/flaps_down",
                "L SHIFT+CTRL sim/lights/landing_lights_toggle", "K CTRL MyPlugin/do_it Do it, gr$([char]0xFC)n", "Mystery <NONE> sim/lights/nav_lights_toggle", "future line", "") -join "`n"
            [System.IO.File]::WriteAllBytes((Join-Path $dir "X-Plane Keys.prf"), [System.Text.Encoding]::GetEncoding(28591).GetBytes($text))
        }
    }
}
