# Kneeboard pages for games other than DCS (dot-sourced by engine_smoke_test.ps1; Run-Engine, Assert-*, $tempDir).
# Only DCS has a kneeboard folder of its own: --target dcs for another game is refused with a plain hint; --target
# folder writes the pages of any game into <folder>\<game>\... (OpenKneeboard's Folder tab, a VR kneeboard app).
$kgDir = Join-Path $tempDir "kneeboard-games"
New-Item -Path $kgDir -ItemType Directory -Force | Out-Null
$kgPrevious = $env:JOYPRO_DATA_DIR
$env:JOYPRO_DATA_DIR = Join-Path $kgDir "data"
try {
    $kgDevice = "KG Stick {7A7A7A7A-0000-1111-2222-555555555555}"
    $kgProfile = Join-Path $kgDir "games.pr0file"
    $kgNodes = [ordered]@{
        "IL2Game" = "IL2Game:rpc_all_engines_throttles:IL2Game"
        "StarCitizen" = "StarCitizen:spaceship_movement|v_pitch"
        "FalconBMS" = "FalconBMS:SimDMSUp"
        "EliteDangerous" = "EliteDangerous:PrimaryFire"
        "MSFS2024" = "MSFS2024:KEY_FLAPS_DECR"
    }
    $kgButton = 1
    foreach ($kgGame in $kgNodes.Keys) {
        $kgAdd = Run-Engine @("--profile", $kgProfile, "relations", "add", ("KG " + $kgGame), "--button", "--node", $kgNodes[$kgGame], "--device", $kgDevice, "--input", ("JOY_BTN" + $kgButton), "--text")
        Assert-True ($kgAdd.ExitCode -eq 0) ("kneeboard games fixture: relations add " + $kgGame + " failed: " + $kgAdd.Output)
        $kgButton++
    }
    $kgLayout = Join-Path $kgDir "stick.callouts.json"
    $kgSheet = Run-Engine @("layout", "callouts", "--model", "vkb-gunfighter-mcg-pro", "--device", $kgDevice, "--save", $kgLayout, "--text")
    Assert-True (Test-Path $kgLayout) ("kneeboard games fixture: the stick's sheet was not saved: " + $kgSheet.Output)
    $kgFolder = Join-Path $kgDir "OpenKneeboard"
    $kgWritten = New-Object System.Collections.Generic.List[string]
    foreach ($kgGame in $kgNodes.Keys) {
        $kgRefused = Run-Engine @("--profile", $kgProfile, "layout", "kneeboard", "--target", "dcs", "--game", $kgGame, "--device", $kgDevice, "--layout-map", ($kgDevice + "=" + $kgLayout), "--text")
        Assert-True ($kgRefused.ExitCode -ne 0) ("kneeboard games: --target dcs for " + $kgGame + " should be refused: " + $kgRefused.Output)
        Assert-Match $kgRefused.Output "use --target folder" ("kneeboard games: the refusal for " + $kgGame + " should name the folder target: " + $kgRefused.Output)
        $kgRun = Run-Engine @("--profile", $kgProfile, "layout", "kneeboard", "--target", "folder", "--folder", $kgFolder, "--game", $kgGame, "--device", $kgDevice, "--layout-map", ($kgDevice + "=" + $kgLayout), "--text")
        Assert-True ($kgRun.ExitCode -eq 0) ("kneeboard games: the folder pages of " + $kgGame + " failed: " + $kgRun.Output)
        $kgPngs = @(Get-ChildItem -Recurse -Path $kgFolder -Filter "JoyPro_*.png" -ErrorAction SilentlyContinue | Where-Object { $_.FullName -like ("*\" + $kgGame + "\*") })
        Assert-True ($kgPngs.Count -ge 1) ("kneeboard games: no page of " + $kgGame + " in " + $kgFolder + ": " + $kgRun.Output)
        $kgWritten.Add($kgGame + "=" + $kgPngs.Count)
    }
    Write-Host ("Kneeboard folder pages: " + ($kgWritten -join ", "))
}
finally {
    $env:JOYPRO_DATA_DIR = $kgPrevious
}
