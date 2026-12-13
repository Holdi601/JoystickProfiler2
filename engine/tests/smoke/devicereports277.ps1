# Device detection with the real USB ids and HID names of tester reports (2.7.7; fixtures tests\fixtures\setupwizard\
# report277-*.tsv): the MOZA AB9 asks for its grip (MOZA grips and grips on MOZA's adapters), WinWing's combined sets
# (both F-15EX handles, UFC + HUD), three WinWing MFDs told apart by their names, a button box is no stick, a second
# throttle gets its own role, pedals are never another maker's model and never left out, a picked grip is used.
# Dot-sourced by engine_smoke_test.ps1 (Run-Engine, Assert-*, $tempDir, $engineDir).

$rep277PreviousDevices = $env:JOYPRO_FAKE_DEVICES
$rep277Fixtures = Join-Path $engineDir "tests\fixtures\setupwizard"
try {
    $env:JOYPRO_FAKE_DEVICES = Join-Path $rep277Fixtures "report277-speed.tsv"
    $rep277Speed = Run-Engine @("setup", "devices", "--text")
    Assert-True ($rep277Speed.ExitCode -eq 0) ("setup devices (report 1) failed: " + $rep277Speed.Output)
    Assert-Match $rep277Speed.Output "MOZA AB9 FFB Base \{[^}]+\} => main-stick \| MOZA AB9 FFB Base \| base .*grip needed" "the MOZA AB9 was not the base asking for its grip."
    Assert-NotMatch $rep277Speed.Output "=> [a-z-]+ \| MOZA MH16" "the MOZA AB9 was taken for an MH16."
    Assert-Match $rep277Speed.Output "(?m)^      grip: moza-mh16 \|" "the AB9 does not offer the MH16."
    Assert-Match $rep277Speed.Output "(?m)^      grip: winwing-viperace-ex-joystick-grip \|" "the AB9 does not offer the WinWing grip on MOZA's adapter."
    Assert-Match $rep277Speed.Output "WINCTRL CarrierAce UFC \+ CarrierAce HUD \{[^}]+\} => keypad-panel \| WinCtrl NavyAce F/A-18 UFC \(UFC1\) \+ HUD panel \(HUD1\)" "the CarrierAce UFC + HUD (the reporter's UFC1 + HUD1, 2.7.8) was not recognised."
    Assert-Match $rep277Speed.Output "\[WINCTRL CarrierAce MFD L\]" "the three MFDs are not told apart by their names."
    $rep277Grip = Run-Engine @("setup", "devices", "--grip", "MOZA AB9 FFB Base=winwing-viperace-ex-joystick-grip", "--text")
    Assert-Match $rep277Grip.Output "MOZA AB9 FFB Base \{[^}]+\} => main-stick \| WinCtrl ViperAce EX F-16 Joystick Grip" "the grip picked for the AB9 was not used."
    Assert-NotMatch $rep277Grip.Output "MOZA AB9 FFB Base \{[^}]+\} => .*grip needed" "the AB9 still asks for its grip after the pick."

    $env:JOYPRO_FAKE_DEVICES = Join-Path $rep277Fixtures "report277-imacken.tsv"
    $rep277Imacken = Run-Engine @("setup", "devices", "--text")
    Assert-Match $rep277Imacken.Output "Total Controls MFBB \{[^}]+\} => panel" "the Total Controls button box was not a panel."
    Assert-Match $rep277Imacken.Output "MOZA AB9 FFB Base \{[^}]+\} => main-stick" "the MOZA AB9 (FLNKR grip) was not the main stick."
    Assert-Match $rep277Imacken.Output "(?m)^      grip: virpil-flnkr-grip \|" "the AB9 does not offer the Virpil FLNKR on MOZA's adapter."

    # The five devices of a tester's support file (2026-12-05): Rhino, Orion throttle with both F-15EX handles, Bravo,
    # Orion combat pedals (4098:BEF0), F/A-18 takeoff panel 2.
    $env:JOYPRO_FAKE_DEVICES = Join-Path $rep277Fixtures "report277-pug.tsv"
    $rep277Pug = Run-Engine @("setup", "devices", "--text")
    Assert-Match $rep277Pug.Output "VPforce Rhino FFB Joystick \{[^}]+\} => main-stick \| VPforce Rhino FFB Joystick \| base .*grip needed" "the Rhino was not the main stick asking for its grip."
    Assert-Match $rep277Pug.Output "F15EX HANDLE R \{[^}]+\} => throttle \| WinCtrl StrikeAce EX F-15EX Throttle, both handles" "the Orion base with both F-15EX handles was not the combined grip and the throttle."
    Assert-Match $rep277Pug.Output "Bravo Throttle Quadrant \{[^}]+\} => throttle-2" "the Bravo was not the second throttle."
    Assert-Match $rep277Pug.Output "WINCTRL Orion Combat Rudder Pedals Metal \{[^}]+\} => pedals \| WinCtrl Orion Combat Rudder Pedals Metal \| pedals \| 3 inputs" "the Orion combat pedals were not this exact model."
    Assert-Match $rep277Pug.Output "WINWING F18 TAKEOFF PANEL 2 \{[^}]+\} => panel \| WinCtrl CarrierAce F/A-18 Takeoff Panel 2" "the takeoff panel was not the panel."
    Assert-NotMatch $rep277Pug.Output "TFRP|model unknown" "WinWing pedals were taken for a TFRP or for unknown pedals."
    Assert-Match $rep277Pug.Output "Helicopters: no collective: the collective goes on the throttle axis of WinCtrl StrikeAce EX" "the collective did not stay on the main throttle."
    $rep277PugPlanFile = Join-Path $tempDir "rep277-pug-plan.json"
    $rep277PugPlan = Run-Engine @("setup", "plan", "--games", "DCS", "--only-aircraft", "F-14,F-16C_50,A-10C II,AH-64D_BLK_II_PLT", "--out-plan", $rep277PugPlanFile, "--text")
    Assert-True ($rep277PugPlan.ExitCode -eq 0) ("setup plan for the tester's set failed: " + $rep277PugPlan.Output)
    $rep277PugRelations = @(([IO.File]::ReadAllText($rep277PugPlanFile) | ConvertFrom-Json).Relations)
    foreach ($rep277Axis in @("pitch", "roll")) {
        Assert-True (@($rep277PugRelations | Where-Object { $_.Function -eq $rep277Axis -and $_.Device -like "VPforce Rhino*" }).Count -ge 1) ("the Rhino without a picked grip got no " + $rep277Axis + " axis.")
    }
    foreach ($rep277Axis in @("rudder", "wheelbrakeleftanalog", "wheelbrakerightanalog")) {
        Assert-True (@($rep277PugRelations | Where-Object { $_.Function -eq $rep277Axis -and $_.Device -like "WINCTRL Orion Combat Rudder Pedals Metal*" }).Count -ge 1) ("the Orion pedals got no " + $rep277Axis + ".")
    }
    Assert-True (@($rep277PugRelations | Where-Object { $_.Function -match "^throttle(left|right|f1)?$" -and $_.Device -like "Bravo*" }).Count -eq 0) "a fixed-wing throttle went on the Bravo while the main throttle has levers."
    # (the AH-64D's engine power levers, taken from the F-14's throttle commands, made its collective redundant: it was dropped)
    Assert-True (@($rep277PugRelations | Where-Object { $_.Name -eq "Collective" -and $_.Device -like "WINCTRL Orion Throttle Base II*" -and $_.Input -match "^JOY_R[XY]$" }).Count -eq 1) "the AH-64D collective is not on a lever of the main throttle."

    # A tester with an AB9 and the MTP on its RJ11 port (both "MOZA AB9 FFB Base"), a KA-50 collective, and in another
    # session a wheel base, car pedals, a shifter and three SimHub Controller Remapper Bridges: never two stick bases;
    # the answer per device ("--grip <device with GUID>=<model>"); no wheel, pedals or shifter in a flight setup; a
    # bridge stands for the real device the user names.
    $env:JOYPRO_FAKE_DEVICES = Join-Path $rep277Fixtures "report277-ab9twins.tsv"
    $rep277Twins = Run-Engine @("setup", "devices", "--text")
    Assert-True (([regex]::Matches($rep277Twins.Output, "MOZA AB9 FFB Base \{[^}]+\} => main-stick")).Count -eq 1) "two devices of the AB9's name were both the main stick."
    Assert-Match $rep277Twins.Output "is one of 2 devices named like the MOZA AB9" "the second device of the AB9's name was not left out with a note."
    Assert-Match $rep277Twins.Output "CGRIP-KA50 \{[^}]+\} => collective \| WinWing KA-50" "the KA-50 collective grip was not the collective."
    Assert-Match $rep277Twins.Output "MFG Crosswind V2/3 \{[^}]+\} => pedals \| MFG Crosswind" "the MFG Crosswind V2/3 were not the pedals."
    $rep277TwinsMtp = Run-Engine @("setup", "devices", "--grip", "MOZA AB9 FFB Base {3c0d0000-0000-0000-0000-000000008002}=moza-mtp", "--text")
    Assert-Match $rep277TwinsMtp.Output "MOZA AB9 FFB Base \{[^}]+8002\} => throttle \| MOZA MTP Throttle \| throttle \| left hand \| \d+ inputs" "the device named MTP (per device) was not the throttle (or got force feedback)."
    Assert-Match $rep277TwinsMtp.Output "MOZA AB9 FFB Base \{[^}]+8001\} => main-stick \| MOZA AB9 FFB Base" "the AB9 lost its role after its twin was named."
    $env:JOYPRO_FAKE_DEVICES = Join-Path $rep277Fixtures "report277-simhub.tsv"
    $rep277SimHub = Run-Engine @("setup", "devices", "--text")
    Assert-True (([regex]::Matches($rep277SimHub.Output, "SimHub Controller Remapper Bridge \{[^}]+\} => virtual \|")).Count -eq 3) "the three SimHub bridges were not virtual devices."
    foreach ($rep277Racing in @("MOZA R9 Base", "MOZA CRP pedals", "Shifter")) {
        Assert-Match $rep277SimHub.Output ([regex]::Escape($rep277Racing) + " \{[^}]+\} => unused \|") ($rep277Racing + " was used in a flight setup.")
    }
    $rep277SimHubPicked = Run-Engine @("setup", "devices", "--grip", "SimHub Controller Remapper Bridge {3c0d0000-0000-0000-0000-000000008011}=moza-mtp",
        "--grip", "SimHub Controller Remapper Bridge {3c0d0000-0000-0000-0000-000000008012}=moza-ab9", "--grip", "SimHub Controller Remapper Bridge {3c0d0000-0000-0000-0000-000000008013}=winwing-ka50-collective-grip", "--text")
    Assert-Match $rep277SimHubPicked.Output "Bridge \{[^}]+8011\} => throttle \| MOZA MTP Throttle" "the bridge named MTP was not the throttle."
    Assert-Match $rep277SimHubPicked.Output "Bridge \{[^}]+8012\} => main-stick \| MOZA AB9" "the bridge named AB9 was not the main stick."
    Assert-Match $rep277SimHubPicked.Output "Bridge \{[^}]+8013\} => collective \| WinWing KA-50" "the bridge named KA-50 collective was not the collective."

    # A tester's support file (2026-12-06, devices renamed in Windows): RealSimulator FSSB-R3L MkII Ultra with a Tianhang
    # F-16C grip reports 12E0:2001 "RS Keyboard" with X/Y, 64 buttons and a hat (never a keyboard), Viper TQS, TPR,
    # PTO 2, Simgears ICP PRO 04D8:E6EE, MOZA FMP18 FPP / two identical DDIs / AMPCD.
    $env:JOYPRO_FAKE_DEVICES = Join-Path $rep277Fixtures "report277-rogue.tsv"
    $rep277Rogue = Run-Engine @("setup", "devices", "--text")
    Assert-True ($rep277Rogue.ExitCode -eq 0) ("setup devices (FSSB report) failed: " + $rep277Rogue.Output)
    Assert-Match $rep277Rogue.Output "F-16C SSC \{[^}]+\} => main-stick \| [^|]+\| base .*grip needed" "the FSSB (RS Keyboard) was not the main stick asking for its grip."
    Assert-NotMatch $rep277Rogue.Output "F-16C SSC \{[^}]+\} => keyboard-joystick" "the FSSB was taken for a keyboard by its HID name."
    Assert-NotMatch $rep277Rogue.Output "no main stick chosen" "the FSSB setup had no main stick."
    foreach ($rep277RogueGrip in @("tianhang-f16-grip", "realsim-f16sgrh", "thrustmaster-f16c-viper-grip")) {
        Assert-Match $rep277Rogue.Output ("(?m)^      grip: " + [regex]::Escape($rep277RogueGrip) + " \|") ("the FSSB does not offer " + $rep277RogueGrip + ".")
    }
    Assert-Match $rep277Rogue.Output "F-16C TQS \{[^}]+\} => throttle \| Thrustmaster VIPER TQS" "the Viper TQS was not the throttle."
    Assert-Match $rep277Rogue.Output "(?m)^  - Rudder \{[^}]+\} => pedals \| Thrustmaster TPR" "the TPR were not the pedals."
    Assert-Match $rep277Rogue.Output "LGP \{[^}]+\} => panel \| WinCtrl CarrierAce F/A-18 Takeoff Panel 2" "the takeoff panel 2 was not the panel."
    Assert-Match $rep277Rogue.Output "F-16C ICP \{[^}]+\} => keypad-panel \| Simgears F16 ICP PRO" "the Simgears ICP PRO was not recognised (or taken for the WinWing ICP)."
    Assert-Match $rep277Rogue.Output "MOZA FMP18 FPP \{[^}]+\} => keypad-panel \| MOZA FMP18 FPP" "the FMP18 FPP was not its own model."
    Assert-Match $rep277Rogue.Output "MOZA FMP18 AMPCD \{[^}]+\} => mfd-panel \| MOZA AMPCD" "the FMP18 AMPCD was not the display keys."
    Assert-Match $rep277Rogue.Output "MOZA FMP18 DDI \{[^}]+8002-444553540000\} => mfd-panel \| MOZA FMP18 DDI Display Panel, left DDI" "the first FMP18 DDI was not the left DDI."
    Assert-Match $rep277Rogue.Output "MOZA FMP18 DDI \{[^}]+8004-444553540000\} => mfd-panel \| MOZA FMP18 DDI Display Panel, right DDI" "the second FMP18 DDI was not the right DDI."
    $rep277RogueGrip = Run-Engine @("setup", "devices", "--grip", "F-16C SSC {F7864510-7D7A-11f1-8037-444553540000}=tianhang-f16-grip",
        "--grip", "MOZA FMP18 DDI {488BAF70-8D9A-11f1-8002-444553540000}=moza-fmp18-ddi-right", "--text")
    Assert-Match $rep277RogueGrip.Output "F-16C SSC \{[^}]+\} => main-stick \| Tianhang F-16 Grip" "the Tianhang grip picked for the FSSB was not used."
    Assert-Match $rep277RogueGrip.Output "MOZA FMP18 DDI \{[^}]+8002-444553540000\} => mfd-panel \| MOZA FMP18 DDI Display Panel, right DDI" "the DDI answered as the right one was not the right DDI."
    # (2.7.7) The F-16 plan with the Tianhang grip: nothing on the FSSB's spare inputs (20-24, 32-64) or on its POV copy of a
    # grip hat, and the F-16's keypad keys all on the ICP PRO, not split with the F/A-18 FPP.
    $rep277RoguePlanFile = Join-Path $tempDir "rep277-rogue-plan.json"
    $rep277RoguePlan = Run-Engine @("setup", "plan", "--games", "DCS", "--only-aircraft", "F-16C_50", "--grip", "F-16C SSC {F7864510-7D7A-11f1-8037-444553540000}=tianhang-f16-grip",
        "--out-plan", $rep277RoguePlanFile, "--text")
    Assert-True ($rep277RoguePlan.ExitCode -eq 0) ("setup plan for the FSSB report failed: " + $rep277RoguePlan.Output)
    $rep277RogueRelations = @(([IO.File]::ReadAllText($rep277RoguePlanFile) | ConvertFrom-Json).Relations)
    $rep277Spare = @($rep277RogueRelations | Where-Object { $_.Device -like "F-16C SSC*" -and $_.Input -match "^JOY_BTN(2[0-4]|3[2-9]|[4-5][0-9]|6[0-4])$|^JOY_BTN_POV" })
    Assert-True ($rep277Spare.Count -eq 0) ("functions on the FSSB's spare inputs or POV copy: " + (($rep277Spare | ForEach-Object { $_.Input + "=" + $_.Name }) -join ", "))
    $rep277Keys = @($rep277RogueRelations | Where-Object { $_.Function -match "^ufc_[0-9](_|$)" })
    Assert-True ($rep277Keys.Count -ge 10 -and @($rep277Keys | Where-Object { $_.Device -notlike "F-16C ICP*" }).Count -eq 0) ("the F-16's keypad digits are not all on the ICP PRO: " + (($rep277Keys | ForEach-Object { $_.Function + "@" + $_.Device }) -join ", "))

    $env:JOYPRO_FAKE_DEVICES = Join-Path $rep277Fixtures "report277-pedals.tsv"
    $rep277Pedals = Run-Engine @("setup", "devices", "--text")
    Assert-Match $rep277Pedals.Output "T-Rudder \{[^}]+\} => \w+ \| Rudder pedals \(model unknown\): T-Rudder \| pedals" "WinWing pedals named 'T-Rudder' were not unknown pedals."
    Assert-Match $rep277Pedals.Output "(?m)^  - Rudder Pedals \{[^}]+\} => \w+ \| Rudder pedals \(model unknown\)" "generic 'Rudder Pedals' were not unknown pedals."
    Assert-Match $rep277Pedals.Output "T\.Flight Rudder Pedals \{[^}]+\} => pedals \| Thrustmaster TFRP" "the real TFRP (Thrustmaster VID) was not recognised."

    # (auto-report issue #17) A Rhino next to a VKB Gunfighter MCG Ultimate and an Orion throttle with both F-15EX handles:
    # the Rhino is the plain base asking for its grip (never a grip guessed from the VKB device); the VKB grip on the
    # Rhino's VKB adapter reports as the VKB device of its own, so that answer makes the Rhino the plain base (the grips
    # stay on offer); another Rhino grip picked is still that grip.
    $env:JOYPRO_FAKE_DEVICES = Join-Path $rep277Fixtures "report17-rhino.tsv"
    $rep17 = Run-Engine @("setup", "devices", "--text")
    Assert-Match $rep17.Output "Rhino FFB Joystick \{[^}]+\} => \S+ \| Rhino FFB Joystick \(VPforce Rhino FFB Base\) \| base .*grip needed" "the Rhino (issue #17) was not the base asking for its grip."
    Assert-NotMatch $rep17.Output "Rhino FFB Joystick \{[^}]+\} => \S+ \| VKB" "the Rhino (issue #17) was taken for a VKB grip."
    Assert-Match $rep17.Output "VKBsim Gunfighter MCG Ultimate \{[^}]+\} => \S+ \| VKB Gunfighter" "the VKB Gunfighter MCG Ultimate (issue #17) was not its own model."
    $rep17Adapter = Run-Engine @("setup", "devices", "--grip", "Rhino FFB Joystick=vpforce-rhino-vkb-adapter", "--text")
    Assert-Match $rep17Adapter.Output "Rhino FFB Joystick \{[^}]+\} => \S+ \| VPforce Rhino FFB Base \| base" "the VKB adapter answer did not make the Rhino the plain base (issue #17)."
    Assert-NotMatch $rep17Adapter.Output "Rhino FFB Joystick \{[^}]+\} => .*grip needed" "the Rhino still asks for its grip after the VKB adapter answer."
    Assert-Match $rep17Adapter.Output "(?m)^      grip: vpforce-rhino-vkb-adapter \|" "the Rhino's grips are no longer on offer after the VKB adapter answer."
    $rep17Hud = Run-Engine @("hud", "devices", "--grip", "Rhino FFB Joystick=vpforce-rhino-vkb-adapter")
    Assert-Match $rep17Hud.Output '"ModelId":"vpforce-rhino"' "the HUD's Rhino was not the plain base after the VKB adapter answer (issue #17)."
    Assert-NotMatch $rep17Hud.Output '"ModelId":"vpforce-rhino-vkb-adapter"' "the HUD's Rhino was the VKB adapter grip (issue #17)."
    $rep17Warthog = Run-Engine @("setup", "devices", "--grip", "Rhino FFB Joystick=vpforce-rhino-tm-warthog-grip", "--text")
    Assert-Match $rep17Warthog.Output "Rhino FFB Joystick \{[^}]+\} => \S+ \| Thrustmaster Warthog Grip on Rhino \| stick" "a Warthog grip picked for the Rhino was not that grip."
}
finally {
    $env:JOYPRO_FAKE_DEVICES = $rep277PreviousDevices
}
