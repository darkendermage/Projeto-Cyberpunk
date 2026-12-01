using CyberpunkDb.Application.Abstractions;
using CyberpunkDb.Application.Common;
using CyberpunkDb.Application.Localization;
using CyberpunkDb.Application.NightMarkets;
using CyberpunkDb.Application.Table;
using CyberpunkDb.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace CyberpunkDb.Application.Characters.Roles;

// Role Abilities with a sheet, a chat line at the table (ToTable) or another module involved (Night Market, a dose on
// another character).
public sealed class RoleAbilityService(
    IAppDbContext db, CharacterService characters, RoleAbilityOperations ops, NightMarketService markets, ChatService chat)
{
    private async Task<RoleActionResponse> RunAsync(int id, int version, bool toTable, Func<Operations.CharacterChange, (CharacterSheet, RoleRollResult?)> op, CancellationToken ct)
    {
        RoleRollResult? result = null;
        var detail = await characters.ChangeAsync(id, version, c =>
        {
            var (sheet, r) = op(c);
            result = r;
            return sheet;
        }, ct);
        if (toTable && result is not null) await PostAsync(detail, result, ct);
        return new RoleActionResponse(detail, result);
    }

    private Task<RoleActionResponse> SimpleAsync(int id, int version, Func<Operations.CharacterChange, CharacterSheet> op, CancellationToken ct) =>
        RunAsync(id, version, false, c => (op(c), null), ct);

    private async Task PostAsync(CharacterDetailDto detail, RoleRollResult r, CancellationToken ct)
    {
        var who = detail.Sheet.Identity.Handle ?? detail.Sheet.Identity.Name;
        var numbers = r.Dv is { } dv ? $" {r.Total} vs {dv}" : r.Total != 0 ? $" {r.Total}" : "";
        var outcome = r.Success ? L.T("sucesso", "success") : L.T("falha", "failure");
        var text = $"⭐ {who} — {r.Label}:{numbers} ({outcome}). {r.Text}";
        await chat.SendAsync(null, new SendMessageRequest(text.Length <= 1000 ? text : text[..1000], r.Secret ? TableVisibility.Secret : TableVisibility.Public), ct);
    }

    // Rockerboy
    public Task<RoleActionResponse> WinFansAsync(int id, WinFansRequest r, CancellationToken ct) =>
        RunAsync(id, r.Version, r.ToTable, c => (ops.WinFans(c.Sheet, r, c, out var x), x), ct);
    public Task<RoleActionResponse> FavorAsync(int id, FavorRequest r, CancellationToken ct) =>
        RunAsync(id, r.Version, r.ToTable, c => (ops.Favor(c.Sheet, r, c, out var x), x), ct);
    public Task<RoleActionResponse> RemoveFansAsync(int id, RoleEntryRequest r, CancellationToken ct) => SimpleAsync(id, r.Version, c => ops.RemoveFans(c.Sheet, r, c), ct);

    // Media
    public Task<RoleActionResponse> RumorCheckAsync(int id, RumorCheckRequest r, CancellationToken ct) =>
        RunAsync(id, r.Version, r.ToTable, c => (ops.RumorCheck(c.Sheet, r, c, out var x), x), ct);
    public Task<RoleActionResponse> AddRumorAsync(int id, AddRumorRequest r, CancellationToken ct) => SimpleAsync(id, r.Version, c => ops.AddRumor(c.Sheet, r, c), ct);
    public Task<RoleActionResponse> RemoveRumorAsync(int id, RoleEntryRequest r, CancellationToken ct) => SimpleAsync(id, r.Version, c => ops.RemoveRumor(c.Sheet, r, c), ct);
    public Task<RoleActionResponse> PublishAsync(int id, PublishRequest r, CancellationToken ct) =>
        RunAsync(id, r.Version, r.ToTable, c => (ops.Publish(c.Sheet, r, c, out var x), x), ct);

    // Exec
    public Task<RoleActionResponse> HireAsync(int id, HireRequest r, CancellationToken ct) => SimpleAsync(id, r.Version, c => ops.Hire(c.Sheet, r, c), ct);
    public Task<RoleActionResponse> LoyaltyAsync(int id, LoyaltyRequest r, CancellationToken ct) => SimpleAsync(id, r.Version, c => ops.Loyalty(c.Sheet, r, c), ct);
    public Task<RoleActionResponse> LoyaltySaveAsync(int id, LoyaltySaveRequest r, CancellationToken ct) =>
        RunAsync(id, r.Version, r.ToTable, c => (ops.LoyaltySave(c.Sheet, r, c, out var x), x), ct);
    public Task<RoleActionResponse> UpdateMemberAsync(int id, UpdateMemberRequest r, CancellationToken ct) => SimpleAsync(id, r.Version, c => ops.UpdateMember(c.Sheet, r, c), ct);
    public Task<RoleActionResponse> EndSessionAsync(int id, RoleEntryRequest r, CancellationToken ct) => SimpleAsync(id, r.Version, c => ops.EndSession(c.Sheet, c), ct);
    public Task<RoleActionResponse> ReplaceAsync(int id, MemberRequest r, CancellationToken ct) => SimpleAsync(id, r.Version, c => ops.Replace(c.Sheet, r, c), ct);
    public Task<RoleActionResponse> DismissAsync(int id, MemberRequest r, CancellationToken ct) => SimpleAsync(id, r.Version, c => ops.Dismiss(c.Sheet, r, c), ct);
    public Task<RoleActionResponse> SuitAsync(int id, RoleEntryRequest r, CancellationToken ct) => SimpleAsync(id, r.Version, c => ops.Suit(c.Sheet, r.Version, c), ct);
    public Task<RoleActionResponse> HousingAsync(int id, ExecHousingRequest r, CancellationToken ct) => SimpleAsync(id, r.Version, c => ops.CorporateHousing(c.Sheet, r, c), ct);

    // Fixer
    public Task<RoleActionResponse> ContactAsync(int id, ContactRequest r, CancellationToken ct) => SimpleAsync(id, r.Version, c => ops.Contact(c.Sheet, r, c), ct);
    public Task<RoleActionResponse> RemoveContactAsync(int id, RoleEntryRequest r, CancellationToken ct) => SimpleAsync(id, r.Version, c => ops.RemoveContact(c.Sheet, r, c), ct);
    public Task<RoleActionResponse> GreaseAsync(int id, GreaseRequest r, CancellationToken ct) => SimpleAsync(id, r.Version, c => ops.Grease(c.Sheet, r, c), ct);

    // Once a month with other Fixers of the Rank; Rank 9 adds a Midnight Market (CP:R p.160-161). The market is a normal
    // generated one organized by this character.
    public async Task<NightMarketDetailDto> OrganizeMarketAsync(int id, OrganizeMarketRequest r, CancellationToken ct)
    {
        var rank = 0;
        var detail = await characters.ChangeAsync(id, r.Version, c => ops.MarkNightMarket(c.Sheet, r.Midnight, c, out rank), ct);
        var who = detail.Sheet.Identity.Handle ?? detail.Sheet.Identity.Name;
        var cool = detail.Report.Stats.FirstOrDefault(s => s.Key == "COOL")?.Effective ?? 0;
        var trading = detail.Report.Skills.FirstOrDefault(s => s.SkillId == "trading")?.Level ?? 0;
        return await markets.CreateAsync(new GenerateMarketRequest
        {
            PresetId = "core", Name = string.IsNullOrWhiteSpace(r.Name) ? null : r.Name.Trim(), Midnight = r.Midnight,
            Organizer = new MarketOrganizer { Name = who, Role = "Fixer", OperatorRank = rank, Trading = cool + trading },
        }, ct);
    }

    // Medtech
    public Task<RoleActionResponse> KnownPharmaAsync(int id, KnownPharmaRequest r, CancellationToken ct) => SimpleAsync(id, r.Version, c => ops.KnownPharma(c.Sheet, r, c), ct);
    public Task<RoleActionResponse> SynthesizeAsync(int id, SynthesizeRequest r, CancellationToken ct) =>
        RunAsync(id, r.Version, r.ToTable, c => (ops.Synthesize(c.Sheet, r, c, out var x), x), ct);
    public Task<RoleActionResponse> RestAsync(int id, RestRequest r, CancellationToken ct) => SimpleAsync(id, r.Version, c => ops.Rest(c.Sheet, r, c), ct);

    // A dose leaves the Medtech's stock and acts on the target; if the target can't take it, the dose comes back.
    public async Task<RoleActionResponse> DoseAsync(int id, DoseRequest r, CancellationToken ct)
    {
        var target = r.TargetCharacterId ?? id;
        string text = "";
        RoleRollResult Result(CharacterDetailDto medtech, Rules.Pharmaceutical drug, string targetName) =>
            new(L.T($"Medicine: {drug.Name} em {targetName}", $"Medicine: {drug.Name} on {targetName}"), 0, 0, 0, null, true, text);

        if (target == id)
        {
            Rules.Pharmaceutical? used = null;
            var detail = await characters.ChangeAsync(id, r.Version, c =>
            {
                var sheet = ops.TakeDose(c.Sheet, r.Drug, c, out var drug);
                used = drug;
                return ops.ApplyPharma(sheet, drug, Name(c.Sheet), c, out text);
            }, ct);
            var self = Result(detail, used!, Name(detail.Sheet));
            if (r.ToTable) await PostAsync(detail, self, ct);
            return new RoleActionResponse(detail, self);
        }

        Rules.Pharmaceutical? dose = null;
        var medtech = await characters.ChangeAsync(id, r.Version, c =>
        {
            var sheet = ops.TakeDose(c.Sheet, r.Drug, c, out var drug);
            dose = drug;
            c.Log(CharacterEventKind.Role, "dose", L.T($"Dose de {drug.Name} aplicada em outro personagem.", $"Dose of {drug.Name} given to another character."));
            return sheet;
        }, ct);
        var from = Name(medtech.Sheet);
        CharacterDetailDto patient;
        try
        {
            var current = await characters.GetAsync(target, ct);
            patient = await characters.ChangeAsync(target, current.Version, c => ops.ApplyPharma(c.Sheet, dose!, from, c, out text), ct);
        }
        catch
        {
            await characters.ChangeAsync(id, medtech.Version, c => ops.ReturnDose(c.Sheet, dose!.Id), ct);
            throw;
        }
        var fresh = await characters.GetAsync(id, ct);
        var result = Result(fresh, dose!, Name(patient.Sheet));
        if (r.ToTable) await PostAsync(fresh, result, ct);
        return new RoleActionResponse(fresh, result);
    }

    // who can receive a dose: the Medtech and the characters seated at the table
    public async Task<IReadOnlyList<DoseTargetDto>> DoseTargetsAsync(int id, CancellationToken ct)
    {
        var seated = await db.TableSeats.AsNoTracking().Where(s => s.CharacterId != null && s.RevokedAt == null).Select(s => s.CharacterId!.Value).ToListAsync(ct);
        var ids = seated.Append(id).Distinct().ToList();
        return await db.Characters.AsNoTracking().Where(c => ids.Contains(c.Id))
            .Select(c => new DoseTargetDto(c.Id, c.Handle ?? c.Name)).ToListAsync(ct);
    }

    private static string Name(CharacterSheet s) => s.Identity.Handle ?? s.Identity.Name;
}
