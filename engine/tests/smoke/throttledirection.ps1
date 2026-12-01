# Throttle direction per game (docs/axis-curves.md "Direction per game"): JoyPro's Invert is DCS's direction (Invert off =
# the device's raw low end is full thrust). A game whose raw high end is full thrust gets its flag XOR 1. The games whose
# model codes a direction of its own, checked against the table (the evidence is in the doc); the others write Invert
# 1:1. Reads the built engine's tables by reflection, runs nothing.
# Dot-sourced by engine_smoke_test.ps1 (Assert-*, $script:EngineExe).
$tdAssembly = [System.Reflection.Assembly]::LoadFrom($script:EngineExe)
$tdFlags = [System.Reflection.BindingFlags]"Static, NonPublic, Public"
function Get-TdMethod([string]$Type, [string]$Method) {
    $t = $tdAssembly.GetType($Type)
    Assert-True ($null -ne $t) "type $Type is missing."
    $m = $t.GetMethod($Method, $tdFlags)
    Assert-True ($null -ne $m) "$Type.$Method is missing."
    return $m
}
# game, the game's id of the axis, the game's flag for a relation WITHOUT Invert (= XOR value), evidence.
$tdTable = @(
    @{ Game = "FateOfTheGalaxy"; Axis = "JOY_ABS_THROTTLE_AXIS"; Flip = $false; Why = "speed = (1 - raw) x 100 %, raw low = full as in DCS [SRC playercontrol.cpp]" },
    @{ Game = "FateOfTheGalaxy"; Axis = "JOY_REL_THROTTLE_AXIS"; Flip = $true; Why = "the centred reading is added: raw high = faster [SRC playercontrol.cpp]" },
    @{ Game = "FateOfTheGalaxy"; Axis = "JOY_PITCH_AXIS"; Flip = $false; Why = "stick axes as they are" },
    @{ Game = "EliteDangerous"; Axis = "ThrottleAxis"; Flip = $true; Why = "Inverted=1 in all 14 shipped HOTAS presets [SRC ControlSchemes]" },
    @{ Game = "EliteDangerous"; Axis = "AheadThrust"; Flip = $true; Why = "as ThrottleAxis" },
    @{ Game = "EliteDangerous"; Axis = "YawAxisRaw"; Flip = $false; Why = "not inverted in the presets" },
    @{ Game = "X4"; Axis = "INPUT_RANGE_THROTTLE"; Flip = $true; Why = "invert_throttle in 9 of 10 shipped HOTAS maps [SRC inputmap_defaults]" }
)
$tdFso = Get-TdMethod "JoyPro.Engine.Games.FreeSpaceOpenIntegration" "HotasInvert"
$tdElite = Get-TdMethod "JoyPro.Engine.Games.EliteDangerousIntegration" "NaturalInvert"
$tdX4 = $tdAssembly.GetType("JoyPro.Engine.Axis.X4GameSettings").GetField("RangeInvert", $tdFlags).GetValue($null)
foreach ($tdRow in $tdTable) {
    switch ($tdRow.Game) {
        "FateOfTheGalaxy" { $tdHas = [bool]$tdFso.Invoke($null, @($tdRow.Axis)) }
        "EliteDangerous" { $tdHas = [bool]$tdElite.Invoke($null, @($tdRow.Axis)) }
        "X4" { $tdHas = [bool]$tdX4[$tdRow.Axis].Value }
    }
    Assert-True ($tdHas -eq $tdRow.Flip) ("throttle direction of " + $tdRow.Game + " " + $tdRow.Axis + ": the model writes the flag XOR " + $tdHas + ", the table says " + $tdRow.Flip + " (" + $tdRow.Why + ").")
}

# The lever check (LeverDirection): DCS thrust axes and the other games' throttle axes count, the throttle's steps do not.
$tdIsThrottle = Get-TdMethod "JoyPro.Engine.Games.LeverDirection" "IsThrottleNode"
$tdItemType = $tdAssembly.GetType("JoyPro.RelationItem")
foreach ($tdCase in @(@("DCS", "a2004cdnil", "F-16C_50", $true), @("DCS", "a2006cdnil", "F-15C", $true), @("DCS", "a2001cdnil", "F-16C_50", $false),
                      @("FateOfTheGalaxy", "JOY_ABS_THROTTLE_AXIS", "FateOfTheGalaxy", $true), @("FateOfTheGalaxy", "ZERO_THROTTLE", "FateOfTheGalaxy", $false),
                      @("EliteDangerous", "ThrottleAxis", "EliteDangerous", $true), @("MSFS2024", "KEY_THROTTLE_AXIS_SET_EX1", "MSFS2024", $true),
                      @("FateOfTheGalaxy", "PLUS_5_PERCENT_THROTTLE", "FateOfTheGalaxy", $false))) {
    $tdItem = [Activator]::CreateInstance($tdItemType)
    $tdItem.ID = $tdCase[1]; $tdItem.Game = $tdCase[0]
    $tdAircraft = New-Object 'System.Collections.Generic.Dictionary[string,bool]'
    $tdAircraft[$tdCase[2]] = $true
    $tdItem.AIRCRAFT = $tdAircraft
    Assert-True ([bool]$tdIsThrottle.Invoke($null, @($tdItem)) -eq $tdCase[3]) ("LeverDirection.IsThrottleNode(" + $tdCase[0] + ":" + $tdCase[1] + ") should be " + $tdCase[3] + ".")
}
