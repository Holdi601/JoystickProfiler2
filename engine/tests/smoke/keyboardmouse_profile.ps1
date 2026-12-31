# Keyboard and mouse in everything JoyPro does with a profile besides the games' files (docs/keyboard-and-mouse-tests.md,
# second table). One profile with a key, a key held with Shift, a key held with a stick button, a mouse button, the wheel
# and stick buttons, one of them held with a key. Arma 3 is the game (it takes keys, mouse buttons and the wheel).
# Dot-sourced by engine_smoke_test.ps1 (Run-Engine, Assert-*, $tempDir, $engineDir).
. (Join-Path $engineDir "tests\lib\keyboardmouse.ps1")
$kpRoot = Join-Path $tempDir "km-profile"
New-Item -ItemType Directory -Force -Path $kpRoot | Out-Null
$kpPrevious = @{ Data = $env:JOYPRO_DATA_DIR; Fake = $env:JOYPRO_FAKE_DEVICES; Detection = $env:JOYPRO_INSTALL_DETECTION; Layout = $env:JOYPRO_TEST_KEYBOARD_LAYOUT }
$env:JOYPRO_DATA_DIR = Join-Path $kpRoot "data"
$env:JOYPRO_FAKE_DEVICES = Join-Path $kmFixtures "xplane\devices.tsv"
$env:JOYPRO_INSTALL_DETECTION = "off"
$env:JOYPRO_TEST_KEYBOARD_LAYOUT = "us"
$kpStick = "Smoke Stick {11111111-2222-3333-4444-555555555555}"
$kpThrottle = "Smoke Throttle {66666666-7777-8888-9999-000000000000}"
$script:kmGame = @{ Id = "Arma3"; Cmd = "arma3"; Stick = $kpStick }

# The binds of a profile: "relation: device input + held".
function Get-KpBinds([string]$Profile) {
    $relations = @((Get-KmJson (Invoke-Km $Profile @("relations", "list"))).Relations)
    return @($relations | ForEach-Object { $name = $_.Name; foreach ($b in @(@($_.Bind) + @($_.Bind.ExtraBinds) | Where-Object { $_ })) {
        $name + ": " + $b.Joystick + " " + $b.JButton + $b.JAxis + (@($b.AllReformers | Where-Object { $_ } | ForEach-Object { $p = $_ -split $kmS; " + " + $p[1] + " " + $p[2] } | Sort-Object) -join "") } } | Sort-Object)
}
function Assert-KpSame([string[]]$Left, [string[]]$Right, [string]$Text) { Assert-Km (($Left -join "`n") -ceq ($Right -join "`n")) ($Text + "`n" + ($Left -join "`n") + "`n--- instead of`n" + ($Right -join "`n")) }
function Test-KpKeys([string[]]$Binds) { return @($Binds | Where-Object { $_ -match "^[^:]+: (Keyboard|Mouse) " }) }

$kpRows = @(
    @{ Name = "KP Key"; Id = "LandGear"; Device = "Keyboard"; Key = "F8" },
    @{ Name = "KP Shift"; Id = "FlapsUp"; Device = "Keyboard"; Key = "F8"; Held = @("LeftShift") },
    @{ Name = "KP Held"; Id = "FlapsDown"; Device = "Keyboard"; Key = "J"; HeldStick = "JOY_BTN12" },
    @{ Name = "KP Mouse"; Id = "Eject"; Device = "Mouse"; Key = "MOUSE_BTN4" },
    @{ Name = "KP Wheel"; Id = "ZoomIn"; Device = "Mouse"; Key = "MOUSE_WHEEL_UP" },
    @{ Name = "KP Stick"; Id = "AutoHover"; Device = $kpStick; Key = "JOY_BTN5" },
    @{ Name = "KP Stick Ctrl"; Id = "AutoHoverCancel"; Device = $kpStick; Key = "JOY_BTN6"; Held = @("LeftControl") }
)
$kpProfile = Join-Path $kpRoot "all.pr0file"
function New-KpProfile([string]$Name) { $path = Join-Path $kpRoot ($Name + ".pr0file"); New-KmProfile $kpRows $path; return $path }
try {
    New-KmProfile $kpRows $kpProfile
    $kpAll = @(Get-KpBinds $kpProfile)
    Assert-Km ($kpAll.Count -eq 7 -and @(Test-KpKeys $kpAll).Count -eq 5) ("the profile should have its 7 binds: " + ($kpAll -join "`n"))

    # ---- save and load, JSON and .rl files, merge
    $kpCopy = Join-Path $kpRoot "copy.pr0file"
    Invoke-Km $kpProfile @("profile", "save", $kpCopy) | Out-Null
    Assert-KpSame (Get-KpBinds $kpCopy) $kpAll "save and load must keep keys and mouse buttons."
    foreach ($kind in @("relations", "binds")) {
        $file = Join-Path $kpRoot ($kind + ".json")
        Invoke-Km $kpProfile @($kind, "export", $file) | Out-Null
        $target = New-KpProfile ("import-" + $kind)
        if ($kind -eq "binds") { Invoke-Km $target @("binds", "clear", "KP Key") | Out-Null }
        else { Invoke-Km $target @("relations", "mass", "delete", "--all") | Out-Null }
        Invoke-Km $target @($kind, "import", $file) | Out-Null
        Assert-KpSame (Get-KpBinds $target) $kpAll ($kind + " export and import must bring everything back.")
    }
    $kpLeft = Join-Path $kpRoot "left.pr0file"; $kpRight = Join-Path $kpRoot "right.pr0file"; $kpMerged = Join-Path $kpRoot "merged.pr0file"
    New-KmProfile @($kpRows | Select-Object -First 3) $kpLeft
    New-KmProfile @($kpRows | Select-Object -Skip 3) $kpRight
    Invoke-Km $kpMerged @("profile", "merge", $kpLeft, $kpRight, "--mode", "left", "--save", $kpMerged) | Out-Null
    Assert-KpSame (Get-KpBinds $kpMerged) $kpAll "profile merge must keep keys and mouse buttons."

    # ---- history: a changed key, undo, redo; unbind by the key
    $p = New-KpProfile "history"
    Invoke-Km $p @("binds", "set", "KP Key", "--device", "Mouse", "--input", "MOUSE_BTN5") | Out-Null
    $kpChanged = @(Get-KpBinds $p)
    Assert-Km ($kpChanged -contains "KP Key: Mouse MOUSE_BTN5") ("binds set should take a mouse button: " + ($kpChanged -join "`n"))
    Invoke-Km $p @("profile", "history", "undo") | Out-Null
    Assert-KpSame (Get-KpBinds $p) $kpAll "undo must bring the key back."
    Invoke-Km $p @("profile", "history", "redo") | Out-Null
    Assert-KpSame (Get-KpBinds $p) $kpChanged "redo must bring the mouse button back."
    Invoke-Km $p @("binds", "unbind", "Mouse::MOUSE_WHEEL_UP") | Out-Null
    Assert-Km (@(Get-KpBinds $p | Where-Object { $_ -match "MOUSE_WHEEL" }).Count -eq 0) "unbind should take a wheel step."

    # ---- conflicts: the same key twice is one, with another key held it is none; the same for the mouse
    $p = Join-Path $kpRoot "conflicts.pr0file"
    New-KmProfile ($kpRows + @(@{ Name = "KP Key Twice"; Id = "HeliBrakes"; Device = "Keyboard"; Key = "F8" }, @{ Name = "KP Mouse Twice"; Id = "NextCM"; Device = "Mouse"; Key = "MOUSE_BTN4" })) $p
    $output = Invoke-Km $p @("relations", "conflicts")
    foreach ($name in @("KP Key", "KP Key Twice", "KP Mouse", "KP Mouse Twice")) { Assert-Km ($output.Contains('"' + $name + '"')) ("the check must name '" + $name + "': " + $output) }
    foreach ($name in @("KP Shift", "KP Wheel", "KP Held")) { Assert-Km (-not $output.Contains('"' + $name + '"')) ("'" + $name + "' is no conflict: " + $output) }

    # ---- another device: only the stick's inputs move, also the one that is held with a key
    $p = New-KpProfile "replace"
    Invoke-Km $p @("devices", "replace", $kpStick, $kpThrottle, "--mode", "same") | Out-Null
    Assert-KpSame (Get-KpBinds $p) @($kpAll | ForEach-Object { $_.Replace($kpStick, $kpThrottle) } | Sort-Object) "devices replace must leave keys and mouse buttons and move a held stick button."

    # ---- the stick is removed or changes its name: the keys stay
    $p = New-KpProfile "exchange"
    Invoke-Km $p @("devices", "exchange", $kpStick, $kpThrottle, "--confirm", "true") | Out-Null
    Assert-KpSame (Test-KpKeys (Get-KpBinds $p)) (Test-KpKeys @($kpAll | ForEach-Object { $_.Replace($kpStick, $kpThrottle) } | Sort-Object)) "devices exchange must leave keys and mouse buttons."
    $p = New-KpProfile "remove"
    Invoke-Km $p @("devices", "remove", $kpStick, "--confirm", "true") | Out-Null
    Assert-KpSame (Get-KpBinds $p) @("KP Held: Keyboard J", "KP Key: Keyboard F8", "KP Mouse: Mouse MOUSE_BTN4", "KP Shift: Keyboard F8 + Keyboard LeftShift", "KP Wheel: Mouse MOUSE_WHEEL_UP") "devices remove must leave keys and mouse buttons."

    # ---- the lists find a bind by its key; the overlay's list names keys and mouse buttons with what is held
    foreach ($search in @(@("F8", "KP Key", "KP Shift"), @("MOUSE_WHEEL_UP", "KP Wheel"), @("Mouse", "KP Mouse", "KP Wheel"))) {
        $found = @([regex]::Matches((Invoke-Km $kpProfile @("binds", "list", $search[0], "--text")), "(?m)^(KP [^|]+) \|") | ForEach-Object { $_.Groups[1].Value })
        Assert-KpSame $found @($search | Select-Object -Skip 1) ("binds list " + $search[0])
    }
    $output = Invoke-Km $kpProfile @("overlay", "map", "--text")
    foreach ($line in @("Keyboard F8 + LeftShift: KP Shift", "Keyboard J + StickShift: KP Held", "Mouse MOUSE_BTN4: KP Mouse", "Mouse MOUSE_WHEEL_UP: KP Wheel")) { Assert-Km ($output.Contains($line)) ("the overlay's list must hold '" + $line + "': " + $output) }

    # ---- several inputs for one relation: a key and a mouse button next to the stick, all in the game's file
    $p = New-KpProfile "extra"
    Invoke-Km $p @("--multi-bind", "on", "binds", "extra", "add", "KP Stick", "--device", "Keyboard", "--input", "F9") | Out-Null
    Invoke-Km $p @("--multi-bind", "on", "binds", "extra", "add", "KP Stick", "--device", "Mouse", "--input", "MOUSE_BTN5") | Out-Null
    $kpExtra = @(Get-KpBinds $p | Where-Object { $_ -match "^KP Stick:" })
    Assert-KpSame $kpExtra @("KP Stick: Keyboard F9", "KP Stick: Mouse MOUSE_BTN5", ("KP Stick: " + $kpStick + " JOY_BTN5")) "a relation should take a key and a mouse button as more inputs."
    $kpGame = Join-Path $kpRoot "Smoke.Arma3Profile"
    $kpText = [System.IO.File]::ReadAllText((Join-Path $kmFixtures "arma3\Smoke.Arma3Profile")).Replace("keyFire[]=", ((@("LandGear", "FlapsUp", "FlapsDown", "Eject", "ZoomIn", "AutoHoverCancel") | ForEach-Object { "key" + $_ + "[]={};`n" }) -join "") + "keyFire[]=")
    [System.IO.File]::WriteAllText($kpGame, $kpText)
    $kpBytes = [Convert]::ToBase64String([System.IO.File]::ReadAllBytes($kpGame))
    $output = Invoke-Km $p @("--multi-bind", "on", "arma3", "export", $kpGame, "--include-keyboard", "--text")
    $kpUses = @(Get-KmSet (Get-KmUses $p $kpGame))
    foreach ($line in @("AutoHover <- F9", "AutoHover <- MOUSE_BTN5", "LandGear <- F8", "FlapsUp <- LeftShift+F8", "Eject <- MOUSE_BTN4", "ZoomIn <- MOUSE_WHEEL_UP")) { Assert-Km ($kpUses -contains $line) ("the export must write '" + $line + "': " + $output + "`n" + ($kpUses -join "`n")) }

    # ---- a new import: names and held keys as in the profile
    $kpBack = Join-Path $kpRoot "back.pr0file"
    Invoke-Km $kpBack @("arma3", "import", $kpGame, "--include-keyboard", "--replace", "--text") | Out-Null
    $kpBackBinds = @(Get-KpBinds $kpBack)
    foreach ($line in @("KP Key: Keyboard F8", "KP Shift: Keyboard F8 + Keyboard LeftShift", "KP Mouse: Mouse MOUSE_BTN4", "KP Wheel: Mouse MOUSE_WHEEL_UP")) { Assert-Km ($kpBackBinds -contains $line) ("the import must bring back '" + $line + "' with its name: " + ($kpBackBinds -join "`n")) }

    # ---- the watcher: a key and a mouse button changed in the game
    $kpInGame = [System.IO.File]::ReadAllText($kpGame).Replace("keyLandGear[]={66};", "keyLandGear[]={67};").Replace("keyEject[]={65539};", "keyEject[]={65540};")
    [System.IO.File]::WriteAllText($kpGame, $kpInGame)
    $kpDiff = Get-KmJson (Invoke-Km $p @("--multi-bind", "on", "sync", "diff", "--game", "Arma3", "--path", $kpGame))
    $kpChanges = ($kpDiff.Changes | ConvertTo-Json -Depth 6)
    Assert-Km ($kpChanges -match "F9" -and $kpChanges -match "MOUSE_BTN5" -and $kpChanges -match "LandGear" -and $kpChanges -match "Eject") ("the watcher must offer a key and a mouse button changed in the game: " + $kpChanges)

    # ---- backups: the state before the export comes back byte for byte (the import after it wrote only JoyPro's own note)
    Invoke-Km $p @("backups", "restore", "latest", "--game", "Arma3") | Out-Null
    Assert-Km ([Convert]::ToBase64String([System.IO.File]::ReadAllBytes($kpGame)) -eq $kpBytes) "undo export must bring back the game's keys byte for byte."

    # ---- Auto Assign and the virtual joystick: nothing goes onto the keyboard or the mouse, nothing of them moves
    $p = Join-Path $kpRoot "assign.pr0file"
    New-KmProfile ($kpRows + @(@{ Name = "KP Free One"; Id = "HeliBrakes"; Device = ""; Key = "" }, @{ Name = "KP Free Two"; Id = "NextCM"; Device = ""; Key = "" })) $p
    $kpKeys = @(Test-KpKeys (Get-KpBinds $p))
    foreach ($extra in @(@(), @("--overwrite"))) {
        $output = Invoke-Km $p (@("relations", "auto-assign") + $extra)
        Assert-KpSame (Test-KpKeys (Get-KpBinds $p)) $kpKeys ("Auto Assign " + ($extra -join " ") + " must neither move a key nor use one: " + $output)
    }
    # Expand to another game: the new relations go onto the controllers.
    $kpPlan = Join-Path $kpRoot "plan.json"
    Invoke-Km $p @("relations", "expand", "--target", "X4", "--llm", "off", "--out-plan", $kpPlan) | Out-Null
    Invoke-Km $p @("relations", "expand", "--apply", "--plan-file", $kpPlan) | Out-Null
    $kpExpanded = @(Get-KpBinds $p)
    Assert-Km ($kpExpanded.Count -gt $kpKeys.Count + 10) ("the expand should have bound something: " + ($kpExpanded -join "`n"))
    Assert-KpSame (Test-KpKeys $kpExpanded) $kpKeys "relations expand must neither move a key nor use one."

    Invoke-Km $kpProfile @("vjoy", "mode", "Arma3", "virtual") | Out-Null
    $output = Invoke-Km $kpProfile @("vjoy", "plan")
    Assert-Km ($output.Contains("JOY_BTN5") -and $output.Contains("JOY_BTN12")) ("the stick's buttons should have a place on the virtual joystick: " + $output)
    Assert-Km ($output -notmatch '"(PhysicalDevice|Device|Joystick)"\s*:\s*"(Keyboard|Mouse)"') ("the virtual joystick must not take keys or mouse buttons: " + $output)
    Write-Host "Keyboard and mouse in the profile: ok"
}
finally {
    $env:JOYPRO_DATA_DIR = $kpPrevious.Data
    $env:JOYPRO_FAKE_DEVICES = $kpPrevious.Fake
    $env:JOYPRO_INSTALL_DETECTION = $kpPrevious.Detection
    $env:JOYPRO_TEST_KEYBOARD_LAYOUT = $kpPrevious.Layout
}
