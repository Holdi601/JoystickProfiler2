using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.VisualTree;
using JoyPro.Gui.Localization;
using JoyPro.Gui.Models;
using JoyPro.Gui.Services;
using JoyPro.Gui.Tests.QualityGate;
using JoyPro.Gui.ViewModels;
using JoyPro.Gui.Views;
using Xunit;

namespace JoyPro.Gui.Tests;

// OpenKneeboard, a program next to the games (docs/games/openkneeboard.md), with the real engine on synthetic files: on
// the Start page only when it is installed, without "Watch for changes", never a game of the setup or of the first-start
// questions, with the profile JoyPro uses named on the card, in the settings and on the export tile; import and export
// from the app. Pictures (Light and Dark) when JOYPRO_OKB_RENDER_OUT names a folder.
[SupportedOSPlatform("windows")]
[Collection("EngineServer")]
public sealed class OpenKneeboardTests : IDisposable
{
    private const string Id = "OpenKneeboard";
    private const string DefaultProfile = "aaaaaaaa-0000-0000-0000-000000000001";
    private const string SecondProfile = "aaaaaaaa-0000-0000-0000-000000000002";

    private readonly string root = Path.Combine(Path.GetTempPath(), "JoyPro2.Gui.Tests", "okb-" + Guid.NewGuid().ToString("N"));
    private readonly Dictionary<string, string?> previous = [];
    private readonly string? engine = DuplicateFixture.EnginePath();

    private string Settings => Path.Combine(root, "user", "LocalAppData", "OpenKneeboard", "Settings");

    private string ButtonFile => Path.Combine(Settings, "Profiles", SecondProfile, "DirectInput.json");

    private string ProfileFile => Path.Combine(root, "okb.pr0file");

    public OpenKneeboardTests()
    {
        Directory.CreateDirectory(Path.Combine(root, "drive"));
        Directory.CreateDirectory(Path.Combine(root, "user"));
        if (engine == null)
            return;
        string fixtures = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(engine)!, "..", "..", "..", "tests", "fixtures"));
        Set("JOYPRO_DATA_DIR", Path.Combine(root, "data"));
        Set("JOYPRO_DEVICE_KB", "off");
        Set("JOYPRO_FAKE_DEVICES", Path.Combine(fixtures, "vjoy", "devices.tsv"));
        Set("JOYPRO_TEST_KNOWN_FOLDERS", Path.Combine(root, "user"));
        Set("JOYPRO_TEST_DRIVES", Path.Combine(root, "drive"));
        Set("JOYPRO_TEST_ASSUME_INSTALLED", null);
        Set("JOYPRO_INSTALL_DETECTION", null);
        Set("JOYPRO_TEST_IGNORE_RUNNING_GAMES", "1");
    }

    private void Set(string name, string? value)
    {
        previous[name] = Environment.GetEnvironmentVariable(name);
        Environment.SetEnvironmentVariable(name, value);
    }

    public void Dispose()
    {
        foreach (KeyValuePair<string, string?> variable in previous)
            Environment.SetEnvironmentVariable(variable.Key, variable.Value);
        EngineServerPool.StopAll();
        try
        {
            Directory.Delete(root, recursive: true);
        }
        catch (Exception)
        {
            // A file still open: the temp folder is cleaned up later.
        }
    }

    // The program in its folder, two profiles, the second one active with the synthetic buttons of the engine's tests.
    private void Install()
    {
        Write(Path.Combine(root, "user", "ProgramFiles", "OpenKneeboard", "bin", "OpenKneeboardApp.exe"), "stand-in");
        Write(Path.Combine(Settings, "Profiles.json"), "{ \"ActiveProfile\": \"{" + SecondProfile + "}\", \"DefaultProfile\": \"{" + DefaultProfile + "}\", \"Enabled\": true, \"LoopProfiles\": false, \"Profiles\": [ " +
            "{ \"Guid\": \"{" + DefaultProfile + "}\", \"Name\": \"Default\" }, { \"Guid\": \"{" + SecondProfile + "}\", \"Name\": \"Night flight\" } ] }");
        string fixtures = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(engine)!, "..", "..", "..", "tests", "fixtures"));
        Write(ButtonFile, File.ReadAllText(Path.Combine(fixtures, "openkneeboard", "DirectInput.json")));
    }

    private static void Write(string file, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }

    private MainWindowViewModel CreateVm() =>
        new(new EngineCliClient(), new AxisTuningFakeCapture(), loadPersistedUiSettings: false) { EnginePath = engine!, ProfilePath = ProfileFile };

    [Fact]
    public void NotInstalled_OnlySettingsKnowsIt()
    {
        if (engine == null)
            return;
        AvaloniaRenderThread.Run(() =>
        {
            MainWindowViewModel vm = CreateVm();
            AvaloniaRenderThread.Wait(vm.RefreshGameCardsCommand.ExecuteAsync(null));
            Assert.Contains(vm.GameCards, c => c.GameId == "DCS");
            Assert.DoesNotContain(vm.GameCards, c => c.GameId == Id);
            Assert.DoesNotContain(vm.RegistryGames, g => g.GameId == Id);
            Assert.True(vm.IsGameHidden(Id));
            // Its folder can be chosen there; it is not a hidden game of the user's.
            Assert.Contains(vm.OwnedGameInstalls, g => g.GameId == Id && g.Companion && g.NotInstalled);
            Assert.False(vm.HasHiddenGames);
            vm.BuildGameSetup(firstStart: true);
            Assert.DoesNotContain(vm.GameSetupItems, i => i.GameId == Id);
        });
    }

    [Fact]
    public void Installed_CardImportExport_AndNoGameThings()
    {
        if (engine == null)
            return;
        Install();
        string? render = Environment.GetEnvironmentVariable("JOYPRO_OKB_RENDER_OUT");
        AvaloniaRenderThread.Run(() =>
        {
            MainWindowViewModel vm = CreateVm();
            AvaloniaRenderThread.Wait(vm.RefreshGameCardsCommand.ExecuteAsync(null));
            GameCardItem card = vm.GameCards.Single(c => c.GameId == Id);
            Assert.True(card.Installed && card.Companion);
            Assert.Equal("OpenKneeboard", card.Name);
            Assert.Equal("OpenKneeboard has 2 profiles. JoyPro uses the active one, 'Night flight'. The other profiles stay as they are.", card.CompanionNote);
            // No watcher, no setup, no count as a game.
            Assert.False(card.CanWatch || card.ShowsWatch || card.Watch);
            Assert.Equal(vm.GameCards.Count(c => c.Installed) - 1, vm.InstalledGameCount);
            Assert.DoesNotContain(Id, vm.InstalledGameIds());
            Assert.DoesNotContain(vm.CreateSetupWizard().Games, g => g.GameId == Id);
            vm.BuildGameSetup(firstStart: true);
            Assert.DoesNotContain(vm.GameSetupItems, i => i.GameId == Id);
            Assert.Contains("0 of " + vm.GameInstalls.Count(g => !g.Companion) + " supported games", vm.GameInstallsStatus);
            GameInstallItem install = vm.OwnedGameInstalls.Single(g => g.GameId == Id);
            Assert.False(install.HasNote);
            Assert.Equal(card.CompanionNote, install.CompanionNote);

            // The card's import, then the export tile.
            vm.StartImportWizardCommand.Execute(card);
            AvaloniaRenderThread.Wait(vm.RunImportWizardCommand.ExecuteAsync(null));
            Assert.False(vm.ImportWizardFailed, vm.ImportWizardResult);
            Assert.Equal(5, vm.Relations.Count);
            Assert.Contains(vm.Relations, r => r.Name == "Kneeboard next page (OpenKneeboard)");
            AvaloniaRenderThread.Wait(vm.RefreshExportGamesCommand.ExecuteAsync(null));
            ExportGameItem tile = vm.ExportGames.Single(g => g.GameId == Id);
            Assert.True(tile.IsSelected && tile.CanPreview);
            Assert.Equal(card.CompanionNote, tile.CompanionNote);
            byte[] before = File.ReadAllBytes(ButtonFile);
            AvaloniaRenderThread.Wait(vm.ExportTickedGamesAsync(askFirst: false));
            Assert.False(tile.ExportFailed, tile.ExportState);
            Assert.Equal(before, File.ReadAllBytes(ButtonFile));

            foreach (string language in new[] { "de", "en" })
            {
                Loc.SetLanguage(language);
                try
                {
                    if (language == "de")
                        Assert.StartsWith("OpenKneeboard hat 2 Profile. JoyPro verwendet das aktive, 'Night flight'.", install.CompanionNote);
                    if (!string.IsNullOrWhiteSpace(render))
                        Render(render, language);
                }
                finally
                {
                    Loc.SetLanguage("en");
                }
            }
        });
    }

    // The Start page's cards, the Export page and Settings > Games, 1280 wide, Light and Dark, in the current language.
    private void Render(string folder, string language)
    {
        Directory.CreateDirectory(folder);
        MainWindowViewModel vm = CreateVm();
        AvaloniaRenderThread.Wait(vm.RefreshGameCardsCommand.ExecuteAsync(null));
        AvaloniaRenderThread.Wait(vm.RefreshRelationsCommand.ExecuteAsync(null));
        AvaloniaRenderThread.Wait(vm.RefreshExportGamesCommand.ExecuteAsync(null));
        foreach ((string theme, ThemeVariant variant) in new[] { ("light", ThemeVariant.Light), ("dark", ThemeVariant.Dark) })
        {
            Application.Current!.RequestedThemeVariant = variant;
            foreach ((UiStage stage, string name) in new[] { (UiStage.Start, "start"), (UiStage.Export, "export"), (UiStage.Settings, "settings"), (UiStage.Relations, "relations") })
            {
                vm.CurrentStage = stage;
                using HiddenWindow page = HiddenWindow.Create(new MainWindow { DataContext = vm }, new Size(1280, 900));
                foreach (Expander expander in page.Page.GetVisualDescendants().OfType<Expander>().ToList())
                {
                    if (stage == UiStage.Settings)
                        expander.IsExpanded = true;
                }
                page.Settle();
                Views.Controls.GameBadge? badge = page.Page.GetVisualDescendants().OfType<Views.Controls.GameBadge>().FirstOrDefault(b => b.GameId == Id && b.IsEffectivelyVisible);
                if (stage != UiStage.Relations)
                    Assert.True(badge != null, name + ": OpenKneeboard is not on the page.");
                badge?.BringIntoView();
                page.Settle();
                GateRender.Save(page, 1280, 900, 1, Path.Combine(folder, "openkneeboard-" + name + "-" + language + "-" + theme + ".png"));
            }
        }
    }
}
