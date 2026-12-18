using JoyPro.Gui.ViewModels;
using Xunit;

namespace JoyPro.Gui.Tests;

/// <summary>The line an import shows when it brought a game's virtual joystick back (EngineVJoy.FinishRestore).</summary>
public class VirtualJoystickImportNoteTests
{
    [Fact]
    public void NoteText_SaysWhatCameBackAndNothingForOtherImports()
    {
        MainWindowViewModel model = new(loadPersistedUiSettings: false);
        string back = model.VirtualJoystickNoteText("Warnings:\r\n  - DCS World was exported with the virtual joystick: its mode, 8 mapped input(s) and 1 virtual function(s) are back in this profile, and the binds are on your own devices again.\r\n");
        Assert.StartsWith("DCS World was exported with the virtual joystick. It is back in this profile", back);
        string kept = model.VirtualJoystickNoteText("{\"Warnings\":[\n\"DCS World was exported with the virtual joystick from another profile. The binds are on your own devices again; this profile keeps DCS World without the virtual joystick (Virtual Joystick page to change it).\"]}");
        Assert.Contains("this profile keeps DCS World without the virtual joystick", kept);
        Assert.Equal(string.Empty, model.VirtualJoystickNoteText("Relations: 12\r\nWarnings:\r\n  - something else\r\n"));
        model.VirtualJoystickImportNote = back;
        model.CloseVirtualJoystickImportNoteCommand.Execute(null);
        Assert.Equal(string.Empty, model.VirtualJoystickImportNote);
    }
}
