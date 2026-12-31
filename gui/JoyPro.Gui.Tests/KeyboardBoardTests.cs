using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using JoyPro.DeviceReference;
using Xunit;

namespace JoyPro.Gui.Tests;

// The keyboards and the mouse of keyboards.json, their labels, the states of the keys and the texts on them.
public sealed class KeyboardBoardTests
{
    public static IEnumerable<object[]> Boards() =>
        from size in KeyboardBoards.Sizes.Select(s => s.Key)
        from shape in new[] { "iso", "ansi" }
        from narrow in new[] { false, true }
        select new object[] { size, shape, narrow };

    [Theory]
    [MemberData(nameof(Boards))]
    public void EveryBoardHasEachKeyOnceWithoutOverlaps(string size, string shape, bool narrow)
    {
        KeyboardBoard board = KeyboardBoards.Board(size, shape, narrow);
        Assert.Equal(board.Parts.Count, board.Parts.Select(p => p.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        foreach (string key in new[] { "Escape", "A", "Z", "D1", "D0", "Tab", "Return", "Backspace", "Space", "LeftShift", "RightShift", "LeftControl", "LeftAlt", "Comma", "Period", "Minus", "Backslash" })
            Assert.True(board.Part(key) != null, size + " " + shape + ": " + key);
        Assert.Equal(shape == "iso", board.Part("Oem102") != null);
        Assert.Equal(shape == "iso", board.Part("Return")!.HasSecond);
        if (size != "60")
            Assert.NotNull(board.Part("UpArrow"));
        if (size == "full")
            Assert.True(board.Part("NumberPad5") != null && board.Part("NumberPadEnter") != null && board.Parts.Count >= 104);
        // A point in the middle of a key belongs to that key alone.
        foreach (KeyPart part in board.Parts)
        {
            Assert.True(part.X >= 0 && part.Y >= 0 && part.X + part.W <= board.Width + 0.001, part.Id);
            Assert.Single(board.Parts, p => p.Contains(part.X + part.W / 2, part.Y + part.H / 2));
        }
    }

    [Fact]
    public void SmallScreensPutTheNumberBlockBelow()
    {
        KeyboardBoard wide = KeyboardBoards.Board("full", "iso", false), narrow = KeyboardBoards.Board("full", "iso", true);
        Assert.True(narrow.Width < wide.Width * 0.75 && narrow.Height > wide.Height);
        Assert.Equal(wide.Parts.Select(p => p.Id).Order(), narrow.Parts.Select(p => p.Id).Order());
    }

    [Theory]
    [InlineData("de", "Y", "Z")]
    [InlineData("de", "Z", "Y")]
    [InlineData("de", "Semicolon", "Ö")]
    [InlineData("de", "Delete", "Entf")]
    [InlineData("de", "LeftControl", "Strg")]
    [InlineData("fr", "Q", "A")]
    [InlineData("fr", "A", "Q")]
    [InlineData("fr", "D1", "1")]
    [InlineData("us", "Y", "Y")]
    [InlineData("us", "Semicolon", ";")]
    [InlineData("uk", "LeftControl", "Ctrl")]
    public void KeysHaveTheLabelsOfTheLayout(string layout, string key, string label) => Assert.Equal(label, KeyboardBoards.Labels(layout).Of(key));

    [Fact]
    public void EveryLayoutLabelsEveryKey()
    {
        KeyboardBoard board = KeyboardBoards.Board("full", "iso", false);
        foreach (KeyValuePair<string, string> layout in KeyboardBoards.Layouts)
        {
            KeyLabels labels = KeyboardBoards.Labels(layout.Key);
            Assert.True(labels.Shape is "iso" or "ansi");
            foreach (KeyPart part in board.Parts)
                Assert.True(labels.Of(part.Id).Length is > 0 and <= 10, layout.Key + " " + part.Id + ": '" + labels.Of(part.Id) + "'");
        }
        Assert.Equal("ansi", KeyboardBoards.Labels("us").Shape);
        Assert.Equal("iso", KeyboardBoards.Labels("de").Shape);
        // Whatever Windows has: every key has a label.
        KeyLabels windows = KeyboardBoards.Labels(KeyboardBoards.Automatic);
        Assert.All(board.Parts, p => Assert.True(windows.Of(p.Id).Length > 0));
    }

    [Theory]
    [InlineData("NumPad1", "NumberPad1")]
    [InlineData("numberpad1", "NumberPad1")]
    [InlineData("LCtrl", "LeftControl")]
    [InlineData("RAlt", "RightAlt")]
    [InlineData("1", "D1")]
    [InlineData("a", "A")]
    [InlineData("Enter", "Return")]
    [InlineData("mouse_btn1", "MOUSE_BTN1")]
    [InlineData("Unknown key", "Unknown key")]
    public void AKeyHasOneIdInEverySpelling(string spelling, string id) => Assert.Equal(id, KeyboardBoards.Canonical(spelling));

    // The names DCS writes (engine/KeyboardKeyNames.cs) all lead to a key of the drawing.
    [Fact]
    public void DcsNamesAreKeysOfTheDrawing()
    {
        string? root = AppContext.BaseDirectory;
        while (root != null && !File.Exists(Path.Combine(root, "engine", "KeyboardKeyNames.cs")))
            root = Path.GetDirectoryName(root);
        Assert.NotNull(root);
        string source = File.ReadAllText(Path.Combine(root, "engine", "KeyboardKeyNames.cs"));
        HashSet<string> keys = KeyboardBoards.Board("full", "iso", false).Parts.Select(p => p.Id).ToHashSet();
        int found = 0;
        foreach (Match pair in Regex.Matches(source, "\\{\\s*\"(?<a>[^\"]+)\"\\s*,\\s*\"(?<b>[^\"]+)\"\\s*\\}"))
        {
            string a = KeyboardBoards.Canonical(Regex.Unescape(pair.Groups["a"].Value)), b = KeyboardBoards.Canonical(Regex.Unescape(pair.Groups["b"].Value));
            if (!keys.Contains(a) && !keys.Contains(b))
                continue;
            Assert.True(a == b, pair.Value + " -> " + a + " / " + b);
            found++;
        }
        Assert.True(found > 40, "only " + found + " pairs read");
    }

    private static KeyCell Cell(IEnumerable<KeyUse> uses, IEnumerable<SheetGameUse> game, string key, params string[]? slots)
    {
        KeyboardModifiers modifiers = new();
        modifiers.Add("LCtrl", "Keyboard", "LCtrl");
        modifiers.Add("Right Alt", "Keyboard", "RAlt");
        modifiers.Add("Shift A", "Stick", "JOY_BTN4");
        return KeyboardSheet.Build(KeyboardBoards.Board("full", "iso", false), KeyboardBoards.Labels("us"), uses, game, modifiers, slots).Single(c => c.Part.Id == key);
    }

    private static KeyUse Use(string keys, string title) => new() { Key = keys.Split('+')[^1], Modifiers = [.. keys.Split('+')[..^1]], Title = title, Relation = title };

    private static SheetGameUse Game(string keys, string title, string relation = "") => new() { Key = keys.Split('+')[^1], Modifiers = [.. keys.Split('+')[..^1]], Title = title, Relation = relation, Game = "DCS" };

    [Fact]
    public void AKeyIsFreeBoundUsedByTheGameOrBoth()
    {
        KeyUse[] uses = [Use("G", "Gear"), Use("LCtrl+G", "Gear, emergency"), Use("Shift A+G", "Hook")];
        SheetGameUse[] game = [Game("G", "Landing gear lever"), Game("H", "HUD"), Game("Ctrl+K", "Kneeboard")];
        Assert.Equal(KeyState.Conflict, Cell(uses, game, "G", []).State);
        Assert.Equal(KeyState.Game, Cell(uses, game, "H", []).State);
        Assert.Equal(KeyState.Free, Cell(uses, game, "K", []).State);
        // Another combination is another bind.
        Assert.Equal(KeyState.Profile, Cell(uses, game, "G", "Ctrl").State);
        Assert.Equal("Gear, emergency", Cell(uses, game, "G", "Ctrl").Text);
        Assert.Equal(KeyState.Game, Cell(uses, game, "K", "Ctrl").State);
        Assert.Equal("Hook", Cell(uses, game, "G", "Shift A").Text);
        Assert.Equal(KeyState.Free, Cell(uses, game, "G", "Ctrl", "Shift A").State);
        // Two more binds on the key, and every combination at once.
        Assert.Equal(2, Cell(uses, game, "G", []).More);
        Assert.Equal(3, Cell(uses, game, "G", null).Uses.Count);
        Assert.Equal(KeyState.Conflict, Cell(uses, game, "G", null).State);
    }

    [Fact]
    public void AGameBindOfTheProfileIsNoConflict()
    {
        Assert.Equal(KeyState.Profile, Cell([Use("G", "Gear")], [Game("G", "Landing gear lever", "Gear")], "G", []).State);
        // "Alt" of a game is either side; the left one of another is not the right one of the profile.
        Assert.Equal(KeyState.Conflict, Cell([Use("Right Alt+J", "Jettison")], [Game("Alt+J", "Jump")], "J", "Alt").State);
        Assert.Equal(KeyState.Profile, Cell([Use("Right Alt+J", "Jettison")], [Game("LeftAlt+J", "Jump")], "J", "Alt").State);
    }

    [Fact]
    public void HeldModifiersAreMarked()
    {
        Assert.True(Cell([], [], "LeftControl", "Ctrl").Held);
        Assert.False(Cell([], [], "LeftControl", []).Held);
        Assert.Equal("Right Alt", Cell([], [], "RightAlt", []).ModifierName);
        Assert.Equal(string.Empty, Cell([], [], "LeftControl", []).ModifierName);
    }

    [Fact]
    public void KeysASmallKeyboardLacksAreCounted()
    {
        KeyUse[] uses = [Use("NumPad1", "a"), Use("LCtrl+F5", "b"), Use("G", "c")];
        Assert.Empty(KeyboardSheet.NotOnBoard(KeyboardBoards.Board("full", "iso", false), uses));
        Assert.Equal(["a"], KeyboardSheet.NotOnBoard(KeyboardBoards.Board("tkl", "iso", false), uses).Select(u => u.Title));
        Assert.Equal(["a", "b"], KeyboardSheet.NotOnBoard(KeyboardBoards.Board("60", "iso", false), uses).Select(u => u.Title));
    }

    [Fact]
    public void TheMouseShowsRareButtonsOnlyWhenUsed()
    {
        KeyboardBoard plain = KeyboardBoards.MouseBoard(null);
        foreach (string id in new[] { "MOUSE_BTN1", "MOUSE_BTN2", "MOUSE_BTN3", "MOUSE_BTN4", "MOUSE_BTN5", "MOUSE_WHEEL_UP", "MOUSE_WHEEL_DOWN", "MOUSE_X", "MOUSE_Y", "MOUSE_WHEEL" })
            Assert.NotNull(plain.Part(id));
        Assert.Equal(["MOUSE_WHEEL", "MOUSE_X", "MOUSE_Y"], plain.Parts.Where(p => p.Axis).Select(p => p.Id).Order());
        Assert.Null(plain.Part("MOUSE_BTN8"));
        KeyboardBoard gaming = KeyboardBoards.MouseBoard(new HashSet<string> { "MOUSE_BTN8" });
        Assert.NotNull(gaming.Part("MOUSE_BTN8"));
        foreach (KeyPart part in gaming.Parts)
            Assert.Single(gaming.Parts, p => p.Contains(part.X + part.W / 2, part.Y + part.H / 2));
    }

    // ---- the text on a key ----

    private sealed class Ruler : IKeyboardSurface
    {
        public double Measure(string text, double size, bool bold) => text.Length * size * 0.5;
        public void Text(string text, double x, double y, double size, bool bold, uint color) { }
        public void Polygon(double[] points, double[] radii, uint fill, uint stroke, double thickness, bool dashed) { }
        public void Line(double x1, double y1, double x2, double y2, uint color, double thickness) { }
    }

    [Fact]
    public void ALongTextKeepsWhatTellsItApart()
    {
        foreach (string way in new[] { "Aft", "Fwd", "Left" })
        {
            KeyText fit = KeyText.Fit("Countermeasures Management Switch - " + way, 60, 33, 14, 9, 1.18, new Ruler());
            Assert.True(fit.Shortened);
            Assert.Equal("- " + way, fit.Lines[^1]);
        }
    }

    [Theory]
    [InlineData("Gear")]
    [InlineData("Countermeasures dispense")]
    [InlineData("Landing gear lever (guard, left) up/down")]
    [InlineData("Höhenrudertrimmung kopflastig")]
    [InlineData("Countermeasures Management Switch - Aft")]
    public void ATextNeverLeavesItsKey(string text)
    {
        Ruler ruler = new();
        foreach (double width in new[] { 40.0, 55, 90, 200 })
        {
            foreach (double height in new[] { 12.0, 24, 36, 60 })
            {
                KeyText fit = KeyText.Fit(text, width, height, 14, 9, 1.18, ruler);
                Assert.NotEmpty(fit.Lines);
                Assert.InRange(fit.Size, 9, 14);
                Assert.All(fit.Lines, line => Assert.True(ruler.Measure(line, fit.Size, false) <= width + 0.01, "'" + line + "' in " + width));
                Assert.True(fit.Lines.Count == 1 || fit.Lines.Count * fit.Size * 1.18 <= height + 0.6);
                if (fit.Shortened)
                    Assert.Contains(fit.Lines, line => line.EndsWith('…'));
            }
        }
        Assert.Equal([text], KeyText.Fit(text, 1000, 30, 14, 9, 1.18, ruler).Lines);
    }
}
