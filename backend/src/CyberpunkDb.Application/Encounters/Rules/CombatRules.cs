using System.Text.Json;
using System.Text.Json.Serialization;
using CyberpunkDb.Application.Characters;
using CyberpunkDb.Application.Common;
using CyberpunkDb.Application.Npcs.Rules;
using CyberpunkDb.Domain.Enums;
using CyberpunkDb.Application.Localization;

namespace CyberpunkDb.Application.Encounters.Rules;

// combat-rules.json (CP:R p.168-188). Autofire, crits, Wound States and Death Saves come from the character
// rules instead, same as the sheet.
public sealed record CombatRulesDocument
{
    public string About { get; init; } = "";
    public Dictionary<string, string> Books { get; init; } = [];
    public Ruled<string> Initiative { get; init; } = new();
    public Ruled<string> InitiativeTies { get; init; } = new();
    public Ruled<string> Turn { get; init; } = new();
    public Ruled<ActionInfo[]> Actions { get; init; } = new();
    public Ruled<RangeBand[]> RangeBands { get; init; } = new();
    public Ruled<RangeRow[]> SingleShot { get; init; } = new();
    public Ruled<int> DodgeRef { get; init; } = new();
    // house rule: each Evasion defense after the first in a Round takes this much off
    public Ruled<int> DodgePenaltyPerAttempt { get; init; } = new();
    public Ruled<bool> DefenderWinsTies { get; init; } = new();
    public Ruled<AimedShotRule> AimedShot { get; init; } = new();
    public Ruled<AimedEffect[]> AimedEffects { get; init; } = new();
    public Ruled<MeleeRule> Melee { get; init; } = new();
    public Ruled<UnarmedDamage[]> UnarmedDamage { get; init; } = new();
    public Ruled<string> CyberarmMinimum { get; init; } = new();
    public Ruled<bool> BrawlingHalvesArmor { get; init; } = new();
    public Ruled<bool> MartialArtsHalvesArmor { get; init; } = new();
    public Ruled<string> Grapple { get; init; } = new();
    public Ruled<ThrownRule> Thrown { get; init; } = new();
    public Ruled<ShotgunShellRule> ShotgunShell { get; init; } = new();
    public Ruled<string> Explosives { get; init; } = new();
    public Ruled<SuppressiveRule> Suppressive { get; init; } = new();
    public Ruled<CoverMaterial[]> CoverMaterials { get; init; } = new();
    public Ruled<CoverExample[]> CoverExamples { get; init; } = new();
    public Ruled<string> CoverRules { get; init; } = new();
    public Ruled<string> Shields { get; init; } = new();
    public Ruled<EnvironmentDamage[]> Environment { get; init; } = new();
    public Ruled<bool> EnvironmentNoCrits { get; init; } = new();
    // no-damage ammo and implants: the targets roll, the immune skip it (CP:R p.345-346)
    public Ruled<AreaEffectRule[]> AreaEffects { get; init; } = new();
    public Ruled<GenericCombatant> Generic { get; init; } = new();
    public Ruled<bool> NpcAmmo { get; init; } = new();

    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        ReadCommentHandling = JsonCommentHandling.Skip,
    };
}

public sealed record ActionInfo(string Name, string Label, string Text);
public sealed record RangeBand(int Min, int Max);
public sealed record RangeRow(string Key, string Label, WeaponClass[] Classes, int?[] Dv);
public sealed record AimedShotRule(int Penalty, int MaxRof, int HeadMultiplier, int CrackedSkullMultiplier);
public sealed record AimedEffect(AttackMode Mode, string Label, string Effect);
public sealed record MeleeRule(string Check, bool HalveArmor, int ReachMeters, int VeryHeavyRof);
public sealed record UnarmedDamage(int? MaxBody, string Dice);
public sealed record ThrownRule(int MaxMeters, string Row, string Check);
public sealed record ShotgunShellRule(int Dv, string Damage, int RangeMeters);
public sealed record SuppressiveRule(string Check, int RangeMeters, string Effect);
public sealed record CoverMaterial(string Id, string Label, int Thick, int Thin);
public sealed record CoverExample(string Label, string Material, bool Thick, int Hp);
public sealed record EnvironmentDamage(string Id, string Label, string Damage, bool BypassArmor, string Note);

// Skill + Stat + 1d10 against Dv. On a failure: injuries (no Bonus Damage) and conditions for Rounds (null = until
// treated), damage straight to HP, Disable pieces of cyberware for Rounds, or Ignite (an environment id). Immune: the
// hazard that skips the whole effect; an injury's own Immune skips only that injury. Cyber: an implant's activation.
public sealed record AreaEffectRule
{
    public string Id { get; init; } = "";
    public string Label { get; init; } = "";
    public string? Skill { get; init; }
    public string? Stat { get; init; }
    public int? Dv { get; init; }
    public int? Rounds { get; init; }
    public AreaInjury[] Injuries { get; init; } = [];
    public string[] Conditions { get; init; } = [];
    public string? Damage { get; init; }
    public int Disable { get; init; }
    public string? Ignite { get; init; }
    public string? Immune { get; init; }
    public bool Cyber { get; init; }
    public string? Source { get; init; }
    public bool Complementary { get; init; }
    public string? Note { get; init; }
}

public sealed record AreaInjury(string Name, InjuryLocation Location, string? Immune = null);
public sealed record GenericCombatant(
    int Ref, int Dex, int Body, int Will, int Move, int Hp, int SpBody, int SpHead, int AttackBase, int EvasionBase, string Damage, WeaponClass WeaponClass);

// CP:R p.170-178
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AttackMode { Single, Autofire, AimedHead, AimedHand, AimedLeg, ShotgunShell, Explosive, Suppressive }

public sealed class CombatRuleBook
{
    private const string Resource = "CyberpunkDb.Application.Encounters.Rules.combat-rules.json";
    private readonly Dictionary<WeaponClass, RangeRow> _rows;

    public CombatRuleBook(CombatRulesDocument document)
    {
        Document = document;
        _rows = document.SingleShot.Value.SelectMany(r => r.Classes.Select(c => (c, r))).ToDictionary(x => x.c, x => x.r);
    }

    public CombatRulesDocument Document { get; }

    public static CombatRuleBook LoadEmbedded()
    {
        using var stream = typeof(CombatRuleBook).Assembly.GetManifestResourceStream(Resource)
                           ?? throw new InvalidOperationException($"Recurso {Resource} não encontrado.");
        return new CombatRuleBook(JsonSerializer.Deserialize<CombatRulesDocument>(stream, CombatRulesDocument.JsonOptions)
                                  ?? throw new InvalidOperationException("combat-rules.json vazio."));
    }

    public RangeRow? RowFor(WeaponClass weaponClass) => _rows.GetValueOrDefault(weaponClass);
    public RangeRow Row(string key) => Document.SingleShot.Value.First(r => r.Key == key);

    // CP:R p.173, null past 800
    public int? Band(int meters) => Document.RangeBands.Value.Select((b, i) => (b, i)).Where(x => meters >= x.b.Min && meters <= x.b.Max)
        .Select(x => (int?)x.i).FirstOrDefault();

    // throws when the shot can't be made
    public int SingleShotDv(RangeRow row, int meters) =>
        row.Dv[TableBand(meters)] ?? throw RequestValidationException.For("range",
            L.T($"{row.Label} não alcança {meters} m (N/A na tabela, {Document.SingleShot.Source}).", $"{L.D(row.Label)} doesn't reach {meters} m (N/A on the table, {Document.SingleShot.Source})."));

    // a dash on the printed table = out of range
    public int PrintedDv(string weapon, int?[] dv, int meters) =>
        dv[TableBand(meters)] ?? throw RequestValidationException.For("range",
            L.T($"{weapon} não alcança {meters} m: fora do alcance na tabela da própria ficha.", $"{weapon} doesn't reach {meters} m: out of range on its own sheet's table."));

    private int TableBand(int meters) =>
        Band(meters) ?? throw RequestValidationException.For("range", L.T($"{meters} m está além da tabela de alcance ({Document.SingleShot.Source}).", $"{meters} m is beyond the range table ({Document.SingleShot.Source})."));

    // by BODY (CP:R p.176, p.178). A Cyberarm makes Brawling at least 2d6.
    public string UnarmedDice(int body, bool cyberarm)
    {
        var dice = Document.UnarmedDamage.Value.First(d => d.MaxBody is null || body <= d.MaxBody).Dice;
        return cyberarm && DiceCount(dice) < DiceCount(Document.CyberarmMinimum.Value) ? Document.CyberarmMinimum.Value : dice;
    }

    public int CoverHp(string material, bool thick)
    {
        var m = Document.CoverMaterials.Value.FirstOrDefault(c => c.Id == material)
                ?? throw RequestValidationException.For("material", L.T($"Material '{material}' não existe.", $"Material '{material}' doesn't exist."));
        return thick ? m.Thick : m.Thin;
    }

    private static int DiceCount(string dice) => int.TryParse(dice.Split('d')[0], out var n) ? n : 0;
}

