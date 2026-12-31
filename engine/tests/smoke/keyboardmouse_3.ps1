# Keyboard and mouse in every game, part 3 (engine\tests\lib\keyboardmouse.ps1; docs/keyboard-and-mouse-tests.md): the
# games whose keys JoyPro cannot write (Reason): the bind is named, the files keep every byte, the stick next to it is
# written as always. (G-Rebels and Tiny Combat Arena: called from their own parts, which build their files.)
# Dot-sourced by engine_smoke_test.ps1.
. (Join-Path $engineDir "tests\lib\keyboardmouse.ps1")
$kmStickName = "Smoke Stick {11111111-2222-3333-4444-555555555555}"
$kmVjStick = "VJ Stick {11111111-2222-3333-4444-000000000001}"

Test-KmGame @{
    Id = "AceCombat7"; Cmd = "ac7"; Fixture = "acecombat7"; Config = "Input.ini"; Devices = "vjoy\devices.tsv"; Stick = $kmVjStick
    Actions = @("Flight_Missile", "Flight_Target"); StickButton = "JOY_BTN9"; Reason = "Input.ini holds joystick binds only"
    Setup = { param($dir) Run-Engine @("ac7", "refresh-db", (Join-Path $dir "Input.ini"), "--text") | Out-Null }
}
Test-KmGame @{
    Id = "AceCombat8"; Cmd = "ac8"; Fixture = "acecombat8"; Config = "System.sav"; Devices = "vjoy\devices.tsv"; Stick = $kmVjStick
    Actions = @("Pad_Flares", "Pad_WingmanUp"); NoStickFile = $true; Reason = "fixed pad layouts; the keys lie in a save JoyPro only reads"
}
Test-KmGame @{
    Id = "ArmaReforger"; Cmd = "reforger"; Fixture = "reforger"; Config = "Smoke.conf"; Devices = "wardogs\devices.tsv"; Stick = $kmStickName
    Actions = @("HelicopterEngineStart", "HelicopterWheelBrake"); Random = "\{[0-9A-F]{16}\}"; Reason = "how the keys of a preset meet the game's own is not known"
}
Test-KmGame @{
    Id = "ProjectWingman"; Cmd = "pw"; Fixture = "projectwingman"; Config = "Input.ini"; Devices = "vjoy\devices.tsv"; Stick = $kmVjStick
    Actions = @("Expand Map", "Change Camera"); Reason = "the keys are set in the game"
}
Test-KmGame @{
    Id = "NuclearOption"; Cmd = "nuclearoption"; Fixture = "nuclearoption"; Config = "registry.json"; Devices = "nuclearoption\devices.tsv"; Stick = $kmStickName
    Actions = @("Roll.Positive", "Yaw.Negative"); KeyNote = $true; Reason = "the keyboard map stays the game's"
}
Test-KmGame @{
    Id = "Wardogs"; Cmd = "wardogs"; Fixture = "wardogs"; Config = "GameUserSettings.ini"; Devices = "wardogs\devices.tsv"; Stick = $kmStickName
    Actions = @("Roll.Positive", "Yaw.Negative"); Reason = "two files hold the keys and which one counts is not known"
    Setup = { param($dir) $file = Join-Path $dir "GameUserSettings.ini"; [System.IO.File]::WriteAllText($file, [System.IO.File]::ReadAllText($file).Replace("Smoke Throttle (ARM)", "Smoke Throttle")) }
}
Test-KmGame @{
    Id = "VTOLVRNative"; Cmd = "vtolvr-native"; Fixture = "vtolvr"; Config = "native\inputbindings.cfg"; Devices = "vtolvr\devices.tsv"; Stick = "MFG Crosswind V2 {42ce2930-0a3f-11f0-8001-444553540000}"
    Actions = @("Rudder", "Wheel Brake L"); StickAxis = "Rudder"; Reason = "the file holds pedal axes only"
}
Test-KmGame @{
    Id = "OpenKneeboard"; Cmd = "openkneeboard"; Fixture = "openkneeboard"; Config = "DirectInput.json"; Devices = "vjoy\devices.tsv"; Stick = $kmVjStick
    Actions = @("NEXT_BOOKMARK", "TOGGLE_BOOKMARK"); Reason = "keys and mouse buttons are set in OpenKneeboard; its keyboard and mouse entries stay"
    Setup = {
        param($dir)
        $file = Join-Path $dir "DirectInput.json"
        [System.IO.File]::WriteAllText($file, [System.IO.File]::ReadAllText($file).Replace("    `"{6f1d2b61-d5a0-11cf-bfc7-444553540000}`": {", "    `"{6f1d2b60-d5a0-11cf-bfc7-444553540000}`": {`n      `"ButtonBindings`": [`n        {`n          `"Action`": `"NEXT_TAB`",`n          `"Buttons`": [`n            3`n          ]`n        }`n      ],`n      `"ID`": `"{6f1d2b60-d5a0-11cf-bfc7-444553540000}`",`n      `"Kind`": `"Mouse`",`n      `"Name`": `"Mouse`"`n    },`n    `"{6f1d2b61-d5a0-11cf-bfc7-444553540000}`": {"))
    }
}
