using JoyPro.Gui.Models;
using JoyPro.Gui.ViewModels;
using Xunit;

namespace JoyPro.Gui.Tests;

// Reports after 2.7.16: a half-typed profile path reached the engine (issue 42), "(temp)" in a new modifier's name
// (issue 44), and Import offered for games with nothing to import (the owner, 2026-12-22: ACE COMBAT 8).
public sealed class Issues2717Tests
{
    [Theory]
    [InlineData(@"C:\JoyPro2\profiles\My profile.pr0file", true)]
    [InlineData(@"I:\JoyPro2\profiles\My profile 2.pr0file", true)]
    [InlineData(@"\\server\share\My profile.pr0file", true)]
    [InlineData(@":\JoyPro2\profiles\My profile.pr0file", false)]
    [InlineData(@"C:", false)]
    [InlineData(@"C:JoyPro2\x.pr0file", false)]
    [InlineData(@"JoyPro2\x.pr0file", false)]
    [InlineData(@"C:\JoyPro2\a:b.pr0file", false)]
    [InlineData(@"", false)]
    [InlineData(null, false)]
    public void OnlyWholePaths_GoToTheEngine(string? path, bool whole)
    {
        Assert.Equal(whole, MainWindowViewModel.IsWholeFilePath(path));
    }

    [Fact]
    public void NewModifier_OnNoBindYet_SaysSo_NotTemp()
    {
        ModifierListItem pending = new("Shift", 0, string.Empty, string.Empty, "Stick", "JOY_BTN5", isPending: true);
        ModifierListItem used = new("Shift", 3, string.Empty, string.Empty, "Stick", "JOY_BTN5");

        Assert.DoesNotContain("temp", pending.DisplayName);
        Assert.StartsWith("Shift", pending.DisplayName);
        Assert.NotEqual("Shift", pending.DisplayName);
        Assert.Equal("Shift", used.DisplayName);
    }

    [Fact]
    public void Import_IsOffered_OnlyWhenTheGameHasSomethingToImport()
    {
        GameCardItem card = new("AceCombat8", "ACE COMBAT 8", "registry", "ac8", installed: true, canRefresh: true);
        // Not looked at yet: Import as always.
        Assert.True(card.ShowImport);
        Assert.False(card.ShowImportAnyway);

        // Nothing of the user's in the game: no Import, only the quiet "Import anyway".
        card.GameBinds = 0;
        Assert.False(card.ShowImport);
        Assert.True(card.ShowImportAnyway);

        card.GameBinds = 12;
        Assert.True(card.ShowImport);
        Assert.False(card.ShowImportAnyway);

        // A game JoyPro did not find: neither button (the card says why).
        GameCardItem missing = new("DCS", "DCS World", "dcs", "dcs", installed: false, canRefresh: true) { GameBinds = 0 };
        Assert.False(missing.ShowImportAnyway);
    }
}
