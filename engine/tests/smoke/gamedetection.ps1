# Game detection for EVERY supported game (dot-sourced by engine_smoke_test.ps1; Run-Engine, Assert-*, $tempDir, $engineDir).
# Each scenario is a fixture of its own: fake drives (JOYPRO_TEST_DRIVES), fake Windows known folders
# (JOYPRO_TEST_KNOWN_FOLDERS: Saved Games, Documents, AppData; with them no registry key of this PC is read) and fake
# Windows apps list entries (JOYPRO_TEST_UNINSTALL_FILE). Nothing of the real PC is looked at.
#   steam      Steam itself on drive C without registry key (found by its libraryfolders.vdf), the game in a second
#              library on drive D (D:\Games\SteamLib) listed only in libraryfolders.vdf
#   standalone a launcher install anywhere, found by its Windows apps list entry
#   drive      installed by hand on drive D (D:\Games\<name>), no Steam, no registry entry at all
#   savedgames Saved Games moved to D:\Moved\Saved Games (DCS config, Fate of the Galaxy's portable Knossos)
#   onedrive   Documents redirected to <user>\OneDrive\Documents (the games that keep their binds in Documents)
# The table (game, scenario, detected yes/no/n.a., source, path) is written to $tempDir\game-detection.tsv and printed.
$gdRoot = Join-Path $tempDir "game-detection"
$gdUtf8 = New-Object System.Text.UTF8Encoding $false
$gdPrevious = @{
    Data = $env:JOYPRO_DATA_DIR; Drives = $env:JOYPRO_TEST_DRIVES; Uninstall = $env:JOYPRO_TEST_UNINSTALL_FILE
    Detection = $env:JOYPRO_INSTALL_DETECTION; Assume = $env:JOYPRO_TEST_ASSUME_INSTALLED; Known = $env:JOYPRO_TEST_KNOWN_FOLDERS
    SavedGames = $env:JOYPRO_TEST_KNOWN_FOLDER_SAVEDGAMES; Documents = $env:JOYPRO_TEST_KNOWN_FOLDER_DOCUMENTS
}

function Write-GdFile {
    param([string]$Path, [string]$Text = "fake")
    $folder = Split-Path -Parent $Path
    if (-not (Test-Path $folder)) { New-Item -ItemType Directory -Force -Path $folder | Out-Null }
    [System.IO.File]::WriteAllText($Path, $Text, $gdUtf8)
}

# A fresh fixture: drives C and D, the user's known folders, an empty apps list, its own data folder.
function New-GdScenario {
    param([string]$Name)
    $root = Join-Path $gdRoot $Name
    $s = [PSCustomObject]@{
        Name = $Name; Root = $root; C = (Join-Path $root "C"); D = (Join-Path $root "D"); User = (Join-Path $root "user")
        Uninstall = (Join-Path $root "uninstall.txt"); Data = (Join-Path $root "data")
    }
    foreach ($folder in @($s.C, $s.D, $s.User, $s.Data)) { New-Item -ItemType Directory -Force -Path $folder | Out-Null }
    Write-GdFile $s.Uninstall ""
    return $s
}

function Invoke-GdInstalls {
    param($Scenario, [string]$SavedGames = $null, [string]$Documents = $null)
    $env:JOYPRO_DATA_DIR = $Scenario.Data
    $env:JOYPRO_TEST_DRIVES = $Scenario.C + ";" + $Scenario.D
    $env:JOYPRO_TEST_KNOWN_FOLDERS = $Scenario.User
    $env:JOYPRO_TEST_UNINSTALL_FILE = $Scenario.Uninstall
    $env:JOYPRO_TEST_KNOWN_FOLDER_SAVEDGAMES = $SavedGames
    $env:JOYPRO_TEST_KNOWN_FOLDER_DOCUMENTS = $Documents
    $result = Run-Engine @("games", "installs")
    Assert-True ($result.ExitCode -eq 0) ("games installs failed in scenario " + $Scenario.Name + ": " + $result.Output)
    $games = @{}
    foreach ($game in @(($result.Output | ConvertFrom-Json).Games)) { $games[$game.GameId] = $game }
    return $games
}

$env:JOYPRO_INSTALL_DETECTION = $null
$env:JOYPRO_TEST_ASSUME_INSTALLED = $null
$gdRows = New-Object System.Collections.Generic.List[object]
$gdFailures = New-Object System.Collections.Generic.List[string]
function Add-GdRow {
    param([string]$Game, [string]$Scenario, [string]$Expected, $Install, [string]$Detected, [string]$Path)
    $ok = $Expected -eq "n.a." -or ($Detected -eq "yes")
    $gdRows.Add([PSCustomObject]@{ Game = $Game; Scenario = $Scenario; Detected = $(if ($Expected -eq "n.a.") { "n.a." } else { $Detected }); Source = $(if ($Install) { $Install.Source } else { "" }); Path = $Path })
    if (-not $ok) { $gdFailures.Add($Game + " / " + $Scenario + ": expected " + $Path + ", got " + ($Install | ConvertTo-Json -Depth 3 -Compress)) }
}

try {
    # The game list, markers and hand-install folder names come from the engine itself: a new game is covered at once.
    $gdList = New-GdScenario "list"
    $gdGames = Invoke-GdInstalls $gdList
    $gdSpecCount = @(Select-String -Path (Join-Path $engineDir "GameInstalls.cs") -Pattern 'new Spec \{ GameId = "').Count
    Assert-True ($gdGames.Count -eq $gdSpecCount -and $gdSpecCount -ge 30) ("games installs listed " + $gdGames.Count + " games, GameInstalls.cs has " + $gdSpecCount)
    $gdSteamIds = @{}
    foreach ($line in (Get-Content (Join-Path $engineDir "GameInstalls.cs"))) {
        $m = [regex]::Match($line, 'GameId = "(?<id>[^"]+)".*?SteamApps = new\[\] \{ (?<app>\d+)')
        if ($m.Success) { $gdSteamIds[$m.Groups["id"].Value] = $m.Groups["app"].Value }
    }
    Assert-True ($gdSteamIds.Count -ge 30) ("Steam app ids not read from GameInstalls.cs: " + $gdSteamIds.Count)

    # --- steam: Steam on C without registry key, the game in a library on D listed in libraryfolders.vdf -----------
    $gd = New-GdScenario "steam"
    $library = Join-Path $gd.D "Games\SteamLib"
    Write-GdFile (Join-Path $gd.C "Steam\steamapps\libraryfolders.vdf") ("`"libraryfolders`"`n{`n`t`"0`"`n`t{`n`t`t`"path`"`t`t`"" + ((Join-Path $gd.C "Steam") -replace '\\', '\\') + "`"`n`t}`n`t`"1`"`n`t{`n`t`t`"path`"`t`t`"" + ($library -replace '\\', '\\') + "`"`n`t}`n}`n")
    $gdExpected = @{}
    foreach ($id in $gdGames.Keys) {
        if (-not $gdSteamIds.ContainsKey($id)) { continue }
        $app = $gdSteamIds[$id]
        $installDir = "App" + $app
        Write-GdFile (Join-Path $library ("steamapps\appmanifest_" + $app + ".acf")) ("`"AppState`"`n{`n`t`"appid`"`t`t`"" + $app + "`"`n`t`"installdir`"`t`t`"" + $installDir + "`"`n}`n")
        $folder = Join-Path $library ("steamapps\common\" + $installDir)
        Write-GdFile (Join-Path $folder $gdGames[$id].Markers[0])
        $gdExpected[$id] = $folder
    }
    $found = Invoke-GdInstalls $gd
    foreach ($id in ($gdGames.Keys | Sort-Object)) {
        if (-not $gdExpected.ContainsKey($id)) { Add-GdRow $id "steam" "n.a." $null "" "(not on Steam)"; continue }
        $g = $found[$id]
        Add-GdRow $id "steam" "yes" $g $(if ($g.Installed -and $g.InstallPath -eq $gdExpected[$id]) { "yes" } else { "no" }) $gdExpected[$id]
    }

    # --- standalone: the launcher's Windows apps list entry points anywhere -----------------------------------------
    $gd = New-GdScenario "standalone"
    $entries = New-Object System.Text.StringBuilder
    $gdExpected = @{}
    foreach ($id in $gdGames.Keys) {
        if ($id -eq "FateOfTheGalaxy") { continue }
        # The two VTOL VR modes are one installed game with one apps list entry.
        if ($id -eq "VTOLVRNative") { $gdExpected[$id] = Join-Path $gd.D "Apps\VTOLVR"; continue }
        $folder = Join-Path $gd.D ("Apps\" + $id)
        Write-GdFile (Join-Path $folder $gdGames[$id].Markers[0])
        [void]$entries.Append("[Fake " + $id + "]`r`nDisplayName=" + $gdGames[$id].Name + "`r`nInstallLocation=" + $folder + "`r`n")
        $gdExpected[$id] = $folder
    }
    Write-GdFile $gd.Uninstall $entries.ToString()
    # Games that keep their binds in the installation: the config follows the detected installation.
    $gdConfigIn = @{ "IL2Game" = "data\input"; "FalconBMS" = "User\Config"; "VTOLVR" = "SaveData" }
    foreach ($id in $gdConfigIn.Keys) { New-Item -ItemType Directory -Force -Path (Join-Path $gdExpected[$id] $gdConfigIn[$id]) | Out-Null }
    $found = Invoke-GdInstalls $gd
    foreach ($id in $gdConfigIn.Keys) {
        $want = Join-Path $gdExpected[$id] $gdConfigIn[$id]
        $paths = @($found[$id].ConfigPaths)
        Add-GdRow $id "standalone-config" "yes" $found[$id] $(if (@($paths | Where-Object { $_ -eq $want -or $_ -like ($want + "\*") }).Count -ge 1) { "yes" } else { "no" }) $want
    }
    foreach ($id in ($gdGames.Keys | Sort-Object)) {
        if (-not $gdExpected.ContainsKey($id)) { Add-GdRow $id "standalone" "n.a." $null "" "(Knossos mod, no installer)"; continue }
        $g = $found[$id]
        Add-GdRow $id "standalone" "yes" $g $(if ($g.Installed -and $g.InstallPath -eq $gdExpected[$id]) { "yes" } else { "no" }) $gdExpected[$id]
    }

    # --- drive: installed by hand in D:\Games, no Steam, no registry entry ------------------------------------------
    $gd = New-GdScenario "drive"
    $gdExpected = @{}
    foreach ($id in $gdGames.Keys) {
        if ($id -eq "FateOfTheGalaxy") {
            Copy-Item -Recurse -Path (Join-Path $engineDir "tests\fixtures\fotg\kn_portable") -Destination (Join-Path $gd.D "Games\kn_portable")
            $gdExpected[$id] = Join-Path $gd.D "Games\kn_portable\Library\FotG_2\FotG_2-2.0.2"
            continue
        }
        $name = ([string]$gdGames[$id].FolderNames[0]).Replace("*", " 4.38")
        $folder = Join-Path $gd.D ("Games\" + $name)
        Write-GdFile (Join-Path $folder $gdGames[$id].Markers[0])
        $gdExpected[$id] = $folder
    }
    # Games sharing a folder name and marker (the two VTOL VR modes) find the same folder.
    $found = Invoke-GdInstalls $gd
    foreach ($id in ($gdGames.Keys | Sort-Object)) {
        $g = $found[$id]
        Add-GdRow $id "drive" "yes" $g $(if ($g.Installed -and $g.InstallPath -eq $gdExpected[$id]) { "yes" } else { "no" }) $gdExpected[$id]
    }

    # --- savedgames: Saved Games moved to another drive ---------------------------------------------------------------
    $gd = New-GdScenario "savedgames"
    $moved = Join-Path $gd.D "Moved\Saved Games"
    New-Item -ItemType Directory -Force -Path (Join-Path $moved "DCS\Config\Input") | Out-Null
    # The usual place under the user folder is not where Windows keeps Saved Games now: not read.
    New-Item -ItemType Directory -Force -Path (Join-Path $gd.User "UserProfile\Saved Games\DCS\Config\Input") | Out-Null
    Copy-Item -Recurse -Path (Join-Path $engineDir "tests\fixtures\fotg\kn_portable") -Destination (Join-Path $moved "FotG\kn_portable")
    $found = Invoke-GdInstalls $gd -SavedGames $moved
    $dcsConfig = @($found["DCS"].ConfigPaths)
    Add-GdRow "DCS" "savedgames" "yes" $found["DCS"] $(if ($dcsConfig.Count -ge 1 -and $dcsConfig[0] -eq (Join-Path $moved "DCS")) { "yes" } else { "no" }) (Join-Path $moved "DCS")
    $fotgFolder = Join-Path $moved "FotG\kn_portable\Library\FotG_2\FotG_2-2.0.2"
    Add-GdRow "FateOfTheGalaxy" "savedgames" "yes" $found["FateOfTheGalaxy"] $(if ($found["FateOfTheGalaxy"].Installed -and $found["FateOfTheGalaxy"].InstallPath -eq $fotgFolder) { "yes" } else { "no" }) $fotgFolder
    $kb = Run-Engine @("layout", "kneeboard", "--dry-run", "--include-easy")
    Assert-NotMatch $kb.Output ([regex]::Escape((Join-Path $gd.User "UserProfile\Saved Games"))) ("the kneeboard went to the old Saved Games place: " + $kb.Output)

    # --- onedrive: Documents redirected into OneDrive ------------------------------------------------------------------
    $gd = New-GdScenario "onedrive"
    $docs = Join-Path $gd.User "UserProfile\OneDrive\Documents"
    $docFiles = [ordered]@{
        "WarThunder" = "My Games\WarThunder\Saves\123456\production\machine.blk"
        "Arma3" = "Arma 3\Smoke.Arma3Profile"
        "Arma2" = "ArmA 2\Smoke.ArmA2Profile"
        "Arma2OA" = "ArmA 2\Smoke.ArmA2OAProfile"
        "ArmaReforger" = "My Games\ArmaReforger\profile\.save\settings\customInputConfigs\"
        "Battlefield6" = "Battlefield 6\settings\PROFSAVEbf6mp_profile"
        "Battlefield2042" = "Battlefield 2042\settings\PROFSAVEbf2042_profile"
        "X4" = "Egosoft\X4\1234\inputmap.xml"
        "IL2CoD" = "1C SoftClub\il-2 sturmovik cliffs of dover\confUser.ini"
        "IL2CoDBlitz" = "1C SoftClub\il-2 sturmovik cliffs of dover\confUser.ini"
    }
    $bfProfile = Get-Content -Raw (Join-Path $engineDir "tests\fixtures\battlefield\PROFSAVEbf6mp_profile")
    foreach ($id in $docFiles.Keys) {
        $path = Join-Path $docs $docFiles[$id]
        if ($path.EndsWith("\")) { New-Item -ItemType Directory -Force -Path $path | Out-Null }
        elseif ($id -like "Battlefield*") { Write-GdFile $path $bfProfile }
        else { Write-GdFile $path "fake" }
    }
    $found = Invoke-GdInstalls $gd -Documents $docs
    foreach ($id in ($gdGames.Keys | Sort-Object)) {
        if (-not $docFiles.Contains($id)) { Add-GdRow $id "onedrive" "n.a." $null "" "(binds not in Documents)"; continue }
        $paths = @($found[$id].ConfigPaths)
        $inside = @($paths | Where-Object { $_ -like ($docs + "\*") })
        Add-GdRow $id "onedrive" "yes" $found[$id] $(if ($inside.Count -ge 1) { "yes" } else { "no" }) (Join-Path $docs $docFiles[$id])
    }
}
finally {
    $env:JOYPRO_DATA_DIR = $gdPrevious.Data
    $env:JOYPRO_TEST_DRIVES = $gdPrevious.Drives
    $env:JOYPRO_TEST_UNINSTALL_FILE = $gdPrevious.Uninstall
    $env:JOYPRO_INSTALL_DETECTION = $gdPrevious.Detection
    $env:JOYPRO_TEST_ASSUME_INSTALLED = $gdPrevious.Assume
    $env:JOYPRO_TEST_KNOWN_FOLDERS = $gdPrevious.Known
    $env:JOYPRO_TEST_KNOWN_FOLDER_SAVEDGAMES = $gdPrevious.SavedGames
    $env:JOYPRO_TEST_KNOWN_FOLDER_DOCUMENTS = $gdPrevious.Documents
}

$gdTable = Join-Path $tempDir "game-detection.tsv"
$gdRows | ForEach-Object { $_.Game + "`t" + $_.Scenario + "`t" + $_.Detected + "`t" + $_.Source + "`t" + $_.Path } | Set-Content -Encoding UTF8 $gdTable
Write-Host ("Game detection: " + @($gdRows | Where-Object { $_.Detected -eq "yes" }).Count + " detected, " + $gdFailures.Count + " missed, " + @($gdRows | Where-Object { $_.Detected -eq "n.a." }).Count + " n.a. (" + $gdTable + ")")
Assert-True ($gdFailures.Count -eq 0) ("Games not detected:`n" + ($gdFailures -join "`n"))
