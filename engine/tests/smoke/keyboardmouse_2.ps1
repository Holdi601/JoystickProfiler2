# Keyboard and mouse in every game, part 2 (engine\tests\lib\keyboardmouse.ps1; docs/keyboard-and-mouse-tests.md): the
# games whose files hold keys, but whose mouse binds JoyPro does not write. Dot-sourced by engine_smoke_test.ps1.
. (Join-Path $engineDir "tests\lib\keyboardmouse.ps1")
$kmStickName = "Smoke Stick {11111111-2222-3333-4444-555555555555}"

Test-KmGame @{
    Id = "IL21946"; Cmd = "il21946"; Fixture = "il21946"; Config = "game\Users\doe\settings.ini"; Devices = "il21946\devices.tsv"; Stick = $kmStickName
    Actions = @("pilot.ElevatorUp", "pilot.ElevatorDown", "pilot.AileronLeft", "pilot.AileronRight"); NoMouse = $true
    Foreign = @("MouseLeft=Fire", "MouseAXE_X=aileron", "mashinegun=500.0")
}
Test-KmGame @{
    Id = "IL2CoDBlitz"; Cmd = "il2codblitz"; Fixture = "il2cod"; Config = "blitz\confUser.ini"; Devices = "il2cod\devices.tsv"; Stick = $kmStickName
    Actions = @("pilot.trigger2", "pilot.trigger3", "pilot.dropbombs", "pilot.bombbaydoors"); NoMouse = $true
    Foreign = @(";BackQuote=Activate", "Control Tab =Activate", "969305076=bExtras")
}
Test-KmGame @{
    Id = "IL2CoD"; Cmd = "il2cod"; Fixture = "il2cod"; Config = "classic\confUser.ini"; Devices = "il2cod\devices.tsv"; Stick = $kmStickName
    Actions = @("pilot.trigger2", "pilot.trigger3", "pilot.dropbombs", "pilot.bombbaydoors"); NoMouse = $true
    Foreign = @("throttle=0 1 0 0 0")
}
Test-KmGame @{
    Id = "IL2Korea"; Cmd = "il2korea"; Fixture = "il2korea"; Config = "input\general.actions"; Devices = "il2korea\devices.tsv"; Stick = $kmStickName
    Actions = @("timefaster", "timeslower", "hidehud", "switchmap"); NoMouse = $true
    Foreign = @('"mouse_b0"', '"mouse_axis_z"', '"key_add/key_subtract"', '"Old Pedals"')
}
Test-KmGame @{
    Id = "VTOLVR"; Cmd = "vtolvr"; Fixture = "vtolvr"; Config = "byoj"; Devices = "vtolvr\devices.tsv"; Stick = $kmStickName
    Actions = @("Flaps Increase", "Flaps Decrease", "Brake Lock Toggle", "Launch Bar Toggle"); NoMouse = $true
    Foreign = @("<Target>KM Unknown</Target>")
    Setup = {
        param($dir)
        $file = Join-Path $dir "byoj\BYOJ_FA26B.xml"
        [System.IO.File]::WriteAllText($file, [System.IO.File]::ReadAllText($file).Replace("  </KeyboardBindings>", "    <KeyboardBinding>`n      <Target>KM Unknown</Target>`n      <Key>F12</Key>`n      <ModifierKey>None</ModifierKey>`n    </KeyboardBinding>`n  </KeyboardBindings>"))
    }
}
Test-KmGame @{
    Id = "WarThunder"; Cmd = "warthunder"; Fixture = "warthunder"; Config = "machine.blk"; Devices = "warthunder\devices.tsv"; Stick = $kmStickName
    Actions = @("ID_FLAPS_DOWN", "ID_FLAPS_UP", "ID_CHUTE", "ID_FIRE_CANNONS"); NoMouse = $true
    Foreign = @("mouseButton:i=0", "keyboardKey:i=183", "keyboardKey:i=57", "mouseAxisId:i=-1")
}
$kmBattlefieldMap = @{ JOYPRO_BATTLEFIELD_MAP = { Join-Path $kmFixtures "battlefield\joystick-map.tsv" } }
foreach ($kmBf in @(@("Battlefield6", "bf6"), @("Battlefield2042", "bf2042"))) {
    Test-KmGame @{
        Id = $kmBf[0]; Cmd = $kmBf[1]; Fixture = "battlefield"; Config = "PROFSAVEbf6mp_profile"; Devices = "vjoy\devices.tsv"; Stick = "VJ Stick {11111111-2222-3333-4444-000000000001}"
        Actions = @("jet.ConceptZoom", "jet.ConceptToggleCamera", "helicopter.ConceptZoom", "helicopter.ConceptToggleCamera"); NoMouse = $true; NoKeyModifier = $true
        Env = $kmBattlefieldMap; StickButton = "JOY_BTN18"
        Foreign = @("GstAudio.MasterVolume 0.800000", "GstKeyBinding.helicopter.ConceptYaw.0.button 30")
    }
}
Test-KmGame @{
    Id = "FateOfTheGalaxy"; Cmd = "fotg"; Fixture = "fotg"; Config = "kn_portable\HardLightProductions\FreeSpaceOpen\data\players\Smoke.json"; Devices = "nuclearoption\devices.tsv"; Stick = $kmStickName
    Actions = @("STOP_TARGETING_SUBSYSTEM", "TARGET_NEXT_LIVE_TURRET", "TARGET_PREV_LIVE_TURRET", "TARGET_NEXT_BOMB"); NoMouse = $true; KeyModifier = "LeftShift" # the game knows Alt and Shift only
   
    Foreign = @('"current_campaign": "_SPC_Test"', '"use_mouse_to_fly": 0')
}
Test-KmGame @{
    Id = "HLLVietnam"; Cmd = "hllv"; Fixture = "hllv"; Config = "EnhancedInputUserSettings.sav"; Devices = "vjoy\devices.tsv"; Stick = "VJ Stick {11111111-2222-3333-4444-000000000001}"
    Actions = @("Driver_PitchForwards", "Driver_PitchBackwards", "Driver_RollLeft", "Driver_RollRight"); NoMouse = $true; NoKeyModifier = $true; NoStickFile = $true; KeyNote = $true
    Env = @{ JOYPRO_OODLE_DLL = { "none" } }
    Foreign = @("Common_PushToTalk_Keyboard", "ThumbMouseButton2", "Infantry_Prone_Keyboard")
}
