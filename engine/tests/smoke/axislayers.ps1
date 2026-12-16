# The four curve layers (docs/axis-curves.md "Four layers"): device axis curve > relation curve > game curve > aircraft
# curve, resolved most specific first (binds tuning show / preview, the DCS export); the relation curve inherits the
# device axis curve until it has its own (a change of invert alone keeps inheriting, a straight line kept on purpose is
# its own); devices axis-curve set / show / clear and the history; the curve link of GitHub #15 (binds tuning link /
# unlink): the follower uses the leader's curves and detent settings with its own invert, device axis curve and detent
# calibration, a change saved on the follower goes to the leader, no chains or cycles, a missing leader falls back to
# the follower's own curves with a warning.
# Dot-sourced by engine_smoke_test.ps1 (Run-Engine, Assert-*, $tempDir).

$alDir = Join-Path $tempDir "axislayers"
New-Item -Path (Join-Path $alDir "data") -ItemType Directory -Force | Out-Null
$alPreviousData = $env:JOYPRO_DATA_DIR
$alPreviousInstalled = $env:JOYPRO_TEST_ASSUME_INSTALLED
$env:JOYPRO_DATA_DIR = Join-Path $alDir "data"
$env:JOYPRO_TEST_ASSUME_INSTALLED = "1"

function Invoke-AlJson([string[]]$Arguments) {
    $out = Join-Path $alDir ("result-" + [Guid]::NewGuid().ToString("N") + ".json")
    $run = Run-Engine (@("--out", $out) + $Arguments)
    Assert-True ($run.ExitCode -eq 0) ("engine " + ($Arguments -join " ") + " failed: " + $run.Output)
    return [IO.File]::ReadAllText($out) | ConvertFrom-Json
}

function Get-AlUse($Show, [string]$Plane) {
    return @($Show.Uses | Where-Object { $_.Plane -eq $Plane })[0]
}

try {
    $alProfile = Join-Path $alDir "layers.pr0file"
    $alDevice = "Smoke Throttle {00000000-0000-0000-0000-0000000000E1}"
    Assert-True ((Run-Engine @("profile", "new", $alProfile, "--text")).ExitCode -eq 0) "profile new failed."
    $alAdd = Run-Engine @("--profile", $alProfile, "relations", "add", "Throttle Left", "--axis", "--node", "DCS:a2004cdnil:F-16C_50|A-10C", "--device", $alDevice, "--input", "JOY_Z", "--text")
    Assert-True ($alAdd.ExitCode -eq 0) ("relations add 'Throttle Left' failed: " + $alAdd.Output)
    $alAdd = Run-Engine @("--profile", $alProfile, "relations", "add", "Throttle Right", "--axis", "--node", "DCS:a2087cdnil:Ka-50_3", "--device", $alDevice, "--input", "JOY_RZ", "--text")
    Assert-True ($alAdd.ExitCode -eq 0) ("relations add 'Throttle Right' failed: " + $alAdd.Output)
    $alAdd = Run-Engine @("--profile", $alProfile, "relations", "add", "Zoom", "--axis", "--node", "DCS:a2087cdnil:SA342M", "--device", $alDevice, "--input", "JOY_SLIDER1", "--text")
    Assert-True ($alAdd.ExitCode -eq 0) ("relations add 'Zoom' failed: " + $alAdd.Output)

    # Nothing set: a straight line from the relation level.
    $alShow = Invoke-AlJson @("--profile", $alProfile, "binds", "tuning", "show", "Throttle Left")
    Assert-True ($alShow.RelationSource -eq "none") ("a fresh relation has no relation curve, got " + $alShow.RelationSource)
    Assert-True ($null -eq $alShow.Scopes.device) "a fresh device axis has no curve."
    Assert-True ((Get-AlUse $alShow "F-16C_50").Source -eq "base") "a fresh aircraft uses the base."

    # The device axis curve: the relations on that axis inherit it.
    $alDev = Invoke-AlJson @("--profile", $alProfile, "devices", "axis-curve", "set", $alDevice, "joy_z", "--deadzone", "0.05", "--curvature", "0.3")
    Assert-True ($alDev.Curves[0].Axis -eq "JOY_Z" -and $alDev.Curves[0].Curve -eq "inv=0;sl=0;dz=0.05;sx=1;sy=1;cv=0.3") ("devices axis-curve set stored " + ($alDev | ConvertTo-Json -Compress -Depth 5))
    Assert-True (@($alDev.Curves[0].Relations | Where-Object { $_.Relation -eq "Throttle Left" -and $_.Inherits }).Count -eq 1) "Throttle Left should inherit the device axis curve."
    $alShow = Invoke-AlJson @("--profile", $alProfile, "binds", "tuning", "show", "Throttle Left", "--game", "DCS", "--plane", "F-16C_50")
    Assert-True ($alShow.RelationSource -eq "device") ("the relation curve should come from the device axis curve, got " + $alShow.RelationSource)
    Assert-True ($alShow.Scopes.device -eq "inv=0;sl=0;dz=0.05;sx=1;sy=1;cv=0.3") ("show should list the device axis curve: " + $alShow.Scopes.device)
    Assert-True ($alShow.Resolved.Source -eq "device" -and $alShow.Resolved.Tuning -eq "inv=0;sl=0;dz=0.05;sx=1;sy=1;cv=0.3") ("DCS should get the device axis curve: " + ($alShow.Resolved | ConvertTo-Json -Compress))
    Assert-True ((Get-AlUse $alShow "A-10C").Source -eq "device") "every aircraft without a curve of its own uses the device axis curve."
    $alText = (Run-Engine @("--profile", $alProfile, "binds", "tuning", "show", "Throttle Left", "--text")).Output
    Assert-Match $alText "Relation curve: inherits from the device axis curve" "show --text should say where the relation curve comes from."
    Assert-True ((Invoke-AlJson @("--profile", $alProfile, "binds", "tuning", "show", "Throttle Right")).RelationSource -eq "none") "another axis of the device keeps its own (no) curve."

    # Invert alone on the relation: it keeps inheriting the device axis curve.
    $alInv = Run-Engine @("--profile", $alProfile, "binds", "tuning", "set", "Throttle Left", "--scope", "base", "--inverted", "true", "--text")
    Assert-Match $alInv.Output "it stays inherited" ("invert alone should keep inheriting: " + $alInv.Output)
    $alShow = Invoke-AlJson @("--profile", $alProfile, "binds", "tuning", "show", "Throttle Left")
    Assert-True ($alShow.RelationSource -eq "device" -and $alShow.RelationCurve -eq "inv=1;sl=0;dz=0.05;sx=1;sy=1;cv=0.3") ("relation level after invert: " + $alShow.RelationSource + " " + $alShow.RelationCurve)

    # Relation curve > device axis curve; game curve > relation curve; aircraft curve > game curve.
    Run-Engine @("--profile", $alProfile, "binds", "tuning", "set", "Throttle Left", "--scope", "base", "--deadzone", "0.1", "--text") | Out-Null
    $alShow = Invoke-AlJson @("--profile", $alProfile, "binds", "tuning", "show", "Throttle Left", "--game", "DCS", "--plane", "F-16C_50")
    Assert-True ($alShow.RelationSource -eq "base" -and $alShow.Resolved.Source -eq "base" -and $alShow.Resolved.Tuning -eq "inv=1;sl=0;dz=0.1;sx=1;sy=1;cv=0.3") ("the relation curve should win: " + ($alShow.Resolved | ConvertTo-Json -Compress))
    Run-Engine @("--profile", $alProfile, "binds", "tuning", "set", "Throttle Left", "--scope", "game:DCS", "--deadzone", "0.2", "--text") | Out-Null
    Run-Engine @("--profile", $alProfile, "binds", "tuning", "set", "Throttle Left", "--scope", "plane:DCS:F-16C_50", "--deadzone", "0.3", "--text") | Out-Null
    $alShow = Invoke-AlJson @("--profile", $alProfile, "binds", "tuning", "show", "Throttle Left")
    Assert-True ((Get-AlUse $alShow "F-16C_50").Source -eq "plane:DCS:F-16C_50" -and (Get-AlUse $alShow "A-10C").Source -eq "game:DCS") "aircraft curve > game curve > relation curve."
    Run-Engine @("--profile", $alProfile, "binds", "tuning", "clear", "Throttle Left", "--scope", "plane:DCS:F-16C_50", "--scope", "game:DCS", "--text") | Out-Null
    $alShow = Invoke-AlJson @("--profile", $alProfile, "binds", "tuning", "show", "Throttle Left")
    Assert-True ((Get-AlUse $alShow "F-16C_50").Source -eq "base") "after the clear the aircraft uses the relation curve again."

    # The relation curve cleared: the device axis curve again (invert stays the relation's).
    $alClear = Run-Engine @("--profile", $alProfile, "binds", "tuning", "clear", "Throttle Left", "--scope", "base", "--text")
    Assert-True ($alClear.ExitCode -eq 0) ("clearing the relation curve over a device axis curve failed: " + $alClear.Output)
    $alShow = Invoke-AlJson @("--profile", $alProfile, "binds", "tuning", "show", "Throttle Left", "--game", "DCS", "--plane", "A-10C")
    Assert-True ($alShow.Resolved.Source -eq "device" -and $alShow.Resolved.Tuning -eq "inv=1;sl=0;dz=0.05;sx=1;sy=1;cv=0.3") ("after clearing the relation curve: " + ($alShow.Resolved | ConvertTo-Json -Compress))
    $alNoClear = Run-Engine @("--profile", $alProfile, "binds", "tuning", "clear", "Zoom", "--scope", "base", "--text")
    Assert-True ($alNoClear.ExitCode -ne 0) "the relation curve of an axis without a device axis curve cannot be cleared."

    # A straight relation curve set on purpose over a device axis curve is the relation's own.
    Run-Engine @("--profile", $alProfile, "binds", "tuning", "set", "Throttle Left", "--scope", "base", "--deadzone", "0", "--curvature", "0", "--text") | Out-Null
    $alShow = Invoke-AlJson @("--profile", $alProfile, "binds", "tuning", "show", "Throttle Left", "--game", "DCS", "--plane", "A-10C")
    Assert-True ($alShow.RelationSource -eq "base" -and $alShow.Resolved.Tuning -eq "inv=1;sl=0;dz=0;sx=1;sy=1;cv=0") ("a straight relation curve on purpose: " + ($alShow.Resolved | ConvertTo-Json -Compress))
    Run-Engine @("--profile", $alProfile, "binds", "tuning", "clear", "Throttle Left", "--scope", "base", "--text") | Out-Null

    # The DCS export writes the device axis curve for the relations that inherit it.
    $alRoot = Join-Path $alDir "saved-games"
    New-Item -ItemType Directory -Force -Path $alRoot | Out-Null
    $alExport = Run-Engine @("--profile", $alProfile, "dcs", "export", $alRoot, "--planes", "F-16C_50", "--text")
    Assert-True ($alExport.ExitCode -eq 0) ("dcs export failed: " + $alExport.Output)
    $alLua = (Get-ChildItem -Path (Join-Path $alRoot "Config\Input\F-16C_50\joystick") -Filter "*.diff.lua" | ForEach-Object { Get-Content -Raw $_.FullName }) -join "`n"
    Assert-Match $alLua '\["deadzone"\] = 0\.05' "the DCS export should write the device axis curve's dead zone."
    Assert-Match $alLua '\[1\] = 0\.3' "the DCS export should write the device axis curve's curvature."

    # devices axis-curve show / clear, and the history takes a change back.
    $alShowDev = (Run-Engine @("--profile", $alProfile, "devices", "axis-curve", "show", $alDevice, "JOY_Z", "--text")).Output
    Assert-Match $alShowDev "Throttle Left: inherits it" "devices axis-curve show should list the relations that inherit the curve."
    Start-Sleep -Milliseconds 2200
    Run-Engine @("--profile", $alProfile, "binds", "tuning", "set", "Throttle Left", "--scope", "device", "--deadzone", "0.07", "--inverted", "true", "--text") | Out-Null
    Assert-True ((Invoke-AlJson @("--profile", $alProfile, "binds", "tuning", "show", "Throttle Left")).Scopes.device -eq "inv=0;sl=0;dz=0.07;sx=1;sy=1;cv=0.3") "--scope device should set the device axis curve (no invert there)."
    $alUndo = Run-Engine @("--profile", $alProfile, "profile", "history", "undo", "--text")
    Assert-True ($alUndo.ExitCode -eq 0) ("undo failed: " + $alUndo.Output)
    Assert-True ((Invoke-AlJson @("--profile", $alProfile, "binds", "tuning", "show", "Throttle Left")).Scopes.device -eq "inv=0;sl=0;dz=0.05;sx=1;sy=1;cv=0.3") "undo should bring the device axis curve back."

    # GitHub #15: Throttle Right follows Throttle Left.
    Run-Engine @("--profile", $alProfile, "binds", "tuning", "set", "Throttle Left", "--scope", "game:DCS", "--deadzone", "0.12", "--curvature", "0.4", "--text") | Out-Null
    $alLink = Run-Engine @("--profile", $alProfile, "binds", "tuning", "link", "Throttle Right", "--to", "Throttle Left", "--text")
    Assert-True ($alLink.ExitCode -eq 0) ("binds tuning link failed: " + $alLink.Output)
    $alShow = Invoke-AlJson @("--profile", $alProfile, "binds", "tuning", "show", "Throttle Right", "--game", "DCS", "--plane", "Ka-50_3")
    Assert-True ($alShow.Link.Leader -eq "Throttle Left" -and $alShow.Link.Valid) ("show should name the leader: " + ($alShow.Link | ConvertTo-Json -Compress))
    Assert-True ($alShow.Resolved.Source -eq "game:DCS" -and $alShow.Resolved.Tuning -eq "inv=0;sl=0;dz=0.12;sx=1;sy=1;cv=0.4") ("the follower should get the leader's game curve with its own invert: " + ($alShow.Resolved | ConvertTo-Json -Compress))
    Assert-True ($alShow.Scopes."game:DCS" -eq "inv=0;sl=0;dz=0.12;sx=1;sy=1;cv=0.4") "show should list the leader's curves for the follower."
    Assert-True (@((Invoke-AlJson @("--profile", $alProfile, "binds", "tuning", "show", "Throttle Left")).Followers) -contains "Throttle Right") "the leader should list its follower."
    # A change saved on the follower goes to the leader; its invert stays the follower's own.
    Run-Engine @("--profile", $alProfile, "binds", "tuning", "set", "Throttle Right", "--scope", "game:DCS", "--deadzone", "0.15", "--inverted", "true", "--text") | Out-Null
    $alLeft = Invoke-AlJson @("--profile", $alProfile, "binds", "tuning", "show", "Throttle Left", "--game", "DCS", "--plane", "A-10C")
    Assert-True ($alLeft.Resolved.Tuning -eq "inv=1;sl=0;dz=0.15;sx=1;sy=1;cv=0.4") ("the leader should get the change, with its own invert: " + $alLeft.Resolved.Tuning)
    $alRight = Invoke-AlJson @("--profile", $alProfile, "binds", "tuning", "show", "Throttle Right", "--game", "DCS", "--plane", "Ka-50_3")
    Assert-True ($alRight.Resolved.Tuning -eq "inv=1;sl=0;dz=0.15;sx=1;sy=1;cv=0.4") ("the follower should follow, with its invert: " + $alRight.Resolved.Tuning)
    # The leader without its game curve and relation curve: each lever falls to its own device axis curve.
    Run-Engine @("--profile", $alProfile, "binds", "tuning", "clear", "Throttle Left", "--scope", "game:DCS", "--text") | Out-Null
    Run-Engine @("--profile", $alProfile, "devices", "axis-curve", "set", $alDevice, "JOY_RZ", "--deadzone", "0.02", "--text") | Out-Null
    $alRight = Invoke-AlJson @("--profile", $alProfile, "binds", "tuning", "show", "Throttle Right", "--game", "DCS", "--plane", "Ka-50_3")
    # (with the invert it was given for DCS above)
    Assert-True ($alRight.Resolved.Source -eq "device" -and $alRight.Resolved.Tuning -eq "inv=1;sl=0;dz=0.02;sx=1;sy=1;cv=0") ("the follower should fall to its own device axis curve: " + ($alRight.Resolved | ConvertTo-Json -Compress))

    # Detent mode: the leader's settings, the follower's own calibration.
    Run-Engine @("--profile", $alProfile, "binds", "detent", "calibrate", "Throttle Right", "--idle", "0.02", "--detent", "0.7", "--text") | Out-Null
    $alDetent = Run-Engine @("--profile", $alProfile, "binds", "detent", "set", "Throttle Right", "--on", "--text")
    Assert-Match $alDetent.Output "Stored on 'Throttle Left'" ("detent settings of a follower should be stored on the leader: " + $alDetent.Output)
    $alDtLeft = Invoke-AlJson @("--profile", $alProfile, "binds", "detent", "show", "Throttle Left")
    Assert-True ($alDtLeft.Settings.On -and $null -eq $alDtLeft.Calibration) "the leader has detent mode on and no calibration of its own."
    $alDtRight = Invoke-AlJson @("--profile", $alProfile, "binds", "detent", "show", "Throttle Right")
    Assert-True ($alDtRight.Settings.On -and [Math]::Abs($alDtRight.Calibration.Detent - 0.7) -lt 1e-9) "the follower shows the leader's settings and its own calibration."
    Run-Engine @("--profile", $alProfile, "binds", "detent", "set", "Throttle Right", "--off", "--text") | Out-Null

    # No chains, no cycles, not itself.
    Assert-True ((Run-Engine @("--profile", $alProfile, "binds", "tuning", "link", "Zoom", "--to", "Throttle Right", "--text")).ExitCode -ne 0) "following a follower must fail (no chains)."
    Assert-True ((Run-Engine @("--profile", $alProfile, "binds", "tuning", "link", "Throttle Left", "--to", "Throttle Right", "--text")).ExitCode -ne 0) "a leader cannot follow its follower (no cycles)."
    Assert-True ((Run-Engine @("--profile", $alProfile, "binds", "tuning", "link", "Zoom", "--to", "Zoom", "--text")).ExitCode -ne 0) "a relation cannot follow itself."

    # A leader may follow another relation: who followed it goes along (tester report on 2.7.13).
    $alCopy = $alProfile + ".lead.pr0file"
    Copy-Item -LiteralPath $alProfile -Destination $alCopy
    $alMove = Run-Engine @("--profile", $alCopy, "binds", "tuning", "link", "Throttle Left", "--to", "Zoom", "--text")
    Assert-True ($alMove.ExitCode -eq 0 -and $alMove.Output -match "So do the relations that followed it: 'Throttle Right'") ("a followed relation should be able to follow another one: " + $alMove.Output)
    foreach ($alName in @("Throttle Left", "Throttle Right")) {
        $alLink = (Invoke-AlJson @("--profile", $alCopy, "binds", "tuning", "show", $alName)).Link
        Assert-True ($alLink.Leader -eq "Zoom" -and $alLink.Valid) ("'" + $alName + "' should follow Zoom: " + ($alLink | ConvertTo-Json -Compress))
    }
    Remove-Item -LiteralPath $alCopy -Force

    # A renamed leader keeps its followers.
    $alRename = Run-Engine @("--profile", $alProfile, "relations", "rename", "Throttle Left", "Thrust Left", "--text")
    Assert-True ($alRename.ExitCode -eq 0) ("relations rename failed: " + $alRename.Output)
    Assert-True ((Invoke-AlJson @("--profile", $alProfile, "binds", "tuning", "show", "Throttle Right")).Link.Leader -eq "Thrust Left") "the link should follow the leader's new name."

    # A missing leader: the follower's own curves, and a warning.
    Run-Engine @("--profile", $alProfile, "binds", "tuning", "set", "Thrust Left", "--scope", "base", "--deadzone", "0.25", "--text") | Out-Null
    Run-Engine @("--profile", $alProfile, "binds", "tuning", "set", "Throttle Right", "--scope", "base", "--saturation-y", "0.9", "--text") | Out-Null
    $alGone = Run-Engine @("--profile", $alProfile, "relations", "mass", "delete", "--relation", "Thrust Left", "--text")
    Assert-True ($alGone.ExitCode -eq 0) ("relations mass delete failed: " + $alGone.Output)
    $alShow = Invoke-AlJson @("--profile", $alProfile, "binds", "tuning", "show", "Throttle Right", "--game", "DCS", "--plane", "Ka-50_3")
    Assert-True (-not $alShow.Link.Valid -and $alShow.Link.Problem -match "not in the profile") ("a missing leader should be reported: " + ($alShow.Link | ConvertTo-Json -Compress))
    # (its own game curve: the copy that kept its own invert while it followed)
    Assert-True ($alShow.Resolved.Source -eq "game:DCS" -and $alShow.Resolved.Tuning -eq "inv=1;sl=0;dz=0.15;sx=1;sy=1;cv=0.4") ("without its leader the follower uses its own curves: " + ($alShow.Resolved | ConvertTo-Json -Compress))
    $alText = (Run-Engine @("--profile", $alProfile, "binds", "tuning", "show", "Throttle Right", "--text")).Output
    Assert-Match $alText "Warning: follows the curve of 'Thrust Left', but" "show --text should warn about the missing leader."
    $alUnlink = Run-Engine @("--profile", $alProfile, "binds", "tuning", "unlink", "Throttle Right", "--text")
    Assert-True ($alUnlink.ExitCode -eq 0 -and $null -eq (Invoke-AlJson @("--profile", $alProfile, "binds", "tuning", "show", "Throttle Right")).Link) "unlink should remove the link."
}
finally {
    $env:JOYPRO_DATA_DIR = $alPreviousData
    $env:JOYPRO_TEST_ASSUME_INSTALLED = $alPreviousInstalled
}
