# Voice commands for VoiceAttack (engine voice ..., engine/VoiceAttack; docs/voice-commands.md). Dot-sourced by
# engine_smoke_test.ps1 (Run-Engine, Assert-*, $tempDir, $engineDir). Every VoiceAttack file is built here.
#  1. proposals: phrase, the relation's own key, the game's key, a free key; nothing is changed.
#  2. add and set: a new key only with consent, unique phrases, buttons, hold; a relation without voice commands stays as is.
#  3. the .vap: element order, key codes, id mark, category, odd characters; never into VoiceAttack's folder.
#  4. reading back: XML, compact .vap and database; there / here / both, copies, deleted, own steps, new, foreign.
#  5. moving a button of any command: only its numbers change, in all three kinds of file.
#  6. rename of a relation, replacing a device.
#  7. damaged, cut, huge files, a document type with entities.
$vcDir = Join-Path $tempDir "voice-commands"
$vcUser = Join-Path $vcDir "user"
$vcProfile = Join-Path $vcDir "vc.pr0file"
$vcStick = "VJ Stick {11111111-2222-3333-4444-000000000001}"
$vcThrottle = "VJ Throttle {11111111-2222-3333-4444-000000000002}"
$vcUtf8 = New-Object System.Text.UTF8Encoding($false)
$vcNames = @("JOYPRO_DATA_DIR", "JOYPRO_FAKE_DEVICES", "JOYPRO_TEST_KNOWN_FOLDERS", "JOYPRO_INSTALL_DETECTION", "JOYPRO_TEST_KEYBOARD_LAYOUT")
$vcPrevious = @{}
foreach ($vcName in $vcNames) { $vcPrevious[$vcName] = [Environment]::GetEnvironmentVariable($vcName) }

# Compact .vap files and databases with the fields JoyPro reads. A command: "id|phrase|description|joystick|button|key,key
# (or 'say')|seconds".
if (-not ("VcVoiceAttack" -as [type])) {
    Add-Type -TypeDefinition @"
using System; using System.Collections.Generic; using System.Globalization; using System.IO; using System.IO.Compression; using System.Text;
public static class VcVoiceAttack {
    static byte[] Record(IList<byte[]> fields) {
        MemoryStream body = new MemoryStream(); int head = 8 + fields.Count * 4; List<int> offsets = new List<int>();
        foreach (byte[] f in fields) { offsets.Add(head + (int)body.Length); body.Write(f, 0, f.Length); }
        MemoryStream all = new MemoryStream(); BinaryWriter w = new BinaryWriter(all);
        w.Write(head + (int)body.Length); w.Write(fields.Count - 1); foreach (int o in offsets) w.Write(o); w.Write(body.ToArray()); return all.ToArray();
    }
    static byte[] Text(string s) { byte[] t = Encoding.UTF8.GetBytes(s); MemoryStream m = new MemoryStream(); BinaryWriter w = new BinaryWriter(m); w.Write(t.Length); w.Write(t); return m.ToArray(); }
    static byte[] List(IList<byte[]> items) { MemoryStream m = new MemoryStream(); BinaryWriter w = new BinaryWriter(m); w.Write(items.Count); foreach (byte[] i in items) w.Write(i); return m.ToArray(); }
    static byte[] Step(string keys, double seconds) {
        List<byte[]> f = new List<byte[]>(); for (int i = 0; i < 12; i++) f.Add(new byte[4]);
        f[0] = Guid.NewGuid().ToByteArray(); f[1] = BitConverter.GetBytes(keys == "say" ? 13 : 0); f[2] = BitConverter.GetBytes(seconds); f[3] = BitConverter.GetBytes(0.0);
        MemoryStream k = new MemoryStream(); BinaryWriter w = new BinaryWriter(k); string[] codes = keys == "say" ? new string[0] : keys.Split(',');
        w.Write(codes.Length); foreach (string c in codes) w.Write(ushort.Parse(c)); f[4] = k.ToArray(); f[5] = Text(keys == "say" ? "hello" : ""); return Record(f);
    }
    public static byte[] Profile(string name, string[] commands) {
        List<byte[]> list = new List<byte[]>();
        foreach (string c in commands) {
            string[] p = c.Split('|'); List<byte[]> f = new List<byte[]>(); for (int i = 0; i < 40; i++) f.Add(new byte[4]);
            f[0] = new Guid(p[0]).ToByteArray(); f[1] = Text(p[1]); List<byte[]> steps = new List<byte[]>();
            foreach (string s in p[5].Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries)) steps.Add(Step(s, double.Parse(p[6], CultureInfo.InvariantCulture)));
            f[2] = List(steps); f[3] = new byte[] { 1 }; f[4] = new byte[] { 1 }; f[6] = Text(p[2]); f[7] = Text("x"); f[15] = new byte[] { 1, 1 };
            f[24] = new byte[] { (byte)(p[3] == "0" ? 0 : 1) }; f[25] = BitConverter.GetBytes(int.Parse(p[3])); f[26] = BitConverter.GetBytes(int.Parse(p[4])); f[27] = new byte[4]; f[28] = BitConverter.GetBytes(-1); f[29] = new byte[] { 0 };
            list.Add(Record(f));
        }
        return Record(new List<byte[]> { Guid.NewGuid().ToByteArray(), Text(name), List(list), new byte[4], Text("behind the list") });
    }
    public static byte[] Compact(byte[] profile) {
        MemoryStream packed = new MemoryStream(); using (DeflateStream d = new DeflateStream(packed, CompressionMode.Compress, true)) d.Write(profile, 0, profile.Length); return packed.ToArray();
    }
    public static byte[] Database(byte[] profile) {
        byte[] data = Compact(profile); MemoryStream doc = new MemoryStream(); BinaryWriter w = new BinaryWriter(doc);
        w.Write(4 + 1 + 5 + 5 + data.Length + 1); w.Write((byte)5); w.Write(Encoding.ASCII.GetBytes("Data\0")); w.Write(data.Length); w.Write((byte)0); w.Write(data); w.Write((byte)0);
        byte[] all = doc.ToArray(); const int block = 5000; int pages = (all.Length + block - 1) / block;
        byte[] file = new byte[(pages + 1) * 8192]; Encoding.ASCII.GetBytes("** This is a LiteDB file **").CopyTo(file, 32);
        for (int i = 0; i < pages; i++) {
            int at = (i + 1) * 8192, n = Math.Min(block, all.Length - i * block); file[at + 4] = 4;
            BitConverter.GetBytes((ushort)(n + 6)).CopyTo(file, at + 8188); BitConverter.GetBytes((ushort)32).CopyTo(file, at + 8190);
            file[at + 32] = (byte)(i == 0 ? 0 : 1); BitConverter.GetBytes(i == pages - 1 ? 0xFFFFFFFF : (uint)(i + 2)).CopyTo(file, at + 33); Array.Copy(all, i * block, file, at + 38, n);
        }
        return file;
    }
    public static string Inflate(byte[] file) {
        using (DeflateStream d = new DeflateStream(new MemoryStream(file), CompressionMode.Decompress)) { MemoryStream m = new MemoryStream(); d.CopyTo(m); return Encoding.UTF8.GetString(m.ToArray()); }
    }
}
"@
}

function Set-VcText([string]$Path, [string]$Text) {
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Path) | Out-Null
    [System.IO.File]::WriteAllText($Path, $Text, $vcUtf8)
}
function Run-Vc([string[]]$Arguments) { return Run-Engine (@("--profile", $vcProfile, "--load-corrections", "false") + $Arguments) }
function Get-VcJson([string[]]$Arguments, [int]$Exit = 0) {
    $out = Join-Path $vcDir ("result-" + [Guid]::NewGuid().ToString("N") + ".json")
    $run = Run-Vc (@("--out", $out) + $Arguments)
    Assert-True ($run.ExitCode -eq $Exit) ("engine " + ($Arguments -join " ") + " ended with " + $run.ExitCode + ": " + $run.Output)
    return ([System.IO.File]::ReadAllText($out) | ConvertFrom-Json)
}
function Assert-VcFails([string[]]$Arguments, [string]$Pattern, [string]$What) {
    $before = (Get-FileHash -LiteralPath $vcProfile).Hash
    $run = Run-Vc $Arguments
    Assert-True ($run.ExitCode -ne 0 -and $run.Output -match $Pattern) ($What + ": " + $run.Output)
    Assert-NotMatch $run.Output "   at |Unhandled" ($What + " shows a stack trace: " + $run.Output)
    Assert-True ((Get-FileHash -LiteralPath $vcProfile).Hash -eq $before) ($What + " changed the profile.")
}
function Get-VcRow($List, [string]$Relation) { return @($List.Rows | Where-Object { $_.Relation -eq $Relation })[0] }
function Get-VcChange($Read, [string]$Relation, [string]$What) { return @($Read.Changes | Where-Object { $_.Relation -eq $Relation -and $_.What -eq $What })[0] }

try {
    New-Item -ItemType Directory -Force -Path $vcUser, (Join-Path $vcDir "data") | Out-Null
    $env:JOYPRO_DATA_DIR = Join-Path $vcDir "data"
    $env:JOYPRO_FAKE_DEVICES = Join-Path $engineDir "tests\fixtures\vjoy\devices.tsv"
    $env:JOYPRO_TEST_KNOWN_FOLDERS = $vcUser
    $env:JOYPRO_INSTALL_DETECTION = "off"
    $env:JOYPRO_TEST_KEYBOARD_LAYOUT = "us"
    $vcScope = @("--game", "dcs", "--plane", "VC-Test_1")
    foreach ($vcRelation in @(@("Gear Handle", "JOY_BTN5", "vc_gear"), @("Flaps (Up)", "JOY_BTN6", "vc_flaps"), @("Radio 1", "JOY_BTN7", "vc_radio"), @("Lights", "JOY_BTN8", "vc_lights"))) {
        $vcAdd = Run-Vc @("relations", "add", $vcRelation[0], "--button", "--node", ("DCS:" + $vcRelation[2] + ":VC-Test_1"), "--device", $vcStick, "--input", $vcRelation[1], "--text")
        Assert-True ($vcAdd.ExitCode -eq 0) ("relations add failed: " + $vcAdd.Output)
    }
    $vcKeyAdd = Run-Vc @("binds", "extra", "add", "Radio 1", "--device", "Keyboard", "--input", "K", "--text")
    if ($vcKeyAdd.ExitCode -ne 0) { throw ("a keyboard bind could not be added: " + $vcKeyAdd.Output) }

    # ---- 1. proposals
    $vcHash = (Get-FileHash $vcProfile).Hash
    $vcSuggest = Get-VcJson (@("voice", "suggest") + $vcScope)
    Assert-True (@($vcSuggest.Rows).Count -eq 4 -and $vcSuggest.Commands -eq 0) "four proposals expected."
    Assert-True ((Get-VcRow $vcSuggest "Radio 1").Keys -eq "K" -and (Get-VcRow $vcSuggest "Radio 1").KeySource -eq "profile") "the relation's own key was not taken."
    $vcGear = Get-VcRow $vcSuggest "Gear Handle"
    Assert-True ($vcGear.KeySource -eq "new" -and $vcGear.Keys -match "^RightControl\+" -and $vcGear.Phrase -eq "gear handle") ("the proposal: " + ($vcGear | ConvertTo-Json -Compress))
    Assert-True (@($vcSuggest.Rows | ForEach-Object { $_.Keys } | Sort-Object -Unique).Count -eq 4) "two proposals have the same key."
    Assert-Match (@($vcSuggest.Warnings) -join " ") "no list of the default keys of VC-Test_1" "an aircraft without a key list must be named."
    Assert-True ((Get-FileHash $vcProfile).Hash -eq $vcHash) "voice suggest changed the profile."
    if ($script:HasDevGameData) {
        # The game's own key: DCS has one for the action (weight on wheels test: any action of the default list with one key).
        $vcList = [System.IO.File]::ReadAllText((Join-Path (Split-Path -Parent $script:EngineExe) "KeyboardCleanProfile\DCS\F-16C_50.cf"))
        $vcMatch = [regex]::Match($vcList, '\["(d3\d+[^"]*)"\] = \{\s+\["name"\] = "[^"]*",\s+\["removed"\] = \{\s+\[1\] = \{\s+\["key"\] = "([A-Z])",\s+\},\s+\},\s+\}')
        Assert-True $vcMatch.Success "no action with one letter in the default keys of the F-16C."
        $vcOwnKey = Join-Path $vcDir "gamekey.pr0file"
        Run-Engine @("--profile", $vcOwnKey, "relations", "add", "Game key", "--button", "--node", ("DCS:" + $vcMatch.Groups[1].Value + ":F-16C_50"), "--device", $vcStick, "--input", "JOY_BTN1", "--text") | Out-Null
        $vcGameKey = (Run-Engine @("--profile", $vcOwnKey, "--load-corrections", "false", "voice", "suggest", "--game", "dcs", "--plane", "F-16C_50")).Output | ConvertFrom-Json
        Assert-True (@($vcGameKey.Rows)[0].KeySource -eq "game" -and @($vcGameKey.Rows)[0].Keys -eq $vcMatch.Groups[2].Value) ("the game's key " + $vcMatch.Groups[2].Value + " was not proposed: " + ($vcGameKey.Rows | ConvertTo-Json -Compress))
    }

    # ---- 2. add and set
    Assert-VcFails (@("voice", "add", "--relation", "Gear Handle") + $vcScope) "only when you agree" "a new key without consent"
    Assert-VcFails (@("voice", "add", "--relation", "Nobody") + $vcScope) "no relation 'Nobody'" "an unknown relation"
    Assert-VcFails @("voice", "suggest", "--game", "nogame") "Unknown game" "an unknown game"
    Assert-VcFails @("voice", "export") "no voice commands" "an export without commands"
    $vcNoKey = Get-VcJson (@("voice", "add", "--relation", "Radio 1", "--relation", "Lights") + $vcScope)
    Assert-True ($vcNoKey.Changed -eq 1 -and @($vcNoKey.Failed).Count -eq 1) "the relation with a key must be added, the other one named."
    $vcAll = Get-VcJson (@("voice", "add", "--all", "--add-keys") + $vcScope)
    Assert-True ($vcAll.Changed -eq 3) "--all did not add the other three."
    $vcExtra = Get-VcJson @("binds", "extra", "list", "Gear Handle")
    Assert-True (($vcExtra | ConvertTo-Json -Depth 6) -match "Keyboard") ("the new key is no bind of the relation: " + ($vcExtra | ConvertTo-Json -Depth 6 -Compress))
    Assert-VcFails (@("voice", "set", "Lights", "--phrase", "Radio 1") + $vcScope) "already belongs to another command" "a phrase used twice"
    Assert-VcFails (@("voice", "set", "Lights", "--phrase", " ; ") + $vcScope) "." "an empty phrase"
    Assert-VcFails (@("voice", "set", "Lights", "--key", "Hyper+Q", "--add-key") + $vcScope) "no key JoyPro knows" "an unknown key"
    Assert-VcFails (@("voice", "set", "Lights", "--button", ($vcStick + "§JOY_BTN_POV1_U")) + $vcScope) "Hats and axes" "a hat as trigger"
    Get-VcJson (@("voice", "set", "Lights", "--phrase", "lights;lights on;J\u00e4ger & <Licht>".Replace("\u00e4", [string][char]0xe4), "--key", "RightShift+Y", "--add-key", "--hold", "0,5", "--button", ($vcStick + "§JOY_BTN9")) + $vcScope) | Out-Null
    $vcListed = Get-VcJson (@("voice", "list") + $vcScope)
    $vcLights = Get-VcRow $vcListed "Lights"
    Assert-True ($vcListed.Commands -eq 4 -and $vcLights.Keys -eq "RightShift+Y" -and $vcLights.Seconds -eq 0.5 -and $vcLights.Input -eq "JOY_BTN9" -and $vcLights.Pending) ("the changed command: " + ($vcLights | ConvertTo-Json -Compress))
    $vcLightsExtra = (Get-VcJson @("binds", "extra", "list", "Lights") | ConvertTo-Json -Depth 6)
    Assert-True (([regex]::Matches($vcLightsExtra, '"Keyboard"')).Count -le 2 -and $vcLightsExtra -match '"Y"') ("the added key must be replaced, not joined by a second one: " + $vcLightsExtra)
    $vcReserved = @((Get-VcJson @("devices", "reserve")).Reserved)
    Assert-True (@($vcReserved | Where-Object { $_.Input -eq "JOY_BTN9" -and $_.Program -eq "VoiceAttack" }).Count -eq 1) "the button is not reserved for VoiceAttack."
    # Undo takes the commands back like any other change.
    $vcCopy = Join-Path $vcDir "plain.pr0file"
    Run-Engine @("--profile", $vcCopy, "relations", "add", "Plain", "--button", "--node", "DCS:vc_x:VC-Test_1", "--device", $vcStick, "--input", "JOY_BTN1", "--text") | Out-Null
    Assert-NotMatch ([System.Text.Encoding]::GetEncoding(28591).GetString([System.IO.File]::ReadAllBytes($vcCopy))) "vc_phrase" "a profile without voice commands."

    # ---- 3. the file
    Assert-VcFails (@("voice", "export", "--file", (Join-Path $vcUser "RoamingAppData\VoiceAttack2\x.vap")) + $vcScope) "never writes into VoiceAttack" "a file in VoiceAttack's folder"
    Assert-VcFails (@("voice", "export", "--file", (Join-Path $vcDir "x.dat")) + $vcScope) "end with .vap" "a file that is no .vap"
    $vcVap = Join-Path $vcDir "out\first.vap"
    $vcExport = Get-VcJson (@("voice", "export", "--file", $vcVap) + $vcScope)
    Assert-True (@($vcExport.Files)[0].Commands -eq 4) "four commands in the file expected."
    Assert-Match (@($vcExport.Notes) -join " ") "does not know which joystick number" "an unknown joystick number must be named."
    $vcExport = Get-VcJson (@("voice", "export", "--file", $vcVap, "--joystick", ("2=" + $vcStick)) + $vcScope)
    Assert-True (@($vcExport.Notes).Count -eq 0) ("nothing to note: " + (@($vcExport.Notes) -join " "))
    $vcXml = [xml][System.IO.File]::ReadAllText($vcVap)
    $vcCommand = @($vcXml.Profile.Commands.Command | Where-Object { $_.CommandString -match "^lights;" })[0]
    Assert-True ($vcCommand.CommandString -eq ("lights;lights on;J" + [char]0xe4 + "ger & <Licht>")) ("the phrase: " + $vcCommand.CommandString)
    $vcAction = $vcCommand.ActionSequence.CommandAction
    Assert-True ($vcAction.ActionType -eq "PressKey" -and (@($vcAction.KeyCodes.unsignedShort) -join ",") -eq "161,89" -and $vcAction.Duration -eq "0.5") ("the key press: " + $vcAction.OuterXml)
    Assert-True ($vcCommand.UseJoystick -eq "true" -and $vcCommand.joystickNumber -eq "2" -and $vcCommand.joystickButton -eq "8" -and $vcCommand.Category -eq "VC-Test_1") ("the button and the category: " + $vcCommand.joystickNumber + "/" + $vcCommand.joystickButton + "/" + $vcCommand.Category)
    Assert-Match $vcCommand.Description "^Lights \[JoyPro:[0-9a-f]{32}\]$" "the mark."
    $vcOrder = @($vcCommand.ChildNodes | ForEach-Object { $_.LocalName })
    $vcPlaces = @("CommandString", "ActionSequence", "Async", "Enabled", "Description", "Category", "UseSpokenPhrase", "UseJoystick", "joystickNumber", "joystickButton") | ForEach-Object { [Array]::IndexOf($vcOrder, $_) }
    Assert-True ($vcPlaces -notcontains -1 -and (@($vcPlaces | Sort-Object) -join ",") -eq ($vcPlaces -join ",")) ("the order of the elements: " + ($vcOrder -join ","))
    Assert-VcFails (@("voice", "export", "--changed") + $vcScope) "Nothing has changed" "an export of nothing new"
    # The German keyboard: the key labelled Y is DirectInput Z and Windows code Y.
    $env:JOYPRO_TEST_KEYBOARD_LAYOUT = "de"
    $vcGerman = Join-Path $vcDir "out\german.vap"
    $vcTemp = Join-Path $vcDir "german.pr0file"; Copy-Item $vcProfile $vcTemp
    Run-Engine @("--profile", $vcTemp, "--load-corrections", "false", "voice", "export", "--file", $vcGerman) | Out-Null
    $env:JOYPRO_TEST_KEYBOARD_LAYOUT = "us"
    $vcCodes = @(([xml][System.IO.File]::ReadAllText($vcGerman)).Profile.Commands.Command | Where-Object { $_.CommandString -match "^lights;" })[0].ActionSequence.CommandAction.KeyCodes.unsignedShort
    Assert-True ((@($vcCodes) -join ",") -eq "161,90") ("the German layout: " + (@($vcCodes) -join ","))

    # ---- 4. reading back
    $vcSame = Get-VcJson @("voice", "read", "--file", $vcVap)
    Assert-True ($vcSame.OwnCommands -eq 4 -and $vcSame.Unchanged -eq 4 -and @($vcSame.Changes).Count -eq 0) ("the file just written differs: " + ($vcSame.Changes | ConvertTo-Json -Compress))
    $vcText = [System.IO.File]::ReadAllText($vcVap)
    $vcIds = @{}
    foreach ($vcRow in $vcListed.Rows) { $vcIds[$vcRow.Relation] = $vcRow.Id }
    # In VoiceAttack: another phrase, another key, another button, a command deleted, one with own steps, two of the user's.
    $vcEdited = Join-Path $vcDir "edited.vap"
    $vcDoc = New-Object System.Xml.XmlDocument; $vcDoc.PreserveWhitespace = $true; $vcDoc.LoadXml($vcText)
    $vcNode = @{}
    foreach ($vcName in $vcIds.Keys) { $vcNode[$vcName] = $vcDoc.SelectSingleNode("//Command[contains(Description,'" + $vcIds[$vcName] + "')]") }
    $vcNode["Gear Handle"].SelectSingleNode("CommandString").InnerText = "wheels"
    # (VoiceAttack gave the command another id: the mark in the description counts)
    $vcNode["Gear Handle"].SelectSingleNode("Id").InnerText = [Guid]::NewGuid().ToString()
    $vcCodesNode = @($vcNode["Lights"].SelectNodes("ActionSequence/CommandAction/KeyCodes/unsignedShort"))
    $vcCodesNode[$vcCodesNode.Count - 1].InnerText = "85"
    $vcNode["Lights"].SelectSingleNode("joystickButton").InnerText = "11"
    [void]$vcNode["Flaps (Up)"].ParentNode.RemoveChild($vcNode["Flaps (Up)"])
    $vcStep = $vcNode["Radio 1"].SelectSingleNode("ActionSequence/CommandAction")
    [void]$vcStep.ParentNode.AppendChild($vcStep.CloneNode($true))
    foreach ($vcForeign in @(@("my own thing", "77"), @("two steps", ""))) {
        $vcClone = $vcNode["Gear Handle"].CloneNode($true)
        $vcClone.SelectSingleNode("Id").InnerText = [Guid]::NewGuid().ToString()
        $vcClone.SelectSingleNode("Description").InnerText = ""
        $vcClone.SelectSingleNode("CommandString").InnerText = $vcForeign[0]
        $vcKeysNode = $vcClone.SelectSingleNode("ActionSequence/CommandAction/KeyCodes")
        if ($vcForeign[1]) { while ($vcKeysNode.SelectNodes("unsignedShort").Count -gt 1) { [void]$vcKeysNode.RemoveChild($vcKeysNode.SelectNodes("unsignedShort")[0]) }; $vcKeysNode.SelectSingleNode("unsignedShort").InnerText = $vcForeign[1] }
        else { $vcOne = $vcClone.SelectSingleNode("ActionSequence/CommandAction"); [void]$vcOne.ParentNode.AppendChild($vcOne.CloneNode($true)) }
        [void]$vcNode["Gear Handle"].ParentNode.AppendChild($vcClone)
    }
    $vcDoc.Save($vcEdited)
    $vcBefore = (Get-FileHash $vcProfile).Hash
    $vcRead = Get-VcJson @("voice", "read", "--file", $vcEdited)
    Assert-True ((Get-FileHash $vcProfile).Hash -eq $vcBefore) "reading changed the profile."
    Assert-True ($vcRead.OwnCommands -eq 3 -and $vcRead.OtherCommands -eq 2) ("own and other commands: " + $vcRead.OwnCommands + "/" + $vcRead.OtherCommands)
    Assert-True (((@($vcRead.Changes) | ForEach-Object { $_.What } | Sort-Object) -join ",") -eq "button,deleted,key,new,phrase,steps") ("the changes: " + ($vcRead.Changes | ConvertTo-Json -Compress))
    Assert-True (@($vcRead.Changes | Where-Object { $_.What -ne "new" -and $_.Where -ne "there" }).Count -eq 0) "all of them were made in VoiceAttack."
    $vcNew = @($vcRead.Changes | Where-Object { $_.What -eq "new" })[0]
    Assert-True ($vcNew.Phrase -eq "my own thing" -and -not $vcNew.CanTake) "the user's own command is listed, not taken by itself."
    # One by one, the rest stays offered.
    $vcTake = Get-VcJson @("voice", "read", "--file", $vcEdited, "--take", (Get-VcChange $vcRead "Gear Handle" "phrase").Key)
    Assert-True (@($vcTake.Taken).Count -eq 1 -and @($vcTake.Changes).Count -eq 5) "one change taken, five left."
    Assert-True ((Get-VcRow (Get-VcJson @("voice", "list")) "Gear Handle").Phrase -eq "wheels") "the phrase was not taken over."
    Get-VcJson @("voice", "read", "--file", $vcEdited, "--take-all") | Out-Null
    $vcNow = Get-VcJson @("voice", "list")
    Assert-True ((Get-VcRow $vcNow "Lights").Keys -eq "RightShift+U" -and (Get-VcRow $vcNow "Lights").Input -eq "JOY_BTN12") ("key and button: " + ((Get-VcRow $vcNow "Lights") | ConvertTo-Json -Compress))
    Assert-True ($null -ne (Get-VcRow $vcNow "Flaps (Up)")) "--take-all deleted a command."
    Assert-True (-not (Get-VcRow $vcNow "Radio 1").OwnInVoiceAttack) "--take-all gave a command away."
    $vcRest = Get-VcJson @("voice", "read", "--file", $vcEdited)
    Get-VcJson @("voice", "read", "--file", $vcEdited, "--take", (Get-VcChange $vcRest "Flaps (Up)" "deleted").Key, "--take", (Get-VcChange $vcRest "Radio 1" "steps").Key, "--take", ($vcNew.Key + "=Flaps (Up)")) | Out-Null
    $vcNow = Get-VcJson @("voice", "list")
    Assert-True ((Get-VcRow $vcNow "Radio 1").OwnInVoiceAttack) "own steps were not kept in VoiceAttack."
    $vcFlaps = Get-VcRow $vcNow "Flaps (Up)"
    Assert-True ($null -eq $vcFlaps -or $vcFlaps.Phrase -eq "my own thing") "the deleted command is still there."
    if ($null -eq $vcFlaps) {
        Get-VcJson @("voice", "read", "--file", $vcEdited, "--take", ($vcNew.Key + "=Flaps (Up)")) | Out-Null
        $vcFlaps = Get-VcRow (Get-VcJson @("voice", "list")) "Flaps (Up)"
    }
    Assert-True ($vcFlaps.Phrase -eq "my own thing" -and $vcFlaps.Keys -eq "M") "the user's own command was not taken for the relation."
    $vcSecond = Join-Path $vcDir "out\second.vap"
    $vcWithout = Get-VcJson (@("voice", "export", "--file", $vcSecond) + $vcScope)
    Assert-True ((@($vcWithout.LeftOut) -join " ") -match "further in VoiceAttack" -and @($vcWithout.Files)[0].Commands -eq 3) "a command with own steps must be left out of the file."
    # Changed here and there; changed only here.
    Get-VcJson (@("voice", "set", "Gear Handle", "--phrase", "landing gear") + $vcScope) | Out-Null
    $vcHere = Get-VcChange (Get-VcJson @("voice", "read", "--file", $vcSecond)) "Gear Handle" "phrase"
    Assert-True ($vcHere.Where -eq "here" -and -not $vcHere.CanTake -and $vcHere.Note -match "Make a new file") ("a change in JoyPro: " + ($vcHere | ConvertTo-Json -Compress))
    Set-VcText $vcEdited ([System.IO.File]::ReadAllText($vcSecond).Replace(">wheels<", ">undercarriage<"))
    $vcBoth = Get-VcChange (Get-VcJson @("voice", "read", "--file", $vcEdited)) "Gear Handle" "phrase"
    Assert-True ($vcBoth.Where -eq "both" -and $vcBoth.CanTake) ("a change in both: " + ($vcBoth | ConvertTo-Json -Compress))
    Get-VcJson @("voice", "read", "--file", $vcEdited, "--take-all") | Out-Null
    Assert-True ((Get-VcRow (Get-VcJson @("voice", "list")) "Gear Handle").Phrase -eq "landing gear") "--take-all decided a change made in both programs."
    # The compact file and VoiceAttack's database, with a copy of the command under its old phrase.
    $vcMark = "[JoyPro:" + $vcIds["Gear Handle"] + "]"
    $vcCompactProfile = [VcVoiceAttack]::Profile("My Profile", @(
        ($vcIds["Gear Handle"] + "|wheels|Gear Handle $vcMark|0|-1|75|0.1"),
        ([Guid]::NewGuid().ToString() + "|gear please|Gear Handle $vcMark|2|14|75|0.1"),
        ([Guid]::NewGuid().ToString() + "|hello|my text|1|3|say|0.1"),
        ([Guid]::NewGuid().ToString() + "|from another PC|x [JoyPro:00000000000000000000000000000001]|0|-1|75|0.1")))
    $vcCompact = Join-Path $vcDir "compact.vap"
    [System.IO.File]::WriteAllBytes($vcCompact, [VcVoiceAttack]::Compact($vcCompactProfile))
    $vcDat = Join-Path $vcUser "RoamingAppData\VoiceAttack2\VoiceAttack.dat"
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $vcDat) | Out-Null
    [System.IO.File]::WriteAllBytes($vcDat, [VcVoiceAttack]::Database($vcCompactProfile))
    $vcDatHash = (Get-FileHash $vcDat).Hash
    foreach ($vcSource in @(@("--file", $vcCompact), @())) {
        $vcBack = Get-VcJson (@("voice", "read") + $vcSource)
        Assert-True ($vcBack.VoiceAttackProfile -eq "My Profile" -and $vcBack.OtherCommands -eq 1) ("the compact file: " + ($vcBack | ConvertTo-Json -Depth 4 -Compress))
        Assert-True ((Get-VcChange $vcBack "Gear Handle" "phrase").InVoiceAttack -eq "gear please" -and (Get-VcChange $vcBack "Gear Handle" "key").InVoiceAttack -eq "K") ("phrase and key: " + ($vcBack.Changes | ConvertTo-Json -Compress))
        Assert-Match (Get-VcChange $vcBack "Gear Handle" "key").Note "also used by: Radio 1" "a key another relation has must be named."
        Assert-Match (@($vcBack.Warnings) -join " ") "2 times.*from JoyPro but not from this profile|from JoyPro but not from this profile.*2 times" "a copy and a command of another profile must be named."
    }

    # ---- 5. moving a button of a command of the user's own
    $vcMoveArgs = @("voice", "move-button", "--from", ($vcThrottle + "§JOY_BTN4"), "--to", ($vcThrottle + "§JOY_BTN21"), "--joystick", ("1=" + $vcThrottle), "--folder", (Join-Path $vcDir "moved"))
    Get-VcJson @("devices", "reserve", "set", $vcThrottle, "JOY_BTN4", "--program", "VoiceAttack") | Out-Null
    foreach ($vcSource in @(@("--file", $vcCompact), @())) {
        $vcMoved = Get-VcJson ($vcMoveArgs + $vcSource)
        Assert-True (@($vcMoved.Files).Count -eq 1 -and (@($vcMoved.Phrases) -join ",") -eq "hello") ("the moved command: " + ($vcMoved | ConvertTo-Json -Compress -Depth 4))
        $vcMovedText = [VcVoiceAttack]::Inflate([System.IO.File]::ReadAllBytes(@($vcMoved.Files)[0].File))
        Assert-True ($vcMovedText.Contains("hello") -and $vcMovedText.Contains("behind the list") -and -not $vcMovedText.Contains("wheels")) "the moved file must hold only the changed command and the rest of the profile."
        $vcMovedRead = Get-VcJson ($vcMoveArgs[0..1] + @("--from", ($vcThrottle + "§JOY_BTN21"), "--to", ($vcThrottle + "§JOY_BTN22"), "--joystick", ("1=" + $vcThrottle), "--folder", (Join-Path $vcDir "moved2"), "--file", @($vcMoved.Files)[0].File))
        Assert-True ((@($vcMovedRead.Phrases) -join ",") -eq "hello") "the written file cannot be read again."
    }
    $vcAfter = @((Get-VcJson @("devices", "reserve")).Reserved | Where-Object { $_.Device -eq $vcThrottle } | ForEach-Object { $_.Input })
    Assert-True ($vcAfter -notcontains "JOY_BTN4" -and $vcAfter -contains "JOY_BTN22") ("the reservation must move along: " + ($vcAfter -join ","))
    Assert-True ((Get-FileHash $vcDat).Hash -eq $vcDatHash) "VoiceAttack's database was changed."
    # An XML file: the reservation and JoyPro's own command follow.
    Get-VcJson (@("voice", "export", "--file", $vcSecond) + $vcScope) | Out-Null
    $vcXmlMove = Get-VcJson @("voice", "move-button", "--from", ($vcStick + "§JOY_BTN12"), "--to", ($vcStick + "§JOY_BTN13"), "--folder", (Join-Path $vcDir "moved"), "--file", $vcSecond)
    $vcXmlMoved = [xml][System.IO.File]::ReadAllText(@($vcXmlMove.Files)[0].File)
    Assert-True (@($vcXmlMoved.Profile.Commands.Command).Count -eq 1 -and $vcXmlMoved.Profile.Commands.Command.joystickButton -eq "12") "the moved XML file."
    Assert-True ((Get-VcRow (Get-VcJson @("voice", "list")) "Lights").Input -eq "JOY_BTN13") "JoyPro's own command did not follow."
    Assert-VcFails ($vcMoveArgs[0..1] + @("--from", ($vcThrottle + "§JOY_BTN60"), "--to", ($vcThrottle + "§JOY_BTN2"), "--joystick", ("1=" + $vcThrottle))) "No command in VoiceAttack listens" "a button nothing listens to"

    # ---- 6. rename and replace
    Assert-True ((Run-Vc @("relations", "rename", "Lights", "Nav Lights", "--text")).ExitCode -eq 0) "relations rename failed."
    Assert-True ((Get-VcRow (Get-VcJson @("voice", "list")) "Nav Lights").Input -eq "JOY_BTN13") "the voice command did not follow its relation's new name."
    $vcReplace = Run-Vc @("devices", "replace", $vcStick, $vcThrottle, "--mode", "same", "--reserved", "move", "--text")
    Assert-True ($vcReplace.ExitCode -eq 0) ("devices replace failed: " + $vcReplace.Output)
    $vcReplaced = Get-VcRow (Get-VcJson @("voice", "list")) "Nav Lights"
    Assert-True ($vcReplaced.Device -eq $vcThrottle -and $vcReplaced.Pending) ("the voice command's button did not move with the device: " + ($vcReplaced | ConvertTo-Json -Compress))
    $vcGone = Get-VcJson @("voice", "remove", "Nav Lights", "--remove-key")
    Assert-True ($vcGone.Changed -eq 1) "voice remove failed."
    Assert-NotMatch (Get-VcJson @("binds", "extra", "list", "Nav Lights") | ConvertTo-Json -Depth 6) '"Keyboard"' "--remove-key left the added key."
    Get-VcJson @("voice", "remove", "Radio 1", "--remove-key") | Out-Null
    Assert-Match (Get-VcJson @("binds", "extra", "list", "Radio 1") | ConvertTo-Json -Depth 6) '"Keyboard"' "--remove-key took a key the user had bound himself."

    # ---- 7. files that cannot be read
    $vcBad = Join-Path $vcDir "bad.vap"
    $vcGood = [System.IO.File]::ReadAllBytes($vcSecond)
    $vcPacked = [System.IO.File]::ReadAllBytes($vcCompact)
    $vcLaugh = '<?xml version="1.0"?><!DOCTYPE lolz [<!ENTITY a "ha"><!ENTITY b "&a;&a;&a;&a;&a;&a;&a;&a;">]><Profile><Name>&b;</Name><Commands /></Profile>'
    $vcOutside = '<?xml version="1.0"?><!DOCTYPE p [<!ENTITY x SYSTEM "' + ([Uri]$vcVap).AbsoluteUri + '">]><Profile><Name>&x;</Name><Commands /></Profile>'
    $vcBadFiles = @([byte[]]@(), [byte[]]$vcGood[0..900], [byte[]]$vcPacked[0..40], $vcUtf8.GetBytes("this is a letter " * 400), $vcUtf8.GetBytes($vcLaugh), $vcUtf8.GetBytes($vcOutside),
        $vcUtf8.GetBytes("<Profile><Name>x</Name></Profile"), $vcUtf8.GetBytes(("<a>" * 20000)), [VcVoiceAttack]::Compact((New-Object byte[] 90000000)))
    for ($vcIndex = 0; $vcIndex -lt $vcBadFiles.Count; $vcIndex++) {
        [System.IO.File]::WriteAllBytes($vcBad, $vcBadFiles[$vcIndex])
        $vcRun = Run-Vc @("voice", "read", "--file", $vcBad, "--text")
        Assert-True ($vcRun.ExitCode -ne 0 -and $vcRun.Output -match "cannot read this file") ("bad file " + $vcIndex + " was not refused: " + $vcRun.Output)
        Assert-NotMatch $vcRun.Output "   at |Unhandled" ("bad file " + $vcIndex + " shows a stack trace: " + $vcRun.Output)
        Assert-VcFails @("voice", "move-button", "--file", $vcBad, "--from", ($vcThrottle + "§JOY_BTN4"), "--to", ($vcThrottle + "§JOY_BTN5"), "--joystick", ("1=" + $vcThrottle), "--folder", (Join-Path $vcDir "moved")) "cannot read this file" ("moving a button in bad file " + $vcIndex)
    }
    $vcRandom = New-Object System.Random 28
    $vcRaw = $vcCompactProfile
    foreach ($vcRound in 1..12) {
        $vcBytes = [byte[]]$vcRaw.Clone()
        foreach ($vcHit in 1..12) { $vcBytes[$vcRandom.Next($vcBytes.Length)] = [byte]$vcRandom.Next(256) }
        [System.IO.File]::WriteAllBytes($vcBad, [VcVoiceAttack]::Compact($vcBytes))
        foreach ($vcTry in @(@("voice", "read", "--file", $vcBad, "--text"), ($vcMoveArgs + @("--file", $vcBad, "--text")))) {
            Assert-NotMatch (Run-Vc $vcTry).Output "   at |Unhandled|OverflowException|IndexOutOfRange" ("random damage, round " + $vcRound)
        }
    }
    # Many commands: read in one go.
    $vcMany = 0..2999 | ForEach-Object { [Guid]::NewGuid().ToString() + "|command $_|nothing|1|" + ($_ % 100) + "|75|0.1" }
    [System.IO.File]::WriteAllBytes($vcBad, [VcVoiceAttack]::Compact([VcVoiceAttack]::Profile("Many", $vcMany)))
    Assert-True ((Get-VcJson @("voice", "read", "--file", $vcBad)).OtherCommands -eq 3000) "3000 commands."
    Assert-NotMatch (Run-Vc @("voice")).Output "Unknown" "voice without an action must list."
    # ---- 8. the list the app sends: phrases and keys as they are shown, commands to take away; the games to choose from
    $vcGames = @((Get-VcJson @("voice")).Games)
    Assert-True ($vcGames.Count -eq 1 -and $vcGames[0].Game -eq "DCS" -and @($vcGames[0].Planes) -contains "VC-Test_1") ("the games: " + ($vcGames | ConvertTo-Json -Compress))
    $vcFrom = Join-Path $vcDir "rows.json"
    Set-VcText $vcFrom '[{"Relation":"Radio 1","Phrase":"radio","KeysText":"Right Ctrl + Num +"},{"Relation":"Gear Handle","Remove":true},{"Relation":"Nobody"},{"Relation":"Nav Lights","KeysText":"What + G"}]'
    $vcRows = Get-VcJson (@("voice", "add", "--from", $vcFrom, "--add-keys") + $vcScope)
    Assert-True ($vcRows.Changed -eq 2 -and @($vcRows.Failed).Count -eq 2 -and @($vcRows.Rows | Where-Object { $_.Relation -eq "Radio 1" })[0].Keys -eq "RightControl+NumberPadPlus") ("the list of the app: " + ($vcRows | ConvertTo-Json -Compress -Depth 4))
    Assert-True ($null -eq (Get-VcRow (Get-VcJson @("voice", "list")) "Gear Handle")) "Remove left the command."
    Set-VcText $vcFrom '[{"Relation":'
    Assert-VcFails (@("voice", "add", "--from", $vcFrom) + $vcScope) "could not be read" "a damaged list"
}
finally {
    foreach ($vcName in $vcNames) { [Environment]::SetEnvironmentVariable($vcName, $vcPrevious[$vcName]) }
}
