# OpenKneeboard, a program next to the games (docs/games/openkneeboard.md), on synthetic files. Dot-sourced by
# engine_smoke_test.ps1 (Run-Engine, Assert-*, $tempDir, $engineDir). Nothing of a real OpenKneeboard is read or written:
# the known folders are stand-ins.
#  1. found / not found, the profile the program uses (Profiles.json), what a companion is left out of.
#  2. scan and import: buttons, hats, combinations, the old action name; unknown actions and the mouse wheel stay.
#  3. export: no change = no write; every mode; what JoyPro does not own stays; backup; damaged file; running program.
#  4. several profiles: only the active one is written, a profile that follows the default one gets its own list.
#  5. an older version's file is read, not written.
#  6. its buttons and a game's stay two relations; no game function is added to an OpenKneeboard relation.
#  7. its buttons are reserved: check, import, export; an import drops what the file no longer has.
#  8. it runs next to every game: Auto Assign and the setup give it only an input no game uses, and never move its button.
#  9. searches in the engine server do not look at the installations; replacing a device says to export; no usage export.
$okDir = Join-Path $tempDir "openkneeboard"
$okUser = Join-Path $okDir "user"
$okSettings = Join-Path $okUser "LocalAppData\OpenKneeboard\Settings"
$okDefault = "aaaaaaaa-0000-0000-0000-000000000001"
$okSecond = "aaaaaaaa-0000-0000-0000-000000000002"
$okFile = Join-Path $okSettings "Profiles\$okDefault\DirectInput.json"
$okSecondFile = Join-Path $okSettings "Profiles\$okSecond\DirectInput.json"
$okProfile = Join-Path $okDir "ok.pr0file"
$okStick = "VJ Stick {11111111-2222-3333-4444-000000000001}"
$okThrottle = "VJ Throttle {11111111-2222-3333-4444-000000000002}"
$okFixture = [System.IO.File]::ReadAllText((Join-Path $engineDir "tests\fixtures\openkneeboard\DirectInput.json")).Replace("`r`n", "`n").Replace("`n", "`r`n")
$okPrevious = @{ Devices = $env:JOYPRO_FAKE_DEVICES; Known = $env:JOYPRO_TEST_KNOWN_FOLDERS; Assume = $env:JOYPRO_TEST_ASSUME_INSTALLED; Ignore = $env:JOYPRO_TEST_IGNORE_RUNNING_GAMES; Data = $env:JOYPRO_DATA_DIR; Detection = $env:JOYPRO_INSTALL_DETECTION; Drives = $env:JOYPRO_TEST_DRIVES }
function Set-OkText([string]$Path, [string]$Text) {
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Path) | Out-Null
    [System.IO.File]::WriteAllText($Path, $Text, (New-Object System.Text.UTF8Encoding($false)))
}
function Get-OkText([string]$Path) { return [System.IO.File]::ReadAllText($Path) }
function Set-OkProfiles([string]$Active, [string]$Enabled) {
    Set-OkText (Join-Path $okSettings "Profiles.json") ('{ "ActiveProfile": "{' + $Active + '}", "DefaultProfile": "{' + $okDefault + '}", "Enabled": ' + $Enabled + ', "LoopProfiles": false, "Profiles": [ { "Guid": "{' + $okDefault + '}", "Name": "Default" }, { "Guid": "{' + $okSecond + '}", "Name": "Night flight" } ] }')
}
# The actions of a device in the file, "ACTION=9" or "ACTION=4+7", sorted.
function Get-OkBinds([string]$Path, [string]$Device) {
    $json = Get-OkText $Path | ConvertFrom-Json
    $entry = $json.Devices.PSObject.Properties[$Device]
    if ($null -eq $entry -or $null -eq $entry.Value.PSObject.Properties["ButtonBindings"]) { return "" }
    return (@($entry.Value.ButtonBindings | ForEach-Object { $_.Action + "=" + ((@($_.Buttons) | Sort-Object) -join "+") } | Sort-Object) -join " ")
}
$okStickKey = "{11111111-2222-3333-4444-000000000001}"
$okThrottleKey = "{11111111-2222-3333-4444-000000000002}"
$okPedalsKey = "{11111111-2222-3333-4444-000000000009}"
$okKeyboardKey = "{6f1d2b61-d5a0-11cf-bfc7-444553540000}"
$okStickBinds = "FUTURE_ACTION=11 NEXT_PAGE=9 NEXT_TAB=4+8 PREVIOUS_PAGE=281474976719656 SHOW=562949953421312 TOGGLE_VISIBILITY=4+7"
try {
    New-Item -ItemType Directory -Force -Path $okUser, (Join-Path $okDir "drive") | Out-Null
    $env:JOYPRO_FAKE_DEVICES = Join-Path $engineDir "tests\fixtures\vjoy\devices.tsv"
    $env:JOYPRO_TEST_KNOWN_FOLDERS = $okUser
    $env:JOYPRO_TEST_DRIVES = Join-Path $okDir "drive"
    $env:JOYPRO_DATA_DIR = Join-Path $okDir "data"
    $env:JOYPRO_TEST_ASSUME_INSTALLED = $null
    $env:JOYPRO_INSTALL_DETECTION = $null

    # ---- 1. found or not
    $okMissing = Run-Engine @("games", "installs", "--game", "OpenKneeboard", "--text")
    Assert-Match $okMissing.Output "OpenKneeboard \(OpenKneeboard\): not installed" ("Without the program it must not count as installed: " + $okMissing.Output)
    foreach ($okAction in @("import", "export")) {
        $okRefused = Run-Engine @("--profile", $okProfile, "openkneeboard", $okAction, "--text")
        Assert-True ($okRefused.ExitCode -ne 0) "openkneeboard $okAction must be refused without the program. Output: $($okRefused.Output)"
    }
    Assert-True (-not (Test-Path (Join-Path $okUser "LocalAppData\OpenKneeboard"))) "Nothing may be written for a program that is not there."
    $okNotListed = Run-Engine @("relations", "browse", "--text")
    Assert-NotMatch $okNotListed.Output "OpenKneeboard" "The catalog must not offer a program that is not on the PC."
    Set-OkText (Join-Path $okUser "ProgramFiles\OpenKneeboard\bin\OpenKneeboardApp.exe") "stand-in"
    $okFound = Run-Engine @("games", "installs", "--game", "OpenKneeboard", "--text")
    Assert-Match $okFound.Output "OpenKneeboard\): installed - .*ProgramFiles\\OpenKneeboard" ("The program folder must be found: " + $okFound.Output)
    $okNever = Run-Engine @("--profile", $okProfile, "openkneeboard", "import", "--text")
    Assert-Match $okNever.Output "No OpenKneeboard config file found" ("Never started: there is no file yet. " + $okNever.Output)
    $okIntegrations = Run-Engine @("games", "integrations")
    $okRows = @(($okIntegrations.Output | ConvertFrom-Json).Integrations)
    Assert-True (@($okRows | Where-Object { $_.Companion }).Count -eq 1 -and @($okRows | Where-Object { $_.Companion })[0].GameId -eq "OpenKneeboard") "OpenKneeboard must be the one companion of the integrations."
    foreach ($okOut in @(@("sync", "status", "--text"), @("vjoy", "status", "--text"), @("db", "check-updates", "--text"), @("vjoy", "limits", "--text"))) {
        $okLeft = Run-Engine (@("--profile", $okProfile) + $okOut)
        Assert-NotMatch $okLeft.Output "OpenKneeboard \(|OpenKneeboard:|(?m)^\s*-?\s*OpenKneeboard" ("engine " + ($okOut -join " ") + " must leave OpenKneeboard out: " + $okLeft.Output)
    }

    # ---- 2. read
    Set-OkProfiles $okSecond "false"
    Set-OkText $okFile $okFixture
    $okPaths = Run-Engine @("openkneeboard", "paths", "--text")
    Assert-Match $okPaths.Output ([regex]::Escape("Profiles\$okDefault\DirectInput.json")) ("With profiles switched off the default one is used: " + $okPaths.Output)
    $okScan = Run-Engine @("--profile", $okProfile, "okb", "scan", "--text")
    Assert-Match $okScan.Output "NEXT_PAGE <- VJ Stick \{11111111-2222-3333-4444-000000000001\} JOY_BTN10" "Button 9 of the file is button 10."
    Assert-Match $okScan.Output "PREVIOUS_PAGE <- VJ Stick \{[^}]+\} JOY_BTN_POV1_R" "The encoded hat must read as hat 1 right."
    Assert-Match $okScan.Output "TOGGLE_VISIBILITY <- VJ Stick \{[^}]+\} JOY_BTN8 \+ VJ Stick \{[^}]+\} JOY_BTN5" "The button of two combinations is the modifier."
    Assert-Match $okScan.Output "SWAP_FIRST_TWO_VIEWS <- Unplugged Pedals \{[^}]+\} JOY_BTN1" "The old name SWITCH_KNEEBOARDS must read as SWAP_FIRST_TWO_VIEWS."
    Assert-Match $okScan.Output "2 bindings of OpenKneeboard with an action or a button JoyPro does not know" "Unknown bindings must be reported."
    Assert-NotMatch $okScan.Output "Keyboard" "Keyboard entries are not read."
    $okImport = Run-Engine @("--profile", $okProfile, "openkneeboard", "import", "--text")
    Assert-True ($okImport.ExitCode -eq 0) "openkneeboard import failed. Output: $($okImport.Output)"
    $okList = Run-Engine @("--profile", $okProfile, "relations", "list", "--text")
    Assert-Match $okList.Output "Relations: 5" $okList.Output
    Assert-Match $okList.Output "Kneeboard next tab \(OpenKneeboard\) \| type=button \| bind=VJ Stick [^|]+::JOY_BTN9 \| mods=1" "A combination becomes a bind with a modifier."

    # ---- 3. write
    $okBytes = [Convert]::ToBase64String([System.IO.File]::ReadAllBytes($okFile))
    $okSame = Run-Engine @("--profile", $okProfile, "openkneeboard", "export", "--text")
    Assert-Match $okSame.Output "already has these buttons; its file was not changed" ("An export without changes: " + $okSame.Output)
    Assert-True ([Convert]::ToBase64String([System.IO.File]::ReadAllBytes($okFile)) -eq $okBytes) "An export without changes must leave every byte."
    foreach ($okMode in @("add", "merge", "clean")) {
        Run-Engine @("--profile", $okProfile, "openkneeboard", "export", "--mode", $okMode, "--nuke-untouched-devices", "--text") | Out-Null
        Assert-True ([Convert]::ToBase64String([System.IO.File]::ReadAllBytes($okFile)) -eq $okBytes) "Mode $okMode of the imported buttons must leave every byte."
    }

    # The page forward moves to the throttle (a device without a list), the page back to button 8 with the same modifier
    # (OpenKneeboard has the tab there), the pedals are not connected.
    Run-Engine @("--profile", $okProfile, "binds", "set", "Kneeboard next page (OpenKneeboard)", "--device", $okThrottle, "--input", "JOY_BTN_POV2_DL", "--text") | Out-Null
    Run-Engine @("--profile", $okProfile, "relations", "mass", "delete", "--relation", "Kneeboard next tab (OpenKneeboard)", "--text") | Out-Null
    Run-Engine @("--profile", $okProfile, "relations", "add", "My dimmer", "--button", "--node", "OpenKneeboard:DECREASE_BRIGHTNESS", "--device", $okStick, "--input", "JOY_BTN10", "--text") | Out-Null
    $okTaken = Run-Engine @("--profile", $okProfile, "openkneeboard", "export", "--mode", "add")
    $okTakenJson = $okTaken.Output.Substring($okTaken.Output.IndexOf('{')) | ConvertFrom-Json
    Assert-True (@($okTakenJson.SkippedTakenInputs | Where-Object { $_.Action -eq "DECREASE_BRIGHTNESS" -and $_.GameAction -eq "NEXT_PAGE" }).Count -eq 1) ("Only add must report the taken button: " + $okTaken.Output)
    Assert-True ((Get-OkBinds $okFile $okStickKey) -eq $okStickBinds) ("Only add must keep every button of the stick: " + (Get-OkBinds $okFile $okStickKey))
    Assert-True ((Get-OkBinds $okFile $okThrottleKey) -eq "NEXT_PAGE=$([uint64]281479271700452)") ("Only add must give the throttle its hat: " + (Get-OkBinds $okFile $okThrottleKey))
    Assert-True (@(Get-ChildItem (Split-Path -Parent $okFile) -Filter "DirectInput.json*" | Where-Object { $_.Name -notlike "*joypro-meta*" }).Count -ge 2) "A backup must lie next to the file."
    Set-OkText $okFile $okFixture
    Run-Engine @("--profile", $okProfile, "openkneeboard", "export", "--mode", "merge", "--text") | Out-Null
    Assert-True ((Get-OkBinds $okFile $okStickKey) -eq $okStickBinds.Replace("NEXT_PAGE=9", "").Replace("FUTURE_ACTION=11 ", "DECREASE_BRIGHTNESS=9 FUTURE_ACTION=11").Trim()) ("Merge must replace only what is on the button: " + (Get-OkBinds $okFile $okStickKey))
    Set-OkText $okFile $okFixture
    $okExport = Run-Engine @("--profile", $okProfile, "openkneeboard", "export", "--text")
    Assert-True ($okExport.ExitCode -eq 0) "openkneeboard export failed. Output: $($okExport.Output)"
    $okText = Get-OkText $okFile
    Assert-True ((Get-OkBinds $okFile $okPedalsKey) -eq "SWITCH_KNEEBOARDS=0") "A device that is not connected must stay as it is, old action name included."
    Assert-True ((Get-OkBinds $okFile $okKeyboardKey) -eq "NEXT_PAGE=209") "Keyboard entries must stay."
    Assert-Match $okText '"FutureOption": 1\.50' "Members JoyPro does not know must keep their spelling."
    Assert-Match $okText '"FutureMember": \{"Kept": \[1, 2\]\}' "Unknown members of a device must stay."
    Assert-Match $okText '"FutureRoot": 12345678901234567890\r\n\}' "Unknown members of the file must stay."
    Assert-NotMatch $okText '(?<!\r)\n' "The line ends must stay."
    Run-Engine @("--profile", $okProfile, "openkneeboard", "export", "--mode", "clean", "--text") | Out-Null
    Assert-True ((Get-OkBinds $okFile $okStickKey) -eq "DECREASE_BRIGHTNESS=9 FUTURE_ACTION=11 PREVIOUS_PAGE=281474976719656 SHOW=562949953421312 TOGGLE_VISIBILITY=4+7") ("Clean must drop the tab and keep what it cannot read: " + (Get-OkBinds $okFile $okStickKey))

    # What the program cannot do is left out with a reason.
    Run-Engine @("--profile", $okProfile, "relations", "add", "Far button", "--button", "--node", "OpenKneeboard:SHOW", "--device", $okStick, "--input", "JOY_BTN129", "--text") | Out-Null
    Run-Engine @("--profile", $okProfile, "relations", "add", "An axis", "--axis", "--node", "OpenKneeboard:SHOW", "--device", $okStick, "--input", "JOY_X", "--text") | Out-Null
    $okFar = Run-Engine @("--profile", $okProfile, "openkneeboard", "export", "--dry-run", "--text")
    Assert-Match $okFar.Output "OpenKneeboard reads buttons 1-128 and hats 1-4" $okFar.Output
    Assert-Match $okFar.Output "OpenKneeboard has no axes, only buttons and hats" $okFar.Output

    # Damaged files are never written.
    foreach ($okBroken in @('{"Devices": {', '[]', '{"Devices": []}', '{"Devices": {}} x', "")) {
        Set-OkText $okFile $okBroken
        $okDamaged = Run-Engine @("--profile", $okProfile, "openkneeboard", "export", "--text")
        Assert-True ($okDamaged.ExitCode -ne 0) "A damaged file must fail the export: '$okBroken' $($okDamaged.Output)"
        Assert-Match $okDamaged.Output "damaged" $okDamaged.Output
        Assert-True ((Get-OkText $okFile) -ceq $okBroken) "A damaged file must stay as it is."
    }

    # While the program runs nothing is written (a stand-in process with its name).
    Set-OkText $okFile $okFixture
    $okStandIn = Join-Path $okDir "OpenKneeboardApp.exe"
    Copy-Item (Join-Path $env:SystemRoot "System32\ping.exe") $okStandIn
    $okProcess = Start-Process -FilePath $okStandIn -ArgumentList @("-n", "120", "127.0.0.1") -WindowStyle Hidden -PassThru
    try {
        $env:JOYPRO_TEST_IGNORE_RUNNING_GAMES = $null
        $okRunning = Run-Engine @("--profile", $okProfile, "openkneeboard", "export", "--text")
        Assert-True ($okRunning.ExitCode -ne 0) "An export while the program runs must be refused."
        Assert-Match $okRunning.Output "OpenKneeboard is running \(OpenKneeboardApp\)\. Close it first; it reads its buttons only when it starts" $okRunning.Output
        Assert-True ((Get-OkText $okFile) -ceq $okFixture) "Nothing may be written while the program runs."
    }
    finally {
        $env:JOYPRO_TEST_IGNORE_RUNNING_GAMES = "1"
        Stop-Process -Id $okProcess.Id -Force -ErrorAction SilentlyContinue
    }

    # ---- 4. several profiles
    Set-OkProfiles $okSecond "true"
    $okProfiles = Run-Engine @("--profile", $okProfile, "openkneeboard", "scan", "--text")
    Assert-Match $okProfiles.Output "has 2 profiles\. JoyPro uses the active one, 'Night flight'" $okProfiles.Output
    Assert-Match $okProfiles.Output "'Night flight' has no buttons of its own" $okProfiles.Output
    Assert-Match $okProfiles.Output "Bindings Read: 5" "A profile without buttons of its own has those of the default one."
    $okFollow = Join-Path $okDir "follow.pr0file"
    Run-Engine @("--profile", $okFollow, "openkneeboard", "import", "--text") | Out-Null
    Run-Engine @("--profile", $okFollow, "openkneeboard", "export", "--text") | Out-Null
    Assert-True (-not (Test-Path $okSecondFile)) "Without a change the profile must keep following the default one."
    Run-Engine @("--profile", $okFollow, "relations", "add", "Next profile", "--button", "--node", "OpenKneeboard:NEXT_PROFILE", "--device", $okThrottle, "--input", "JOY_BTN3", "--text") | Out-Null
    $okOwn = Run-Engine @("--profile", $okFollow, "openkneeboard", "export", "--text")
    Assert-True ($okOwn.ExitCode -eq 0) $okOwn.Output
    Assert-True ((Get-OkText $okFile) -ceq $okFixture) "The default profile must not be written."
    Assert-True ((Get-OkBinds $okSecondFile $okStickKey) -eq $okStickBinds) ("The new list must hold the buttons the profile had: " + (Get-OkBinds $okSecondFile $okStickKey))
    Assert-True ((Get-OkBinds $okSecondFile $okThrottleKey) -eq "NEXT_PROFILE=2") (Get-OkBinds $okSecondFile $okThrottleKey)
    Assert-True ((Get-OkBinds $okSecondFile $okKeyboardKey) -eq "NEXT_PAGE=209") "The keyboard's buttons belong to the list too."
    $okInstall = Run-Engine @("games", "installs", "--game", "okb", "--text")
    Assert-Match $okInstall.Output "JoyPro uses the active one, 'Night flight'" ("Settings > Games must say which profile it is: " + $okInstall.Output)

    # ---- 5. older versions
    Remove-Item $okSettings -Recurse -Force
    Set-OkText (Join-Path $okSettings "DirectInput.json") $okFixture
    $okOld = Run-Engine @("--profile", (Join-Path $okDir "old.pr0file"), "openkneeboard", "import", "--text")
    Assert-Match $okOld.Output "Bindings Read: 5" $okOld.Output
    $okOldExport = Run-Engine @("--profile", (Join-Path $okDir "old.pr0file"), "openkneeboard", "export", "--text")
    Assert-True ($okOldExport.ExitCode -ne 0) "The old place must not be written."
    Assert-Match $okOldExport.Output "older OpenKneeboard version" $okOldExport.Output
    Assert-True ((Get-OkText (Join-Path $okSettings "DirectInput.json")) -ceq $okFixture) "The old file must stay."
    # A file the user names is read and written wherever it lies.
    $okCopy = Join-Path $okDir "copy\DirectInput.json"
    Set-OkText $okCopy $okFixture
    Run-Engine @("--profile", $okFollow, "openkneeboard", "export", $okCopy, "--text") | Out-Null
    Assert-True ((Get-OkBinds $okCopy $okThrottleKey) -eq "NEXT_PROFILE=2") "A file given by its path must be written."

    # ---- 6. next to the games
    $okMixed = Join-Path $okDir "mixed.pr0file"
    Run-Engine @("--profile", $okMixed, "relations", "add", "Gun", "--button", "--node", "AceCombat7:Flight_Gun", "--device", $okStick, "--input", "JOY_BTN10", "--text") | Out-Null
    Run-Engine @("--profile", $okMixed, "openkneeboard", "import", $okCopy, "--text") | Out-Null
    $okMixedList = Run-Engine @("--profile", $okMixed, "relations", "list", "--text")
    Assert-Match $okMixedList.Output "Gun \| type=button \| [^\r\n]*games=AceCombat7 \|" ("A game's relation must not get the program's action: " + $okMixedList.Output)
    Assert-Match $okMixedList.Output "Kneeboard next page \(OpenKneeboard\)" $okMixedList.Output
    $okSearch = Run-Engine @("relations", "search", "Kniebrett umblättern", "--game", "OpenKneeboard", "--text")
    Assert-Match $okSearch.Output "NEXT_PAGE" ("The search must find it by meaning: " + $okSearch.Output)
    # Other words for the actions, German ones included: the action itself comes first.
    foreach ($okWord in @(@("Kniebrett heller", "INCREASE_BRIGHTNESS"), @("dim kneeboard", "DECREASE_BRIGHTNESS"), @("vorherige Seite", "PREVIOUS_PAGE"), @("Kniebrett ausblenden", "HIDE"), @("VR zentrieren", "RECENTER_VR"), @("Farbton aus", "DISABLE_TINT"))) {
        $okFirst = Run-Engine @("relations", "search", $okWord[0], "--game", "OpenKneeboard")
        Assert-True (@(($okFirst.Output | ConvertFrom-Json).Results)[0].Id -eq $okWord[1]) ("The search for '" + $okWord[0] + "' must lead with " + $okWord[1] + ": " + $okFirst.Output)
    }
    $okSuggest = Run-Engine @("--profile", $okMixed, "relations", "suggest", "Kneeboard next page (OpenKneeboard)", "--min", "low", "--text")
    Assert-Match $okSuggest.Output "Suggestions: 0" ("No game action is suggested for the program's button: " + $okSuggest.Output)

    # ---- 7. its buttons are reserved (docs/reserved-inputs.md)
    $env:JOYPRO_DATA_DIR = Join-Path $okDir "data-reserved"
    $okStore = Join-Path $env:JOYPRO_DATA_DIR "reserved-inputs.json"
    # At once from the open profile: the check names the game relation on the same button, not OpenKneeboard's own.
    $okCheck = Run-Engine @("--profile", $okMixed, "--load-corrections", "false", "--text", "profile", "validate", "--fail-on-warnings", "false")
    Assert-Match $okCheck.Output "Button 10 on VJ Stick is reserved for OpenKneeboard, but Gun uses it(\r|\n|$)" ("validate must warn about a game on OpenKneeboard's button: " + $okCheck.Output)
    Assert-True (-not (Test-Path $okStore)) "Looking at a profile must not write the list."
    # A relation that does both on purpose is no warning.
    $okBoth = Join-Path $okDir "both.pr0file"
    Run-Engine @("--profile", $okBoth, "relations", "add", "Page", "--button", "--node", "AceCombat7:Flight_Radar", "--node", "OpenKneeboard:NEXT_PAGE", "--device", $okStick, "--input", "JOY_BTN10", "--text") | Out-Null
    $okBothCheck = Run-Engine @("--profile", $okBoth, "--load-corrections", "false", "--text", "profile", "validate", "--fail-on-warnings", "false")
    Assert-NotMatch $okBothCheck.Output "is reserved for" ("One relation for the game and OpenKneeboard is on purpose: " + $okBothCheck.Output)
    # After an import they count in every profile; a moved button is free again after the export; other entries stay.
    Remove-Item (Join-Path $okSettings "DirectInput.json") -Force -ErrorAction SilentlyContinue
    Set-OkProfiles $okDefault "true"
    Set-OkText $okFile $okFixture
    $okKeep = Join-Path $okDir "keep.pr0file"
    Run-Engine @("devices", "reserve", "set", $okThrottle, "30", "--program", "VoiceAttack", "--text") | Out-Null
    Run-Engine @("--profile", $okKeep, "openkneeboard", "import", "--text") | Out-Null
    $okReserved = @((Get-OkText $okStore | ConvertFrom-Json).Reserved | Where-Object { $_.Device -eq $okStick -and $_.Program -eq "OpenKneeboard" } | ForEach-Object { $_.Input })
    Assert-True ($okReserved -contains "JOY_BTN10" -and $okReserved -contains "JOY_BTN_POV1_R" -and $okReserved -notcontains "JOY_BTN5") ("The import must reserve its buttons, not the modifier of a combination: " + ($okReserved -join ", "))
    $okOther = Join-Path $okDir "other.pr0file"
    Run-Engine @("--profile", $okOther, "relations", "add", "Gun", "--button", "--node", "AceCombat7:Flight_Gun", "--device", $okStick, "--input", "JOY_BTN10", "--text") | Out-Null
    $okOtherCheck = Run-Engine @("--profile", $okOther, "--load-corrections", "false", "--text", "profile", "validate", "--fail-on-warnings", "false")
    Assert-Match $okOtherCheck.Output "is reserved for OpenKneeboard, but Gun uses it" ("Another profile must know the button too: " + $okOtherCheck.Output)
    Run-Engine @("--profile", $okKeep, "binds", "set", "Kneeboard next page (OpenKneeboard)", "--device", $okStick, "--input", "JOY_BTN20", "--text") | Out-Null
    Run-Engine @("--profile", $okKeep, "openkneeboard", "export", "--text") | Out-Null
    $okAfter = @((Get-OkText $okStore | ConvertFrom-Json).Reserved)
    $okStickAfter = @($okAfter | Where-Object { $_.Device -eq $okStick } | ForEach-Object { $_.Input })
    Assert-True ($okStickAfter -contains "JOY_BTN20" -and $okStickAfter -notcontains "JOY_BTN10") ("The export must move the reservation: " + ($okStickAfter -join ", "))
    Assert-True (@($okAfter | Where-Object { $_.Program -eq "VoiceAttack" }).Count -eq 1) "Another program's button must stay on the list."
    # The user moves the page back to button 23 in OpenKneeboard itself, and gives button 20 to an action JoyPro does not know:
    # the import takes the hat off the list. Button 20 is still in use, 26 was entered by hand, 32 is on an ignored device.
    Assert-True ($okStickAfter -contains "JOY_BTN_POV1_R") "The hat must be on the list before the next import."
    Run-Engine @("devices", "reserve", "set", $okStick, "26", "--program", "OpenKneeboard", "--text") | Out-Null
    Set-OkText $okFile ((Get-OkText $okFile).Replace("281474976719656", "22") -replace '"NEXT_PAGE"([^\]]*\[\s*19\s*\])', '"FUTURE_PAGE"$1')
    Assert-Match (Get-OkBinds $okFile $okStickKey) "FUTURE_PAGE=19 .*PREVIOUS_PAGE=22" ("The test's own edit of the file failed: " + (Get-OkText $okFile))
    $okLater = Join-Path $okDir "later.pr0file"
    Run-Engine @("--profile", $okLater, "openkneeboard", "import", "--ignore-device", $okStick, "--text") | Out-Null
    $okKept = @((Get-OkText $okStore | ConvertFrom-Json).Reserved | Where-Object { $_.Device -eq $okStick } | ForEach-Object { $_.Input })
    Assert-True ($okKept -contains "JOY_BTN_POV1_R") ("An ignored device's entries must stay: " + ($okKept -join ", "))
    Run-Engine @("--profile", $okLater, "openkneeboard", "import", "--text") | Out-Null
    $okKept = @((Get-OkText $okStore | ConvertFrom-Json).Reserved)
    $okStickKept = @($okKept | Where-Object { $_.Device -eq $okStick } | ForEach-Object { $_.Input })
    Assert-True ($okStickKept -contains "JOY_BTN23" -and $okStickKept -notcontains "JOY_BTN_POV1_R") ("The import must drop the button the file no longer has: " + ($okStickKept -join ", "))
    Assert-True ($okStickKept -contains "JOY_BTN20") ("A button of a binding JoyPro cannot read must stay: " + ($okStickKept -join ", "))
    Assert-True ($okStickKept -contains "JOY_BTN26" -and @($okKept | Where-Object { $_.Program -eq "VoiceAttack" }).Count -eq 1) ("Entries made by hand must stay: " + ($okStickKept -join ", "))
    # A controller that is not connected keeps its entries.
    $okUnplugged = Join-Path $okDir "devices-without-stick.tsv"
    [System.IO.File]::WriteAllLines($okUnplugged, [string[]]@([System.IO.File]::ReadAllLines($env:JOYPRO_FAKE_DEVICES) | Where-Object { $_ -notlike "VJ Stick*" }))
    $okDevices = $env:JOYPRO_FAKE_DEVICES
    $env:JOYPRO_FAKE_DEVICES = $okUnplugged
    Set-OkText $okFile ((Get-OkText $okFile) -replace '\b22\b', '23')
    Run-Engine @("--profile", (Join-Path $okDir "unplugged.pr0file"), "openkneeboard", "import", "--text") | Out-Null
    $env:JOYPRO_FAKE_DEVICES = $okDevices
    Assert-True (@((Get-OkText $okStore | ConvertFrom-Json).Reserved | Where-Object { $_.Device -eq $okStick -and $_.Input -eq "JOY_BTN23" }).Count -eq 1) "A controller that is not connected must keep its entries."

    # ---- 8. next to every game
    $env:JOYPRO_DATA_DIR = Join-Path $okDir "data-next"
    function Get-OkAssigned([string]$Profile, [string[]]$More) {
        $run = Run-Engine (@("--profile", $Profile, "relations", "auto-assign", "--dry-run") + $More)
        Assert-True ($run.ExitCode -eq 0) ("auto-assign failed: " + $run.Output)
        $answer = $run.Output.Substring($run.Output.IndexOf('{')) | ConvertFrom-Json
        $map = @{}
        foreach ($item in $answer.Assignments) { $map[$item.Relation] = $item.Device + "|" + $item.Input + "|" + $item.Modifier }
        return $map
    }
    $okNext = Join-Path $okDir "next.pr0file"
    Run-Engine @("--profile", $okNext, "relations", "add", "Kneeboard page", "--button", "--node", "OpenKneeboard:NEXT_PAGE", "--text") | Out-Null
    $okAlone = (Get-OkAssigned $okNext @())["Kneeboard page"]
    Assert-True (-not [string]::IsNullOrEmpty($okAlone)) "An unbound OpenKneeboard relation must get a free button."
    $okSpot = $okAlone.Split('|')
    # The button it would take belongs to a game: plain, then only with a modifier.
    $okPlain = Join-Path $okDir "next-plain.pr0file"
    Copy-Item $okNext $okPlain
    Run-Engine @("--profile", $okPlain, "relations", "add", "Gun", "--button", "--node", "AceCombat7:Flight_Gun", "--device", $okSpot[0], "--input", $okSpot[1], "--text") | Out-Null
    $okMoved = (Get-OkAssigned $okPlain @())["Kneeboard page"]
    Assert-True (-not [string]::IsNullOrEmpty($okMoved) -and -not $okMoved.StartsWith($okSpot[0] + "|" + $okSpot[1] + "|")) ("OpenKneeboard must not get a button a game uses: " + $okMoved)
    $okShifted = Join-Path $okDir "next-shifted.pr0file"
    Copy-Item $okNext $okShifted
    Run-Engine @("--profile", $okShifted, "relations", "add", "Gun", "--button", "--node", "AceCombat7:Flight_Gun", "--text") | Out-Null
    $okModifier = @("JOY_BTN31", "JOY_BTN30") | Where-Object { $_ -ne $okSpot[1] } | Select-Object -First 1
    $okSet = Run-Engine @("--profile", $okShifted, "binds", "set", "Gun", "--device", $okSpot[0], "--input", $okSpot[1], "--modifier", ("Smoke shift" + [char]0xA7 + $okSpot[0] + [char]0xA7 + $okModifier + [char]0xA7 + "False"), "--text")
    Assert-True ($okSet.ExitCode -eq 0) $okSet.Output
    $okMoved = (Get-OkAssigned $okShifted @())["Kneeboard page"]
    Assert-True (-not [string]::IsNullOrEmpty($okMoved) -and -not $okMoved.StartsWith($okSpot[0] + "|" + $okSpot[1] + "|") -and -not $okMoved.StartsWith($okSpot[0] + "|" + $okModifier + "|")) ("OpenKneeboard hears a game's button with a modifier too: " + $okMoved)
    # Several of both in one run: no input twice.
    $okMany = Join-Path $okDir "next-many.pr0file"
    Copy-Item $okNext $okMany
    foreach ($okNode in @("OpenKneeboard:PREVIOUS_PAGE", "OpenKneeboard:NEXT_TAB", "AceCombat7:Flight_Gun", "AceCombat7:Flight_Radar", "AceCombat7:Flight_Missile")) {
        Run-Engine @("--profile", $okMany, "relations", "add", ("Many " + $okNode.Split(':')[1]), "--button", "--node", $okNode, "--text") | Out-Null
    }
    $okAll = Get-OkAssigned $okMany @()
    $okKneeboard = @($okAll.Keys | Where-Object { $_ -in @("Kneeboard page", "Many PREVIOUS_PAGE", "Many NEXT_TAB") })
    Assert-True ($okKneeboard.Count -eq 3 -and $okAll.Count -ge 5) ("Every relation must find a button: " + ($okAll.Keys -join ", "))
    foreach ($okName in $okKneeboard) {
        $okInput = $okAll[$okName].Substring(0, $okAll[$okName].LastIndexOf('|') + 1)
        Assert-True (@($okAll.Keys | Where-Object { $okAll[$_].StartsWith($okInput) }).Count -eq 1) ("Two relations of one run share OpenKneeboard's button " + $okInput)
        Assert-True ($okAll[$okName].EndsWith("|")) "OpenKneeboard's own button needs no modifier."
    }
    # Its button stays when the others are laid out again, also one that does something in a game too.
    $okStay = Join-Path $okDir "next-stay.pr0file"
    Run-Engine @("--profile", $okStay, "relations", "add", "Kneeboard page", "--button", "--node", "OpenKneeboard:NEXT_PAGE", "--device", $okThrottle, "--input", "JOY_BTN27", "--text") | Out-Null
    Run-Engine @("--profile", $okStay, "relations", "add", "Both", "--button", "--node", "AceCombat7:Flight_Radar", "--node", "OpenKneeboard:NEXT_TAB", "--device", $okThrottle, "--input", "JOY_BTN28", "--text") | Out-Null
    Run-Engine @("--profile", $okStay, "relations", "add", "Gun", "--button", "--node", "AceCombat7:Flight_Gun", "--device", $okThrottle, "--input", "JOY_BTN29", "--text") | Out-Null
    $okAgain = Get-OkAssigned $okStay @("--overwrite")
    Assert-True ($okAgain.ContainsKey("Gun")) "The game's relation must be laid out again."
    Assert-True (-not $okAgain.ContainsKey("Kneeboard page") -and -not $okAgain.ContainsKey("Both")) ("--overwrite must leave OpenKneeboard's buttons: " + ($okAgain.Keys -join ", "))
    # The setup's replace mode.
    $okPlan = Join-Path $okDir "plan.json"
    $okPlanned = Run-Engine @("--profile", $okStay, "setup", "plan", "--games", "AceCombat7", "--replace-existing", "--out", $okPlan)
    Assert-True ($okPlanned.ExitCode -eq 0) ("setup plan failed: " + $okPlanned.Output)
    $okRelations = @((Get-OkText $okPlan | ConvertFrom-Json).Relations)
    $okBothPlan = @($okRelations | Where-Object { $_.Name -eq "Both" })
    Assert-True ($okBothPlan.Count -eq 1 -and $okBothPlan[0].Kept -and $okBothPlan[0].Input -eq "JOY_BTN28") ("The setup must keep OpenKneeboard's button: " + ($okBothPlan | ConvertTo-Json -Compress -Depth 4))
    Assert-True (@($okRelations | Where-Object { $_.Name -eq "Gun" -and -not $_.Kept }).Count -eq 1) "The setup must lay out the game's own relation again."
    # A relation for a game and OpenKneeboard without a button gets one that no other game's function is on.
    $okUnbound = Join-Path $okDir "next-unbound.pr0file"
    Run-Engine @("--profile", $okUnbound, "relations", "add", "Both", "--button", "--node", "AceCombat7:Flight_Radar", "--node", "OpenKneeboard:NEXT_TAB", "--text") | Out-Null
    $okPlanned = Run-Engine @("--profile", $okUnbound, "setup", "plan", "--games", "AceCombat7,ProjectWingman,DCS", "--only-aircraft", "F-16C_50", "--modifiers", "2", "--out", $okPlan)
    Assert-True ($okPlanned.ExitCode -eq 0) ("setup plan failed: " + $okPlanned.Output)
    $okRelations = @((Get-OkText $okPlan | ConvertFrom-Json).Relations)
    $okBothPlan = @($okRelations | Where-Object { $_.Name -eq "Both" })[0]
    Assert-True (-not [string]::IsNullOrEmpty($okBothPlan.Input)) "The setup must find a button for the relation."
    $okShares = @($okRelations | Where-Object { $_.Device -eq $okBothPlan.Device -and $_.Input -eq $okBothPlan.Input } | ForEach-Object { $_.Name })
    Assert-True ($okShares.Count -eq 1) ("The setup must not share OpenKneeboard's button: " + ($okShares -join ", "))

    # ---- 9. the engine server, replacing a device, the statistics
    $okScript = Join-Path $okDir "searches.json"
    [System.IO.File]::WriteAllLines($okScript, [string[]]@(foreach ($okWord in @("dim kneeboard", "gear up", "vorherige Seite", "flaps down")) { ConvertTo-Json -Compress -InputObject ([string[]]@("--status", "false", "relations", "search", $okWord)) }))
    $okLogBefore = $env:JOYPRO_LOG_DIR
    $okLevelBefore = $env:JOYPRO_LOG_LEVEL
    $okScriptOut = $env:JOYPRO_SCRIPT_OUT
    try {
        $env:JOYPRO_LOG_DIR = Join-Path $okDir "logs"
        $env:JOYPRO_LOG_LEVEL = "debug"
        $env:JOYPRO_SCRIPT_OUT = Join-Path $okDir "searches"
        $okServed = Run-Engine @("serve", "--script", $okScript)
        Assert-True ($okServed.ExitCode -eq 0) $okServed.Output
    }
    finally {
        $env:JOYPRO_LOG_DIR = $okLogBefore
        $env:JOYPRO_LOG_LEVEL = $okLevelBefore
        $env:JOYPRO_SCRIPT_OUT = $okScriptOut
    }
    Assert-Match (Get-OkText (Join-Path $okDir "searches\0001.txt")) "DECREASE_BRIGHTNESS" "The search in the server must know OpenKneeboard's words."
    $okLooks = @(Get-ChildItem (Join-Path $okDir "logs") -Recurse -File | Get-Content | Where-Object { $_ -match "OpenKneeboard: (not )?installed" }).Count
    Assert-True ($okLooks -eq 1) ("Only the first search may look for the program (it reads the command lists), found " + $okLooks)

    $env:JOYPRO_DATA_DIR = Join-Path $okDir "data-replace"
    $okSwap = Join-Path $okDir "swap.pr0file"
    Run-Engine @("--profile", $okSwap, "relations", "add", "Kneeboard page", "--button", "--node", "OpenKneeboard:NEXT_PAGE", "--device", $okStick, "--input", "JOY_BTN3", "--text") | Out-Null
    foreach ($okEntry in @(@("3", "OpenKneeboard"), @("4", "VoiceAttack"))) { Run-Engine @("devices", "reserve", "set", $okStick, $okEntry[0], "--program", $okEntry[1], "--text") | Out-Null }
    $okReplaced = Run-Engine @("--profile", $okSwap, "devices", "replace", "--old", $okStick, "--new", $okThrottle, "--map", "JOY_BTN3=JOY_BTN7", "--map", "JOY_BTN4=JOY_BTN8", "--text")
    Assert-True ($okReplaced.ExitCode -eq 0) $okReplaced.Output
    Assert-Match $okReplaced.Output "Reserved for OpenKneeboard: Button 3 -> Button \d+ of the new device\. Export to OpenKneeboard, so that it uses the new button\." ("The profile has the bind: " + $okReplaced.Output)
    Assert-Match $okReplaced.Output "Reserved for VoiceAttack: .*Choose the new input in VoiceAttack too\." $okReplaced.Output

    Assert-True (@(Get-ChildItem $okDir -Recurse -Filter "exports.jsonl" | Get-Content | Where-Object { $_ -match "OpenKneeboard" }).Count -eq 0) "Exports to OpenKneeboard must not count in the statistics."
}
finally {
    $env:JOYPRO_FAKE_DEVICES = $okPrevious.Devices
    $env:JOYPRO_TEST_KNOWN_FOLDERS = $okPrevious.Known
    $env:JOYPRO_TEST_ASSUME_INSTALLED = $okPrevious.Assume
    $env:JOYPRO_TEST_IGNORE_RUNNING_GAMES = $okPrevious.Ignore
    $env:JOYPRO_DATA_DIR = $okPrevious.Data
    $env:JOYPRO_INSTALL_DETECTION = $okPrevious.Detection
    $env:JOYPRO_TEST_DRIVES = $okPrevious.Drives
}
