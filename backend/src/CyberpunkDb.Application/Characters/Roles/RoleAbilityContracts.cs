namespace CyberpunkDb.Application.Characters.Roles;

// Roll: a d10 (or d6) rolled at the table instead of the server's. Luck: LUCK points spent before rolling, +1 each.
// ToTable: the table's sheet popup also posts the result in the table chat.
public sealed record WinFansRequest(int Version, string Name, string Size, int? Roll = null, int Luck = 0, bool ToTable = false);
public sealed record FavorRequest(int Version, string FanId, string Favor, int? Roll = null, int Luck = 0, bool ToTable = false);
public sealed record RoleEntryRequest(int Version, string Id);
public sealed record RumorCheckRequest(int Version, int? Roll = null, bool ToTable = false);
public sealed record AddRumorRequest(int Version, string Tier, string Text);
public sealed record PublishRequest(
    int Version, string Title, string Topic, bool EasyEvidence = false, int HardEvidence = 0, bool NewInformation = false, int? Roll = null, bool ToTable = false);
public sealed record HireRequest(int Version, string Job, string? Name = null, int? StatRoll = null, int? LoyaltyRoll = null);
public sealed record LoyaltyRequest(int Version, string MemberId, int Delta, string Reason);
public sealed record LoyaltySaveRequest(int Version, string MemberId, int? Roll = null, bool ToTable = false);
public sealed record UpdateMemberRequest(int Version, string MemberId, string? Name = null, string? Notes = null, int? Hp = null);
public sealed record MemberRequest(int Version, string MemberId);
public sealed record ExecHousingRequest(int Version, string? Option = null);
public sealed record ContactRequest(int Version, string? Id, string Name, string? Who = null, string? Notes = null);
public sealed record GreaseRequest(int Version, List<string>? Cultures, List<string>? Languages);
public sealed record OrganizeMarketRequest(int Version, bool Midnight = false, string? Name = null);
public sealed record KnownPharmaRequest(int Version, List<string>? Drugs);
public sealed record SynthesizeRequest(int Version, string Drug, int Batches = 1, int? Roll = null, bool ToTable = false);
public sealed record DoseRequest(int Version, string Drug, int? TargetCharacterId = null, bool ToTable = false);
public sealed record RestRequest(int Version, int Days = 1);

// Secret: only the GM reads it in the table chat (Media rumors)
public sealed record RoleRollResult(string Label, int Roll, int Bonus, int Total, int? Dv, bool Success, string Text, bool Secret = false);
public sealed record RoleActionResponse(CharacterDetailDto Character, RoleRollResult? Result);
public sealed record DoseTargetDto(int Id, string Name);
