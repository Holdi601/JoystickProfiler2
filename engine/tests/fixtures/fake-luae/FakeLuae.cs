// A stand-in for DCS's bin\luae.exe in the engine smoke test (tests\smoke\progress.ps1): it reads the Lua script the
// engine writes for a headless DCS refresh and answers with the lines the real script prints, slowly enough that the
// engine's live progress can be seen. Built with the .NET Framework csc.exe (C# 5, no newer syntax).
//   probe script ("JoyPro DCS input profile probe"): per module the InputProfiles of its entry.lua
//     (["<unit>"] = current_mod_path .. '/Input/<folder>'), JOYPRO_PROBE_PROGRESS, JOYPRO_PROBE_DONE;
//   ID refresh: per profile JOYPRO_PROGRESS|i|n|export|<unit>, an HTML file in <exportPath>\InputLayoutsTxt\<unit>,
//     JOYPRO_PROFILE_OK; clean refresh: load/clear/save progress and the fake stick's diff in Config\Input\<unit>.
//   The engine runs several at once: only the profiles of assignedProfiles (1-based, all when nil) are this run's.
// FAKE_LUAE_CANCEL_AT=<n> with JOYPRO_CANCEL_FILE: creates the cancel file at profile n (the user presses Cancel),
// FAKE_LUAE_DELAY_MS: the time per profile (default 40). Crashes on purpose: FAKE_LUAE_CRASH_* (see CrashCode) and
// FAKE_LUAE_CRASH_ON_MKDIR (a folder the run had to make itself); tests\smoke\dcsluaecrash.ps1 uses them.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

internal static class FakeLuae
{
    private static int Main(string[] args)
    {
        if (args.Length == 0 || !File.Exists(args[0]))
        {
            Console.WriteLine("JOYPRO_FATAL|no script");
            return 1;
        }
        string script = File.ReadAllText(args[0], Encoding.Default);
        int delay = 40;
        int parsedDelay;
        if (int.TryParse(Environment.GetEnvironmentVariable("FAKE_LUAE_DELAY_MS") ?? string.Empty, out parsedDelay))
            delay = parsedDelay;
        if (script.Contains("JoyPro DCS input profile probe"))
            return Probe(script, delay);
        if (script.Contains("JoyPro headless DCS ID refresh"))
            return Refresh(script, true, delay);
        if (script.Contains("JoyPro headless DCS clean refresh"))
            return Refresh(script, false, delay);
        Console.WriteLine("JOYPRO_FATAL|unknown script");
        return 1;
    }

    private static int Probe(string script, int delay)
    {
        List<string> modules = new List<string>();
        foreach (Match m in Regex.Matches(script, @"^\s*\[==\[(.*)\]==\],\s*$", RegexOptions.Multiline))
            modules.Add(m.Groups[1].Value);
        Regex profile = new Regex(@"\[\s*""([^""]+)""\s*\]\s*=\s*current_mod_path\s*\.\.\s*'([^']+)'");
        for (int i = 0; i < modules.Count; i++)
        {
            string module = modules[i];
            string entry = Path.Combine(module, "entry.lua");
            MatchCollection found = File.Exists(entry) ? profile.Matches(File.ReadAllText(entry)) : null;
            Console.WriteLine("JOYPRO_MODULE|" + module + "|1");
            if (found != null)
            {
                foreach (Match m in found)
                    Console.WriteLine("JOYPRO_INPUTPROFILE|" + module + "|" + m.Groups[1].Value + "|" + module + m.Groups[2].Value.Replace('/', '\\'));
            }
            Console.WriteLine("JOYPRO_PROBE_PROGRESS|" + module + "|" + (i + 1) + "|" + modules.Count);
            Console.Out.Flush();
            Thread.Sleep(delay);
        }
        Console.WriteLine("JOYPRO_PROBE_DONE|" + modules.Count);
        return 0;
    }

    private static int Refresh(string script, bool exportHtml, int delay)
    {
        string savedGames = Regex.Match(script, @"^local savedGamesPath = '(.*)'\s*$", RegexOptions.Multiline).Groups[1].Value.Replace("\\\\", "\\");
        // The ID refresh's makeHtml writes into exportPath (a temporary folder per run).
        Match export = Regex.Match(script, @"^local exportPath = '(.*)'\s*$", RegexOptions.Multiline);
        string exportRoot = export.Success ? export.Groups[1].Value.Replace("\\\\", "\\") : savedGames;
        // Several runs at once: every script lists all profiles, assignedProfiles names this run's share (nil = all).
        HashSet<int> assigned = null;
        Match share = Regex.Match(script, @"^local assignedProfiles = \{(.*)\}\s*$", RegexOptions.Multiline);
        if (share.Success)
        {
            assigned = new HashSet<int>();
            foreach (Match m in Regex.Matches(share.Groups[1].Value, @"\[(\d+)\] = true"))
                assigned.Add(int.Parse(m.Groups[1].Value));
        }
        List<string> units = new List<string>();
        List<int> unitNumbers = new List<int>();
        int listed = 0;
        foreach (Match m in Regex.Matches(script, @"^\s*\{ unit = '(.*?)', folder = '(.*?)' \},\s*$", RegexOptions.Multiline))
        {
            listed++;
            if (assigned == null || assigned.Contains(listed))
            {
                units.Add(m.Groups[1].Value);
                unitNumbers.Add(listed);
            }
        }
        int cancelAt;
        if (!int.TryParse(Environment.GetEnvironmentVariable("FAKE_LUAE_CANCEL_AT") ?? string.Empty, out cancelAt))
            cancelAt = 0;
        string cancelFile = Environment.GetEnvironmentVariable("JOYPRO_CANCEL_FILE") ?? string.Empty;
        // FAKE_LUAE_CRASH_ONCE=<marker file>: the first run with a profile crashes (as luae.exe now and then does with
        // 0xC000041D) and creates the marker; the engine must repeat the run.
        string crashMarker = Environment.GetEnvironmentVariable("FAKE_LUAE_CRASH_ONCE") ?? string.Empty;
        if (crashMarker.Length > 0 && units.Count > 0 && !File.Exists(crashMarker))
        {
            File.WriteAllText(crashMarker, units[0]);
            Console.WriteLine("JOYPRO_DEVICES|2");
            return -1073740771;
        }
        bool withDefaults = Regex.IsMatch(script, @"^local withDefaults = true\s*$", RegexOptions.Multiline);
        int crash = CrashCode(units, withDefaults, exportHtml);
        if (crash != 0)
        {
            Console.WriteLine("JOYPRO_DEVICES|2");
            Console.Out.Flush();
            return crash;
        }
        bool crashOnMkdir = Environment.GetEnvironmentVariable("FAKE_LUAE_CRASH_ON_MKDIR") == "1";
        Console.WriteLine("JOYPRO_DEVICES|2");
        for (int i = 0; i < units.Count; i++)
        {
            string unit = units[i];
            // FAKE_LUAE_CRASH_ON_MKDIR=1: as the real luae.exe, a folder DCS's lfs.mkdir has to make (cmd.exe) is followed
            // by a crash (0xC0000005); the engine makes every folder a run writes into beforehand.
            string unitFolder = exportHtml ? Path.Combine(Path.Combine(exportRoot, "InputLayoutsTxt"), unit) : Path.Combine(Path.Combine(Path.Combine(savedGames, "Config"), "Input"), unit);
            if (crashOnMkdir && !Directory.Exists(unitFolder))
            {
                Console.WriteLine("JOYPRO_MKDIR|" + unitFolder.Replace('\\', '/'));
                Directory.CreateDirectory(unitFolder);
                Console.Out.Flush();
                LogRun(units, withDefaults, exportHtml, -1073741819, 0);
                return -1073741819;
            }
            // The n-th profile of the whole list, whichever run has it.
            if (cancelAt == unitNumbers[i] && cancelFile.Length > 0)
                File.WriteAllText(cancelFile, "cancel");
            Console.WriteLine("JOYPRO_PROGRESS|" + (i + 1) + "|" + units.Count + "|" + (exportHtml ? "export" : "clear") + "|" + unit);
            Console.Out.Flush();
            Thread.Sleep(cancelAt > 0 ? Math.Max(delay, 1500) : delay);
            if (exportHtml)
            {
                string folder = Path.Combine(exportRoot, "InputLayoutsTxt", unit);
                Directory.CreateDirectory(folder);
                string html = Path.Combine(folder, "Fake Stick.html");
                File.WriteAllText(html, "<html><body><table><tr><td>JOY_BTN1</td><td>" + unit + " fire</td><td>Weapons</td></tr></table></body></html>");
                Console.WriteLine("JOYPRO_PROFILE_OK|" + unit + "|" + html);
            }
            else
            {
                string folder = Path.Combine(savedGames, "Config", "Input", unit, "joystick");
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, "JoyPro Headless Device {FAKE-JOYSTICK-0001}.diff.lua"), "local diff = {}\r\nreturn diff\r\n");
                Console.WriteLine("JOYPRO_PROFILE_OK|" + unit + "|cleared");
            }
            Console.Out.Flush();
        }
        if (!exportHtml)
            Console.WriteLine("JOYPRO_PROGRESS|" + units.Count + "|" + units.Count + "|save|");
        Console.WriteLine("JOYPRO_DONE|" + units.Count + "|" + units.Count + "|0");
        LogRun(units, withDefaults, exportHtml, 0, othersSeen >= 0 ? othersSeen : OthersRunning());
        return 0;
    }

    // Crashes as luae.exe does now and then (0 = none), with a code of FAKE_LUAE_CRASH_CODES (hex or decimal, comma
    // separated; default 0xC0000005), in turn:
    //   FAKE_LUAE_CRASH_UNITS=<unit|unit|...>: a run with one of these units crashes every time ("DEFAULTS" = the run of
    //     DCS's default profiles);
    //   FAKE_LUAE_CRASH_TIMES=<n> with FAKE_LUAE_STATE=<folder>: the first n runs of each unit (or of the default
    //     profiles) crash;
    //   FAKE_LUAE_CRASH_RATE=<0..1> (FAKE_LUAE_CRASH_SEED): a run crashes at random;
    //   FAKE_LUAE_CRASH_WHEN_PARALLEL=1: a run crashes while another of this luae.exe runs (a PC under pressure).
    // FAKE_LUAE_RUN_LOG=<file>: one line per run: id|clean, the units ("DEFAULTS" first for the default profiles), the exit
    // code and how many others ran at once.
    // The runs at once FAKE_LUAE_CRASH_WHEN_PARALLEL saw (-1 = not looked).
    private static int othersSeen = -1;

    private static int CrashCode(List<string> units, bool withDefaults, bool exportHtml)
    {
        List<int> codes = new List<int>();
        foreach (string text in (Environment.GetEnvironmentVariable("FAKE_LUAE_CRASH_CODES") ?? string.Empty).Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string t = text.Trim();
            if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                t = t.Substring(2);
            uint value;
            int signed;
            if (uint.TryParse(t, System.Globalization.NumberStyles.HexNumber, null, out value) && t.Length == 8)
                codes.Add(unchecked((int)value));
            else if (int.TryParse(t, out signed))
                codes.Add(signed);
        }
        if (codes.Count == 0)
            codes.Add(-1073741819);
        List<string> keys = new List<string>(units);
        if (withDefaults)
            keys.Insert(0, "DEFAULTS");
        if (keys.Count == 0)
            return 0;
        int code = 0;
        string always = Environment.GetEnvironmentVariable("FAKE_LUAE_CRASH_UNITS") ?? string.Empty;
        if (always.Length > 0)
        {
            foreach (string unit in always.Split('|'))
            {
                if (keys.Contains(unit))
                    code = codes[0];
            }
        }
        int times;
        string state = Environment.GetEnvironmentVariable("FAKE_LUAE_STATE") ?? string.Empty;
        if (code == 0 && state.Length > 0 && int.TryParse(Environment.GetEnvironmentVariable("FAKE_LUAE_CRASH_TIMES") ?? string.Empty, out times) && times > 0)
        {
            // The runs so far of the first unit of this run (a counter file per unit).
            Directory.CreateDirectory(state);
            string counter = Path.Combine(state, (exportHtml ? "id-" : "clean-") + Regex.Replace(keys[0], @"[^\w\-]", "_") + ".count");
            int before = 0;
            using (Mutex gate = new Mutex(false, "JoyProFakeLuaeState"))
            {
                gate.WaitOne();
                try
                {
                    if (File.Exists(counter))
                        int.TryParse(File.ReadAllText(counter).Trim(), out before);
                    File.WriteAllText(counter, (before + 1).ToString());
                }
                finally
                {
                    gate.ReleaseMutex();
                }
            }
            if (before < times)
                code = codes[before % codes.Count];
        }
        double rate;
        if (code == 0 && double.TryParse(Environment.GetEnvironmentVariable("FAKE_LUAE_CRASH_RATE") ?? string.Empty, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out rate) && rate > 0)
        {
            int seed;
            if (!int.TryParse(Environment.GetEnvironmentVariable("FAKE_LUAE_CRASH_SEED") ?? string.Empty, out seed))
                seed = 1;
            Random random = new Random(unchecked(seed * 7919 + System.Diagnostics.Process.GetCurrentProcess().Id * 31 + Environment.TickCount));
            if (random.NextDouble() < rate)
                code = codes[random.Next(codes.Count)];
        }
        int others = 0;
        if (code == 0 && Environment.GetEnvironmentVariable("FAKE_LUAE_CRASH_WHEN_PARALLEL") == "1")
        {
            // The runs that start together see each other.
            Thread.Sleep(400);
            others = OthersRunning();
            othersSeen = others;
            if (others > 0)
                code = codes[0];
        }
        if (code != 0)
            LogRun(units, withDefaults, exportHtml, code, others);
        return code;
    }

    // The other processes of this luae.exe running now.
    private static int OthersRunning()
    {
        int others = 0;
        System.Diagnostics.Process self = System.Diagnostics.Process.GetCurrentProcess();
        string path = self.MainModule.FileName;
        foreach (System.Diagnostics.Process process in System.Diagnostics.Process.GetProcessesByName(self.ProcessName))
        {
            try
            {
                if (process.Id != self.Id && !process.HasExited && string.Equals(process.MainModule.FileName, path, StringComparison.OrdinalIgnoreCase))
                    others++;
            }
            catch (Exception)
            {
            }
            finally
            {
                process.Dispose();
            }
        }
        return others;
    }

    private static void LogRun(List<string> units, bool withDefaults, bool exportHtml, int code, int others)
    {
        string log = Environment.GetEnvironmentVariable("FAKE_LUAE_RUN_LOG") ?? string.Empty;
        if (log.Length == 0)
            return;
        List<string> keys = new List<string>(units);
        if (withDefaults)
            keys.Insert(0, "DEFAULTS");
        string line = (exportHtml ? "id" : "clean") + "|" + string.Join(",", keys.ToArray()) + "|" + code + "|" + others + Environment.NewLine;
        using (Mutex gate = new Mutex(false, "JoyProFakeLuaeLog"))
        {
            gate.WaitOne();
            try
            {
                File.AppendAllText(log, line);
            }
            finally
            {
                gate.ReleaseMutex();
            }
        }
    }
}
