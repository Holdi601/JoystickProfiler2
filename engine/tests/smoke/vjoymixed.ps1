# Native + functions (mode "mixed", docs/virtual-joystick.md "Native + functions"). Dot-sourced by
# engine_smoke_test.ps1 (Run-Engine, Assert-*, $tempDir, $engineDir). Never touches the PC's vJoy or HidHide:
# JOYPRO_VJOY_FAKE points the engine at files in a temp folder, JOYPRO_FAKE_DEVICES lists two sticks and the vJoy device.
#  1. engine vjoy mode DCS mixed is stored and shown; the game's inputs get no slot.
#  2. The export in mixed mode equals the native export (the physical devices, the bind on a function's vJoy output).
#  3. A function whose input the game also binds natively is warned about (functions list, status, mode).
#  4. forwarder-config passes the function of the mixed game, but no slot and no other input of it.
#  5. apply-hidhide never hides the devices from the mixed game's program (block list and allow list).
#  6. An import in mixed mode keeps the binds on the function outputs (also with the tunnel device set).
#  7. The device range: engine vjoy settings --first-device/--last-device, the tunnel device wins.
$mxDir = Join-Path $tempDir "vjoy-mixed"
$mxFake = Join-Path $mxDir "fake"
$mxData = Join-Path $mxDir "data"
$mxFixture = Join-Path $engineDir "tests\fixtures\vjoy"
$mxProfile = Join-Path $mxDir "mixed.pr0file"
$mxDcsExe = Join-Path $mxDir "games\DCS World\bin\DCS.exe"
$mxIl2Exe = Join-Path $mxDir "games\IL-2 Sturmovik Great Battles\bin\game\Il-2.exe"
$mxStick = "VJ Stick {11111111-2222-3333-4444-000000000001}"
$mxThrottle = "VJ Throttle {11111111-2222-3333-4444-000000000002}"
$mxVJoy = "vJoy Device {89D63500-B53F-11F1-8002-444553540000}"
$mxUtf8 = New-Object System.Text.UTF8Encoding $false
New-Item -ItemType Directory -Force -Path $mxFake, $mxData, (Split-Path -Parent $mxDcsExe), (Split-Path -Parent $mxIl2Exe) | Out-Null
[System.IO.File]::WriteAllText($mxDcsExe, "", $mxUtf8)
[System.IO.File]::WriteAllText($mxIl2Exe, "", $mxUtf8)
Copy-Item (Join-Path $mxFixture "hidhide-gaming.json") (Join-Path $mxFake "hidhide-gaming.json")
$mxBlockList = "--cloak-off`r`n--inv-on`r`n"
[System.IO.File]::WriteAllText((Join-Path $mxFake "hidhide-state.txt"), $mxBlockList, $mxUtf8)
[System.IO.File]::WriteAllText((Join-Path $mxFake "vjoy.txt"), "installed=2.1.9.1`r`ndevice=1 axes=x,y,z,rx,ry,rz,sl0,sl1 buttons=128 povs=4 discrete=0`r`n", $mxUtf8)

$mxPrevious = @{
    Fake = $env:JOYPRO_VJOY_FAKE
    Devices = $env:JOYPRO_FAKE_DEVICES
    Data = $env:JOYPRO_DATA_DIR
    Detection = $env:JOYPRO_INSTALL_DETECTION
    Dry = $env:JOYPRO_VJOY_DRY
}
$env:JOYPRO_VJOY_FAKE = $mxFake
$env:JOYPRO_FAKE_DEVICES = Join-Path $mxFixture "devices.tsv"
$env:JOYPRO_DATA_DIR = $mxData
$env:JOYPRO_INSTALL_DETECTION = "off"
$env:JOYPRO_VJOY_DRY = "1"

# Every joystick .diff.lua and the modifiers of the F-16C export, name -> text.
function Get-MxExport([string]$Saved) {
    $files = @{}
    $root = Join-Path $Saved "Config\Input\F-16C_50"
    foreach ($file in @(Get-ChildItem -Path $root -Recurse -File | Where-Object { $_.Name -like "*.diff.lua" -or $_.Name -eq "modifiers.lua" })) {
        $files[$file.FullName.Substring($root.Length)] = [System.IO.File]::ReadAllText($file.FullName)
    }
    return $files
}

try {
    # ---- 1. mode
    Run-Engine @("--profile", $mxProfile, "relations", "add", "MX Pitch", "--axis", "--node", "DCS:a2001cdnil:F-16C_50", "--device", $mxStick, "--input", "JOY_Y", "--text") | Out-Null
    Run-Engine @("--profile", $mxProfile, "relations", "add", "MX Fire", "--button", "--node", "DCS:d3015pnilunilcd2vd1vpnilvunil:F-16C_50", "--device", $mxStick, "--input", "JOY_BTN1", "--text") | Out-Null
    Run-Engine @("--profile", $mxProfile, "relations", "add", "MX Gear", "--button", "--node", "DCS:d3001pnilunilcdnilvdnilvpnilvunil:F-16C_50", "--device", $mxStick, "--input", "JOY_BTN5", "--text") | Out-Null
    # The bind on a function's output: the game gets it on vJoy (JoyPro's function writes vJoy button 40).
    Run-Engine @("--profile", $mxProfile, "relations", "add", "MX Cycle Out", "--button", "--node", "DCS:d3016pnilunilcd2vd1vpnilvunil:F-16C_50", "--device", $mxVJoy, "--input", "JOY_BTN40", "--text") | Out-Null
    Run-Engine @("--profile", $mxProfile, "relations", "add", "MX IL2", "--button", "--node", "IL2Game:somekey", "--device", $mxThrottle, "--input", "JOY_BTN5", "--text") | Out-Null

    $mxNativeSaved = Join-Path $mxDir "saved-native"
    $mxNativeExport = Run-Engine @("--profile", $mxProfile, "dcs", "export", $mxNativeSaved, "--text")
    Assert-True ($mxNativeExport.ExitCode -eq 0) "dcs export in native mode failed. Output: $($mxNativeExport.Output)"

    $mxBad = Run-Engine @("--profile", $mxProfile, "vjoy", "mode", "DCS", "halfway", "--text")
    Assert-True ($mxBad.ExitCode -ne 0 -and $mxBad.Output -match "mixed") "vjoy mode must refuse an unknown mode and name mixed. Output: $($mxBad.Output)"
    $mxMode = Run-Engine @("--profile", $mxProfile, "vjoy", "mode", "DCS", "mixed", "--text")
    Assert-True ($mxMode.ExitCode -eq 0) "vjoy mode DCS mixed failed. Output: $($mxMode.Output)"
    Assert-Match $mxMode.Output "DCS World now uses its physical devices plus its virtual functions" "vjoy mode mixed must say what the game uses."
    $mxStatus = Run-Engine @("--profile", $mxProfile, "vjoy", "status", "--text")
    Assert-Match $mxStatus.Output "DCS \| mixed \| " "status must show the game's mode mixed (stored in the profile)."
    Assert-Match $mxStatus.Output "Mapping: 0 slot\(s\)" "The inputs of a game in Native + functions must get no slot."
    $mxAlias = Run-Engine @("--profile", $mxProfile, "vjoy", "mode", "IL2Game", "native+functions", "--dry-run", "--text")
    Assert-Match $mxAlias.Output "IL-2 .* now uses its physical devices plus its virtual functions" "native+functions must be taken for mixed."

    # ---- 2. export: the same as native
    $mxMixedSaved = Join-Path $mxDir "saved-mixed"
    $mxMixedExport = Run-Engine @("--profile", $mxProfile, "dcs", "export", $mxMixedSaved, "--text")
    Assert-True ($mxMixedExport.ExitCode -eq 0) "dcs export in mixed mode failed. Output: $($mxMixedExport.Output)"
    $mxNativeFiles = Get-MxExport $mxNativeSaved
    $mxMixedFiles = Get-MxExport $mxMixedSaved
    Assert-SetEquivalent @($mxMixedFiles.Keys) @($mxNativeFiles.Keys) "The export in mixed mode must write the same files as in native mode."
    foreach ($mxName in $mxNativeFiles.Keys) {
        Assert-True ($mxNativeFiles[$mxName] -eq $mxMixedFiles[$mxName]) "The export in mixed mode must equal the native export: $mxName"
    }
    Assert-True (@($mxMixedFiles.Keys | Where-Object { $_ -like "*VJ Stick*" }).Count -eq 1) "The mixed export must write the physical stick."
    $mxVJoyFile = @($mxMixedFiles.Keys | Where-Object { $_ -like "*vJoy Device*" })
    Assert-True ($mxVJoyFile.Count -eq 1) "The mixed export must write the bind on the function's vJoy output."
    $mxVJoyJp = Get-ChildItem -Path (Join-Path $mxMixedSaved "Config\Input\F-16C_50\joystick") -Filter "vJoy Device*.jp" | Select-Object -First 1
    Assert-Match ([System.IO.File]::ReadAllText($mxVJoyJp.FullName)) '\["d3016pnilunilcd2vd1vpnilvunil"\][\s\S]*?\["key"\] = "JOY_BTN40"' "The function-output bind must stay on vJoy button 40."
    $mxBinds = Run-Engine @("--profile", $mxProfile, "binds", "list", "--text")
    Assert-Match $mxBinds.Output "MX Gear \| type=button \| device=VJ Stick \{11111111-2222-3333-4444-000000000001\} \| input=JOY_BTN5" "The profile keeps the physical devices."

    # ---- 3. the double input
    $mxCycle = Run-Engine @("--profile", $mxProfile, "vjoy", "functions", "add", "--game", "DCS", "--type", "cycle", "--name", "Gear cycle", "--input", ("next=" + $mxStick + "|JOY_BTN5"), "--output", "step1=JOY_BTN40@1", "--output", "step2=JOY_BTN41@1", "--text")
    Assert-True ($mxCycle.ExitCode -eq 0) "functions add for a mixed game failed. Output: $($mxCycle.Output)"
    $mxList = (Run-Engine @("--profile", $mxProfile, "vjoy", "functions", "list", "--game", "DCS")).Output | ConvertFrom-Json
    $mxCycleItem = @($mxList.Functions | Where-Object { $_.Type -eq "cycle" })[0]
    $mxWarnings = @($mxCycleItem.Warnings) -join " | "
    Assert-Match $mxWarnings "VJ Stick JOY_BTN5 is bound in DCS World \(MX Gear\) and also feeds Gear cycle: the game gets both" "The function list must warn about the double input. Got: $mxWarnings"
    Assert-NotMatch $mxWarnings "runs only while" "A function of a mixed game runs: no 'runs only in virtual mode' warning."
    $mxStatus2 = Run-Engine @("--profile", $mxProfile, "vjoy", "status", "--text")
    Assert-Match $mxStatus2.Output "! VJ Stick JOY_BTN5 is bound in DCS World" "status must list the double input under the game."
    Run-Engine @("--profile", $mxProfile, "vjoy", "functions", "add", "--game", "DCS", "--type", "toggle", "--name", "Free toggle", "--input", ("in=" + $mxStick + "|JOY_BTN9"), "--output", "out=JOY_BTN42@1", "--text") | Out-Null
    $mxList2 = (Run-Engine @("--profile", $mxProfile, "vjoy", "functions", "list", "--game", "DCS")).Output | ConvertFrom-Json
    Assert-True (-not ((@(@($mxList2.Functions | Where-Object { $_.Type -eq "toggle" })[0].Warnings) -join " ") -match "is bound in")) "An input the game does not bind must not be warned about."

    # ---- 4. forwarder: the functions only
    $mxTable = Join-Path $mxDir "forwarder.json"
    $mxConfig = Run-Engine @("--profile", $mxProfile, "vjoy", "forwarder-config", "--out", $mxTable, "--text")
    Assert-True ($mxConfig.ExitCode -eq 0) "forwarder-config with a mixed game failed. Output: $($mxConfig.Output)"
    $mxTableObject = Get-Content $mxTable -Raw | ConvertFrom-Json
    Assert-True (@($mxTableObject.slots).Count -eq 0) "The mixed game's physical inputs must not be forwarded (no slot)."
    Assert-True (@($mxTableObject.functions).Count -eq 2) "forwarder-config must pass the mixed game's two functions."
    Assert-True (@($mxTableObject.sources).Count -eq 1 -and $mxTableObject.sources[0].device -eq $mxStick) "Only the functions' source device must be read."
    Assert-True ((@($mxTableObject.mixedGames) -join ",") -eq "DCS" -and @($mxTableObject.vjoyDevices) -contains 1) "forwarder-config must name the mixed game and the vJoy device of its functions."
    Remove-Item $mxTable
    Run-Engine @("--profile", $mxProfile, "vjoy", "forwarder-config", "--out", $mxTable, "--game", "DCS", "--text") | Out-Null
    Assert-True (@((Get-Content $mxTable -Raw | ConvertFrom-Json).functions).Count -eq 2) "forwarder-config --game must take the mixed game's functions."

    # ---- 5. HidHide: IL-2 virtual, DCS mixed: DCS never loses the devices
    Run-Engine @("--profile", $mxProfile, "vjoy", "mode", "IL2Game", "virtual", "--text") | Out-Null
    Run-Engine @("--profile", $mxProfile, "vjoy", "exe", "DCS", "--add", $mxDcsExe, "--text") | Out-Null
    Run-Engine @("--profile", $mxProfile, "vjoy", "exe", "IL2Game", "--add", $mxIl2Exe, "--text") | Out-Null
    $mxHide = Run-Engine @("--profile", $mxProfile, "vjoy", "apply-hidhide", "--dry-run", "--exe", $mxDcsExe, "--text")
    Assert-Match $mxHide.Output ('--app-reg "' + [regex]::Escape($mxIl2Exe) + '"') "The virtual game's program must go on the block list. Output: $($mxHide.Output)"
    Assert-NotMatch $mxHide.Output ('--app-reg "' + [regex]::Escape($mxDcsExe) + '"') "The mixed game's program must never go on the block list (also not as --exe)."
    Assert-Match $mxHide.Output "belongs to a game in Native \+ functions" "--exe of a mixed game must be refused with a note."
    Assert-Match $mxHide.Output '--dev-hide "HID\\VID_03EB&PID_2054\\c&7187b8&0&0000"' "The virtual game's device (throttle) must be hidden."
    Assert-NotMatch $mxHide.Output '--dev-hide "HID\\VID_3344&PID_80CB' "The stick (only read by the mixed game's functions) must not be hidden."
    # The user's own allow list: the mixed game is allowed, so it keeps seeing the hidden devices.
    [System.IO.File]::WriteAllText((Join-Path $mxFake "hidhide-state.txt"), "--cloak-on`r`n--inv-off`r`n--app-reg `"C:\Tools\Gremlin\joystick_gremlin.exe`"`r`n", $mxUtf8)
    $mxAllow = Run-Engine @("--profile", $mxProfile, "vjoy", "apply-hidhide", "--dry-run", "--text")
    Assert-Match $mxAllow.Output ('--app-reg "' + [regex]::Escape($mxDcsExe) + '"') "On an allow list the mixed game's program must be allowed. Output: $($mxAllow.Output)"
    Assert-NotMatch $mxAllow.Output ('--app-reg "' + [regex]::Escape($mxIl2Exe) + '"') "On an allow list the virtual game must not be allowed."
    [System.IO.File]::WriteAllText((Join-Path $mxFake "hidhide-state.txt"), $mxBlockList, $mxUtf8)
    Assert-True (-not (Test-Path (Join-Path $mxFake "hidhide-calls.txt"))) "apply-hidhide --dry-run must not call HidHideCLI."
    Run-Engine @("--profile", $mxProfile, "vjoy", "mode", "IL2Game", "native", "--text") | Out-Null
    $mxOnlyMixed = Run-Engine @("--profile", $mxProfile, "vjoy", "apply-hidhide", "--dry-run", "--text")
    Assert-Match $mxOnlyMixed.Output "HidHide was not changed" "With only a mixed game nothing is hidden."

    # ---- 6. import in mixed mode keeps the function-output binds (also with the tunnel device)
    foreach ($mxCase in @(@{ Name = "import-mixed"; Mode = "mixed"; VJoy = $true }, @{ Name = "import-native"; Mode = "native"; VJoy = $false })) {
        $mxImportProfile = Join-Path $mxDir ($mxCase.Name + ".pr0file")
        Run-Engine @("--profile", $mxImportProfile, "vjoy", "mode", "DCS", $mxCase.Mode, "--text") | Out-Null
        $mxImport = Run-Engine @("--profile", $mxImportProfile, "--remap-missing-devices", "false", "dcs", "import", $mxMixedSaved, "--confirm", "false", "--vjoy-tunnel", "1", "--text")
        Assert-True ($mxImport.ExitCode -eq 0) ("dcs import (" + $mxCase.Name + ") failed: " + $mxImport.Output)
        $mxImported = Run-Engine @("--profile", $mxImportProfile, "--remap-missing-devices", "false", "binds", "list")
        $mxJoysticks = @(($mxImported.Output | ConvertFrom-Json).Binds | ForEach-Object { $_.Joystick.ToUpperInvariant() } | Sort-Object -Unique)
        Assert-True ($mxJoysticks -contains $mxStick.ToUpperInvariant()) ("The import (" + $mxCase.Name + ") must read the physical stick: " + ($mxJoysticks -join ", "))
        Assert-True (($mxJoysticks -contains $mxVJoy.ToUpperInvariant()) -eq $mxCase.VJoy) ("The binds on the tunnel device: kept in mixed mode, left out in native mode (" + $mxCase.Name + "): " + ($mxJoysticks -join ", "))
    }

    # ---- 7. the vJoy device range
    $mxRange = Run-Engine @("--profile", $mxProfile, "vjoy", "settings", "--first-device", "2", "--last-device", "4", "--text")
    Assert-Match $mxRange.Output "vJoy devices 2-4" "settings must store the device range."
    $mxRangeStatus = (Run-Engine @("--profile", $mxProfile, "vjoy", "status")).Output | ConvertFrom-Json
    Assert-True ($mxRangeStatus.Settings.FirstDevice -eq 2 -and $mxRangeStatus.Settings.LastDevice -eq 4) "The device range must survive (stored in the profile)."
    $mxRangeBad = Run-Engine @("--profile", $mxProfile, "vjoy", "settings", "--first-device", "5", "--last-device", "3", "--text")
    Assert-True ($mxRangeBad.ExitCode -ne 0) "A range whose end lies below its start must be refused."
    $mxTunnel = Run-Engine @("--profile", $mxProfile, "vjoy", "settings", "--first-device", "3", "--vjoy-tunnel", "1", "--text")
    Assert-Match $mxTunnel.Output "vJoy devices 1-4 \(they start at vJoy 1, the device JoyPro tunnels into\)" "The tunnel device must win over --first-device."
    Run-Engine @("--profile", $mxProfile, "vjoy", "settings", "--first-device", "1", "--last-device", "16", "--text") | Out-Null
}
finally {
    $env:JOYPRO_VJOY_FAKE = $mxPrevious.Fake
    $env:JOYPRO_FAKE_DEVICES = $mxPrevious.Devices
    $env:JOYPRO_DATA_DIR = $mxPrevious.Data
    $env:JOYPRO_INSTALL_DETECTION = $mxPrevious.Detection
    $env:JOYPRO_VJOY_DRY = $mxPrevious.Dry
}
