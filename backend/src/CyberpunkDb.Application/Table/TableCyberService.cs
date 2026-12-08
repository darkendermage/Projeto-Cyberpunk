using CyberpunkDb.Application.Abstractions;
using CyberpunkDb.Application.Common;
using CyberpunkDb.Application.Encounters;
using CyberpunkDb.Application.Localization;
using CyberpunkDb.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CyberpunkDb.Application.Table;

// Targets: who an implant hits (Flashbulb, Gang Jazzler...)
public sealed record PlayerCyberRequest(string Slug, List<string>? Targets = null);

public sealed record GmCyberRequest(string CombatantId, string Slug, List<string>? Targets = null);

// any installed implant "used" at the table: a line in the chat with what it does (flashlight finger, Shoulder Cam...)
public sealed record PlayerCyberUseRequest(string Slug);

public sealed record GmCyberUseRequest(string CombatantId, string Slug);

// Implants switched on at the table (Sandevistan, Berserk, Flashbulb...): the fight applies the effect and the chat
// says what happened and what the targets roll. The player does it on its own Turn; the GM any time.
public sealed class TableCyberService(IAppDbContext db, EncounterService encounters, TableTurnService turns, ChatService chat)
{
    public async Task<PlayerEncounterDto> PlayerAsync(TableSeat seat, PlayerCyberRequest r, CancellationToken ct)
    {
        var (detail, own, state) = await turns.OwnFighterAsync(seat, ownTurn: true, ct);
        var after = await ActivateAsync(detail, own.Id, r.Slug, r.Targets, seat, ct);
        return PlayerEncounters.For(after, seat, state);
    }

    public async Task<EncounterDetailDto> GmAsync(int sceneId, GmCyberRequest r, CancellationToken ct) =>
        await ActivateAsync(await SceneEncounterAsync(sceneId, ct), r.CombatantId, r.Slug, r.Targets, null, ct);

    // using a utility implant doesn't need the player's Turn
    public async Task<PlayerEncounterDto> PlayerUseAsync(TableSeat seat, PlayerCyberUseRequest r, CancellationToken ct)
    {
        var (detail, own, state) = await turns.OwnFighterAsync(seat, ownTurn: false, ct);
        await UseAsync(detail, own.Id, r.Slug, seat, ct);
        return PlayerEncounters.For(detail, seat, state);
    }

    public async Task<EncounterDetailDto> GmUseAsync(int sceneId, GmCyberUseRequest r, CancellationToken ct)
    {
        var detail = await SceneEncounterAsync(sceneId, ct);
        await UseAsync(detail, r.CombatantId, r.Slug, null, ct);
        return detail;
    }

    private async Task<EncounterDetailDto> SceneEncounterAsync(int sceneId, CancellationToken ct)
    {
        var encounterId = await db.Scenes.AsNoTracking().Where(s => s.Id == sceneId).Select(s => s.EncounterId).FirstOrDefaultAsync(ct)
                          ?? throw RequestValidationException.For("sceneId", L.T("Esta cena não tem combate.", "This scene has no fight."));
        return await encounters.GetAsync(encounterId, ct);
    }

    private async Task<EncounterDetailDto> ActivateAsync(EncounterDetailDto detail, string combatantId, string slug, List<string>? targets, TableSeat? seat, CancellationToken ct)
    {
        var fighter = detail.Queue.FirstOrDefault(f => f.Id == combatantId) ?? throw new NotFoundException(L.T("Combatente não encontrado.", "Combatant not found."));
        var trait = fighter.Traits?.FirstOrDefault(t => t.Slug == slug && t.Activate is not null)
                    ?? throw RequestValidationException.For("slug", L.T("Esse cyberware não é ativável neste personagem.", "That cyberware can't be switched on for this character."));
        var wasOn = fighter.ActiveCyber?.ContainsKey(slug) ?? false;
        var after = await encounters.ActivateCyberAsync(detail.Id, combatantId, new CyberActivateRequest(detail.Version, slug, targets), ct);
        var line = after.Log.LastOrDefault()?.Text ?? trait.Note;
        var text = wasOn
            ? L.T($"⚡ {fighter.Name}: {line}", $"⚡ {fighter.Name}: {line}")
            : L.T($"⚡ {fighter.Name} ativa {trait.Label}. {line}", $"⚡ {fighter.Name} switches on {trait.Label}. {line}");
        await chat.SendAsync(seat, new SendMessageRequest(text.Length <= 1000 ? text : text[..1000]), ct);
        return after;
    }

    private async Task UseAsync(EncounterDetailDto detail, string combatantId, string slug, TableSeat? seat, CancellationToken ct)
    {
        var fighter = detail.Queue.FirstOrDefault(f => f.Id == combatantId) ?? throw new NotFoundException(L.T("Combatente não encontrado.", "Combatant not found."));
        var implant = fighter.Implants?.FirstOrDefault(i => i.Slug.Equals(slug, StringComparison.OrdinalIgnoreCase))
                      ?? throw RequestValidationException.For("slug", L.T("Esse implante não está instalado.", "That implant isn't installed."));
        if (implant.DisabledUntil is not null)
            throw RequestValidationException.For("slug", L.T($"{implant.Name} está desligado (EMP) até o fim da rodada {implant.DisabledUntil}.", $"{implant.Name} is knocked out (EMP) until the end of Round {implant.DisabledUntil}."));
        var what = fighter.Traits?.FirstOrDefault(t => t.Slug.Equals(implant.Slug, StringComparison.OrdinalIgnoreCase))?.Note ?? implant.Effect;
        var text = L.T($"🔧 {fighter.Name} usa {implant.Name}{(what is { Length: > 0 } ? $": {what}" : ".")}", $"🔧 {fighter.Name} uses {implant.Name}{(what is { Length: > 0 } ? $": {L.D(what)}" : ".")}");
        await chat.SendAsync(seat, new SendMessageRequest(text.Length <= 1000 ? text : text[..1000]), ct);
    }
}
