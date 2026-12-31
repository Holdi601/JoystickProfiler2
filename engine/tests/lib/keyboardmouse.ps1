# Keyboard and mouse for every game (docs/keyboard-and-mouse-tests.md): the same checks for each game the engine knows,
# from the table in Get-KmGames. Used by smoke\keyboardmouse_*.ps1 (Run-Engine, Assert-*, $tempDir, $engineDir).
# A game the engine lists without an entry here fails keyboardmouse_1.ps1.
#
# What Test-KmGame checks, with a copy of a fixture (all names in brackets are the columns of the page):
#   - every export mode writes a key, a key with Ctrl, a mouse button and a wheel step, and leaves every other key and
#     stick bind of the game's file [export keys, export mouse, modifiers, modes, foreign entries];
#   - the import of that file brings them back, only when keys are asked for [import keys, import mouse, round trip];
#   - without the switch the file stays byte for byte as it was [switch off], a profile without keys gives the same file
#     with and without the switch and no word about keys [joystick only];
#   - a key held with a stick button is written as such or named as left out, never written without the button;
#   - a key the game uses: kept without an answer, taken with "replace", put elsewhere with "move", never taken by "only
#     add" [own key];
#   - what a game cannot take is named, and nothing is written for it.
$kmUtf8 = New-Object System.Text.UTF8Encoding($false)
$kmS = [string][char]0xA7
$kmFixtures = Join-Path $engineDir "tests\fixtures"
$kmModes = @("add", "merge", "merge-overwrite", "clean")
$kmFreeKeys = @("J", "K", "N", "U", "I", "O", "P", "F7", "F8", "F9", "F10", "D8", "D9", "Home", "End", "Insert", "H", "Y")

function Assert-Km([bool]$Condition, [string]$Text) { Assert-True $Condition ("keyboard/mouse, " + $script:kmGame.Id + ": " + $Text) }

# Rows: Name, Id, Device, Key, Held (keys), HeldStick (a stick button), Aircraft.
function New-KmProfile([object[]]$Rows, [string]$Path) {
    $doc = @{ Relations = @{}; Binds = @{} }
    foreach ($row in $Rows) {
        $plane = if ($row.Plane) { $row.Plane } elseif ($script:kmGame.Plane) { $script:kmGame.Plane } else { $script:kmGame.Id }
        $held = @()
        foreach ($k in @($row.Held | Where-Object { $_ })) { $held += ($k + $kmS + "Keyboard" + $kmS + $k + $kmS + "False") }
        if ($row.HeldStick) { $held += ("StickShift" + $kmS + $script:kmGame.Stick + $kmS + $row.HeldStick + $kmS + "False") }
        $doc.Relations[$row.Name] = @{ NAME = $row.Name; ISAXIS = [bool]$row.Axis; Groups = @(); NODES = @(@{ ID = $row.Id; Game = $script:kmGame.Id; AIRCRAFT = @{ $plane = $true } }) }
        $doc.Binds[$row.Name] = @{ Joystick = $row.Device; JAxis = $(if ($row.Axis) { $row.Key } else { "" }); JButton = $(if ($row.Axis) { "" } else { $row.Key }); AllReformers = $held; Curvature = @(0.0); AdditionalImportInfo = ""; AliasJoystick = "" }
    }
    [System.IO.File]::WriteAllText($Path, ($doc | ConvertTo-Json -Depth 10), $kmUtf8)
}

function Invoke-Km([string]$Profile, [string[]]$Arguments, [switch]$AnyExit) {
    $run = Run-Engine (@("--profile", $Profile, "--load-corrections", "false", "--remap-missing-devices", "false") + $Arguments)
    if (-not $AnyExit) { Assert-Km ($run.ExitCode -eq 0) ("engine " + ($Arguments -join " ") + ": " + $run.Output) }
    return $run.Output
}
function Get-KmJson([string]$Text) { return $Text.Substring($Text.IndexOf("{")) | ConvertFrom-Json }

# A fresh copy of the game's files; the path the engine gets.
function Reset-Km {
    $target = Join-Path $script:kmRoot "target"
    if (Test-Path $target) { Remove-Item -Recurse -Force $target }
    # What JoyPro remembers of its own writes and imports belongs to the replaced files.
    foreach ($folder in @("Ownership", "Sync")) { if (Test-Path (Join-Path $env:JOYPRO_DATA_DIR $folder)) { Remove-Item -Recurse -Force (Join-Path $env:JOYPRO_DATA_DIR $folder) } }
    Copy-Item -Recurse -Path (Join-Path $script:kmRoot "original") -Destination $target
    return (Join-Path $target $script:kmGame.Config).TrimEnd("\")
}
# Every file of the copy with its content (Random: ids the game's format wants new each time).
function Get-KmBytes {
    $target = Join-Path $script:kmRoot "target"
    return @(Get-ChildItem -Path $target -Recurse -File | Where-Object { $_.Name -notmatch 'joypro|^jp\.actions|\.jp(\.jpbak)?$|\.xml\.jpbak$' } | Sort-Object FullName | ForEach-Object { $_.FullName.Substring($target.Length) + ":" + [Convert]::ToBase64String($(if ($script:kmGame.Random) { [System.Text.Encoding]::UTF8.GetBytes(([System.IO.File]::ReadAllText($_.FullName) -replace $script:kmGame.Random, "")) } else { [System.IO.File]::ReadAllBytes($_.FullName) })) }) -join "`n"
}
# The files that differ between two states.
function Get-KmChanged([string]$A, [string]$B) { return (@(Compare-Object @($A -split "`n") @($B -split "`n")) | ForEach-Object { ($_.InputObject -split ":")[0] } | Select-Object -Unique) -join ", " }
function Export-Km([string]$Profile, [string]$Path, [string]$Mode, [bool]$Keys, [string[]]$More = @()) {
    $switch = if ($Keys) { $script:kmGame.ExportOn } else { $script:kmGame.ExportOff }
    return Invoke-Km $Profile (@($script:kmGame.Cmd, "export", $Path, "--mode", $Mode, "--text") + @($switch | Where-Object { $_ }) + $More)
}
function Get-KmUses([string]$Profile, [string]$Path) {
    $doc = Get-KmJson (Invoke-Km $Profile (@("keys", "uses", "--game", $script:kmGame.Id, "--path", $Path) + @(if ($script:kmGame.Plane) { "--aircraft"; $script:kmGame.Plane })))
    return @($doc.Uses)
}
# "action <- LeftControl+K"; a side the game does not keep is written as the left one.
function Get-KmKey($Input_, $Held) { return (@(@($Held | Where-Object { $_ }) | ForEach-Object { $_ -replace '^Right(Control|Shift|Alt)$', 'Left$1' } | Sort-Object) + $Input_) -join "+" }
function Get-KmSet([object[]]$Uses) { return @($Uses | ForEach-Object { $_.Action + " <- " + (Get-KmKey $_.Input $_.Modifiers) } | Sort-Object -Unique) }
# The binds of the game's file as an import reads them.
function Import-Km([string]$Path, [bool]$Keys, [string]$Name) {
    $profile = Join-Path $script:kmRoot ($Name + ".pr0file")
    if (Test-Path $profile) { Remove-Item -Force $profile }
    $switch = if ($Keys) { $script:kmGame.ImportOn } else { $script:kmGame.ImportOff }
    $script:kmImportOutput = Invoke-Km $profile (@($script:kmGame.Cmd, "import", $Path, "--text") + @($switch | Where-Object { $_ })) -AnyExit:(-not $Keys -and $script:kmGame.ImportOffMayFail)
    $relations = @((Get-KmJson (Invoke-Km $profile @("relations", "list"))).Relations)
    $list = @()
    foreach ($relation in $relations) {
        foreach ($node in @($relation.Nodes)) {
            foreach ($bind in @(@($relation.Bind) + @($relation.Bind.ExtraBinds) | Where-Object { $_ })) {
                $held = @($bind.AllReformers | Where-Object { $_ } | ForEach-Object { $parts = $_ -split $kmS; if ($parts.Count -ge 3) { $parts[2] } else { $_ } })
                $list += [PSCustomObject]@{ Id = $node.Id; Device = $bind.Joystick; Input = $(if ($bind.JAxis) { $bind.JAxis } else { $bind.JButton }); Held = $held }
            }
        }
    }
    return $list
}
function Get-KmDx([string]$Key) {
    # The spelling of a profile (DCS's) as DirectInput's name.
    $map = @{ "LCtrl" = "LeftControl"; "RCtrl" = "RightControl"; "LShift" = "LeftShift"; "RShift" = "RightShift"; "LAlt" = "LeftAlt"; "RAlt" = "RightAlt" }
    if ($map.ContainsKey($Key)) { return $map[$Key] }
    if ($Key -match '^\d$') { return "D" + $Key }
    return $Key
}
function Get-KmImportSet([object[]]$Binds, [string]$Device) { return @($Binds | Where-Object { if ($Device) { $_.Device -eq $Device } else { $true } } | ForEach-Object { $_.Id + " <- " + $(if ($Device) { "" } else { $_.Device + " " }) + (Get-KmKey (Get-KmDx $_.Input) @($_.Held | ForEach-Object { Get-KmDx $_ })) } | Sort-Object -Unique) }

function Test-KmGame([hashtable]$Game) {
    # $kmOnly: set by hand to try single games.
    if ($kmOnly -and $kmOnly -notcontains $Game.Id) { return }
    $script:kmGame = $Game
    if (-not $Game.ContainsKey("ExportOn")) { $Game.ExportOn = @("--include-keyboard") }
    if (-not $Game.ContainsKey("ImportOn")) { $Game.ImportOn = @("--include-keyboard", "--replace") }
    if (-not $Game.ContainsKey("ImportOff")) { $Game.ImportOff = @("--replace") }
    $previous = @{}
    $names = @("JOYPRO_DATA_DIR", "JOYPRO_FAKE_DEVICES", "JOYPRO_INSTALL_DETECTION", "JOYPRO_TEST_KEYBOARD_LAYOUT") + @(if ($Game.Env) { $Game.Env.Keys })
    foreach ($name in $names) { $previous[$name] = [Environment]::GetEnvironmentVariable($name) }
    try {
        $script:kmRoot = Join-Path $tempDir ("km\" + $Game.Id)
        $original = Join-Path $script:kmRoot "original"
        New-Item -ItemType Directory -Force -Path $script:kmRoot | Out-Null
        if ($Game.Fixture) { Copy-Item -Recurse -Path (Join-Path $kmFixtures $Game.Fixture) -Destination $original } else { New-Item -ItemType Directory -Force -Path $original | Out-Null }
        $env:JOYPRO_DATA_DIR = Join-Path $script:kmRoot "data"
        # The game's list of functions, where this run has one of its own.
        foreach ($folder in @($Game.Id) + @($Game.Catalog | Where-Object { $_ })) {
            $catalog = Join-Path $previous["JOYPRO_DATA_DIR"] ("GameData\DB\" + $folder)
            if (Test-Path $catalog) {
                New-Item -ItemType Directory -Force -Path (Join-Path $env:JOYPRO_DATA_DIR "GameData\DB") | Out-Null
                Copy-Item -Recurse -Path $catalog -Destination (Join-Path $env:JOYPRO_DATA_DIR "GameData\DB")
            }
        }
        $env:JOYPRO_FAKE_DEVICES = if ([System.IO.Path]::IsPathRooted($Game.Devices)) { $Game.Devices } else { Join-Path $kmFixtures $Game.Devices }
        $env:JOYPRO_INSTALL_DETECTION = "off"
        $env:JOYPRO_TEST_KEYBOARD_LAYOUT = "us"
        if ($Game.Env) { foreach ($name in $Game.Env.Keys) { [Environment]::SetEnvironmentVariable($name, (& $Game.Env[$name])) } }
        if ($Game.Setup) { & $Game.Setup $original }
        # The entry says the same as the engine about the game's keys.
        $says = @((Get-KmJson (Run-Engine @("games", "support")).Output).Rows | Where-Object { $_.GameId -eq $Game.Id })[0]
        Assert-Km ($null -ne $says -and ($says.Cells.keyboard.Mark -eq [string][char]0x2713) -eq (-not $Game.Reason)) "'games support' and the entry (Reason) differ about writing keys."
        if ($Game.Reason) { Test-KmWithoutKeys } else { Test-KmWithKeys }
        Write-Host ("Keyboard and mouse: " + $Game.Id + " passed.")
    }
    finally {
        foreach ($name in $names) { [Environment]::SetEnvironmentVariable($name, $previous[$name]) }
    }
}

function Test-KmWithKeys {
    $game = $script:kmGame
    $empty = Join-Path $script:kmRoot "empty.pr0file"
    New-KmProfile @() $empty
    $path = Reset-Km
    $before = @(Get-KmUses $empty $path)
    $usedKeys = @($before | ForEach-Object { $_.Input } | Select-Object -Unique)
    $free = @($kmFreeKeys | Where-Object { $usedKeys -notcontains $_ })
    Assert-Km ($free.Count -ge 6) ("the fixture leaves too few free keys: " + ($usedKeys -join " "))
    $a, $b, $c, $d = $game.Actions
    $rows = @(@{ Name = "KM Key"; Id = $a; Device = "Keyboard"; Key = $free[0] })
    $wanted = @($a + " <- " + $free[0])
    $refused = @()
    $ctrl = @{ Name = "KM Ctrl"; Id = $b; Device = "Keyboard"; Key = $free[1]; Held = @($(if ($game.KeyModifier) { $game.KeyModifier } else { "LeftControl" })) }
    if ($game.NoKeyModifier) { $refused += $ctrl } else { $rows += $ctrl; $wanted += ($b + " <- " + (Get-KmKey $free[1] $ctrl.Held)) }
    $mouse = @{ Name = "KM Mouse"; Id = $c; Device = "Mouse"; Key = $(if ($game.MouseButton) { $game.MouseButton } else { "MOUSE_BTN4" }) }
    if ($game.NoMouse) { $refused += $mouse } else { $rows += $mouse; $wanted += ($c + " <- " + $mouse.Key) }
    $wheel = @{ Name = "KM Wheel"; Id = $d; Device = "Mouse"; Key = "MOUSE_WHEEL_UP" }
    if ($game.NoMouse -or $game.NoWheel) { $refused += $wheel } else { $rows += $wheel; $wanted += ($d + " <- MOUSE_WHEEL_UP") }
    $keys = Join-Path $script:kmRoot "keys.pr0file"
    New-KmProfile $rows $keys
    $ownActions = @($game.Actions)
    $keptUses = @(Get-KmSet @($before | Where-Object { $ownActions -notcontains $_.Action }))
    $sticks = @(Get-KmImportSet (Import-Km $path $true "before") "" | Where-Object { $line = $_; @($ownActions | Where-Object { $line.StartsWith($_ + " <- ") }).Count -eq 0 })
    $originalBytes = Get-KmBytes
    $foreign = @($game.Foreign)

    foreach ($mode in $kmModes) {
        $path = Reset-Km
        $output = Export-Km $keys $path $mode $true
        $after = @(Get-KmSet (Get-KmUses $empty $path))
        foreach ($line in $wanted) { Assert-Km ($after -contains $line) ($mode + " must write '" + $line + "': " + $output + "`n" + ($after -join "`n")) }
        foreach ($line in $keptUses) { Assert-Km ($after -contains $line) ($mode + " must keep the game's '" + $line + "': " + $output) }
        $text = Get-KmText
        foreach ($marker in $foreign) { Assert-Km ($text.Contains($marker)) ($mode + " must leave '" + $marker + "' alone.") }
        # The same export again changes nothing (before the import: imported keys follow the profile they went into).
        $once = Get-KmBytes
        Export-Km $keys $path $mode $true | Out-Null
        Assert-Km ((Get-KmBytes) -eq $once) ($mode + ": the second export must change nothing.")
        if ($mode -eq "merge") {
            $back = @(Import-Km $path $true "back")
            $all = @(Get-KmImportSet $back "")
            foreach ($line in $wanted) { $device = if ($line -match "MOUSE_") { "Mouse" } else { "Keyboard" }; Assert-Km ($all -contains ($line -replace " <- ", (" <- " + $device + " "))) ("the import must bring back '" + $line + "': " + ($all -join "`n")) }
            foreach ($line in $sticks) { Assert-Km ($all -contains $line) ("the export must keep '" + $line + "': " + ($all -join "`n")) }
            $off = @(Import-Km $path $false "back-off")
            Assert-Km (@($off | Where-Object { $_.Device -eq "Keyboard" -or $_.Device -eq "Mouse" }).Count -eq 0 -or $game.ImportsKeysAlways) ("an import without keys must bring none: " + ((Get-KmImportSet $off "") -join "`n"))
        }

        # Without the switch the game's files stay as they are.
        $path = Reset-Km
        $output = Export-Km $keys $path $mode $false
        Assert-Km ((Get-KmBytes) -eq $originalBytes) ($mode + " without the switch must not touch the files (" + (Get-KmChanged $originalBytes (Get-KmBytes)) + "): " + $output)
    }

    # A profile without keys: the same files with and without the switch, no key touched, no word about keys.
    $stick = Join-Path $script:kmRoot "stick.pr0file"
    New-KmProfile @(@{ Name = "KM Stick"; Id = $a; Device = $game.Stick; Key = $(if ($game.StickButton) { $game.StickButton } else { "JOY_BTN11" }) }) $stick
    foreach ($mode in @("merge-overwrite", "clean")) {
        $path = Reset-Km
        $output = Export-Km $stick $path $mode $false
        Assert-Km ($output -notmatch "(?i)keyboard|mouse" -or $game.KeyNote) ($mode + " of a stick profile must not speak of keys: " + $output)
        $offBytes = Get-KmBytes
        Assert-Km ($offBytes -ne $originalBytes -or $game.NoStickFile) ($mode + ": the stick bind must be written: " + $output)
        $path = Reset-Km
        Export-Km $stick $path $mode $true | Out-Null
        Assert-Km ((Get-KmBytes) -eq $offBytes) ($mode + " of a stick profile must be the same with and without the switch.")
        $after = @(Get-KmSet (Get-KmUses $empty $path))
        foreach ($line in $keptUses) { Assert-Km ($after -contains $line) ($mode + " of a stick profile must keep the game's '" + $line + "'.") }
        # The keys another profile exported before stay too (JoyPro's own mark must not cost the user their keys).
        $path = Reset-Km
        Export-Km $keys $path "merge" $true | Out-Null
        $output = Export-Km $stick $path $mode $true
        $after = @(Get-KmSet (Get-KmUses $empty $path))
        foreach ($line in @($wanted | Where-Object { -not $_.StartsWith($a + " <- ") })) { Assert-Km ($after -contains $line) ($mode + " of a stick profile must keep '" + $line + "' of another profile: " + $output) }
    }

    # A key held with a stick button: written with it, or named.
    $path = Reset-Km
    $held = Join-Path $script:kmRoot "held.pr0file"
    New-KmProfile @(@{ Name = "KM Held"; Id = $a; Device = "Keyboard"; Key = $free[2]; HeldStick = "JOY_BTN12" }) $held
    $output = Export-Km $held $path "merge" $true
    $after = @(Get-KmSet (Get-KmUses $empty $path))
    Assert-Km ($after -notcontains ($a + " <- " + $free[2])) ("a key held with a stick button must not be written without the button: " + $output)
    if ($game.StickModifier) {
        $all = @(Get-KmImportSet (Import-Km $path $true "held-back") "")
        Assert-Km ($all -contains ($a + " <- Keyboard " + (Get-KmKey $free[2] @("JOY_BTN12")))) ("a key held with a stick button must come back with it: " + $output + "`n" + ($all -join "`n"))
    }
    else { Assert-Km ($output -match "KM Held|" + [regex]::Escape($a)) ("a key held with a stick button must be named: " + $output) }

    # What the game cannot take is named and nothing else is written.
    foreach ($row in $refused) {
        $no = Join-Path $script:kmRoot "refused.pr0file"
        New-KmProfile @($row) $no
        # (What an export of an empty profile writes: a game's file may be written new as a whole.)
        $path = Reset-Km
        Invoke-Km $empty (@($game.Cmd, "export", $path, "--mode", "merge", "--text") + @($game.ExportOn | Where-Object { $_ })) -AnyExit | Out-Null
        $nothing = Get-KmBytes
        $path = Reset-Km
        $output = Export-Km $no $path "merge" $true
        Assert-Km ((Get-KmBytes) -eq $nothing) ("'" + $row.Name + "' cannot be written and must change nothing: " + $output)
        Assert-Km ($output -match ([regex]::Escape($row.Name) + "|" + [regex]::Escape($row.Id))) ("'" + $row.Name + "' cannot be written and must be named: " + $output)
    }

    if (-not $game.NoOwnKeyTest) { Test-KmOwnKey $before $free }
}

# A key the game uses for something else.
function Test-KmOwnKey([object[]]$Before, [string[]]$Free) {
    $game = $script:kmGame
    $own = Join-Path $script:kmRoot "own.pr0file"
    $path = Reset-Km
    $conflict = $null
    $candidates = @($Before | Where-Object { $_.Device -eq "Keyboard" -and $game.Actions -notcontains $_.Action -and -not ($game.NoKeyModifier -and @($_.Modifiers).Count) } | Select-Object -First 25)
    foreach ($action in @($game.Actions)) {
        $rows = @(); $i = 0
        foreach ($use in $candidates) { $i++; $rows += @{ Name = "KM Own $i"; Id = $action; Device = "Keyboard"; Key = $use.Input; Held = @($use.Modifiers) } }
        if ($rows.Count -eq 0) { break }
        New-KmProfile $rows $own
        # (One use only, so that one answer decides.)
        $conflict = @(@((Get-KmJson (Invoke-Km $own @("keys", "check", "--game", $game.Id, "--path", $path))).Conflicts) | Group-Object Relation | Where-Object { $_.Count -eq 1 } | ForEach-Object { $_.Group } | Where-Object { $_.CanReplace -and $_.CanMove })[0]
        if ($conflict) { break }
    }
    Assert-Km ($null -ne $conflict) ("no key of the game meets an action of the table (Actions): " + ($candidates | ConvertTo-Json -Compress) + (Invoke-Km $own @("keys", "check", "--game", $game.Id, "--path", $path)))
    $name = $conflict.Relation
    New-KmProfile @($rows | Where-Object { $_.Name -eq $name }) $own
    $mine = $conflict.ActionId + " <- " + (Get-KmKey $conflict.Input $conflict.Modifiers)
    $theirs = $conflict.GameActionId + " <- " + (Get-KmKey $conflict.Input $conflict.Modifiers)
    $empty = Join-Path $script:kmRoot "empty.pr0file"
    $check = @("--game", $game.Id, "--path", $path)
    if ($game.Unanswered -ne "replace") {
        foreach ($mode in $kmModes) {
            $path = Reset-Km
            $output = Export-Km $own $path $mode $true
            $after = @(Get-KmSet (Get-KmUses $empty $path))
            Assert-Km ($after -contains $theirs -and $after -notcontains $mine) ($mode + " without an answer: the game keeps '" + $theirs + "': " + $output)
            Assert-Km ($output.Contains($name)) ($mode + " must name the bind it left out: " + $output)
        }
    }
    Invoke-Km $own (@("keys", "choose", "--key", $conflict.Key, "--choice", "replace", "--text") + $check) | Out-Null
    foreach ($mode in $kmModes) {
        $path = Reset-Km
        $output = Export-Km $own $path $mode $true
        $after = @(Get-KmSet (Get-KmUses $empty $path))
        if ($mode -eq "add") { Assert-Km ($after -contains $theirs -and $after -notcontains $mine) ("'only add' never takes a key: " + $output) }
        else { Assert-Km ($after -contains $mine -and $after -notcontains $theirs) ($mode + ", replace: the profile gets '" + $mine + "': " + $output + "`n" + ($after -join "`n")) }
    }
    $to = if ($game.MoveTo) { $game.MoveTo } else { $Free[3] }
    Invoke-Km $own (@("keys", "choose", "--key", $conflict.Key, "--choice", "move", "--to", $to, "--text") + @("--game", $game.Id, "--path", (Reset-Km))) | Out-Null
    $path = Reset-Km
    $output = Export-Km $own $path "merge" $true
    $after = @(Get-KmSet (Get-KmUses $empty $path))
    Assert-Km ($after -contains $mine -and $after -notcontains $theirs -and $after -contains ($conflict.GameActionId + " <- " + $to)) ("move: '" + $conflict.GameActionId + "' goes to " + $to + ", the profile gets its key: " + $output + "`n" + ($after -join "`n"))
    Invoke-Km $own (@("keys", "choose", "--key", $conflict.Key, "--choice", "keep", "--text") + @("--game", $game.Id, "--path", (Reset-Km))) | Out-Null
    $path = Reset-Km
    $output = Export-Km $own $path "merge-overwrite" $true
    $after = @(Get-KmSet (Get-KmUses $empty $path))
    Assert-Km ($after -contains $theirs -and $after -notcontains $mine) ("keep: the game keeps '" + $theirs + "': " + $output)
}

# All text files of the copy (for markers of entries JoyPro does not know).
function Get-KmText {
    $target = Join-Path $script:kmRoot "target"
    return (@(Get-ChildItem -Path $target -Recurse -File | ForEach-Object { [System.Text.Encoding]::GetEncoding(28591).GetString([System.IO.File]::ReadAllBytes($_.FullName)) }) -join "`n")
}

# A game without keys for actions: the export names the bind and leaves the files alone, the import brings no key.
function Test-KmWithoutKeys {
    $game = $script:kmGame
    if (-not $game.Fixture -and -not $game.Setup) { return }
    $keys = Join-Path $script:kmRoot "keys.pr0file"
    New-KmProfile @(@{ Name = "KM Key"; Id = $game.Actions[0]; Device = "Keyboard"; Key = "J" }, @{ Name = "KM Mouse"; Id = $game.Actions[0]; Device = "Mouse"; Key = "MOUSE_BTN4" }) $keys
    $path = Reset-Km
    $originalBytes = Get-KmBytes
    foreach ($keysOn in @($true, $false)) {
        foreach ($mode in $kmModes) {
            $path = Reset-Km
            $output = Export-Km $keys $path $mode $keysOn
            Assert-Km ((Get-KmBytes) -eq $originalBytes) ($mode + " must write no key: " + $output)
            if ($keysOn) { foreach ($name in @("KM Key", "KM Mouse")) { Assert-Km ($output.Contains($name) -or $output.Contains($game.Actions[0])) ($mode + " must name '" + $name + "', which it cannot write: " + $output) } }
        }
    }
    $back = @(Import-Km (Reset-Km) $true "back")
    Assert-Km (@($back | Where-Object { $_.Device -eq "Keyboard" -or $_.Device -eq "Mouse" }).Count -eq 0) "the import has no keys to bring."
    Assert-Km ((Get-KmBytes) -eq $originalBytes) "an import must not touch the game's files."
    # A stick next to the keys: the same files as without the keys, with and without the switch.
    if ($game.NoStickFile) { return }
    $axis = [bool]$game.StickAxis
    $stickRow = @{ Name = "KM Stick"; Id = $(if ($axis) { $game.StickAxis } else { $game.Actions[0] }); Device = $game.Stick; Key = $(if ($axis) { "JOY_X" } elseif ($game.StickButton) { $game.StickButton } else { "JOY_BTN5" }); Axis = $axis }
    $stick = Join-Path $script:kmRoot "stick.pr0file"
    New-KmProfile @($stickRow) $stick
    $both = Join-Path $script:kmRoot "both.pr0file"
    New-KmProfile @($stickRow, @{ Name = "KM Key"; Id = $game.Actions[1]; Device = "Keyboard"; Key = "J" }, @{ Name = "KM Mouse"; Id = $game.Actions[1]; Device = "Mouse"; Key = "MOUSE_BTN4" }) $both
    foreach ($mode in $kmModes) {
        $path = Reset-Km
        $output = Export-Km $stick $path $mode $false
        $wanted = Get-KmBytes
        Assert-Km ($mode -eq "add" -or $wanted -ne $originalBytes) ($mode + ": the stick bind must be written: " + $output)
        Assert-Km ($output -notmatch "(?i)keyboard|mouse" -or $game.KeyNote) ($mode + " of a stick profile must not speak of keys: " + $output)
        foreach ($profile in @($stick, $both)) {
            $path = Reset-Km
            $output = Export-Km $profile $path $mode $true
            Assert-Km ((Get-KmBytes) -eq $wanted) ($mode + ": keys must change nothing of what is written for the stick (" + (Get-KmChanged $wanted (Get-KmBytes)) + "): " + $output)
        }
    }
}
