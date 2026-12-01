using CyberpunkDb.Application.Npcs.Rules;
using CyberpunkDb.Domain.Enums;

namespace CyberpunkDb.Application.Characters.Rules;

// character-rules.json "roleAbilities": the Role Abilities with mechanics (CP:R p.144-162) and the campaign clock
public sealed record RoleAbilityRules
{
    public ClockRules Clock { get; init; } = new();
    public RockerboyRules Rockerboy { get; init; } = new();
    public MediaRules Media { get; init; } = new();
    public ExecRules Exec { get; init; } = new();
    public LawmanRules Lawman { get; init; } = new();
    public FixerRules Fixer { get; init; } = new();
    public MedtechRules Medtech { get; init; } = new();
    public NetrunnerRules Netrunner { get; init; } = new();

    // the band holding the rank; below the first = first, above the last = last
    public static T Band<T>(IReadOnlyList<T> bands, int rank) where T : IRankBand =>
        bands.FirstOrDefault(b => rank >= b.Min && rank <= b.Max) ?? (rank < bands[0].Min ? bands[0] : bands[^1]);
}

public interface IRankBand
{
    int Min { get; }
    int Max { get; }
}

public sealed record ClockRules
{
    public Ruled<int> RoundSeconds { get; init; } = new();
}

public sealed record RockerboyRules
{
    public string Source { get; init; } = "";
    public Dictionary<string, int> Dvs { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Ruled<int> FavorLockDays { get; init; } = new();
    public string? Note { get; init; }
    public RockerBand[] Bands { get; init; } = [];
}

public sealed record RockerBand(int Min, int Max, string Venue, string Single, string Small, string Huge, bool HugeImpossible = false) : IRankBand;

public sealed record MediaRules
{
    public string Source { get; init; } = "";
    public Ruled<int> RumorChecksPerWeek { get; init; } = new();
    public MediaRumor[] Rumors { get; init; } = [];
    public MediaEvidence Evidence { get; init; } = new(1, 2, 4, "");
    public MediaBand[] Bands { get; init; } = [];
}

public sealed record MediaRumor(string Id, string Label, int Passive, int Active, string Text);
public sealed record MediaEvidence(int Easy, int Many, int ManyOver, string Source);
public sealed record MediaBand(int Min, int Max, int Believability, string Access, string Audience, string Impact) : IRankBand;

public sealed record ExecRules
{
    public string Source { get; init; } = "";
    public ExecSuit Suit { get; init; } = new(1, [], "");
    public ExecHousing[] Housing { get; init; } = [];
    public ExecTraumaTeam[] TraumaTeam { get; init; } = [];
    public ExecSlot[] TeamSlots { get; init; } = [];
    public Ruled<int> ReplacementFee { get; init; } = new();
    public Ruled<int> LoyaltyCap { get; init; } = new();
    public Ruled<string> StartingLoyalty { get; init; } = new();
    public string? ArmorRule { get; init; }
    public LoyaltyChange[] Gains { get; init; } = [];
    public LoyaltyChange[] Losses { get; init; } = [];
    public Ruled<int> NoGainLoss { get; init; } = new();
    public TeamJob[] Jobs { get; init; } = [];

    public int Slots(int rank) => TeamSlots.Where(s => rank >= s.Rank).Select(s => s.Count).DefaultIfEmpty(0).Max();
}

public sealed record ExecSuit(int Rank, string[] Slugs, string Source);
public sealed record ExecHousing(int Rank, string[] Options, string Source);
public sealed record ExecTraumaTeam(int Rank, string Plan, string Source);
public sealed record ExecSlot(int Rank, int Count);
public sealed record LoyaltyChange(string Id, string Label, int Value);

public sealed record TeamJob
{
    public string Id { get; init; } = "";
    public string Label { get; init; } = "";
    public string? Cover { get; init; }
    public string? Job { get; init; }
    // one row per d6 result
    public Dictionary<string, int>[] Stats { get; init; } = [];
    // level ("2", "4", "6") -> skill names as printed
    public Dictionary<string, string[]> Skills { get; init; } = [];
    public string[] Cyberware { get; init; } = [];
    public string[] Gear { get; init; } = [];
    // catalog slugs of the weapons they carry
    public string[] Weapons { get; init; } = [];
    public int Sp { get; init; }
    public string Source { get; init; } = "";
}

public sealed record LawmanRules
{
    public string Source { get; init; } = "";
    public string? Note { get; init; }
    public Ruled<int> InitiativeRef { get; init; } = new();
    public BackupTier[] Tiers { get; init; } = [];
}

public sealed record BackupTier(
    int Min, int Max, string Name, int Count, int CombatNumber, int Sp, int Hp, int MoveBody, string[] Weapons, string Text) : IRankBand;

public sealed record FixerRules
{
    public string Source { get; init; } = "";
    public FixerNightMarket NightMarket { get; init; } = new(5, 9, 30, "");
    public FixerBand[] Bands { get; init; } = [];
}

public sealed record FixerNightMarket(int Rank, int MidnightRank, int Days, string Source);

public sealed record FixerBand(
    int Min, int Max, PriceCategory Reach, int Cultures, int Languages, string Contacts, string ReachText, string Haggle, string Grease) : IRankBand;

public sealed record MedtechRules
{
    public string Source { get; init; } = "";
    public MedSynthesis Synthesis { get; init; } = new(13, 200, 1, "");
    public int SurgeryPerPoint { get; init; } = 2;
    public Pharmaceutical[] Pharmaceuticals { get; init; } = [];
    public string? DoseNote { get; init; }
    public CryoBenefit[] Cryosystem { get; init; } = [];
    public Ruled<string> NaturalHealing { get; init; } = new();

    public Pharmaceutical? Find(string id) => Pharmaceuticals.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
}

public sealed record MedSynthesis(int Dv, int Cost, int Hours, string Source);
// Duration / Cooldown in campaign seconds
public sealed record Pharmaceutical(string Id, string Name, string Effect, long? Duration, long? Cooldown);
public sealed record CryoBenefit(int Level, string Benefit);

public sealed record NetrunnerRules
{
    public string Source { get; init; } = "";
    public NetActionBand[] NetActions { get; init; } = [];
    public NetAbility[] Abilities { get; init; } = [];
}

public sealed record NetActionBand(int Min, int Max, int Actions) : IRankBand;
public sealed record NetAbility(string Id, string Name, string Text);
