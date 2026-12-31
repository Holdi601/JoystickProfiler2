# The buttons read from OpenKneeboard and VoiceAttack, and the virtual joystick beside them (engine EngineReservedImport,
# VoiceAttackFile, VJoy/VJoyReserved; docs/reserved-inputs.md). Dot-sourced by engine_smoke_test.ps1 (Run-Engine, Assert-*,
# $tempDir, $engineDir). Everything is synthetic: the known folders are stand-ins, the VoiceAttack database is built here,
# vJoy and HidHide are the files of JOYPRO_VJOY_FAKE.
#  1. OpenKneeboard: preview only, combinations, hats, an unknown device, --take, --take-all, reading again.
#  2. VoiceAttack: buttons count from 0 in the file, two buttons, press + release, a switched-off shortcut, which device a
#     joystick number is (its own settings, --joystick, remembered), left-out shortcuts.
#  3. damaged, cut off, foreign, huge and locked files: said plainly, nothing reserved.
#  4. JoyPro gives a new vJoy slot or function output no input another program uses.
#  5. an existing slot on such an input stays and is named, in the status and in the check.
#  6. a reserved physical input is not passed on until the user allows it (buttons, one hat direction).
#  7. HidHide as an allow list: the programs that lose the devices are named.
#  8. replacing a device by the virtual joystick keeps the reservations unless --reserved move.
$rmDir = Join-Path $tempDir "reserved-import"
$rmUser = Join-Path $rmDir "user"
$rmData = Join-Path $rmDir "data"
$rmFake = Join-Path $rmDir "fake"
$rmStore = Join-Path $rmData "reserved-inputs.json"
$rmProfile = Join-Path $rmDir "rm.pr0file"
$rmStick = "VJ Stick {11111111-2222-3333-4444-000000000001}"
$rmThrottle = "VJ Throttle {11111111-2222-3333-4444-000000000002}"
$rmVJoy = "vJoy Device {89D63500-B53F-11F1-8002-444553540000}"
$rmUtf8 = New-Object System.Text.UTF8Encoding($false)
$rmOkb = Join-Path $rmUser "LocalAppData\OpenKneeboard\Settings\Profiles\aaaaaaaa-0000-0000-0000-000000000001\DirectInput.json"
$rmVa = Join-Path $rmUser "RoamingAppData\VoiceAttack2\VoiceAttack.dat"
$rmVaConfig = Join-Path $rmUser "LocalAppData\VoiceAttack.com\VoiceAttack_Url_test\2.2.0.0\user.config"
$rmNames = @("JOYPRO_DATA_DIR", "JOYPRO_FAKE_DEVICES", "JOYPRO_TEST_KNOWN_FOLDERS", "JOYPRO_VJOY_FAKE", "JOYPRO_VJOY_DRY", "JOYPRO_INSTALL_DETECTION")
$rmPrevious = @{}
foreach ($rmName in $rmNames) { $rmPrevious[$rmName] = [Environment]::GetEnvironmentVariable($rmName) }

# A VoiceAttack database with these commands ("name;enabled;joystick;button;joystick2;button2;release"): a header page and
# data pages with one document whose member "Data" is the deflated profile.
if (-not ("RmVoiceAttack" -as [type])) {
    Add-Type -TypeDefinition @"
using System; using System.Collections.Generic; using System.IO; using System.IO.Compression; using System.Text;
public static class RmVoiceAttack {
    static byte[] Record(IList<byte[]> fields) {
        MemoryStream body = new MemoryStream(); int head = 8 + fields.Count * 4; List<int> offsets = new List<int>();
        foreach (byte[] f in fields) { offsets.Add(head + (int)body.Length); body.Write(f, 0, f.Length); }
        MemoryStream all = new MemoryStream(); BinaryWriter w = new BinaryWriter(all);
        w.Write(head + (int)body.Length); w.Write(fields.Count - 1); foreach (int o in offsets) w.Write(o); w.Write(body.ToArray()); return all.ToArray();
    }
    static byte[] Text(string s) { byte[] t = Encoding.UTF8.GetBytes(s); MemoryStream m = new MemoryStream(); BinaryWriter w = new BinaryWriter(m); w.Write(t.Length); w.Write(t); return m.ToArray(); }
    public static byte[] Profile(string name, string[] commands) {
        MemoryStream list = new MemoryStream(); BinaryWriter w = new BinaryWriter(list); w.Write(commands.Length);
        foreach (string c in commands) {
            string[] p = c.Split(';'); List<byte[]> f = new List<byte[]>();
            for (int i = 0; i < 40; i++) f.Add(new byte[4]);
            f[1] = Text(p[0]); f[24] = new byte[] { byte.Parse(p[1]) };
            for (int i = 0; i < 4; i++) f[25 + i] = BitConverter.GetBytes(int.Parse(p[2 + i]));
            f[29] = new byte[] { byte.Parse(p[6]) }; w.Write(Record(f));
        }
        return Record(new List<byte[]> { new byte[16], Text(name), list.ToArray(), new byte[4] });
    }
    public static byte[] Database(byte[] profile) {
        MemoryStream packed = new MemoryStream(); using (DeflateStream d = new DeflateStream(packed, CompressionMode.Compress, true)) d.Write(profile, 0, profile.Length);
        byte[] data = packed.ToArray(); MemoryStream doc = new MemoryStream(); BinaryWriter w = new BinaryWriter(doc);
        w.Write(4 + 1 + 5 + 5 + data.Length + 1); w.Write((byte)5); w.Write(Encoding.ASCII.GetBytes("Data\0")); w.Write(data.Length); w.Write((byte)0); w.Write(data); w.Write((byte)0);
        byte[] all = doc.ToArray(); const int block = 5000; int pages = (all.Length + block - 1) / block;
        byte[] file = new byte[(pages + 1) * 8192]; Encoding.ASCII.GetBytes("** This is a LiteDB file **").CopyTo(file, 32);
        for (int i = 0; i < pages; i++) {
            int at = (i + 1) * 8192, n = Math.Min(block, all.Length - i * block); file[at + 4] = 4; file[at + 30] = 0;
            BitConverter.GetBytes((ushort)(n + 6)).CopyTo(file, at + 8188); BitConverter.GetBytes((ushort)32).CopyTo(file, at + 8190);
            file[at + 32] = (byte)(i == 0 ? 0 : 1); BitConverter.GetBytes(i == pages - 1 ? 0xFFFFFFFF : (uint)(i + 2)).CopyTo(file, at + 33); Array.Copy(all, i * block, file, at + 38, n);
        }
        return file;
    }
}
"@
}

function Set-RmText([string]$Path, [string]$Text) {
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Path) | Out-Null
    [System.IO.File]::WriteAllText($Path, $Text, $rmUtf8)
}
function Set-RmVoiceAttack([string]$Path, [string[]]$Commands) {
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Path) | Out-Null
    [System.IO.File]::WriteAllBytes($Path, [RmVoiceAttack]::Database([RmVoiceAttack]::Profile("Test voices", $Commands)))
}
function Set-RmOkb([string[]]$Devices) {
    Set-RmText $rmOkb ('{ "Devices": { ' + ($Devices -join ", ") + ' } }')
}
function Get-RmOkbDevice([string]$Id, [string]$Name, [string]$Binds) {
    return '"{' + $Id + '}": { "ID": "{' + $Id + '}", "Name": "' + $Name + '", "Kind": "GameController", "ButtonBindings": [ ' + $Binds + ' ] }'
}
function Set-RmReserved([string[]]$Items) {
    # "device|input|program|forward"
    $rows = $Items | ForEach-Object { $p = $_ -split "\|"; '{"Device":"' + $p[0] + '","Input":"' + $p[1] + '","Program":"' + $p[2] + '","Forward":' + $(if ($p.Count -gt 3) { "true" } else { "false" }) + '}' }
    Set-RmText $rmStore ('{"Version":1,"Reserved":[' + ($rows -join ",") + ']}')
}
function Get-RmJson([string[]]$Arguments, [int]$Exit = 0) {
    $out = Join-Path $rmDir ("result-" + [Guid]::NewGuid().ToString("N") + ".json")
    $run = Run-Engine (@("--profile", $rmProfile, "--load-corrections", "false", "--remap-missing-devices", "false", "--out", $out) + $Arguments)
    Assert-True ($run.ExitCode -eq $Exit) ("engine " + ($Arguments -join " ") + " ended with " + $run.ExitCode + ": " + $run.Output)
    return ([System.IO.File]::ReadAllText($out) | ConvertFrom-Json)
}
function Get-RmHash([string]$Path) { return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }

try {
    New-Item -ItemType Directory -Force -Path $rmUser, $rmData, $rmFake | Out-Null
    $env:JOYPRO_DATA_DIR = $rmData
    $env:JOYPRO_FAKE_DEVICES = Join-Path $engineDir "tests\fixtures\vjoy\devices.tsv"
    $env:JOYPRO_TEST_KNOWN_FOLDERS = $rmUser
    $env:JOYPRO_VJOY_FAKE = $rmFake
    $env:JOYPRO_VJOY_DRY = "1"
    $env:JOYPRO_INSTALL_DETECTION = "off"
    Copy-Item (Join-Path $engineDir "tests\fixtures\vjoy\hidhide-gaming.json") (Join-Path $rmFake "hidhide-gaming.json")
    Set-RmText (Join-Path $rmFake "vjoy.txt") "installed=2.1.9.1`r`ndevice=1 axes=x,y,z,rx,ry,rz,sl0,sl1 buttons=32 povs=4 discrete=0`r`n"
    Set-RmText (Join-Path $rmFake "hidhide-state.txt") "--cloak-off`r`n--inv-on`r`n"

    # ---- 1. OpenKneeboard
    $rmNone = Get-RmJson @("devices", "reserve", "import", "openkneeboard") 1
    Assert-True ($rmNone.Error -match "no settings on this PC" -and -not $rmNone.Found) ("without OpenKneeboard: " + $rmNone.Error)
    $rmNoVa = Get-RmJson @("devices", "reserve", "import", "voiceattack") 1
    Assert-True ($rmNoVa.Error -match "not found on this PC") ("without VoiceAttack: " + $rmNoVa.Error)
    Set-RmText (Join-Path $rmUser "LocalAppData\OpenKneeboard\Settings\Profiles.json") '{ "ActiveProfile": "{aaaaaaaa-0000-0000-0000-000000000001}", "DefaultProfile": "{aaaaaaaa-0000-0000-0000-000000000001}", "Enabled": false, "Profiles": [ { "Guid": "{aaaaaaaa-0000-0000-0000-000000000001}", "Name": "Default" } ] }'
    Set-RmOkb @(
        (Get-RmOkbDevice "11111111-2222-3333-4444-000000000001" "VJ Stick" '{ "Action": "NEXT_PAGE", "Buttons": [ 9 ] }, { "Action": "NEXT_TAB", "Buttons": [ 4, 8 ] }, { "Action": "PREVIOUS_PAGE", "Buttons": [ 281474976719656 ] }'),
        (Get-RmOkbDevice "11111111-2222-3333-4444-000000000099" "Sold Box" '{ "Action": "NEXT_PAGE", "Buttons": [ 2 ] }'))
    $rmHash = Get-RmHash $rmOkb
    $rmRead = Get-RmJson @("devices", "reserve", "import", "openkneeboard")
    Assert-True (-not (Test-Path $rmStore)) "reading reserved something by itself."
    Assert-True (@($rmRead.Items).Count -eq 5) ("five buttons expected: " + ($rmRead.Items | ConvertTo-Json -Compress))
    Assert-True (((@($rmRead.Items) | Where-Object { $_.CanTake } | ForEach-Object { $_.Input }) -join ",") -eq "JOY_BTN5,JOY_BTN9,JOY_BTN10,JOY_BTN_POV1_R") ("the stick's buttons: " + ((@($rmRead.Items) | ForEach-Object { $_.Input }) -join ","))
    $rmCombo = @($rmRead.Items | Where-Object { $_.Input -eq "JOY_BTN5" })[0]
    Assert-Match $rmCombo.Action "together with Button 9" "a combination does not name its other button."
    $rmSold = @($rmRead.Items | Where-Object { $_.DeviceName -eq "Sold Box" })[0]
    Assert-True (-not $rmSold.CanTake -and $rmSold.Reason -match "not connected" -and $rmSold.Key -eq "") "a device JoyPro does not know must be listed, not takeable."
    Assert-True ((Run-Engine @("devices", "reserve", "import", "openkneeboard", "--take", "Nobody§JOY_BTN1")).ExitCode -ne 0) "an unknown button was taken."
    Assert-True (-not (Test-Path $rmStore)) "a refused --take reserved something."
    $rmTaken = Get-RmJson @("devices", "reserve", "import", "openkneeboard", "--take", $rmCombo.Key)
    Assert-True ($rmTaken.Changed -eq 1 -and @((Get-RmJson @("devices", "reserve")).Reserved).Count -eq 1) "--take did not take one."
    $rmAgain = @($rmTaken.Items | Where-Object { $_.Input -eq "JOY_BTN5" })[0]
    Assert-True (-not $rmAgain.CanTake -and $rmAgain.ReservedFor -eq "OpenKneeboard" -and $rmAgain.Reason -match "Already reserved for OpenKneeboard") "a reserved button is not marked."
    Get-RmJson @("devices", "reserve", "import", "openkneeboard", "--take-all") | Out-Null
    $rmList = @((Get-RmJson @("devices", "reserve")).Reserved)
    Assert-True ($rmList.Count -eq 4 -and @($rmList | Where-Object { $_.Program -eq "OpenKneeboard" -and $_.Action }).Count -eq 4) "--take-all did not take the rest with their actions."
    # A button given up in OpenKneeboard stays reserved until the user removes it.
    Set-RmOkb @(Get-RmOkbDevice "11111111-2222-3333-4444-000000000001" "VJ Stick" '{ "Action": "NEXT_PAGE", "Buttons": [ 9 ] }')
    Get-RmJson @("devices", "reserve", "import", "openkneeboard", "--take-all") | Out-Null
    Assert-True (@((Get-RmJson @("devices", "reserve")).Reserved).Count -eq 4) "reading again removed a reservation."

    # ---- 2. VoiceAttack
    Remove-Item $rmStore
    Set-RmVoiceAttack $rmVa @("Radio press;1;1;4;0;-1;0", "Radio release;1;1;4;0;-1;1", "Wingman attack;1;1;7;2;11;0", "Switched off;0;1;20;0;-1;0", "A hat;1;1;-1;0;-1;0", "No shortcut;0;0;-1;0;-1;0")
    $rmHashVa = Get-RmHash $rmVa
    $rmVaRead = Get-RmJson @("devices", "reserve", "import", "voiceattack")
    Assert-True (((@($rmVaRead.Items) | ForEach-Object { [string]$_.Joystick + ":" + $_.Input }) -join ",") -eq "1:JOY_BTN5,1:JOY_BTN8,2:JOY_BTN12") ("the buttons of VoiceAttack: " + ($rmVaRead.Items | ConvertTo-Json -Compress))
    Assert-True (@($rmVaRead.Items | Where-Object { $_.CanTake }).Count -eq 0 -and @($rmVaRead.Items)[0].Reason -match "Choose which of your devices") "an unknown joystick number must be asked for."
    Assert-True (@($rmVaRead.Items | Where-Object { $_.Input -eq "JOY_BTN5" })[0].Action -eq "Radio") ("press and release must be one action: " + @($rmVaRead.Items)[0].Action)
    Assert-Match @($rmVaRead.Items | Where-Object { $_.Input -eq "JOY_BTN8" })[0].Action "together with Joystick 2 Button 12" "two buttons of two joysticks."
    Assert-True ($rmVaRead.Skipped -eq 1 -and (@($rmVaRead.Warnings) -join " ") -match "1 shortcut was left out") ("the hat must be counted: " + (@($rmVaRead.Warnings) -join " "))
    $rmVaTaken = Get-RmJson @("devices", "reserve", "import", "voiceattack", "--joystick", ("1=" + $rmThrottle), "--take-all")
    Assert-True ($rmVaTaken.Changed -eq 2) "the buttons of the named joystick were not taken."
    $rmVaRemembered = Get-RmJson @("devices", "reserve", "import", "voiceattack")
    Assert-True (@($rmVaRemembered.Joysticks | Where-Object { $_.Number -eq 1 })[0].Device -eq $rmThrottle) "the chosen device of joystick 1 was forgotten."
    Assert-True ((Run-Engine @("devices", "reserve", "import", "voiceattack", "--joystick", "9=VJ Stick")).ExitCode -ne 0) "joystick 9 was accepted."
    # VoiceAttack's own settings name the device.
    Remove-Item $rmStore
    Set-RmText $rmVaConfig '<?xml version="1.0" encoding="utf-8"?><configuration><userSettings><VoiceAttack.Properties.Settings><setting name="Joystick1Id" serializeAs="String"><value>11111111-2222-3333-4444-000000000001</value></setting><setting name="Joystick1Name" serializeAs="String"><value>VJ Stick</value></setting><setting name="Joystick1Enabled" serializeAs="String"><value>True</value></setting><setting name="Joystick2Id" serializeAs="String"><value>11111111-2222-3333-4444-000000000077</value></setting><setting name="Joystick2Name" serializeAs="String"><value>Gone Pad</value></setting><setting name="Joystick2Enabled" serializeAs="String"><value>False</value></setting></VoiceAttack.Properties.Settings></userSettings></configuration>'
    $rmOwn = Get-RmJson @("devices", "reserve", "import", "voiceattack")
    Assert-True (@($rmOwn.Items | Where-Object { $_.CanTake -and $_.Device -eq $rmStick }).Count -eq 2) ("VoiceAttack's own device for joystick 1: " + ($rmOwn.Joysticks | ConvertTo-Json -Compress))
    $rmGone = @($rmOwn.Items | Where-Object { $_.Joystick -eq 2 })[0]
    Assert-True (-not $rmGone.CanTake -and $rmGone.DeviceName -eq "Gone Pad" -and (@($rmOwn.Warnings) -join " ") -match "Joystick 2 is switched off") "a device that is gone, switched off in VoiceAttack."
    # A picked file from elsewhere: this PC's numbers do not count for it.
    $rmCopy = Join-Path $rmDir "copy\VoiceAttack.dat"
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $rmCopy) | Out-Null
    Copy-Item $rmVa $rmCopy
    Assert-True (@((Get-RmJson @("devices", "reserve", "import", "voiceattack", "--file", $rmCopy)).Items | Where-Object { $_.CanTake }).Count -eq 0) "a picked file took this PC's joystick numbers."
    # Many commands over several pages.
    $rmMany = 0..1499 | ForEach-Object { "Command " + [Guid]::NewGuid().ToString("N") + ";1;1;" + ($_ % 100) + ";0;-1;0" }
    $rmBig = Join-Path $rmDir "many.dat"
    Set-RmVoiceAttack $rmBig $rmMany
    Assert-True ((Get-Item $rmBig).Length -gt 60000) "the big database is not big."
    $rmBigRead = Get-RmJson @("devices", "reserve", "import", "voiceattack", "--file", $rmBig)
    Assert-True (@($rmBigRead.Items).Count -eq 100 -and @($rmBigRead.Items | Where-Object { $_.Action.Length -gt 170 }).Count -eq 0) "1500 commands on 100 buttons."

    # ---- 3. files that cannot be read
    $rmGood = [System.IO.File]::ReadAllBytes($rmBig)
    $rmBadFiles = @{}
    $rmBadFiles["empty.dat"] = [byte[]]@()
    $rmBadFiles["text.dat"] = [System.Text.Encoding]::UTF8.GetBytes(("this is a letter " * 1000))
    $rmBadFiles["cut.dat"] = [byte[]]$rmGood[0..40000]
    $rmOther = [RmVoiceAttack]::Database([System.Text.Encoding]::UTF8.GetBytes(("no profile " * 300)))
    $rmBadFiles["layout.dat"] = $rmOther
    foreach ($rmBadName in $rmBadFiles.Keys) {
        $rmBad = Join-Path $rmDir $rmBadName
        [System.IO.File]::WriteAllBytes($rmBad, $rmBadFiles[$rmBadName])
        $rmBadRead = Get-RmJson @("devices", "reserve", "import", "voiceattack", "--file", $rmBad) 1
        Assert-True ($rmBadRead.Error -match "cannot read this file.*reserve the buttons by hand" -and @($rmBadRead.Items).Count -eq 0) ($rmBadName + " was not refused plainly: " + $rmBadRead.Error)
        $rmBadTake = Run-Engine @("devices", "reserve", "import", "voiceattack", "--file", $rmBad, "--take-all")
        Assert-True ($rmBadTake.ExitCode -ne 0) ($rmBadName + ": --take-all did not fail.")
        Assert-NotMatch $rmBadTake.Output "   at |Exception" ($rmBadName + " shows a stack trace: " + $rmBadTake.Output)
    }
    # Random damage never crashes and never hangs.
    $rmRandom = New-Object System.Random 2718
    foreach ($rmRound in 1..12) {
        $rmBytes = [byte[]]$rmGood.Clone()
        foreach ($rmHit in 1..40) { $rmBytes[$rmRandom.Next(8192, $rmBytes.Length)] = [byte]$rmRandom.Next(256) }
        $rmBad = Join-Path $rmDir "random.dat"
        [System.IO.File]::WriteAllBytes($rmBad, $rmBytes)
        $rmRun = Run-Engine @("devices", "reserve", "import", "voiceattack", "--file", $rmBad, "--text")
        Assert-NotMatch $rmRun.Output "   at |Unhandled|OutOfMemory|OverflowException|IndexOutOfRange" ("a damaged database (round " + $rmRound + ") crashed the reader: " + $rmRun.Output)
    }
    # Another program has the file open for itself.
    $rmLock = [System.IO.File]::Open($rmCopy, "Open", "ReadWrite", "None")
    try { $rmLocked = Get-RmJson @("devices", "reserve", "import", "voiceattack", "--file", $rmCopy) 1 } finally { $rmLock.Dispose() }
    Assert-Match $rmLocked.Error "cannot open this file" "a locked file."
    foreach ($rmText in @("{ `"Devices`": { `"{1111", "[1,2]", "")) {
        $rmBad = Join-Path $rmDir "bad.json"
        Set-RmText $rmBad $rmText
        $rmBadJson = Run-Engine @("devices", "reserve", "import", "openkneeboard", "--file", $rmBad, "--take-all")
        Assert-NotMatch $rmBadJson.Output "   at |Exception" ("a damaged DirectInput.json: " + $rmBadJson.Output)
    }
    Assert-True (-not (Test-Path $rmStore)) "a file that cannot be read reserved something."
    Assert-True ((Get-RmHash $rmVa) -eq $rmHashVa) "VoiceAttack's file was changed."

    # ---- 4. new slots and function outputs
    Remove-Item $rmVa
    # OpenKneeboard listens to the vJoy device's buttons 1 and 2 (not on the list), button 3 is on the list.
    Set-RmOkb @(Get-RmOkbDevice "89D63500-B53F-11F1-8002-444553540000" "vJoy Device" '{ "Action": "NEXT_PAGE", "Buttons": [ 0 ] }, { "Action": "PREVIOUS_PAGE", "Buttons": [ 1 ] }')
    Set-RmReserved @("$rmVJoy|JOY_BTN3|VoiceAttack")
    foreach ($rmBind in @(@("RM Fire", "JOY_BTN1", "d3015pnilunilcd2vd1vpnilvunil"), @("RM Gear", "JOY_BTN5", "d3001pnilunilcdnilvdnilvpnilvunil"), @("RM Trim", "JOY_BTN_POV1_U", "d3016pnilunilcd2vd1vpnilvunil"))) {
        $rmAdd = Run-Engine @("--profile", $rmProfile, "relations", "add", $rmBind[0], "--button", "--node", ("DCS:" + $rmBind[2] + ":F-16C_50"), "--device", $rmStick, "--input", $rmBind[1], "--text")
        Assert-True ($rmAdd.ExitCode -eq 0) ("relations add failed: " + $rmAdd.Output)
    }
    Run-Engine @("--profile", $rmProfile, "vjoy", "mode", "DCS", "virtual", "--text") | Out-Null
    $rmMap = Run-Engine @("--profile", $rmProfile, "vjoy", "map", "--text")
    Assert-True ($rmMap.ExitCode -eq 0) ("vjoy map failed: " + $rmMap.Output)
    $rmStatus = Get-RmJson @("vjoy", "status")
    $rmTargets = @($rmStatus.Mapping | ForEach-Object { $_.Target })
    Assert-True ($rmTargets.Count -ge 3) ("three slots expected: " + ($rmStatus.Mapping | ConvertTo-Json -Compress))
    foreach ($rmTaken in @("JOY_BTN1", "JOY_BTN2", "JOY_BTN3")) {
        Assert-True ($rmTargets -notcontains $rmTaken) ("a new slot took " + $rmTaken + ", which another program uses: " + ($rmTargets -join ","))
    }
    Assert-True (@($rmStatus.ReservedInputs.Notes).Count -eq 0 -and @($rmStatus.ReservedInputs.LeftOut).Count -eq 0) "nothing collides here, still something is noted."
    # An automatic function output: also a free one.
    $rmFunction = Run-Engine @("--profile", $rmProfile, "vjoy", "functions", "add", "--game", "DCS", "--type", "toggle", "--name", "Auto toggle", "--input", ("in=" + $rmStick + "|JOY_BTN9"), "--text")
    Assert-True ($rmFunction.ExitCode -eq 0) ("functions add failed: " + $rmFunction.Output)
    $rmOutputs = @(((Run-Engine @("--profile", $rmProfile, "vjoy", "functions", "list", "--game", "DCS")).Output | ConvertFrom-Json).Functions | ForEach-Object { $_.Outputs } | ForEach-Object { $_.Target })
    Assert-True ($rmOutputs.Count -ge 1) "the toggle has no output."
    foreach ($rmTaken in @("JOY_BTN1", "JOY_BTN2", "JOY_BTN3")) { Assert-True ($rmOutputs -notcontains $rmTaken) ("a function output took " + $rmTaken) }
    # None left: said, never a double use.
    $rmFull = Join-Path $rmDir "full.pr0file"
    Set-RmReserved @(1..128 | ForEach-Object { "$rmVJoy|JOY_BTN$_|VoiceAttack" })
    Run-Engine @("--profile", $rmFull, "relations", "add", "RM Fire", "--button", "--node", "DCS:d3015pnilunilcd2vd1vpnilvunil:F-16C_50", "--device", $rmStick, "--input", "JOY_BTN1", "--text") | Out-Null
    Run-Engine @("--profile", $rmFull, "vjoy", "settings", "--first-device", "1", "--last-device", "1", "--text") | Out-Null
    $rmNoRoom = Run-Engine @("--profile", $rmFull, "vjoy", "mode", "DCS", "virtual", "--text")
    Assert-True ($rmNoRoom.ExitCode -ne 0 -and $rmNoRoom.Output -match "No free vJoy button left .* Those other programs listen to are left free") ("no free vJoy button must be said: " + $rmNoRoom.Output)

    # ---- 5. a slot that is on such an input already
    $rmSlot = @($rmStatus.Mapping | Where-Object { $_.Input -eq "JOY_BTN1" })[0]
    $rmBefore = Get-RmHash $rmProfile
    Set-RmReserved @("$rmVJoy|$($rmSlot.Target)|VoiceAttack")
    $rmDouble = Get-RmJson @("vjoy", "status")
    Assert-True ((@($rmDouble.ReservedInputs.Notes) -join " ") -match "is used by VoiceAttack and by the virtual joystick \(.*Button 1") ("the double use must name both: " + (@($rmDouble.ReservedInputs.Notes) -join " "))
    Assert-True (@($rmDouble.Mapping | Where-Object { $_.Input -eq "JOY_BTN1" })[0].Target -eq $rmSlot.Target) "an existing slot was moved."
    $rmCheck = @((Get-RmJson @("relations", "conflicts")).ReservedInputs)
    Assert-True (@($rmCheck | Where-Object { (@($_.Virtual) -join " ") -match "the virtual joystick" -and $_.Program -eq "VoiceAttack" }).Count -eq 1) ("the check must list the double use: " + ($rmCheck | ConvertTo-Json -Compress -Depth 5))
    Run-Engine @("--profile", $rmProfile, "vjoy", "map", "--text") | Out-Null
    Assert-True (@((Get-RmJson @("vjoy", "status")).Mapping | Where-Object { $_.Input -eq "JOY_BTN1" })[0].Target -eq $rmSlot.Target) "vjoy map moved an existing slot by itself."

    # ---- 6. physical inputs
    Set-RmReserved @("$rmStick|JOY_BTN5|VoiceAttack", "$rmStick|JOY_BTN_POV1_D|OpenKneeboard")
    $rmTable = Join-Path $rmDir "forwarder.json"
    Run-Engine @("--profile", $rmProfile, "vjoy", "forwarder-config", "--out", $rmTable, "--text") | Out-Null
    $rmSlots = @(([System.IO.File]::ReadAllText($rmTable) | ConvertFrom-Json).slots)
    Assert-True (@($rmSlots | Where-Object { $_.kind -eq "button" -and $_.index -eq 4 }).Count -eq 0 -and @($rmSlots | Where-Object { $_.kind -eq "button" -and $_.index -eq 0 }).Count -eq 1) ("a reserved button is passed on: " + ($rmSlots | ConvertTo-Json -Compress -Depth 5))
    $rmHat = @($rmSlots | Where-Object { $_.kind -eq "hat" })
    Assert-True ($rmHat.Count -eq 1 -and $rmHat[0].skip -eq 16) ("only the hat's reserved direction is left out: " + ($rmHat | ConvertTo-Json -Compress -Depth 5))
    $rmLeft = @((Get-RmJson @("vjoy", "status")).ReservedInputs.LeftOut)
    Assert-True (@($rmLeft | Where-Object { $_.Input -eq "JOY_BTN5" -and $_.Program -eq "VoiceAttack" -and (@($_.Users) -join " ") -match "RM Gear" }).Count -eq 1) ("the status must say what is left out: " + ($rmLeft | ConvertTo-Json -Compress -Depth 5))
    # Allowed for that one input: name and action stay.
    Assert-True ((Run-Engine @("devices", "reserve", "set", $rmStick, "JOY_BTN5", "--forward", "on")).ExitCode -eq 0) "--forward on failed."
    $rmAllowed = @((Get-RmJson @("devices", "reserve")).Reserved | Where-Object { $_.Input -eq "JOY_BTN5" })[0]
    Assert-True ($rmAllowed.Program -eq "VoiceAttack" -and $rmAllowed.Forward) ("--forward changed the program: " + ($rmAllowed | ConvertTo-Json -Compress))
    Run-Engine @("--profile", $rmProfile, "vjoy", "forwarder-config", "--out", $rmTable, "--text") | Out-Null
    Assert-True (@(([System.IO.File]::ReadAllText($rmTable) | ConvertFrom-Json).slots | Where-Object { $_.kind -eq "button" -and $_.index -eq 4 }).Count -eq 1) "an allowed button is not passed on."
    Assert-True (@((Get-RmJson @("vjoy", "status")).ReservedInputs.LeftOut | Where-Object { $_.Input -eq "JOY_BTN5" }).Count -eq 0) "an allowed button is still noted."

    # One relation for the game and for OpenKneeboard on one button: both on purpose, so it is passed on.
    $rmBoth = Run-Engine @("--profile", $rmProfile, "relations", "add", "RM Kneeboard", "--button", "--node", "DCS:d3033pnilunilcd2vd1vpnilvunil:F-16C_50", "--node", "OpenKneeboard:NEXT_PAGE", "--device", $rmStick, "--input", "JOY_BTN7", "--text")
    Assert-True ($rmBoth.ExitCode -eq 0) ("relations add for two programs failed: " + $rmBoth.Output)
    Run-Engine @("--profile", $rmProfile, "vjoy", "map", "--text") | Out-Null
    Run-Engine @("--profile", $rmProfile, "vjoy", "forwarder-config", "--out", $rmTable, "--text") | Out-Null
    Assert-True (@(([System.IO.File]::ReadAllText($rmTable) | ConvertFrom-Json).slots | Where-Object { $_.kind -eq "button" -and $_.index -eq 6 }).Count -eq 1) "a button shared with OpenKneeboard on purpose is not passed on."

    # ---- 7. HidHide
    $rmQuiet = (@((Get-RmJson @("vjoy", "status")).ReservedInputs.Notes) -join " ")
    Assert-NotMatch $rmQuiet "HidHide" "a block list hides nothing from the other programs."
    Set-RmText (Join-Path $rmFake "hidhide-state.txt") "--cloak-on`r`n--inv-off`r`n--app-reg `"C:\Program Files\OpenKneeboard\bin\OpenKneeboardApp.exe`"`r`n"
    $rmBlind = (@((Get-RmJson @("vjoy", "status")).ReservedInputs.Notes) -join " ")
    Assert-Match $rmBlind "HidHide on this PC lets only the programs on its list see hidden devices\. While the virtual joystick runs, VoiceAttack does not see" ("the allow list must name VoiceAttack only: " + $rmBlind)
    $rmDry = Run-Engine @("--profile", $rmProfile, "vjoy", "apply-hidhide", "--dry-run", "--text")
    Assert-Match $rmDry.Output "VoiceAttack does not see your devices" ("apply-hidhide must warn: " + $rmDry.Output)
    Assert-NotMatch $rmDry.Output "--app-reg `"[^`"]*VoiceAttack" "JoyPro must not put another program on HidHide's list."
    Assert-True (-not (Test-Path (Join-Path $rmFake "hidhide-calls.txt"))) "HidHide was changed."
    Set-RmText (Join-Path $rmFake "hidhide-state.txt") "--cloak-off`r`n--inv-on`r`n"

    # ---- 8. replace by the virtual joystick
    $rmMove = Join-Path $rmDir "move.pr0file"
    foreach ($rmChoice in @("", "move", "keep")) {
        Remove-Item $rmMove -ErrorAction SilentlyContinue
        Set-RmReserved @("$rmStick|JOY_BTN5|VoiceAttack")
        Run-Engine @("--profile", $rmMove, "relations", "add", "RM Gear", "--button", "--node", "DCS:d3001pnilunilcdnilvdnilvpnilvunil:F-16C_50", "--device", $rmStick, "--input", "JOY_BTN5", "--text") | Out-Null
        $rmArgs = @("--profile", $rmMove, "devices", "replace", $rmStick, $rmVJoy, "--mode", "same", "--text")
        if ($rmChoice) { $rmArgs += @("--reserved", $rmChoice) }
        $rmReplaced = Run-Engine $rmArgs
        Assert-True ($rmReplaced.ExitCode -eq 0) ("devices replace failed: " + $rmReplaced.Output)
        # (the profile's own OpenKneeboard bind is listed too)
        $rmNow = @((Get-RmJson @("devices", "reserve")).Reserved | Where-Object { -not $_.FromProfile })[0].Device
        Assert-True ($rmNow -eq $(if ($rmChoice -eq "move") { $rmVJoy } else { $rmStick })) ("--reserved '" + $rmChoice + "': the reservation is on " + $rmNow + ": " + $rmReplaced.Output)
        if ($rmChoice -ne "move") { Assert-Match $rmReplaced.Output "stay on .*still listen" "replace must say that the reservations stay." }
    }
    Assert-True ((Run-Engine @("--profile", $rmMove, "devices", "replace", $rmVJoy, $rmStick, "--reserved", "perhaps")).ExitCode -ne 0) "--reserved perhaps was accepted."
}
finally {
    foreach ($rmName in $rmNames) { [Environment]::SetEnvironmentVariable($rmName, $rmPrevious[$rmName]) }
}
