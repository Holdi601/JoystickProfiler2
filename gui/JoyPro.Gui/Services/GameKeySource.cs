using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using JoyPro.DeviceReference;

namespace JoyPro.Gui.Services;

// The keys and mouse inputs the games use themselves (their defaults or the player's settings in the game), for the
// keyboard view of the Layout page. SheetGameUse.Relation names the relation whose bind the entry is: then the two are
// one and no conflict.
public interface IGameKeySource
{
    // False: nobody reads the games' keys; the view then leaves out "used by the game" and the conflicts.
    bool IsAvailable { get; }

    // games: "DCS|F-16C_50" (one aircraft) or "MSFS2020|" (a whole game).
    Task<IReadOnlyList<SheetGameUse>> ReadAsync(IReadOnlyList<string> games, CancellationToken cancellation);

    // The profile, its choices or a game's file changed: the next reading asks again.
    void Forget()
    {
    }
}

// From the engine (engine keys uses), one call per game, answers kept until the profile or the choices change.
public sealed class EngineGameKeySource(Func<string, IReadOnlyList<string>, Task<string>> read) : IGameKeySource
{
    private readonly Dictionary<string, IReadOnlyList<SheetGameUse>> known = new(StringComparer.OrdinalIgnoreCase);

    public bool IsAvailable => true;

    public void Forget() => known.Clear();

    public async Task<IReadOnlyList<SheetGameUse>> ReadAsync(IReadOnlyList<string> games, CancellationToken cancellation)
    {
        List<SheetGameUse> uses = [];
        foreach (IGrouping<string, string> game in games.GroupBy(g => g[..g.IndexOf('|')], g => g[(g.IndexOf('|') + 1)..], StringComparer.OrdinalIgnoreCase))
        {
            // (the whole game: "" among its aircraft)
            List<string> planes = game.Contains(string.Empty) ? [] : game.Where(p => !p.Equals(game.Key, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase).ToList();
            string key = game.Key + "|" + string.Join("|", planes);
            if (!known.TryGetValue(key, out IReadOnlyList<SheetGameUse>? found))
            {
                cancellation.ThrowIfCancellationRequested();
                string answer = await read(game.Key, planes);
                cancellation.ThrowIfCancellationRequested();
                found = Parse(answer);
                if (answer.Length > 0)
                    known[key] = found;
            }
            uses.AddRange(found);
        }
        return uses;
    }

    internal static List<SheetGameUse> Parse(string json)
    {
        List<SheetGameUse> uses = [];
        if (json.Length == 0)
            return uses;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("Uses", out JsonElement list) || list.ValueKind != JsonValueKind.Array)
                return uses;
            string game = Text(doc.RootElement, "Game");
            // One entry for the aircraft that have the same function on the same key.
            foreach (IGrouping<string, JsonElement> same in list.EnumerateArray().GroupBy(u => string.Join("\t", Text(u, "Input"), string.Join("+", Texts(u, "Modifiers")), Text(u, "Title"), Text(u, "Context"), Text(u, "Relation"),
                         string.Join("|", Texts(u, "Conflicts")), Text(u, "Effect"), Text(u, "MoveTo"))))
            {
                JsonElement item = same.First();
                List<string> planes = same.Select(u => Text(u, "Aircraft")).Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                uses.Add(new SheetGameUse
                {
                    Key = Text(item, "Input"), Modifiers = Texts(item, "Modifiers"), Title = Text(item, "Title"), Game = game,
                    Plane = string.Join(", ", planes.Take(4)) + (planes.Count > 4 ? " " + T("and {0} more", planes.Count - 4) : string.Empty), Category = Text(item, "Context"),
                    Relation = Text(item, "Relation"), ConflictsWith = Texts(item, "Conflicts"), Effect = Text(item, "Effect"), MoveTo = Text(item, "MoveTo")
                });
            }
        }
        catch (JsonException ex)
        {
            UiErrors.Note(ex);
        }
        return uses;
    }

    private static string Text(JsonElement item, string name) => item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;

    private static List<string> Texts(JsonElement item, string name) =>
        item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().Select(v => v.GetString() ?? string.Empty).Where(v => v.Length > 0).ToList() : [];
}

public sealed class NoGameKeySource : IGameKeySource
{
    public bool IsAvailable => false;

    public Task<IReadOnlyList<SheetGameUse>> ReadAsync(IReadOnlyList<string> games, CancellationToken cancellation) => Task.FromResult<IReadOnlyList<SheetGameUse>>([]);
}
