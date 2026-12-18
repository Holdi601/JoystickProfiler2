# Several inputs per relation (docs/multi-bind.md; on by default since 2.6.6; dot-sourced by engine_smoke_test.ps1:
# Run-Engine, Assert-*, $tempDir, $engineDir).
#   - --multi-bind off: binds extra add is refused, list works, exports write the main bind only and name the extra
#     inputs once; a profile without extra inputs is saved byte for byte as before (no new member);
#   - on (the default, no option): add / set / move / remove with numbers 2.., binds list and relations show list them,
#     binds tuning --bind 2 tunes the extra input alone, history undo takes an added input back out;
#   - binds unbind, binds modifier rename and devices remove handle the extra inputs (2.6.6);
#   - checks: a relation's own extra input is no conflict, another relation on that input is;
#   - DCS export writes the extra input into its device's file, a re-import (JoyPro's .jp) gives it back as an extra
#     input; Star Citizen (one joystick input per action) writes the main bind and names the relation;
#   - devices copy-to: device A's binds get device B's matching inputs (preview changes nothing, apply is one version).
$mbDir = Join-Path $tempDir "multi-bind"
New-Item -ItemType Directory -Force -Path $mbDir | Out-Null
$mbA = "Grip A {AAAAAAAA-1111-0000-0000-000000000001}"
$mbB = "MOZA AB9 Base {BBBBBBBB-2222-0000-0000-000000000001}"
$mbProfile = Join-Path $mbDir "multi.pr0file"
$mbPreviousData = $env:JOYPRO_DATA_DIR
$mbPreviousFake = $env:JOYPRO_FAKE_DEVICES
$env:JOYPRO_DATA_DIR = Join-Path $mbDir "data"
$mbDevices = Join-Path $mbDir "devices.tsv"
[System.IO.File]::WriteAllText($mbDevices, ($mbA + "`t3344`t8130`tL-VPC Stick MT-50CM2`tX,Y`t31`t0`r`n") + ($mbB + "`t346E`t1000`tMOZA AB9 Base`tX,Y`t32`t1`r`n"), (New-Object System.Text.UTF8Encoding $false))
$env:JOYPRO_FAKE_DEVICES = $mbDevices
try {
    $mbNew = Run-Engine @("profile", "new", $mbProfile)
    Assert-True ($mbNew.ExitCode -eq 0) ("profile new failed: " + $mbNew.Output)
    foreach ($mbRel in @(@("Weapon Release", "--button", "DCS:d3001pnilu3001cd2vd1vpnilvunil:F-16C_50", "JOY_BTN2"), @("Pitch", "--axis", "DCS:a2001cdnil:F-16C_50", "JOY_Y"))) {
        $mbAdd = Run-Engine @("--profile", $mbProfile, "--remap-missing-devices", "false", "relations", "add", $mbRel[0], $mbRel[1], "--node", $mbRel[2], "--device", $mbA, "--input", $mbRel[3], "--text")
        Assert-True ($mbAdd.ExitCode -eq 0) ("relations add " + $mbRel[0] + " failed: " + $mbAdd.Output)
    }
    $mbNode = Run-Engine @("--profile", $mbProfile, "--remap-missing-devices", "false", "relations", "item", "add", "Weapon Release", "--node", "StarCitizen:v_attack1_group1", "--force", "--text")
    Assert-True ($mbNode.ExitCode -eq 0) ("relations item add (Star Citizen) failed: " + $mbNode.Output)
    $mbBase = Join-Path $mbDir "base.pr0file"
    Copy-Item $mbProfile $mbBase -Force
    $mbBaseSaved = Join-Path $mbDir "base-saved.pr0file"
    Assert-True ((Run-Engine @("--profile", $mbBase, "--remap-missing-devices", "false", "profile", "save", $mbBaseSaved)).ExitCode -eq 0) "profile save of the base failed."
    Assert-True (-not ([System.Text.Encoding]::ASCII.GetString([System.IO.File]::ReadAllBytes($mbBaseSaved)).Contains("ExtraBinds"))) "a profile without extra inputs must not carry the ExtraBinds member."

    # --multi-bind off: changing is refused, listing works.
    $mbOff = Run-Engine @("--multi-bind", "off", "--profile", $mbProfile, "--remap-missing-devices", "false", "binds", "extra", "add", "Weapon Release", "--device", $mbB, "--input", "JOY_BTN2", "--text")
    Assert-True ($mbOff.ExitCode -ne 0) "binds extra add must be refused with --multi-bind off."
    Assert-Match $mbOff.Output "switched off for this call" "the refusal should name the option."

    # On by default (no option): add (button with a modifier, axis with its own dead zone), list, set, move, remove.
    $mbOn = @("--profile", $mbProfile, "--remap-missing-devices", "false")
    $mbAddB = Run-Engine ($mbOn + @("binds", "extra", "add", "Weapon Release", "--device", $mbB, "--input", "JOY_BTN2", "--modifier", "RShift", "--text"))
    Assert-True ($mbAddB.ExitCode -eq 0) ("binds extra add failed: " + $mbAddB.Output)
    Assert-Match $mbAddB.Output "Added input 2" "binds extra add should name the new input 2."
    $mbAddAxis = Run-Engine ($mbOn + @("binds", "extra", "add", "Pitch", "--device", $mbB, "--input", "JOY_Y", "--deadzone", "0.2", "--text"))
    Assert-True ($mbAddAxis.ExitCode -eq 0) ("binds extra add of an axis failed: " + $mbAddAxis.Output)
    $mbDup = Run-Engine ($mbOn + @("binds", "extra", "add", "Weapon Release", "--device", $mbA, "--input", "JOY_BTN2", "--text"))
    Assert-True ($mbDup.ExitCode -ne 0) "the main input again must be refused."
    # The main input set to what is an extra input already: the relation has it once (a tester's axis was there twice).
    $mbTwice = Join-Path $tempDir "multi-bind-twice.pr0file"
    Copy-Item -LiteralPath $mbProfile -Destination $mbTwice
    $mbSame = Run-Engine @("--profile", $mbTwice, "--remap-missing-devices", "false", "binds", "set", "Pitch", "--device", $mbB, "--input", "JOY_Y", "--text")
    Assert-True ($mbSame.ExitCode -eq 0) ("binds set to an extra input failed: " + $mbSame.Output)
    Assert-Match (Run-Engine @("--profile", $mbTwice, "--remap-missing-devices", "false", "binds", "extra", "list", "Pitch", "--text")).Output "(?s)1 \(main\): .*JOY_Y(?!.*JOY_Y)" "an input that became the main input must not stay an extra input."
    $mbList = Run-Engine @("--profile", $mbProfile, "--remap-missing-devices", "false", "binds", "list", "--text")
    Assert-Match $mbList.Output ("\+ input 2: device=" + [regex]::Escape($mbB) + " \| input=JOY_BTN2 \| modifiers\(1\)=RShift") "binds list should list the extra input with its modifier."
    $mbShow = Run-Engine @("--profile", $mbProfile, "--remap-missing-devices", "false", "relations", "show", "Pitch", "--text")
    Assert-Match $mbShow.Output "More inputs: 1" "relations show should count the extra inputs."
    Assert-Match $mbShow.Output "tuning=false/0.2/1/1/0" "the extra axis input keeps its own dead zone."
    $mbTune = Run-Engine ($mbOn + @("binds", "tuning", "set", "Pitch", "--bind", "2", "--scope", "game:DCS", "--curvature", "0.4", "--text"))
    Assert-True ($mbTune.ExitCode -eq 0) ("binds tuning --bind 2 failed: " + $mbTune.Output)
    $mbTuneShow = Run-Engine @("--profile", $mbProfile, "--remap-missing-devices", "false", "binds", "tuning", "show", "Pitch", "--text")
    Assert-NotMatch $mbTuneShow.Output "game:DCS" "binds tuning --bind 2 must leave the main bind's scopes alone."

    # History: the add is one version; undo takes it out, redo brings it back.
    $mbAdd3 = Run-Engine ($mbOn + @("binds", "extra", "add", "Weapon Release", "--device", $mbB, "--input", "JOY_BTN9", "--text"))
    Assert-True ($mbAdd3.ExitCode -eq 0) ("third input failed: " + $mbAdd3.Output)
    $mbUndo = Run-Engine @("--profile", $mbProfile, "--remap-missing-devices", "false", "profile", "history", "undo", "--text")
    Assert-True ($mbUndo.ExitCode -eq 0) ("history undo failed: " + $mbUndo.Output)
    Assert-NotMatch (Run-Engine @("--profile", $mbProfile, "--remap-missing-devices", "false", "binds", "list", "--text")).Output "JOY_BTN9" "undo should take the added input out."
    Assert-True ((Run-Engine @("--profile", $mbProfile, "--remap-missing-devices", "false", "profile", "history", "redo", "--text")).ExitCode -eq 0) "history redo failed."
    Assert-Match (Run-Engine @("--profile", $mbProfile, "--remap-missing-devices", "false", "binds", "list", "--text")).Output "input 3: device=.*JOY_BTN9" "redo should bring input 3 back."
    $mbMove = Run-Engine ($mbOn + @("binds", "extra", "move", "Weapon Release", "3", "--to", "2", "--text"))
    Assert-Match $mbMove.Output "2: .*JOY_BTN9" "move --to 2 should reorder the extra inputs."
    $mbRemove = Run-Engine @("--profile", $mbProfile, "--remap-missing-devices", "false", "binds", "extra", "remove", "Weapon Release", "2", "--text")
    Assert-True ($mbRemove.ExitCode -eq 0) ("binds extra remove (setting off) failed: " + $mbRemove.Output)
    Assert-NotMatch $mbRemove.Output "(?m)^  \d+: .*JOY_BTN9" "remove 2 should take the moved input out."

    # Checks: the own extra input is no conflict; a second relation on it is.
    $mbConf = Run-Engine ($mbOn + @("relations", "conflicts", "--text"))
    Assert-Match $mbConf.Output "Inputs that do two things: 0" "a relation's own extra input must not be a conflict."
    $mbOther = Run-Engine @("--profile", $mbProfile, "--remap-missing-devices", "false", "relations", "add", "Pickle", "--button", "--node", "DCS:d3001pnilu3001cd2vd1vpnilvunil:F-16C_50", "--device", $mbB, "--input", "JOY_BTN2", "--modifier", "RShift", "--text")
    Assert-True ($mbOther.ExitCode -eq 0) ("relations add Pickle failed: " + $mbOther.Output)
    $mbConf2 = Run-Engine ($mbOn + @("relations", "conflicts", "--text"))
    Assert-Match $mbConf2.Output "Inputs that do two things: 1" "another relation on the extra input must be a conflict."
    $mbValidate = Run-Engine ($mbOn + @("profile", "validate", "--text"))
    Assert-Match $mbValidate.Output "Button Item key found in multiple Relation" "profile validate should name the collision."
    Assert-NotMatch (Run-Engine @("--multi-bind", "off", "--profile", $mbProfile, "--remap-missing-devices", "false", "relations", "conflicts", "--text")).Output "Inputs that do two things: 1" "with --multi-bind off the extra input is not checked."
    Assert-True ((Run-Engine @("--profile", $mbProfile, "--remap-missing-devices", "false", "relations", "mass", "delete", "--relation", "Pickle")).ExitCode -eq 0) "deleting Pickle failed."

    # DCS: off = main bind only plus one note; on = both device files; the .jp brings the extra input back.
    $mbPreviousAssume = $env:JOYPRO_TEST_ASSUME_INSTALLED
    $env:JOYPRO_TEST_ASSUME_INSTALLED = "1"
    try {
        foreach ($mbMode in @("off", "on")) {
            $mbSg = Join-Path $mbDir ("dcs-" + $mbMode)
            New-Item -ItemType Directory -Force -Path (Join-Path $mbSg "Config\Input") | Out-Null
            $mbExport = Run-Engine @("--multi-bind", $mbMode, "--profile", $mbProfile, "--remap-missing-devices", "false", "dcs", "export", $mbSg, "--mode", "add", "--text")
            Assert-True ($mbExport.ExitCode -eq 0) ("dcs export (" + $mbMode + ") failed: " + $mbExport.Output)
            $mbBFile = Join-Path $mbSg "Config\Input\F-16C_50\joystick\MOZA AB9 Base {BBBBBBBB-2222-0000-0000-000000000001}.diff.lua"
            if ($mbMode -eq "off") {
                Assert-True (-not (Test-Path $mbBFile)) "with the setting off the extra input's device gets no file."
                Assert-Match $mbExport.Output "extra input\(s\) of 2 relation\(s\) were not exported to DCS" "the export should name the extra inputs it left out."
            }
            else {
                Assert-True (Test-Path $mbBFile) "with the setting on the extra input's device gets its file."
                $mbLua = [System.IO.File]::ReadAllText($mbBFile)
                Assert-Match $mbLua "JOY_BTN2" "the extra button should be in the device's file."
                Assert-Match $mbLua "RShift" "the extra button keeps its modifier."
            }
        }
        $mbBack = Join-Path $mbDir "back.pr0file"
        Assert-True ((Run-Engine @("profile", "new", $mbBack)).ExitCode -eq 0) "profile new (re-import) failed."
        $mbImport = Run-Engine @("--multi-bind", "on", "--profile", $mbBack, "--remap-missing-devices", "false", "dcs", "import", (Join-Path $mbDir "dcs-on"), "--only-connected", "false", "--text")
        Assert-True ($mbImport.ExitCode -eq 0) ("dcs import failed: " + $mbImport.Output)
        $mbBackList = Run-Engine @("--profile", $mbBack, "--remap-missing-devices", "false", "binds", "list", "--text")
        Assert-Match $mbBackList.Output ("(?m)^Weapon Release \| type=button \| device=" + [regex]::Escape($mbA)) "the re-import should keep Weapon Release on device A."
        Assert-Match $mbBackList.Output ("\+ input 2: device=" + [regex]::Escape($mbB) + " \| input=JOY_BTN2 \| modifiers\(1\)=RShift") "the re-import should give the extra input back."
        Assert-NotMatch $mbBackList.Output "Weapon Release__" "the extra input must not become a copied relation."
        $mbBackOff = Join-Path $mbDir "back-off.pr0file"
        Assert-True ((Run-Engine @("profile", "new", $mbBackOff)).ExitCode -eq 0) "profile new (re-import off) failed."
        Assert-True ((Run-Engine @("--multi-bind", "off", "--profile", $mbBackOff, "--remap-missing-devices", "false", "dcs", "import", (Join-Path $mbDir "dcs-on"), "--only-connected", "false", "--text")).ExitCode -eq 0) "dcs import (off) failed."
        Assert-NotMatch (Run-Engine @("--profile", $mbBackOff, "--remap-missing-devices", "false", "binds", "list", "--text")).Output "\+ input 2" "with the setting off the import makes no extra inputs."

        # Star Citizen keeps one joystick input per action: the main bind and a warning per relation.
        $mbSc = Join-Path $mbDir "sc"
        New-Item -ItemType Directory -Force -Path $mbSc | Out-Null
        Copy-Item (Join-Path $engineDir "tests\smoke\fixtures\starcitizen\actionmaps.xml") (Join-Path $mbSc "actionmaps.xml") -Force
        $mbScExport = Run-Engine ($mbOn + @("starcitizen", "export", $mbSc, "--mode", "clean", "--text"))
        Assert-Match $mbScExport.Output "Star Citizen keeps one joystick input per action: relation 'Weapon Release' was exported with its main input only" "Star Citizen should name the relation whose extra input it cannot hold."
    }
    finally {
        $env:JOYPRO_TEST_ASSUME_INSTALLED = $mbPreviousAssume
    }

    # Join inputs: two relations doing the same on other inputs become one with two inputs (preview first).
    $mbJoin = Join-Path $mbDir "join.pr0file"
    Assert-True ((Run-Engine @("profile", "new", $mbJoin)).ExitCode -eq 0) "profile new (join) failed."
    foreach ($mbRel in @(@("Gear", $mbA, "JOY_BTN5"), @("Gear (2)", $mbB, "JOY_BTN5"))) {
        Assert-True ((Run-Engine @("--profile", $mbJoin, "--remap-missing-devices", "false", "relations", "add", $mbRel[0], "--button", "--node", "DCS:d68pnilunilcdnilvdnilvpnilvunil:F-16C_50", "--device", $mbRel[1], "--input", $mbRel[2], "--text")).ExitCode -eq 0) ("relations add " + $mbRel[0] + " failed.")
    }
    $mbJoinPreview = Run-Engine @("--profile", $mbJoin, "--remap-missing-devices", "false", "relations", "join-inputs", "--text")
    Assert-Match $mbJoinPreview.Output "Would join: 1" "join-inputs should find the two relations."
    $mbJoinApply = Run-Engine @("--multi-bind", "on", "--profile", $mbJoin, "--remap-missing-devices", "false", "relations", "join-inputs", "--apply", "--text")
    Assert-Match $mbJoinApply.Output "Relations removed: 1, inputs added: 1" "join-inputs --apply should keep one relation with two inputs."
    $mbJoinList = Run-Engine @("--profile", $mbJoin, "--remap-missing-devices", "false", "binds", "list", "--text")
    Assert-Match $mbJoinList.Output "Binds: 1" "one relation should be left."

    # Copy to another device: the preview changes nothing; apply adds B's inputs as extra inputs (one version).
    $mbCopy = Join-Path $mbDir "copy.pr0file"
    Copy-Item $mbBase $mbCopy -Force
    $mbCopyBefore = [System.IO.File]::ReadAllBytes($mbCopy)
    $mbCopyDry = Run-Engine @("--profile", $mbCopy, "--remap-missing-devices", "false", "devices", "copy-to", $mbA, $mbB, "--dry-run", "--text")
    Assert-True ($mbCopyDry.ExitCode -eq 0) ("devices copy-to --dry-run failed: " + $mbCopyDry.Output)
    Assert-Match $mbCopyDry.Output "Would copy 2 input\(s\)" "the preview should count both inputs."
    Assert-True ([Convert]::ToBase64String($mbCopyBefore) -eq [Convert]::ToBase64String([System.IO.File]::ReadAllBytes($mbCopy))) "the preview must not change the profile."
    $mbCopyOff = Run-Engine @("--multi-bind", "off", "--profile", $mbCopy, "--remap-missing-devices", "false", "devices", "copy-to", $mbA, $mbB, "--text")
    Assert-True ($mbCopyOff.ExitCode -ne 0) "devices copy-to must be refused with --multi-bind off."
    $mbCopyApply = Run-Engine @("--multi-bind", "on", "--profile", $mbCopy, "--remap-missing-devices", "false", "devices", "copy-to", $mbA, $mbB, "--text")
    Assert-Match $mbCopyApply.Output "Copied 2 input\(s\)" "copy-to should add both inputs."
    $mbCopyList = Run-Engine @("--profile", $mbCopy, "--remap-missing-devices", "false", "binds", "list", "--text")
    Assert-Match $mbCopyList.Output ("Pitch .*\r?\n\s+\+ input 2: device=" + [regex]::Escape($mbB) + " \| input=JOY_Y") "Pitch should be on B's JOY_Y too."
    Assert-Match $mbCopyList.Output ("Weapon Release .*\r?\n\s+\+ input 2: device=" + [regex]::Escape($mbB) + " \| input=JOY_BTN2") "Weapon Release should be on B's BTN 2 too."
    $mbCopyAgain = Run-Engine @("--multi-bind", "on", "--profile", $mbCopy, "--remap-missing-devices", "false", "devices", "copy-to", $mbA, $mbB, "--dry-run", "--text")
    Assert-Match $mbCopyAgain.Output "Would copy 0 input\(s\).*2 already there" "a second copy finds both inputs there."
    $mbHistory = Run-Engine @("--profile", $mbCopy, "--remap-missing-devices", "false", "profile", "history", "undo", "--text")
    Assert-True ($mbHistory.ExitCode -eq 0) ("undo of the copy failed: " + $mbHistory.Output)
    Assert-NotMatch (Run-Engine @("--profile", $mbCopy, "--remap-missing-devices", "false", "binds", "list", "--text")).Output "\+ input 2" "one undo takes the whole copy back."

    # Clearing the main bind: the next input becomes the relation's bind.
    $mbClear = Join-Path $mbDir "clear.pr0file"
    Copy-Item $mbCopy $mbClear -Force
    Assert-True ((Run-Engine @("--multi-bind", "on", "--profile", $mbClear, "--remap-missing-devices", "false", "binds", "extra", "add", "Weapon Release", "--device", $mbB, "--input", "JOY_BTN7")).ExitCode -eq 0) "add for the clear check failed."
    Assert-True ((Run-Engine @("--profile", $mbClear, "--remap-missing-devices", "false", "binds", "clear", "Weapon Release")).ExitCode -eq 0) "binds clear failed."
    Assert-Match (Run-Engine @("--profile", $mbClear, "--remap-missing-devices", "false", "binds", "list", "--text")).Output ("(?m)^Weapon Release \| type=button \| device=" + [regex]::Escape($mbB) + " \| input=JOY_BTN7") "after clear the extra input should be the bind."
    # Removing every extra input gives the bytes of a profile that never had one.
    $mbStrip = Join-Path $mbDir "strip.pr0file"
    Copy-Item $mbBase $mbStrip -Force
    Assert-True ((Run-Engine @("--multi-bind", "on", "--profile", $mbStrip, "--remap-missing-devices", "false", "binds", "extra", "add", "Pitch", "--device", $mbB, "--input", "JOY_Y")).ExitCode -eq 0) "add for the strip check failed."
    Assert-True ((Run-Engine @("--profile", $mbStrip, "--remap-missing-devices", "false", "binds", "extra", "remove", "Pitch", "--all")).ExitCode -eq 0) "remove --all failed."
    $mbStripSaved = Join-Path $mbDir "strip-saved.pr0file"
    Assert-True ((Run-Engine @("--profile", $mbStrip, "--remap-missing-devices", "false", "profile", "save", $mbStripSaved)).ExitCode -eq 0) "profile save (strip) failed."
    Assert-True (-not ([System.Text.Encoding]::ASCII.GetString([System.IO.File]::ReadAllBytes($mbStripSaved)).Contains("ExtraBinds"))) "a profile whose extra inputs were all removed must not carry the member."
    # On by default changes nothing for a profile without extra inputs: load + save gives the bytes of --multi-bind off.
    $mbSavedOff = Join-Path $mbDir "base-saved-off.pr0file"
    Assert-True ((Run-Engine @("--multi-bind", "off", "--profile", $mbBase, "--remap-missing-devices", "false", "profile", "save", $mbSavedOff)).ExitCode -eq 0) "profile save (off) failed."
    Assert-True ([Convert]::ToBase64String([System.IO.File]::ReadAllBytes($mbBaseSaved)) -eq [Convert]::ToBase64String([System.IO.File]::ReadAllBytes($mbSavedOff))) "a profile without extra inputs must save byte for byte the same with multi-bind on and off."

    # binds unbind: an extra input on the given device and input goes, the main bind stays.
    $mbUnbind = Join-Path $mbDir "unbind.pr0file"
    Copy-Item $mbBase $mbUnbind -Force
    Assert-True ((Run-Engine @("--profile", $mbUnbind, "--remap-missing-devices", "false", "binds", "extra", "add", "Weapon Release", "--device", $mbB, "--input", "JOY_BTN6")).ExitCode -eq 0) "add for the unbind check failed."
    $mbUnbindRun = Run-Engine @("--profile", $mbUnbind, "--remap-missing-devices", "false", "binds", "unbind", "--device", $mbB, "--input", "JOY_BTN6", "--text")
    Assert-True ($mbUnbindRun.ExitCode -eq 0) ("binds unbind of an extra input failed: " + $mbUnbindRun.Output)
    $mbUnbindList = (Run-Engine @("--profile", $mbUnbind, "--remap-missing-devices", "false", "binds", "list", "--text")).Output
    Assert-NotMatch $mbUnbindList "JOY_BTN6" "binds unbind should take the extra input out."
    Assert-Match $mbUnbindList ("(?m)^Weapon Release \| type=button \| device=" + [regex]::Escape($mbA) + " \| input=JOY_BTN2") "binds unbind of an extra input keeps the main bind."

    # binds modifier rename: the extra inputs' modifier is renamed too (else the old name comes back from them).
    $mbRename = Join-Path $mbDir "rename.pr0file"
    Copy-Item $mbBase $mbRename -Force
    Assert-True ((Run-Engine @("--profile", $mbRename, "--remap-missing-devices", "false", "binds", "extra", "add", "Weapon Release", "--device", $mbB, "--input", "JOY_BTN3", "--modifier", "RShift")).ExitCode -eq 0) "add for the rename check failed."
    $mbRenameRun = Run-Engine @("--profile", $mbRename, "--remap-missing-devices", "false", "binds", "modifier", "rename", "RShift", "Pinky", "--text")
    Assert-True ($mbRenameRun.ExitCode -eq 0) ("binds modifier rename failed: " + $mbRenameRun.Output)
    $mbRenameList = (Run-Engine @("--profile", $mbRename, "--remap-missing-devices", "false", "binds", "list", "--text")).Output
    Assert-Match $mbRenameList "input=JOY_BTN3 \| modifiers\(1\)=Pinky" "the extra input's modifier should be renamed."
    Assert-NotMatch $mbRenameList "modifiers\(1\)=RShift" "the old modifier name must be gone."

    # A new input works with the main input's modifiers (a tester's second stick lost them without a word in 2.7.15: its
    # button then ran two relations at once); --copy-modifiers false and --modifier say otherwise.
    $mbMods = Join-Path $mbDir "modifiers.pr0file"
    Copy-Item $mbBase $mbMods -Force
    $mbM = @("--profile", $mbMods, "--remap-missing-devices", "false")
    $mbKey = "RShift$([char]0xA7)Keyboard$([char]0xA7)RightShift$([char]0xA7)False"
    Assert-True ((Run-Engine ($mbM + @("binds", "modifier", "add", "Weapon Release", $mbKey))).ExitCode -eq 0) "modifier add for the copy check failed."
    $mbTake = Run-Engine ($mbM + @("binds", "extra", "add", "Weapon Release", "--device", $mbB, "--input", "JOY_BTN2", "--text"))
    Assert-Match $mbTake.Output "with RShift, as the main input" "binds extra add should say that the modifier came along."
    Assert-Match $mbTake.Output "2: .*JOY_BTN2 \| modifiers=RShift" "a new input should have the main input's modifier."
    $mbBare = Run-Engine ($mbM + @("binds", "extra", "add", "Weapon Release", "--device", $mbB, "--input", "JOY_BTN3", "--copy-modifiers", "false", "--text"))
    Assert-Match $mbBare.Output "3: .*JOY_BTN3 \| modifiers=<none>" "--copy-modifiers false should add the input without modifiers."
    $mbOwn = Run-Engine ($mbM + @("binds", "extra", "add", "Weapon Release", "--device", $mbB, "--input", "JOY_BTN4", "--modifier", "Other", "--text"))
    Assert-Match $mbOwn.Output "4: .*JOY_BTN4 \| modifiers=Other" "--modifier should win over the main input's modifiers."
    Assert-Match (Run-Engine ($mbM + @("binds", "extra", "set", "Weapon Release", "3", "--copy-modifiers", "true", "--text"))).Output "3: .*JOY_BTN3 \| modifiers=RShift" "extra set --copy-modifiers true should give the input the main input's modifiers."
    # binds modifier --bind: one input, every input, none that exists.
    Assert-True ((Run-Engine ($mbM + @("binds", "modifier", "remove", "Weapon Release", "RShift", "--bind", "3"))).ExitCode -eq 0) "modifier remove --bind 3 failed."
    $mbOne = (Run-Engine ($mbM + @("binds", "extra", "list", "Weapon Release", "--text"))).Output
    Assert-Match $mbOne "(?s)1 \(main\): [^\r\n]*modifiers=RShift.*3: [^\r\n]*modifiers=<none>" "modifier remove --bind 3 should change input 3 only."
    Assert-True ((Run-Engine ($mbM + @("binds", "modifier", "remove", "Weapon Release", "--all", "--bind", "all"))).ExitCode -eq 0) "modifier remove --all --bind all failed."
    Assert-NotMatch (Run-Engine ($mbM + @("binds", "extra", "list", "Weapon Release", "--text"))).Output "RShift|Other" "modifier remove --bind all should change every input."
    Assert-True ((Run-Engine ($mbM + @("binds", "modifier", "add", "Weapon Release", "RShift", "--bind", "9"))).ExitCode -ne 0) "an input that does not exist must be refused."

    # Two relations that do exactly the same on two devices: the check names the relation they can become; joined, each
    # input keeps its modifier.
    $mbPair = Join-Path $mbDir "pair.pr0file"
    Copy-Item $mbBase $mbPair -Force
    $mbP = @("--profile", $mbPair, "--remap-missing-devices", "false")
    Assert-True ((Run-Engine ($mbP + @("relations", "item", "remove", "Weapon Release", "--game", "StarCitizen", "--id", "v_attack1_group1"))).ExitCode -eq 0) "item remove for the pair check failed."
    Assert-True ((Run-Engine ($mbP + @("relations", "add", "Weapon Release (stick B)", "--button", "--node", "DCS:d3001pnilu3001cd2vd1vpnilvunil:F-16C_50", "--device", $mbB, "--input", "JOY_BTN2"))).ExitCode -eq 0) "relations add for the pair check failed."
    foreach ($mbName in @("Weapon Release", "Weapon Release (stick B)")) { Assert-True ((Run-Engine ($mbP + @("binds", "modifier", "add", $mbName, $mbKey))).ExitCode -eq 0) "modifier add for the pair check failed." }
    Assert-Match (Run-Engine ($mbP + @("relations", "duplicates"))).Output '"JoinInto":\s*"Weapon Release"' "the check should name the relation that can take both inputs."
    Assert-True ((Run-Engine ($mbP + @("relations", "join-inputs", "--relation", "Weapon Release", "--apply"))).ExitCode -eq 0) "join-inputs of the pair failed."
    Assert-Match (Run-Engine ($mbP + @("binds", "extra", "list", "Weapon Release", "--text"))).Output "(?s)1 \(main\): [^\r\n]*modifiers=RShift.*2: [^\r\n]*JOY_BTN2 \| modifiers=RShift" "each joined input should keep its modifier."

    # devices remove: an extra input on the removed device goes; a main bind on it gives way to the next input.
    $mbRemoveDev = Join-Path $mbDir "remove-device.pr0file"
    Copy-Item $mbBase $mbRemoveDev -Force
    Assert-True ((Run-Engine @("--profile", $mbRemoveDev, "--remap-missing-devices", "false", "binds", "extra", "add", "Weapon Release", "--device", $mbB, "--input", "JOY_BTN4")).ExitCode -eq 0) "add for the device remove check failed."
    Assert-True ((Run-Engine @("--profile", $mbRemoveDev, "--remap-missing-devices", "false", "binds", "extra", "add", "Pitch", "--device", $mbB, "--input", "JOY_X")).ExitCode -eq 0) "add (axis) for the device remove check failed."
    $mbRemoveRun = Run-Engine @("--profile", $mbRemoveDev, "--remap-missing-devices", "false", "devices", "remove", $mbA, "--confirm", "false", "--text")
    Assert-True ($mbRemoveRun.ExitCode -eq 0) ("devices remove failed: " + $mbRemoveRun.Output)
    $mbRemoveList = (Run-Engine @("--profile", $mbRemoveDev, "--remap-missing-devices", "false", "binds", "list", "--text")).Output
    Assert-Match $mbRemoveList ("(?m)^Weapon Release \| type=button \| device=" + [regex]::Escape($mbB) + " \| input=JOY_BTN4") "the extra input should become the main bind when its device is removed."
    Assert-Match $mbRemoveList ("(?m)^Pitch \| type=axis \| device=" + [regex]::Escape($mbB) + " \| input=JOY_X") "the axis' extra input should become its main bind."
    Assert-NotMatch $mbRemoveList "\+ input 2" "no extra input is left after the promotion."
    Assert-NotMatch $mbRemoveList ([regex]::Escape($mbA)) "nothing of the removed device is left."
    $mbRemoveB = Run-Engine @("--profile", $mbRemoveDev, "--remap-missing-devices", "false", "binds", "extra", "add", "Weapon Release", "--device", $mbA, "--input", "JOY_BTN1")
    Assert-True ($mbRemoveB.ExitCode -eq 0) ("add back on A failed: " + $mbRemoveB.Output)
    Assert-True ((Run-Engine @("--profile", $mbRemoveDev, "--remap-missing-devices", "false", "devices", "remove", $mbA, "--confirm", "false", "--text")).ExitCode -eq 0) "devices remove (extra only) failed."
    Assert-NotMatch (Run-Engine @("--profile", $mbRemoveDev, "--remap-missing-devices", "false", "binds", "list", "--text")).Output "\+ input 2" "an extra input on the removed device goes."
}
finally {
    $env:JOYPRO_DATA_DIR = $mbPreviousData
    $env:JOYPRO_FAKE_DEVICES = $mbPreviousFake
}
