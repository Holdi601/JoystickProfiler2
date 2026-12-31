# Keyboard and mouse in every game, part 1 (engine\tests\lib\keyboardmouse.ps1; docs/keyboard-and-mouse-tests.md). Space
# games, FSX and Prepar3D. Dot-sourced by engine_smoke_test.ps1 (Run-Engine, Assert-*, $tempDir, $engineDir).
. (Join-Path $engineDir "tests\lib\keyboardmouse.ps1")

Test-KmGame @{
    Id = "X4"; Cmd = "x4"; Fixture = "x4"; Config = "1234\inputmap.xml"; Devices = "bms\devices.tsv"; Stick = "Smoke Stick {11111111-2222-3333-4444-555555555555}"
    Actions = @("INPUT_STATE_FIRE_PRIMARY_WEAPON", "INPUT_STATE_STEER_UP", "INPUT_STATE_STEER_DOWN", "INPUT_STATE_STEER_LEFT")
    NoMouse = $true
    Foreign = @('id="INPUT_ACTION_WIDGET_BACK"', 'id="INPUT_STATE_FP_INTERACTION_MENU"', '<!-- input ranges -->', 'id="INPUT_KM_UNKNOWN" source="INPUT_SOURCE_KEYBOARD" code="INPUT_KEYCODE_KM"')
    Setup = {
        param($dir)
        $file = Join-Path $dir "1234\inputmap.xml"
        [System.IO.File]::WriteAllText($file, [System.IO.File]::ReadAllText($file).Replace("  <!-- input states -->", "  <action id=`"INPUT_KM_UNKNOWN`" source=`"INPUT_SOURCE_KEYBOARD`" code=`"INPUT_KEYCODE_KM`"/>`n  <!-- input states -->"))
    }
}
Test-KmGame @{
    Id = "EliteDangerous"; Cmd = "elite"; Fixture = "elite"; Config = "Custom.4.2.binds"; Devices = "bms\devices.tsv"; Stick = "Smoke Stick {11111111-2222-3333-4444-555555555555}"
    Actions = @("YawLeftButton", "YawRightButton", "RollLeftButton", "RollRightButton")
    NoMouse = $true
    Foreign = @("<KeyboardLayout>en-GB</KeyboardLayout>", "<HumanoidJumpButton>", 'Device="25BB00D8"', '<KmUnknown Value="1" />')
    Setup = {
        param($dir)
        $file = Join-Path $dir "Custom.4.2.binds"
        $kmEliteRows = (@("YawLeftButton", "YawRightButton", "RollLeftButton", "RollRightButton") | ForEach-Object { "`t<$_>`r`n`t`t<Primary Device=`"{NoDevice}`" Key=`"`" />`r`n`t`t<Secondary Device=`"{NoDevice}`" Key=`"`" />`r`n`t</$_>`r`n" }) -join ""
        [System.IO.File]::WriteAllText($file, [System.IO.File]::ReadAllText($file).Replace("</Root>", $kmEliteRows + "`t<KmUnknown Value=`"1`" />`r`n</Root>"))
    }
}
foreach ($kmSim in @(@("FSX", "fsx"), @("FSXSE", "fsxse"), @("P3D4", "p3d4"), @("P3D5", "p3d5"), @("P3D6", "p3d6"))) {
    Test-KmGame @{
        Id = $kmSim[0]; Cmd = $kmSim[1]; Fixture = "fsx"; Config = "Microsoft\FSX\Controls\Standard.XML"; Devices = "fsx\devices.tsv"; Stick = "Smoke Stick {11111111-2222-3333-4444-555555555555}"
        Actions = @("ELEV_UP", "ELEV_DOWN", "AILERONS_LEFT", "AILERONS_RIGHT")
        NoMouse = $true
        Foreign = @("<Down>VIEW_RIGHT_UP</Down>", "<Key>SHIFT+Num_6+Num_5</Key>", "synthetic smoke fixture", "<AxNull>36</AxNull>")
    }
}

# Every game of the engine's list has an entry somewhere in these parts, and a row in the table of the docs; the engine's
# "keyboard" answer and the entry say the same.
$kmParts = (@(Get-ChildItem -Path (Join-Path $engineDir "tests\smoke") -Filter "*.ps1" | ForEach-Object { [System.IO.File]::ReadAllText($_.FullName) } | Where-Object { $_.Contains("Test-KmGame") }) -join "`n")
$kmDocsPath = Join-Path (Split-Path -Parent $engineDir) "docs\keyboard-and-mouse-tests.md"
$kmDocs = if (Test-Path $kmDocsPath) { [System.IO.File]::ReadAllText($kmDocsPath) } else { $null }
$kmSupport = Run-Engine @("games", "support")
$kmListed = @((Get-KmJson $kmSupport.Output).Rows | Where-Object { $_.InEngine })
Assert-True ($kmListed.Count -ge 36) ("games support should list the engine's games: " + $kmListed.Count)
foreach ($kmRow in $kmListed) {
    $kmEntry = [regex]::Match($kmParts, '(?s)(Id = |@\()"' + [regex]::Escape($kmRow.GameId) + '"[,;].*?(?=Test-KmGame|\z)')
    Assert-True $kmEntry.Success ("keyboard/mouse: '" + $kmRow.GameId + "' has no Test-KmGame entry (engine\tests\smoke\keyboardmouse_*.ps1): add one, with Reason when the game's keys cannot be written.")
    if ($kmDocs) { Assert-True ($kmDocs -match ("(?m)^\| [^|]*``" + [regex]::Escape($kmRow.GameId) + "``")) ("docs\keyboard-and-mouse-tests.md has no row for '" + $kmRow.GameId + "'.") }
}
Write-Host ("Keyboard and mouse: every one of the " + $kmListed.Count + " games has an entry.")
