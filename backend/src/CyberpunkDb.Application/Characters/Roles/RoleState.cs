using System.Text.Json;
using System.Text.Json.Serialization;

namespace CyberpunkDb.Application.Characters.Roles;

// Per-Role data kept in CharacterSheet.RoleData (raw JSON, so old sheets and new modules don't clash).
public static class RoleState
{
    public const string Rockerboy = "rockerboy", Media = "media", Exec = "exec", Fixer = "fixer", Medtech = "medtech";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public static T Get<T>(CharacterSheet sheet, string key) where T : new() =>
        sheet.RoleData.TryGetValue(key, out var raw) ? raw.Deserialize<T>(Json) ?? new T() : new T();

    public static CharacterSheet With<T>(CharacterSheet sheet, string key, T value)
    {
        var data = new Dictionary<string, JsonElement>(sheet.RoleData, StringComparer.OrdinalIgnoreCase)
        {
            [key] = JsonSerializer.SerializeToElement(value, Json),
        };
        return sheet with { RoleData = data };
    }

    public static string NewId(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..(prefix.Length + 9)];
}

public sealed record TimedEffect
{
    public string Id { get; init; } = "";
    // stim, antibiotic, surge... (drugs later)
    public string Kind { get; init; } = "";
    public string Label { get; init; } = "";
    public string? Source { get; init; }
    public long StartedAt { get; init; }
    public long ExpiresAt { get; init; }
    public string? Note { get; init; }
    // who applied it (the Medtech's name)
    public string? From { get; init; }
}

public sealed record RockerboyData
{
    public List<FanGroup> Fans { get; init; } = [];
    public List<FavorLock> Locks { get; init; } = [];
}

// Size: single, small (up to 6) or huge (CP:R p.144)
public sealed record FanGroup(string Id, string Name, string Size, string? Notes, long At);
public sealed record FavorLock(string FanId, string Favor, long Until);

public sealed record MediaData
{
    public List<RumorEntry> Rumors { get; init; } = [];
    public List<StoryEntry> Stories { get; init; } = [];
    // campaign seconds of the GM's passive checks
    public List<long> RumorChecks { get; init; } = [];
}

public sealed record RumorEntry(string Id, string Tier, string Text, long At, bool Active);
public sealed record StoryEntry(string Id, string Title, string Topic, int Chance, int Roll, bool Believed, int Evidence, long At);

public sealed record ExecData
{
    public bool SuitGiven { get; init; }
    public List<TeamMember> Team { get; init; } = [];
}

public sealed record TeamMember
{
    public string Id { get; init; } = "";
    public string Job { get; init; } = "";
    public string Name { get; init; } = "";
    public string? Cover { get; init; }
    // the d6 row of the job's STAT table (CP:R p.155)
    public int Roll { get; init; }
    public Dictionary<string, int> Stats { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    // printed skill name -> level
    public Dictionary<string, int> Skills { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Cyberware { get; init; } = [];
    public List<string> Gear { get; init; } = [];
    public int Loyalty { get; init; }
    public bool GainedThisSession { get; init; }
    // null = full
    public int? Hp { get; init; }
    public bool Lost { get; init; }
    public string? Notes { get; init; }
}

public sealed record FixerData
{
    public List<FixerContact> Contacts { get; init; } = [];
    public List<string> Cultures { get; init; } = [];
    // language specializations granted at level 4 (CP:R p.160-161)
    public List<string> Languages { get; init; } = [];
    public long? LastNightMarketAt { get; init; }
}

public sealed record FixerContact(string Id, string Name, string? Who, string? Notes);

public sealed record MedtechData
{
    // pharmaceutical ids, one per Pharmaceuticals point (CP:R p.149)
    public List<string> Known { get; init; } = [];
    public Dictionary<string, int> Doses { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}
