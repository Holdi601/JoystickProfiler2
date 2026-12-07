# A grip per aircraft on a grip-taking base (dot-sourced by engine_smoke_test.ps1; Run-Engine, Assert-*, $tempDir).
# devices grips set / list / clear: kept in the profile, one answer per device and aircraft also when the device comes
# under another name with the same GUID, "*" = every aircraft, a grip that is not in the catalog is refused.
$agDir = Join-Path $tempDir "aircraft-grips"
New-Item -ItemType Directory -Force -Path $agDir | Out-Null
$agProfile = Join-Path $agDir "grips.pr0file"
$agBase = "Joystick - HOTAS Warthog {AAAAAAAA-0000-0000-0000-000000000001}"
$agRenamed = "HOTAS Warthog {AAAAAAAA-0000-0000-0000-000000000001}"
$agHornet = "thrustmaster-fa18c-hornet-grip"
$agViper = "thrustmaster-f16c-viper-grip"

$agNew = Run-Engine @("profile", "new", $agProfile)
Assert-True ($agNew.ExitCode -eq 0) ("aircraft grips: profile new failed: " + $agNew.Output)

$agSet = Run-Engine @("--profile", $agProfile, "devices", "grips", "set", $agBase, "--aircraft", "DCS:FA-18C_hornet", "--grip", $agHornet)
Assert-True ($agSet.ExitCode -eq 0) ("aircraft grips: set failed: " + $agSet.Output)
Assert-Match $agSet.Output '"Aircraft":"FA-18C_hornet"' "aircraft grips: the aircraft is kept without its game prefix."

# The same device under another name (same GUID): one answer, not two.
$agAgain = Run-Engine @("--profile", $agProfile, "devices", "grips", "set", $agRenamed, "--aircraft", "FA-18C_hornet", "--grip", $agViper)
Assert-True ($agAgain.ExitCode -eq 0) ("aircraft grips: set under another name failed: " + $agAgain.Output)
Assert-True (([regex]::Matches($agAgain.Output, '"Aircraft":"FA-18C_hornet"')).Count -eq 1) ("aircraft grips: two answers for one device: " + $agAgain.Output)
Assert-Match $agAgain.Output $agViper "aircraft grips: the new answer did not replace the old one."

$agAlways = Run-Engine @("--profile", $agProfile, "devices", "grips", "set", $agBase, "--aircraft", "*", "--grip", $agHornet)
Assert-True ($agAlways.ExitCode -eq 0) ("aircraft grips: always failed: " + $agAlways.Output)
Assert-Match $agAlways.Output '"Aircraft":"\*"' "aircraft grips: always this grip is not kept."

$agBad = Run-Engine @("--profile", $agProfile, "devices", "grips", "set", $agBase, "--aircraft", "F-16C_50", "--grip", "no-such-grip")
Assert-True ($agBad.ExitCode -ne 0) "aircraft grips: a grip that is not in the catalog was taken."

# Clear by the other name: the aircraft's answer goes, "Always" stays; the list survives a reload of the profile.
$agClear = Run-Engine @("--profile", $agProfile, "devices", "grips", "clear", $agBase, "--aircraft", "FA-18C_hornet")
Assert-True ($agClear.ExitCode -eq 0) ("aircraft grips: clear failed: " + $agClear.Output)
$agList = Run-Engine @("--profile", $agProfile, "devices", "grips", "list")
Assert-True ($agList.ExitCode -eq 0) ("aircraft grips: list failed: " + $agList.Output)
Assert-NotMatch $agList.Output '"Aircraft":"FA-18C_hornet"' "aircraft grips: clear left the aircraft's answer."
Assert-Match $agList.Output '"Aircraft":"\*"' "aircraft grips: clear of one aircraft removed always this grip."

$agForget = Run-Engine @("--profile", $agProfile, "devices", "grips", "clear", $agBase)
Assert-True ($agForget.ExitCode -eq 0) ("aircraft grips: clear all failed: " + $agForget.Output)
Assert-Match $agForget.Output '"Grips":\[\]' "aircraft grips: clear without an aircraft kept answers."
Assert-Match $agForget.Output '"SwapBases":\[\]' "aircraft grips: clear without an aircraft kept the base's grip swapping."

# "I swap grips on this base between aircraft" (unticked by default): a grip of its own for an aircraft ticks it; off
# forgets the grips per aircraft ("Always" stays: one grip for every aircraft); on without any answer survives a reload.
$agOwn = Run-Engine @("--profile", $agProfile, "devices", "grips", "set", $agBase, "--aircraft", "F-16C_50", "--grip", $agViper)
Assert-True ($agOwn.ExitCode -eq 0) ("aircraft grips: set for swapping failed: " + $agOwn.Output)
Assert-Match $agOwn.Output '"SwapBases":\["Joystick - HOTAS Warthog' "aircraft grips: a grip of its own for an aircraft did not tick the base's grip swapping."
$agStar = Run-Engine @("--profile", $agProfile, "devices", "grips", "set", $agBase, "--aircraft", "*", "--grip", $agHornet)
Assert-True ($agStar.ExitCode -eq 0) ("aircraft grips: always for swapping failed: " + $agStar.Output)
$agOff = Run-Engine @("--profile", $agProfile, "devices", "grips", "swap", $agRenamed, "off")
Assert-True ($agOff.ExitCode -eq 0) ("aircraft grips: swap off failed: " + $agOff.Output)
Assert-Match $agOff.Output '"SwapBases":\[\]' "aircraft grips: swap off kept the base."
Assert-NotMatch $agOff.Output '"Aircraft":"F-16C_50"' "aircraft grips: swap off kept a grip per aircraft."
Assert-Match $agOff.Output '"Aircraft":"\*"' "aircraft grips: swap off forgot always this grip."
$agOn = Run-Engine @("--profile", $agProfile, "devices", "grips", "swap", $agBase, "--on")
Assert-True ($agOn.ExitCode -eq 0) ("aircraft grips: swap on failed: " + $agOn.Output)
$agReload = Run-Engine @("--profile", $agProfile, "devices", "grips", "list")
Assert-Match $agReload.Output '"SwapBases":\["Joystick - HOTAS Warthog \{AAAAAAAA' "aircraft grips: swap on did not survive a reload."
$agNoState = Run-Engine @("--profile", $agProfile, "devices", "grips", "swap", $agBase)
Assert-True ($agNoState.ExitCode -ne 0) "aircraft grips: swap without on or off was taken."

# A profile from before the switch (a grip of its own for an aircraft, no GripSwapBases): the base swaps grips.
$agOld = Join-Path $agDir "before-the-switch.pr0file"
$agOldJson = '{"Relations":{},"Binds":{},"AircraftGrips":{"' + $agBase + '@FA-18C_hornet":"' + $agHornet + '"}}'
[System.IO.File]::WriteAllText($agOld, $agOldJson, (New-Object System.Text.UTF8Encoding($false)))
$agOldList = Run-Engine @("--profile", $agOld, "devices", "grips", "list")
Assert-True ($agOldList.ExitCode -eq 0) ("aircraft grips: list of an older profile failed: " + $agOldList.Output)
Assert-Match $agOldList.Output '"SwapBases":\["Joystick - HOTAS Warthog' "aircraft grips: an older profile with a grip per aircraft does not swap grips."
Write-Host "Aircraft grips smoke passed."
