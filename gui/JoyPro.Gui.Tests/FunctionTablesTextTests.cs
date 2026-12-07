using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using JoyPro.Setup;
using Xunit;

namespace JoyPro.Gui.Tests;

// The function tables (DB\Functions) feed text the user reads: the setup plan / review ("GameDescription" from the
// catalog's control column), JoyPro's own action names and explanations and the readable function names. Internal
// remarks (test dates, "not confirmed", TODO, guesses) belong in '#' comment lines, never in a displayed column.
public sealed class FunctionTablesTextTests
{
    private static readonly Regex InternalRemark = new(
        @"not confirmed|unconfirmed|live[- ]test|\bTODO\b|\bFIXME\b|\bTBD\b|\bverify\b|\bguess(ed|ing)?\b|\bunsure\b|\buntested\b|\(\?\)|\b20\d\d-\d\d-\d\d\b|\bowner\b|\btester\b",
        RegexOptions.IgnoreCase);

    private static string FunctionsFolder()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "JoyPro.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "EngineOnly_Runtime", "DB", "Functions");
    }

    private static IEnumerable<(int Line, string[] Parts)> Rows(string file)
    {
        string[] lines = File.ReadAllLines(file);
        for (int i = 0; i < lines.Length; i++)
            if (lines[i].Length > 0 && lines[i][0] != '#')
                yield return (i + 1, lines[i].Split('\t'));
    }

    [Theory]
    [InlineData("pad: LB from the twist (axis end, live test 2026-11-14)", true)]
    [InlineData("pad: left + right stick click together (not confirmed in game)", true)]
    [InlineData("stick: DMS left", false)]
    [InlineData("main panel: holding brake switch ON", false)]
    public void InternalRemarkPattern(string text, bool flagged)
    {
        Assert.Equal(flagged, InternalRemark.IsMatch(text));
    }

    [Fact]
    public void DisplayedColumns_CarryNoInternalRemarks()
    {
        string folder = FunctionsFolder();
        List<string> faults = new();
        foreach (string file in Directory.GetFiles(folder, "*.tsv", SearchOption.AllDirectories))
        {
            string name = Path.GetRelativePath(folder, file);
            bool gameTable = Path.GetDirectoryName(file) == folder && !name.EndsWith(".rejected.tsv", StringComparison.OrdinalIgnoreCase) &&
                             !name.Equals("slot_controls.tsv", StringComparison.OrdinalIgnoreCase) && !name.Equals("function-names.tsv", StringComparison.OrdinalIgnoreCase);
            if (name.EndsWith(".rejected.tsv", StringComparison.OrdinalIgnoreCase) || name.Equals("slot_controls.tsv", StringComparison.OrdinalIgnoreCase))
                continue;
            foreach ((int line, string[] parts) in Rows(file))
            {
                // Game tables: plane, slot, action, status, hotas, frequency, control (the control column is shown as
                // the description, provenance notes like "profile style ..." are hidden by DescribeControl).
                // ActionTexts and function-names.tsv: id, then the shown name / category / explanation.
                IEnumerable<string> shown = gameTable
                    ? new[] { parts.Length > 6 ? SetupPlanner.DescribeControl(parts[6]) : string.Empty }
                    : parts.Skip(1);
                foreach (string text in shown.Where(t => InternalRemark.IsMatch(t)))
                    faults.Add(name + ":" + line + ": " + text);
            }
        }
        Assert.True(faults.Count == 0, "Internal remarks in displayed function texts (move them to a '#' comment line):\n" + string.Join("\n", faults.Take(30)));
    }
}
