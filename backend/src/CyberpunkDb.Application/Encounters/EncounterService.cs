using System.Text.Json;
using System.Text.Json.Serialization;
using CyberpunkDb.Application.Abstractions;
using CyberpunkDb.Application.Characters;
using CyberpunkDb.Application.Characters.Calculation;
using CyberpunkDb.Application.Characters.Operations;
using CyberpunkDb.Application.Characters.Rules;
using CyberpunkDb.Application.Common;
using CyberpunkDb.Application.Encounters.Combat;
using CyberpunkDb.Application.Encounters.Rules;
using CyberpunkDb.Application.Npcs;
using CyberpunkDb.Application.Npcs.Compendium;
using CyberpunkDb.Domain.Entities;
using CyberpunkDb.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using CyberpunkDb.Application.Localization;

namespace CyberpunkDb.Application.Encounters;

// Friday Night Firefight. NPCs live in the encounter, PCs on their sheets, so hits on a PC go through the sheet's
// own combat operations. Every write carries the encounter version (409 when stale).
public sealed partial class EncounterService(
    IAppDbContext db,
    CombatRuleBook combat,
    CharacterRuleBook characterRules,
    CharacterService characters,
    NpcService npcs,
    NpcCatalogProvider catalogs,
    NpcCompendium compendium,
    FighterViews views,
    AttackResolver resolver,
    NpcCombat npcCombat,
    IDiceRoller dice,
    IEncounterObserver observer,
    Table.GameClockService clock)
{
    internal static readonly JsonSerializerOptions StateJson = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private const int MaxCount = 12;

    public EncounterRulesDto GetRules() =>
        new(combat.Document, new { characterRules.Document.Combat, characterRules.Document.Derived });

    // library

    public async Task<IReadOnlyList<EncounterSummaryDto>> ListAsync(CancellationToken ct)
    {
        var rows = await db.Encounters.AsNoTracking().OrderByDescending(e => e.UpdatedAt).ToListAsync(ct);
        return rows.Select(e =>
        {
            var s = Deserialize(e.StateJson);
            return new EncounterSummaryDto(e.Id, e.Name, e.Status, e.Round,
                s.Combatants.Count(c => c.Side == CombatSide.Ally), s.Combatants.Count(c => c.Side == CombatSide.Enemy),
                s.Combatants.Count(c => c.Dead || (c.Kind != CombatantKind.Pc && c.Hp <= 0)), e.UpdatedAt);
        }).ToList();
    }

    public async Task<EncounterDetailDto> GetAsync(int id, CancellationToken ct)
    {
        var entity = await FindAsync(id, ct);
        return await DetailAsync(entity, Deserialize(entity.StateJson), null, [], ct);
    }

    public async Task<EncounterDetailDto> CreateAsync(CreateEncounterRequest request, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var entity = new Encounter
        {
            Name = Truncate(string.IsNullOrWhiteSpace(request.Name) ? $"Tiroteio {now:dd/MM HH:mm}" : request.Name.Trim(), 80),
            CreatedAt = now, Status = EncounterStatus.Active,
        };
        Apply(entity, new EncounterState(), now);
        db.Encounters.Add(entity);
        await db.SaveChangesAsync(ct);
        return await DetailAsync(entity, new EncounterState(), null, [], ct);
    }

    public Task<EncounterDetailDto> UpdateAsync(int id, UpdateEncounterRequest r, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(r.Name)) throw RequestValidationException.For("name", L.T("Dê um nome ao encontro.", "Give the encounter a name."));
        return MutateAsync(id, r.Version, (s, e, _) =>
        {
            e.Name = Truncate(r.Name.Trim(), 80);
            return Task.FromResult(s with { Notes = string.IsNullOrWhiteSpace(r.Notes) ? null : Truncate(r.Notes.Trim(), 4000) });
        }, ct);
    }

    public Task<EncounterDetailDto> EndAsync(int id, EncounterVersionRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, (s, e, _) =>
        {
            e.Status = e.Status == EncounterStatus.Active ? EncounterStatus.Ended : EncounterStatus.Active;
            return Task.FromResult(Log(s, null, "end", e.Status == EncounterStatus.Ended ? L.T("Combate encerrado.", "Fight ended.") : L.T("Combate reaberto.", "Fight reopened.")));
        }, ct);

    public async Task DeleteAsync(int id, CancellationToken ct)
    {
        db.Encounters.Remove(await FindAsync(id, ct));
        // no FK here, so unlink the scenes by hand
        foreach (var scene in await db.Scenes.Where(s => s.EncounterId == id).ToListAsync(ct)) scene.EncounterId = null;
        await db.SaveChangesAsync(ct);
        await observer.RemovedAsync(id, ct);
    }

    // combatants

    public Task<EncounterDetailDto> AddCombatantsAsync(int id, AddCombatantsRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, async (s, _, notices) =>
        {
            var count = Math.Clamp(r.Count, 1, MaxCount);
            var added = new List<Combatant>();
            if (r.CharacterId is { } characterId)
            {
                if (s.Combatants.Any(c => c.CharacterId == characterId))
                    throw RequestValidationException.For("characterId", L.T("Esse personagem já está no combate.", "That character is already in the fight."));
                var pc = await characters.GetAsync(characterId, ct);
                added.Add(new Combatant
                {
                    Id = NextId(s, added), Kind = CombatantKind.Pc, Side = r.Side, CharacterId = characterId,
                    Name = pc.Sheet.Identity.Handle is { Length: > 0 } h ? h : pc.Sheet.Identity.Name,
                });
            }
            else if (r.NpcId is { } npcId)
            {
                var npc = await npcs.GetAsync(npcId, ct);
                var snapshot = views.Snapshot(npc.Sheet, npc.Report, await catalogs.GetAsync(ct), npcId, $"NPC salvo: {npc.Sheet.Name}");
                for (var i = 0; i < count; i++)
                    added.Add(Npc(s, added, NameOf(r.Name ?? npc.Sheet.Name, i, count), r.Side, CombatantKind.Npc, snapshot));
            }
            else if (r.Generate is { } generate)
            {
                var catalog = await catalogs.GetAsync(ct);
                for (var i = 0; i < count; i++)
                {
                    var result = await npcs.GenerateAsync(generate with { Seed = generate.Seed is { } seed ? seed + i : null }, ct);
                    if (!result.Success || result.Sheet is null || result.Report is null)
                        throw RequestValidationException.For("generate", string.Join(" ", result.Conflicts.Select(c => c.Message)));
                    var sheet = result.Sheet;
                    var name = r.Name is { Length: > 0 } n ? NameOf(n, i, count) : $"{sheet.Name} ({sheet.Concept})";
                    added.Add(Npc(s, added, name, r.Side, CombatantKind.Npc, views.Snapshot(sheet, result.Report, catalog, null, $"Gerado: {sheet.Concept}, seed {result.Seed}")));
                }
            }
            else if (r.Generic is { } generic)
            {
                var snapshot = views.Generic(generic);
                var baseName = string.IsNullOrWhiteSpace(generic.Name) ? "Inimigo" : generic.Name.Trim();
                for (var i = 0; i < count; i++) added.Add(Npc(s, added, NameOf(baseName, i, count), r.Side, CombatantKind.Generic, snapshot));
            }
            else if (r.CompendiumNpcId is { } compendiumId)
            {
                var npc = compendium.Require(compendiumId);
                if (npc.Sheet is null)
                    throw RequestValidationException.For("compendiumNpcId", L.T("Este NPC não tem ficha oficial.", "This NPC has no official sheet."));
                var snapshot = views.Compendium(npc);
                for (var i = 0; i < count; i++)
                    added.Add(Npc(s, added, NameOf(r.Name ?? npc.Name, i, count), r.Side, CombatantKind.Npc, snapshot));
            }
            else if (r.TeamMember is { } tm)
            {
                var exec = await characters.GetAsync(tm.CharacterId, ct);
                var team = Characters.Roles.RoleState.Get<Characters.Roles.ExecData>(exec.Sheet, Characters.Roles.RoleState.Exec);
                var member = team.Team.FirstOrDefault(m => m.Id == tm.MemberId)
                             ?? throw new NotFoundException(L.T("Team Member não encontrado.", "Team Member not found."));
                if (member.Lost) throw RequestValidationException.For("teamMember", L.T($"{member.Name} saiu da equipe.", $"{member.Name} left the team."));
                var job = characterRules.Document.RoleAbilities.Exec.Jobs.First(j => j.Id == member.Job);
                var snapshot = views.TeamMember(member, job, await catalogs.GetAsync(ct), $"Team Member de {exec.Sheet.Identity.Handle ?? exec.Sheet.Identity.Name}");
                var c = Npc(s, added, member.Name, r.Side, CombatantKind.Npc, snapshot);
                added.Add(member.Hp is { } hp ? c with { Hp = Math.Min(hp, snapshot.MaxHp) } : c);
            }
            else throw RequestValidationException.For("combatant", L.T("Escolha um personagem, um NPC salvo, um do compêndio, um gerado ou um genérico.", "Pick a character, a saved NPC, a compendium one, a generated one or a generic one."));

            notices.Add(L.T($"{added.Count} combatente(s) na mesa.", $"{added.Count} combatant(s) at the table."));
            return Log(s with { Combatants = [.. s.Combatants, .. added] }, null, "join", $"Entraram: {string.Join(", ", added.Select(a => a.Name))}.");
        }, ct);

    public Task<EncounterDetailDto> RemoveCombatantAsync(int id, string combatantId, EncounterVersionRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, (s, _, _) =>
        {
            var c = Require(s, combatantId);
            var next = s with { Combatants = s.Combatants.Where(x => x.Id != combatantId).ToList(), ActiveId = s.ActiveId == combatantId ? null : s.ActiveId };
            return Task.FromResult(Log(next, null, "leave", L.T($"{c.Name} saiu do combate.", $"{c.Name} left the fight.")));
        }, ct);

    // initiative and turns

    // REF + 1d10, ties roll again (CP:R p.168)
    public Task<EncounterDetailDto> RollInitiativeAsync(int id, InitiativeRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, async (s, _, notices) =>
        {
            var fighters = await ViewsAsync(s, ct);
            var who = r.Only is { Count: > 0 } only ? only.ToHashSet() : s.Combatants.Select(c => c.Id).ToHashSet();
            var lines = new List<string>();
            var list = s.Combatants.Select(c =>
            {
                if (!who.Contains(c.Id)) return c;
                var roll = r.Rolls?.GetValueOrDefault(c.Id) is int typed and >= 1 and <= 10 ? typed : dice.Roll(10);
                var reflex = fighters[c.Id].Ref;
                // Initiative Reaction, +1 per Combat Awareness point (CP:R p.146)
                var reaction = fighters[c.Id].Awareness("initiativeReaction");
                // Kerenzikov, Sandevistan on (CP:R p.359)
                var cyber = fighters[c.Id].InitiativeParts ?? [];
                var total = reflex + roll + reaction + cyber.Sum(p => p.Value);
                lines.Add($"{c.Name}: REF {reflex} + {roll}{(reaction > 0 ? $" + Initiative Reaction {reaction}" : "")}{string.Concat(cyber.Select(p => $" + {p.Label} {p.Value}"))} = {total}");
                return c with { Initiative = total, TieBreak = 0 };
            }).ToList();
            list = BreakTies(list);
            var next = s with { Combatants = list };
            next = next with { ActiveId = s.ActiveId ?? next.Queue.FirstOrDefault()?.Id };
            notices.Add(L.T("Iniciativa rolada.", "Initiative rolled."));
            return Log(next, null, "initiative", $"Iniciativa ({combat.Document.Initiative.Source}): {string.Join("; ", lines)}.");
        }, ct);

    // Implants switched on at the table (character-rules.json cyberwareEffects.activate): Speedware raises the stored
    // Initiative (without stacking with what it excludes) until it runs out; Berserk drops the wound penalties; David's
    // Sandevistan jumps to the top and costs Humanity; the rest is a line in the log for the chat.
    public Task<EncounterDetailDto> ActivateCyberAsync(int id, string combatantId, CyberActivateRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, async (s, _, notices) =>
        {
            var c = Require(s, combatantId);
            var fighters = await ViewsAsync(s, ct);
            var f = fighters[c.Id];
            var trait = f.Traits?.FirstOrDefault(t => t.Slug == r.Slug && t.Activate is not null)
                        ?? throw RequestValidationException.For("slug", L.T("Esse cyberware não é ativável neste personagem.", "That cyberware can't be switched on for this character."));
            var a = trait.Activate!;
            if (c.ActiveCyber.ContainsKey(trait.Slug))
                throw RequestValidationException.For("slug", L.T($"{trait.Label} já está ligado.", $"{trait.Label} is already on."));
            var until = s.Round + Math.Max(1, a.Rounds ?? 1) - 1;
            string line;
            switch (a.Effect)
            {
                case "initiative":
                {
                    var excluded = (f.Traits ?? []).Where(t => t.Kind == "initiative" && a.Excludes.Contains(t.Slug, StringComparer.OrdinalIgnoreCase)).Sum(t => t.Add);
                    var delta = c.Initiative is null ? 0 : a.Add - excluded;
                    c = c with { Initiative = c.Initiative + delta, ActiveCyber = new(c.ActiveCyber) { [trait.Slug] = new ActiveCyberState(until, delta) } };
                    line = L.T($"+{a.Add} na Iniciativa até o fim da rodada {until}{(excluded > 0 ? $" (não acumula com {excluded:+0})" : "")}.",
                        $"+{a.Add} to Initiative until the end of Round {until}{(excluded > 0 ? $" (doesn't stack with {excluded:+0})" : "")}.");
                    break;
                }
                case "ignoreWounds":
                    c = c with { ActiveCyber = new(c.ActiveCyber) { [trait.Slug] = new ActiveCyberState(until) } };
                    line = L.T($"Ignora as penalidades de ferimento até o fim da rodada {until}.", $"Ignores wound penalties until the end of Round {until}.");
                    break;
                case "top":
                {
                    var top = s.Combatants.Where(x => x.Id != c.Id && x.Initiative is not null).Select(x => x.Initiative!.Value).DefaultIfEmpty(0).Max();
                    c = c with { Initiative = top + 1, TieBreak = 0 };
                    var loss = a.Humanity is { } expr ? Characters.Operations.Dice.Roll(expr, dice) ?? 0 : 0;
                    if (loss > 0 && c.CharacterId is { } pc) await characters.LoseHumanityAsync(pc, loss, trait.Label, ct);
                    line = L.T($"Vai ao topo da Iniciativa e ganha uma Ação extra{(loss > 0 ? $"; perde {loss} de Humanidade ({a.Humanity})" : "")}.",
                        $"Goes to the top of the Initiative and gains an extra Action{(loss > 0 ? $"; loses {loss} Humanity ({a.Humanity})" : "")}.");
                    break;
                }
                default:
                    line = trait.Note;
                    break;
            }
            s = Replace(s, c);
            if (s.ActiveId is null && c.Initiative is not null) s = s with { ActiveId = s.Queue.FirstOrDefault()?.Id };
            return Log(s, c.Id, "cyber", line);
        }, ct);

    private static string Label(Dictionary<string, FighterView> fighters, string id, string slug) =>
        fighters.GetValueOrDefault(id)?.Traits?.FirstOrDefault(t => t.Slug == slug)?.Label ?? slug;

    public Task<EncounterDetailDto> SetInitiativeAsync(int id, string combatantId, SetInitiativeRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, (s, _, _) =>
        {
            var c = Require(s, combatantId);
            var next = Replace(s, c with { Initiative = r.Initiative, TieBreak = 0 });
            next = next with { Combatants = BreakTies(next.Combatants) };
            return Task.FromResult(Log(next, c.Id, "initiative", L.T($"{c.Name}: Iniciativa {r.Initiative} (ajuste manual).", $"{c.Name}: Initiative {r.Initiative} (manual adjustment).")));
        }, ct);

    // The moved combatant takes the Initiative of its new neighbor below (above if it's last) and the tie is settled
    // in the GM's order, so the queue stays sorted.
    public Task<EncounterDetailDto> MoveInQueueAsync(int id, string combatantId, MoveInQueueRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, (s, _, _) =>
        {
            var c = Require(s, combatantId);
            if (r.BeforeId == c.Id) return Task.FromResult(s);
            var order = s.Queue.Where(x => x.Id != c.Id).ToList();
            var at = r.BeforeId is null ? order.Count : order.FindIndex(x => x.Id == r.BeforeId);
            if (at < 0) throw new NotFoundException(L.T("Combatente não encontrado.", "Combatant not found."));
            order.Insert(at, c);

            var initiative = (at + 1 < order.Count ? order[at + 1].Initiative : null) ?? (at > 0 ? order[at - 1].Initiative : null)
                ?? throw RequestValidationException.For("initiative", L.T("Role a iniciativa primeiro.", "Roll initiative first."));
            order[at] = c with { Initiative = initiative };
            var group = order.Where(x => x.Initiative == initiative).ToList();
            var tieBreaks = group.Select((x, i) => (x.Id, TieBreak: group.Count == 1 ? 0 : group.Count - i)).ToDictionary(x => x.Id, x => x.TieBreak);
            var list = s.Combatants.Select(x => x.Id == c.Id ? order[at] : x)
                .Select(x => tieBreaks.TryGetValue(x.Id, out var t) ? x with { TieBreak = t } : x).ToList();
            var next = s with { Combatants = list };
            return Task.FromResult(Log(next, c.Id, "initiative", L.T($"{c.Name}: movido na fila (Iniciativa {initiative}, ajuste manual).", $"{c.Name}: moved in the queue (Initiative {initiative}, manual adjustment).")));
        }, ct);

    public Task<EncounterDetailDto> SetActiveAsync(int id, string combatantId, EncounterVersionRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, (s, _, _) => Task.FromResult(s with { ActiveId = Require(s, combatantId).Id }), ct);

    // An NPC Solo's Combat Awareness (CP:R p.146): points = Rank, checked like the sheet. In a running fight moving
    // them costs an Action, which the GM judges.
    public Task<EncounterDetailDto> SetAwarenessAsync(int id, string combatantId, CombatantAwarenessRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, (s, _, _) =>
        {
            var c = Require(s, combatantId);
            if (c.Kind == CombatantKind.Pc) throw RequestValidationException.For("split", L.T("O Combat Awareness de um PC fica na ficha.", "A PC's Combat Awareness lives on the sheet."));
            var snapshot = c.Snapshot;
            var rule = characterRules.FindRole(snapshot?.Role)?.Ability.Split;
            if (rule is null || !string.Equals(snapshot?.Role, "Solo", StringComparison.OrdinalIgnoreCase))
                throw RequestValidationException.For("split", L.T($"{c.Name} não é Solo: não tem Combat Awareness.", $"{c.Name} isn't a Solo: no Combat Awareness."));
            var split = Characters.Operations.ProgressionOperations.ValidSplit(rule, Math.Max(1, snapshot!.RoleRank), r.Split);
            var text = split.Count == 0 ? "—" : string.Join(", ", split.Select(kv => $"{kv.Key} {kv.Value}"));
            return Task.FromResult(Log(Replace(s, c with { Awareness = split }), c.Id, "awareness",
                L.T($"{c.Name}: Combat Awareness {text} (CP:R p.146).", $"{c.Name}: Combat Awareness {text} (CP:R p.146).")));
        }, ct);

    // what the players' Initiative queue calls this fighter (the GM decides; hidden ones still take their place)
    public Task<EncounterDetailDto> SetQueueNameAsync(int id, string combatantId, CombatantQueueNameRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, (s, _, _) => Task.FromResult(Replace(s, Require(s, combatantId) with { QueueName = r.Show })), ct);

    // Fire burns at the end of the Turn (CP:R p.180). Skips the dead; past the bottom a new Round starts (p.168).
    // a new Round moves the campaign clock 3 seconds (CP:R p.126), so effects count down with the fight
    public async Task<EncounterDetailDto> NextTurnAsync(int id, EncounterVersionRequest r, CancellationToken ct)
    {
        var newRound = false;
        var detail = await MutateAsync(id, r.Version, async (s, entity, notices) =>
        {
            if (s.Combatants.All(c => c.Initiative is null)) throw RequestValidationException.For("initiative", L.T("Role a iniciativa primeiro.", "Roll initiative first."));
            if (s.Find(s.ActiveId) is { } current)
                foreach (var burning in current.Conditions.Where(x => x.StartsWith("OnFire:")).ToList())
                    s = await EnvironmentOnAsync(s, current.Id, burning["OnFire:".Length..], null, notices, ct);

            var fighters = await ViewsAsync(s, ct);
            var queue = s.Queue.Where(c => c.Initiative is not null).ToList();
            var index = queue.FindIndex(c => c.Id == s.ActiveId);
            var round = s.Round;
            for (var step = 0; step < queue.Count; step++)
            {
                index++;
                if (index >= queue.Count) { index = 0; round++; }
                if (!fighters[queue[index].Id].Dead) break;
            }
            var actor = queue[index];
            var next = s with { ActiveId = actor.Id, Round = round };
            // house rule: the dodge penalty lasts until the dodger's own next Turn
            if (actor.DodgesThisRound != 0) next = Replace(next, actor with { DodgesThisRound = 0 });
            if (round != s.Round)
            {
                // Spot Weakness / Damage Deflection reset every Round
                next = next with { Combatants = next.Combatants.Select(c => c.RoundFlags.Count == 0 ? c : c with { RoundFlags = [] }).ToList() };
                next = Log(next, null, "round", $"Rodada {round}.");
                newRound = true;
                next = await BackupArrivesAsync(next, round, notices, ct);
                // implants switched on run out (Sandevistan gives its Initiative back)
                foreach (var c in next.Combatants.Where(c => c.ActiveCyber.Values.Any(a => a.UntilRound < round)).ToList())
                {
                    var ended = c.ActiveCyber.Where(a => a.Value.UntilRound < round).ToList();
                    var delta = ended.Sum(a => a.Value.InitiativeDelta);
                    next = Replace(next, c with
                    {
                        ActiveCyber = c.ActiveCyber.Where(a => a.Value.UntilRound >= round).ToDictionary(a => a.Key, a => a.Value),
                        Initiative = c.Initiative is { } init ? init - delta : null,
                    });
                    foreach (var (slug, _) in ended)
                        next = Log(next, c.Id, "cyber", L.T($"{c.Name}: {Label(fighters, c.Id, slug)} desligou.", $"{c.Name}: {Label(fighters, c.Id, slug)} switched off."));
                }
            }
            var view = fighters[actor.Id];
            // Ranger boomerang comes back to a Targeting Scope (Black Chrome p.100)
            if (next.Find(actor.Id) is { Thrown.Count: > 0 } thrower)
            {
                var back = thrower.Thrown.Where(k => view.Weapon(k)?.ReturnsWith is { } scope && view.HasCyberware(scope)).ToList();
                if (back.Count > 0)
                {
                    next = Replace(next, thrower with { Thrown = thrower.Thrown.Except(back).ToList() });
                    foreach (var k in back) next = Log(next, actor.Id, "return", L.T($"{view.Weapon(k)!.Name} volta para a mão de {actor.Name}.", $"{view.Weapon(k)!.Name} comes back to {actor.Name}'s hand."));
                }
            }
            if (view.MustDeathSave) notices.Add(L.T($"{actor.Name} está Mortally Wounded: role o Death Save antes do turno (CP:R p.188).", $"{actor.Name} is Mortally Wounded: roll the Death Save before the turn (CP:R p.188)."));
            if (actor.Conditions.Contains("Prone")) notices.Add(L.T($"{actor.Name} está Prone: precisa do Get Up antes de mover (CP:R p.169).", $"{actor.Name} is Prone: needs a Get Up before moving (CP:R p.169)."));
            entity.Round = round;
            return Log(next, actor.Id, "turn", L.T($"Turno de {actor.Name}.", $"{actor.Name}'s turn."));
        }, ct);
        if (newRound) await clock.AdvanceAsync(characterRules.Document.RoleAbilities.Clock.RoundSeconds.Value, ct);
        return detail;
    }

    // Lawman Backup (CP:R p.158-159): an Action; d10 <= Rank answers, 1d6 Rounds later they arrive; a 6 sends the next tier
    // (Rank 10: two groups). Nobody answering can be tried again next Turn.
    public Task<EncounterDetailDto> CallBackupAsync(int id, string combatantId, BackupRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, async (s, _, notices) =>
        {
            var caller = Require(s, combatantId);
            if (caller.CharacterId is not { } characterId)
                throw RequestValidationException.For("combatantId", L.T("Só um Lawman da mesa chama reforço.", "Only a Lawman PC calls Backup."));
            var pc = await characters.GetAsync(characterId, ct);
            var rank = pc.Sheet.Roles.FirstOrDefault(x => x.Role.Equals("Lawman", StringComparison.OrdinalIgnoreCase))?.Rank
                       ?? throw RequestValidationException.For("combatantId", L.T($"{caller.Name} não é Lawman.", $"{caller.Name} isn't a Lawman."));
            var law = characterRules.Document.RoleAbilities.Lawman;
            var roll = r.Roll ?? dice.Roll(10);
            if (roll > rank)
            {
                notices.Add(L.T($"d10 = {roll}, acima do Rank {rank}: ninguém respondeu. Dá para tentar de novo no próximo turno.", $"d10 = {roll}, over Rank {rank}: nobody answered. Try again next Turn."));
                return Log(s, caller.Id, "backup", L.T($"{caller.Name} chamou reforço: ninguém respondeu (d10 {roll}).", $"{caller.Name} called Backup: nobody answered (d10 {roll})."));
            }
            var arrival = r.ArrivalRoll ?? dice.Roll(6);
            var tier = Array.IndexOf(law.Tiers, Characters.Rules.RoleAbilityRules.Band(law.Tiers, rank));
            var groups = 1;
            if (arrival == 6)
            {
                if (tier < law.Tiers.Length - 1) tier++;
                else groups = 2;
            }
            var t = law.Tiers[tier];
            var call = new BackupCall($"bk{s.Backups.Count + 1}-{s.Round}", caller.Id, tier, s.Round + arrival, groups);
            var text = L.T($"{caller.Name} chamou reforço (d10 {roll}): {t.Name}{(groups > 1 ? " ×2" : "")} chega em {arrival} rodada(s), na rodada {call.ArrivesRound}.",
                $"{caller.Name} called Backup (d10 {roll}): {t.Name}{(groups > 1 ? " ×2" : "")} arrives in {arrival} Round(s), on Round {call.ArrivesRound}.");
            notices.Add(text);
            return Log(s with { Backups = [.. s.Backups, call] }, caller.Id, "backup", text);
        }, ct);

    private async Task<EncounterState> BackupArrivesAsync(EncounterState s, int round, List<string> notices, CancellationToken ct)
    {
        var due = s.Backups.Where(b => b.ArrivesRound <= round).ToList();
        if (due.Count == 0) return s;
        var law = characterRules.Document.RoleAbilities.Lawman;
        var catalog = await catalogs.GetAsync(ct);
        var added = new List<Combatant>();
        foreach (var call in due)
        {
            var tier = law.Tiers[Math.Clamp(call.Tier, 0, law.Tiers.Length - 1)];
            var side = s.Find(call.CallerId)?.Side ?? CombatSide.Ally;
            var snapshot = views.Backup(tier, catalog, law.InitiativeRef.Value);
            var count = tier.Count * call.Groups;
            for (var i = 0; i < count; i++)
            {
                var c = Npc(s, added, NameOf(tier.Name, i, count), side, CombatantKind.Generic, snapshot);
                added.Add(c with { Initiative = law.InitiativeRef.Value + dice.Roll(10) });
            }
            notices.Add(L.T($"Reforço chegou: {tier.Name} ×{count}.", $"Backup arrived: {tier.Name} ×{count}."));
        }
        var next = s with { Combatants = BreakTies([.. s.Combatants, .. added]), Backups = s.Backups.Except(due).ToList() };
        return Log(next, null, "backup", L.T($"Reforço chegou: {string.Join(", ", added.Select(a => a.Name))}.", $"Backup arrived: {string.Join(", ", added.Select(a => a.Name))}."));
    }

    // attacks

    public Task<EncounterDetailDto> AttackAsync(int id, AttackRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, async (s, e, notices) =>
        {
            var fighters = await ViewsAsync(s, ct);
            CheckLuck(fighters, r);
            // From the table the attack waits for the target's dodge and the attacker's Critical Injury roll.
            return r.Interactive
                ? await ContinueAttackAsync(s, e, notices, fighters, r, [], ct)
                : await ApplyAttackAsync(s, e, notices, fighters, r, ct);
        }, ct);

    private async Task<EncounterState> ApplyAttackAsync(EncounterState s, Encounter e, List<string> notices, Dictionary<string, FighterView> fighters,
        AttackRequest r, CancellationToken ct)
    {
        s = s with { Pending = null };
        var (attacker, targets) = Participants(fighters, r);
        var plan = resolver.Resolve(r, attacker, targets, dice);

        // snapshot for the undo: the fight plus the sheets of the PCs involved
        var before = JsonSerializer.Serialize(s, StateJson);
        var pcs = targets.Prepend(attacker).Select(f => f.CharacterId).OfType<int>().Distinct().ToList();
        var sheets = new List<SheetSnapshot>();
        foreach (var pc in pcs)
        {
            var (_, json) = await characters.SnapshotAsync(pc, ct);
            sheets.Add(new SheetSnapshot(pc, 0, json));
        }

        // ammo first: if the magazine can't pay, nothing happens
        s = await SpendAmmoAsync(s, attacker, plan, r.Mode, ct);
        // LUCK goes with the shot, the reserved reroll point too, also on the reroll itself, which put the sheet back
        // to before the first shot (the sheet snapshot above gives it back on undo)
        var luck = r.Luck + (r.RerollLuck || r.RerollOf is not null ? 1 : 0);
        if (luck > 0 && attacker.CharacterId is { } shooter) await characters.SpendLuckAsync(shooter, luck, ct);
        // CP:R p.344, or the bolt waiting for its Action
        if (plan.Jammed) s = await SetJammedAsync(s, attacker, plan.WeaponKey, true, ct);
        if (plan.Destroyed) s = await SetDestroyedAsync(s, attacker, plan.WeaponKey, ct);
        // thrown weapons leave the hand (CP:R p.177, Black Chrome p.100)
        if (plan.LeavesHand && s.Find(attacker.Id) is { } thrower)
            s = Replace(s, thrower with { Thrown = [.. thrower.Thrown.Where(k => k != plan.WeaponKey), plan.WeaponKey] });

        var results = new List<TargetResult>();
        foreach (var planned in plan.Hits)
        {
            var hit = planned;
            (s, hit) = AwarenessOnHit(s, attacker, fighters[hit.TargetId], hit);
            var (state, result) = await ApplyHitAsync(s, fighters[hit.TargetId], hit, r, notices, ct);
            s = state;
            results.Add(result with { Attack = plan.AttackTotal });
            // every Evasion roll counts towards the next dodge's penalty until the dodger's next Turn
            if (hit.DefenseRoll is not null && plan.Mode != AttackMode.Suppressive && s.Find(hit.TargetId) is { } dodger)
                s = Replace(s, dodger with { DodgesThisRound = dodger.DodgesThisRound + 1 });
        }
        for (var i = 0; i < sheets.Count; i++)
            sheets[i] = sheets[i] with { Version = (await characters.SnapshotAsync(sheets[i].CharacterId, ct)).Version };
        var seq = s.AttackSeq + 1;
        s = s with { AttackSeq = seq, Undo = new AttackUndo(seq, e.Version + 1, before, sheets, r) };
        var melee = attacker.Weapon(plan.WeaponKey)?.Pick(plan.ModeId)?.Melee ?? false;
        var attack = new AttackResult(attacker.Name, plan.WeaponName, plan.Mode, plan.AttackRoll, plan.AttackTotal, results, plan.Notes, attacker.Id, seq, melee,
            plan.AttackExtra, r.CritDice, r.RerollLuck, r.RerollOf);
        _lastAttack = attack;
        var summary = plan.Mode == AttackMode.Suppressive
            ? string.Join("; ", results.Select(t => $"{t.TargetName}: {t.Notes.FirstOrDefault()}"))
            : string.Join("; ", results.Select(t => t.Hit ? L.T($"{t.TargetName}: acertou, {t.Damage} de dano{(t.Through is { } th ? $", {th} no HP" : "")}{(t.CriticalInjury is { } ci ? $", {ci}" : "")}", $"{t.TargetName}: hit, {t.Damage} damage{(t.Through is { } th2 ? $", {th2} to HP" : "")}{(t.CriticalInjury is { } ci2 ? $", {ci2}" : "")}") : $"{t.TargetName}: errou"));
        return Log(s, attacker.Id, "attack",
            L.T($"{attacker.Name} ataca com {plan.WeaponName} ({ModeLabel(plan.Mode)}): d10 {plan.AttackRoll} → {plan.AttackTotal}. {summary}.", $"{attacker.Name} attacks with {plan.WeaponName} ({ModeLabel(plan.Mode)}): d10 {plan.AttackRoll} → {plan.AttackTotal}. {summary}."));
    }

    // Combat Awareness, once a Round (CP:R p.146). Spot Weakness adds to the attacker's first hit; Damage Deflection
    // takes 1 per 2 points (max 5) off the first damage the target takes. Both before armor.
    private (EncounterState, PlannedHit) AwarenessOnHit(EncounterState s, FighterView attacker, FighterView target, PlannedHit hit)
    {
        if (!hit.Hit || hit.Damage <= 0) return (s, hit);
        var spot = attacker.Awareness("spotWeakness");
        if (spot > 0 && s.Find(attacker.Id) is { } a && !a.RoundFlags.Contains(SpotWeakness))
        {
            hit = hit with { Damage = hit.Damage + spot, Notes = [.. hit.Notes, L.T($"Spot Weakness: +{spot} no dano (CP:R p.146).", $"Spot Weakness: +{spot} damage (CP:R p.146).")] };
            s = Replace(s, a with { RoundFlags = [.. a.RoundFlags, SpotWeakness] });
        }
        var deflect = Math.Min(5, target.Awareness("damageDeflection") / 2);
        if (deflect > 0 && s.Find(target.Id) is { } t && !t.RoundFlags.Contains(DamageDeflection))
        {
            hit = hit with { Damage = Math.Max(0, hit.Damage - deflect), Notes = [.. hit.Notes, L.T($"Damage Deflection: −{deflect} no dano (CP:R p.146).", $"Damage Deflection: −{deflect} damage (CP:R p.146).")] };
            s = Replace(s, t with { RoundFlags = [.. t.RoundFlags, DamageDeflection] });
        }
        return (s, hit);
    }

    private const string SpotWeakness = "spotWeakness";
    private const string DamageDeflection = "damageDeflection";

    private static (FighterView Attacker, List<FighterView> Targets) Participants(Dictionary<string, FighterView> fighters, AttackRequest r)
    {
        var attacker = fighters.GetValueOrDefault(r.AttackerId) ?? throw new NotFoundException(L.T("Atacante não está no combate.", "The attacker isn't in the fight."));
        if (attacker.Dead) throw RequestValidationException.For("attackerId", L.T($"{attacker.Name} está morto.", $"{attacker.Name} is dead."));
        var targets = r.TargetIds.Distinct().Select(t => fighters.GetValueOrDefault(t) ?? throw new NotFoundException(L.T("Alvo não está no combate.", "The target isn't in the fight."))).ToList();
        return (attacker, targets);
    }

    private AttackResult? _lastAttack;

    // the GM decides where it landed
    public Task<EncounterDetailDto> PickUpAsync(int id, string combatantId, UnjamRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, async (s, _, _) =>
        {
            var c = Require(s, combatantId);
            if (!c.Thrown.Contains(r.Weapon)) throw RequestValidationException.For("weapon", L.T("Essa arma não está no chão.", "That weapon isn't on the ground."));
            var name = (await ViewsAsync(s, ct))[c.Id].Weapon(r.Weapon)?.Name ?? r.Weapon;
            return Log(Replace(s, c with { Thrown = c.Thrown.Where(k => k != r.Weapon).ToList() }), c.Id, "pick-up",
                L.T($"{c.Name} pega {name} do chão.", $"{c.Name} picks {name} up."));
        }, ct);

    // costs an Action (CP:R p.344)
    public Task<EncounterDetailDto> UnjamAsync(int id, string combatantId, UnjamRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, async (s, _, _) =>
        {
            var c = Require(s, combatantId);
            var fighter = (await ViewsAsync(s, ct))[c.Id];
            var weapon = fighter.Weapon(r.Weapon) ?? throw RequestValidationException.For("weapon", L.T("Arma não encontrada.", "Weapon not found."));
            if (!weapon.Jammed) throw RequestValidationException.For("weapon", L.T($"{weapon.Name} não está travada.", $"{weapon.Name} isn't jammed."));
            s = await SetJammedAsync(s, fighter, weapon.Key, false, ct);
            return Log(s, c.Id, "unjam", weapon.Bolt
                ? L.T($"{c.Name} manobra o ferrolho de {weapon.Name} (Ação).", $"{c.Name} works the bolt of {weapon.Name} (Action).")
                : L.T($"{c.Name} destrava {weapon.Name} (Ação).", $"{c.Name} unjams {weapon.Name} (Action)."));
        }, ct);

    // Modes that stay on the weapon (weapon-rules.json): an Action, a Move Action or a minute, as the rule says.
    public Task<EncounterDetailDto> SwitchModeAsync(int id, string combatantId, WeaponModeSwitchRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, async (s, _, _) =>
        {
            var c = Require(s, combatantId);
            var fighter = (await ViewsAsync(s, ct))[c.Id];
            var weapon = fighter.Weapon(r.Weapon) ?? throw RequestValidationException.For("weapon", L.T("Arma não encontrada.", "Weapon not found."));
            var mode = weapon.Modes?.FirstOrDefault(m => m.ModeId == r.Mode && m.ModeSwitch is not (null or WeaponModes.Free))
                       ?? throw RequestValidationException.For("mode", L.T($"{weapon.Name} não tem o modo '{r.Mode}' para ligar.", $"{weapon.Name} has no '{r.Mode}' mode to switch to."));
            if (mode.ModeActive) throw RequestValidationException.For("mode", L.T($"{weapon.Name} já está em {mode.ModeLabel}.", $"{weapon.Name} is already in {mode.ModeLabel}."));
            if (fighter.Kind == CombatantKind.Pc && fighter.CharacterId is { } characterId)
                await characters.SetWeaponModeAsync(characterId, weapon.Key, r.Mode, ct);
            else s = Replace(s, c with { Modes = new Dictionary<string, string>(c.Modes) { [weapon.Key] = r.Mode } });
            var cost = AttackResolver.SwitchCost(mode.ModeSwitch);
            return Log(s, c.Id, "mode", L.T($"{c.Name} passa {weapon.Name} para {mode.ModeLabel} ({cost}).", $"{c.Name} switches {weapon.Name} to {mode.ModeLabel} ({cost})."));
        }, ct);

    private async Task<EncounterState> SetDestroyedAsync(EncounterState s, FighterView fighter, string weaponKey, CancellationToken ct)
    {
        if (fighter.Kind == CombatantKind.Pc && fighter.CharacterId is { } characterId)
        {
            await characters.SetWeaponDestroyedAsync(characterId, weaponKey, true, ct);
            return s;
        }
        var c = Require(s, fighter.Id);
        return Replace(s, c with { Destroyed = [.. c.Destroyed.Where(k => k != weaponKey), weaponKey] });
    }

    private async Task<EncounterState> SetJammedAsync(EncounterState s, FighterView fighter, string weaponKey, bool jammed, CancellationToken ct)
    {
        if (fighter.Kind == CombatantKind.Pc && fighter.CharacterId is { } characterId)
        {
            await characters.SetJammedAsync(characterId, weaponKey, jammed, ct);
            return s;
        }
        var c = Require(s, fighter.Id);
        var list = c.Jammed.Where(k => k != weaponKey).ToList();
        if (jammed) list.Add(weaponKey);
        return Replace(s, c with { Jammed = list });
    }

    // House rule: the LUCK point reserved with the attack pays for this. The attack goes back and the attacker's d10
    // is rolled again; the targets' choices and dice stay. Only right after it, like the undo. characterId: a player
    // may only reroll their own character's attack.
    public async Task<EncounterDetailDto> RerollAttackAsync(int id, AttackRerollRequest r, int? characterId, CancellationToken ct)
    {
        var entity = await FindAsync(id, ct);
        var current = Deserialize(entity.StateJson);
        if (current.Undo is not { Request: { RerollLuck: true } request } undo || undo.Seq != r.Seq || undo.EncounterVersion != entity.Version)
            throw new ConflictException(L.T("Esse ataque não pode mais ser rerrolado: algo mudou no combate depois dele.", "That attack can't be rerolled anymore: something changed in the fight after it."));
        if (characterId is { } own && current.Find(request.AttackerId)?.CharacterId != own)
            throw RequestValidationException.For("seq", L.T("Só dá para rerrolar um ataque seu.", "You can only reroll an attack of yours."));
        foreach (var sheet in undo.Sheets)
            if ((await characters.SnapshotAsync(sheet.CharacterId, ct)).Version != sheet.Version)
                throw new ConflictException(L.T("Uma ficha mudou depois do ataque; ele não pode mais ser rerrolado.", "A sheet changed after the attack; it can't be rerolled anymore."));
        return await MutateAsync(id, entity.Version, async (_, e, notices) =>
        {
            foreach (var sheet in undo.Sheets)
                await characters.RestoreAsync(sheet.CharacterId, sheet.Version, sheet.SheetJson, L.T("Ataque rerrolado com Sorte na mesa.", "Attack rerolled with LUCK on the table."), ct);
            var s = Deserialize(undo.State) with { AttackSeq = current.AttackSeq, Undo = null };
            var name = current.Find(request.AttackerId)?.Name ?? request.AttackerId;
            s = Log(s, request.AttackerId, "reroll", L.T($"{name} rerrola o ataque com a Sorte reservada.", $"{name} rerolls the attack with the reserved LUCK."));
            var again = request with { AttackRoll = null, AttackExtra = null, RerollLuck = false, RerollOf = undo.Seq };
            var fighters = await ViewsAsync(s, ct);
            return again.Interactive
                ? await ContinueAttackAsync(s, e, notices, fighters, again, [.. again.TargetIds], ct)
                : await ApplyAttackAsync(s, e, notices, fighters, again, ct);
        }, ct, undone: undo.Seq);
    }

    // Only right after the attack: anything else done in the fight, or on one of those sheets, closes the undo.
    public async Task<EncounterDetailDto> UndoAttackAsync(int id, EncounterVersionRequest r, CancellationToken ct)
    {
        var entity = await FindAsync(id, ct);
        if (entity.Version != r.Version)
            throw new ConflictException(L.T("Este combate foi alterado em outra janela. Recarregue para ver a versão atual.", "This fight was changed in another window. Reload to see the current version."));
        var current = Deserialize(entity.StateJson);
        if (current.Undo is not { } undo || undo.EncounterVersion != entity.Version)
            throw new ConflictException(L.T("Não há ataque para desfazer: algo mudou no combate depois dele.", "There's no attack to undo: something changed in the fight after it."));
        foreach (var sheet in undo.Sheets)
            if ((await characters.SnapshotAsync(sheet.CharacterId, ct)).Version != sheet.Version)
                throw new ConflictException(L.T("Uma ficha mudou depois do ataque; desfaça à mão.", "A sheet changed after the attack; undo it by hand."));
        using (Table.CharacterBroadcast.Quiet())
            foreach (var sheet in undo.Sheets)
                await characters.RestoreAsync(sheet.CharacterId, sheet.Version, sheet.SheetJson, L.T("Ataque desfeito na mesa de combate.", "Attack undone on the combat table."), ct);

        var state = Log(Deserialize(undo.State) with { AttackSeq = current.AttackSeq, Undo = null }, null, "undo", L.T("Último ataque desfeito.", "Last attack undone."));
        Apply(entity, state, DateTime.UtcNow);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException(L.T("Este combate foi alterado ao mesmo tempo em outra janela. Recarregue e tente de novo.", "This fight was changed at the same time in another window. Reload and try again."));
        }
        var detail = await DetailAsync(entity, state, null, [], ct) with { UndoneAttack = undo.Seq };
        await observer.ChangedAsync(detail, ct);
        return detail;
    }

    // From the magazine the mode fires from, plus a charge from the one it drains (AVAR railgun battery)
    private async Task<EncounterState> SpendAmmoAsync(EncounterState s, FighterView attacker, PlannedAttack plan, AttackMode mode, CancellationToken ct)
    {
        var weapon = attacker.Weapon(plan.WeaponKey);
        if (weapon is null || !plan.UsesAmmo) return s;
        if (attacker.Kind == CombatantKind.Pc)
        {
            var id = attacker.CharacterId!.Value;
            var sheet = await characters.GetAsync(id, ct);
            var fireMode = mode switch { AttackMode.Autofire => FireMode.Autofire, AttackMode.Suppressive => FireMode.Suppressive, _ => FireMode.Single };
            var after = await characters.FireAsync(id, new FireRequest(sheet.Version, weapon.Key, fireMode, plan.Rounds, plan.MagazineId), ct);
            if (plan.Drains is { } drained) await characters.FireAsync(id, new FireRequest(after.Version, weapon.Key, FireMode.Single, 1, drained), ct);
            return s;
        }
        var c = Require(s, attacker.Id);
        var ammo = new Dictionary<string, int>(c.Ammo);
        void Take(string? magazine, int rounds)
        {
            var key = magazine is null ? weapon.Key : FighterViews.ExtraAmmoKey(weapon.Key, magazine);
            var full = magazine is null ? weapon.Magazines?.FirstOrDefault(m => m.Id is null)?.Capacity ?? weapon.Magazine ?? 0
                : weapon.Magazines?.FirstOrDefault(m => m.Id == magazine)?.Capacity ?? 0;
            var left = ammo.GetValueOrDefault(key, full);
            if (left < rounds) throw RequestValidationException.For("weapon", L.T($"{weapon.Name} tem {left} bala(s); recarregue.", $"{weapon.Name} has {left} round(s); reload."));
            ammo[key] = left - rounds;
        }
        Take(plan.MagazineId, plan.Rounds);
        if (plan.Drains is { } drain) Take(drain, 1);
        return Replace(s, c with { Ammo = ammo });
    }

    private async Task<(EncounterState, TargetResult)> ApplyHitAsync(EncounterState s, FighterView target, PlannedHit hit, AttackRequest r,
        List<string> notices, CancellationToken ct)
    {
        var notes = new List<string>(hit.Notes);
        string Loc() => hit.Location == InjuryLocation.Head ? L.T("cabeça", "head") : "corpo";
        if (!hit.Hit || hit.Damage <= 0 && !hit.Critical)
            return (s, new TargetResult(target.Id, target.Name, hit.Hit, 0, hit.Dv, hit.DefenseRoll, hit.Defense, hit.Dice, 0, Loc(), null, false,
                null, null, false, null, null, notes));

        var amount = hit.Damage;
        int? absorbed = null;
        var destroyed = false;
        if (!r.IgnoreCover && target.CoverId is { } coverId && s.Covers.FirstOrDefault(c => c.Id == coverId) is { Hp: > 0 } cover)
        {
            // CP:R p.182: cover takes the hit; excess is lost. CP:R p.174: a blast that destroys the cover hits in full.
            var left = cover.Hp - amount;
            destroyed = left <= 0;
            absorbed = Math.Min(cover.Hp, amount);
            s = ReplaceCover(s, cover with { Hp = Math.Max(0, left) });
            if (destroyed) s = s with { Combatants = s.Combatants.Select(c => c.CoverId == cover.Id ? c with { CoverId = null } : c).ToList() };
            notes.Add(destroyed ? L.T($"{cover.Label} foi destruída.", $"{L.D(cover.Label)} was destroyed.") : $"{cover.Label} absorveu o golpe ({Math.Max(0, left)} HP restantes).");
            if (!(hit.Explosive && destroyed))
                return (s, new TargetResult(target.Id, target.Name, true, 0, hit.Dv, hit.DefenseRoll, hit.Defense, hit.Dice, amount, Loc(), absorbed, destroyed,
                    null, 0, false, null, target.WoundState.ToString(), notes));
        }

        // A held Bulletproof Shield works like cover (CP:R p.184, p.182): it takes the hit, excess is lost; a blast that
        // breaks it still hits in full.
        if (target.Kind == CombatantKind.Pc && target.ShieldHp is > 0 and var shieldHp && target.CharacterId is { } holder)
        {
            var taken = Math.Min(shieldHp, amount);
            var broken = amount >= shieldHp;
            await characters.DamageShieldAsync(holder, taken, ct);
            notes.Add(broken ? L.T("O escudo quebrou.", "The shield broke.") : L.T($"O escudo absorveu o golpe ({shieldHp - taken} HP restantes).", $"The shield took the hit ({shieldHp - taken} HP left)."));
            if (!(hit.Explosive && broken))
                return (s, new TargetResult(target.Id, target.Name, true, 0, hit.Dv, hit.DefenseRoll, hit.Defense, hit.Dice, amount, Loc(), taken, broken,
                    null, 0, false, null, target.WoundState.ToString(), notes));
        }

        // railguns and monoblades ignore armor under a given SP (weapon-rules.json)
        var targetSp = hit.Location == InjuryLocation.Head ? target.SpHead : target.SpBody;
        var bypass = hit.IgnoreArmorBelow is { } below && targetSp < below;
        if (bypass) notes.Add(L.T($"SP {targetSp} abaixo de {hit.IgnoreArmorBelow}: a armadura é ignorada.", $"SP {targetSp} is below {hit.IgnoreArmorBelow}: the armor is ignored."));
        var hitRules = new HitRules(hit.Knockout, hit.NoCrit, hit.NoAblation, hit.Ablation);
        var (next, sp, through, after, crit) = await DamageAsync(s, target, amount, hit.Location, hit.HalveArmor, bypass, hit.Critical, r.CritRoll,
            $"{ModeLabel(hit.Mode)}", fromAttack: true, notes, notices, ct, hitRules);
        s = next;

        // aimed shots at a hand or a leg (CP:R p.170)
        if (hit.Mode == AttackMode.AimedLeg && through > 0)
            (s, crit) = await AddNamedCriticalAsync(s, target, "Broken Leg", notes, ct, crit);
        // martial arts strikes: their Critical Injury besides the damage, and conditions like Prone
        if (hit.InjuryOnHit is { } injury)
            (s, crit) = await AddNamedCriticalAsync(s, target, injury, notes, ct, crit, hit.Location, L.T("Golpe especial", "Special Move"));
        if (hit.ConditionOnHit is { } condition && s.Find(target.Id) is { } struck && !struck.Conditions.Contains(condition))
        {
            s = Replace(s, struck with { Conditions = [.. struck.Conditions, condition] });
            notes.Add(L.T($"{target.Name} fica {condition}.", $"{target.Name} is now {condition}."));
        }
        if (hit.Mode == AttackMode.AimedHand && through > 0) notes.Add(L.T("O alvo derruba um item da mão, à escolha do atacante (CP:R p.170).", "The target drops a held item, of the attacker's choice (CP:R p.170)."));

        return (s, new TargetResult(target.Id, target.Name, true, 0, hit.Dv, hit.DefenseRoll, hit.Defense, hit.Dice, amount, Loc(), absorbed, destroyed,
            sp, through, crit is not null, crit, after.ToString(), notes));
    }

    // damage, healing, Death Saves

    public Task<EncounterDetailDto> DamageCombatantAsync(int id, string combatantId, ManualDamageRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, async (s, _, notices) =>
        {
            if (r.Amount < 0) throw RequestValidationException.For("amount", L.T("Dano não pode ser negativo.", "Damage can't be negative."));
            var fighters = await ViewsAsync(s, ct);
            var target = fighters.GetValueOrDefault(combatantId) ?? throw new NotFoundException(L.T("Combatente não encontrado.", "Combatant not found."));
            var notes = new List<string>();
            var (next, _, through, after, crit) = await DamageAsync(s, target, r.Amount, r.Location, r.HalveArmor, r.BypassArmor, r.Critical, null,
                r.Description ?? L.T("dano manual", "manual damage"), fromAttack: r.Critical, notes, notices, ct);
            return Log(next, target.Id, "damage", L.T($"{target.Name}: {r.Amount} de dano ({(r.Location == InjuryLocation.Head ? "cabeça" : "corpo")}), {through} no HP", $"{target.Name}: {r.Amount} damage ({(r.Location == InjuryLocation.Head ? "head" : "body")}), {through} to HP")
                + (crit is not null ? $", {crit}" : "") + $". {Translate(after)}.");
        }, ct);

    // CP:R p.180-181. Never causes Critical Injuries.
    public Task<EncounterDetailDto> EnvironmentAsync(int id, string combatantId, EnvironmentDamageRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, (s, _, notices) => EnvironmentOnAsync(s, combatantId, r.EnvironmentId, r.Dice, notices, ct), ct);

    private async Task<EncounterState> EnvironmentOnAsync(EncounterState s, string combatantId, string environmentId, List<int>? typed,
        List<string> notices, CancellationToken ct)
    {
        var env = combat.Document.Environment.Value.FirstOrDefault(e => e.Id == environmentId)
                  ?? throw RequestValidationException.For("environmentId", L.T($"'{environmentId}' não existe.", $"'{environmentId}' doesn't exist."));
        var fighters = await ViewsAsync(s, ct);
        var target = fighters.GetValueOrDefault(combatantId) ?? throw new NotFoundException(L.T("Combatente não encontrado.", "Combatant not found."));
        var rolled = AttackResolver.RollDice(env.Damage, typed, dice);
        var (next, _, through, after, _) = await DamageAsync(s, target, rolled.Sum(), InjuryLocation.Body, false, env.BypassArmor, false, null,
            env.Label, fromAttack: false, [], notices, ct);
        return Log(next, target.Id, "environment", L.T($"{target.Name}: {env.Label}, {rolled.Sum()} de dano, {through} no HP. {Translate(after)}.", $"{target.Name}: {L.D(env.Label)}, {rolled.Sum()} damage, {through} to HP. {Translate(after)}."));
    }

    private async Task<(EncounterState State, int? Sp, int Through, WoundState After, string? Critical)> DamageAsync(
        EncounterState s, FighterView target, int amount, InjuryLocation location, bool halve, bool bypass, bool critical, int? critRoll,
        string description, bool fromAttack, List<string> notes, List<string> notices, CancellationToken ct, HitRules? rules = null)
    {
        var noCrit = rules?.NoCrit == true;
        if (target.Kind == CombatantKind.Pc)
        {
            var id = target.CharacterId!.Value;
            var before = await characters.GetAsync(id, ct);
            var wasMortal = before.Report.Health.WoundState == WoundState.Mortally;
            var sp = DamageMath.EffectiveSp(location == InjuryLocation.Head ? before.Report.Armor.Head.Sp : before.Report.Armor.Body.Sp, halve, bypass);
            var after = await characters.DamageAsync(id, new DamageRequest(before.Version, amount, location, bypass, description, halve,
                rules?.Knockout ?? false, rules?.NoAblation ?? false, rules?.Ablation), ct);
            var through = before.Report.Health.CurrentHp - after.Report.Health.CurrentHp;
            string? crit = null;
            if (!noCrit && (critical || (fromAttack && wasMortal && through > 0)))
            {
                var active = after.Sheet.Injuries.Where(i => i.Status != InjuryStatus.Healed && i.Location == location).Select(i => i.Name);
                var def = npcCombat.RollCritical(location, active, critRoll, dice);
                after = await characters.AddInjuryAsync(id, new AddInjuryRequest(after.Version, location, def.Name), ct);
                crit = def.Name;
                notes.Add(L.T($"Critical Injury: {def.Name}. {def.Effect} (+{characterRules.Document.Combat.CriticalInjury.Value.BonusDamage} no HP)", $"Critical Injury: {def.Name}. {L.D(def.Effect)} (+{characterRules.Document.Combat.CriticalInjury.Value.BonusDamage} to HP)"));
            }
            notices.AddRange(after.Notices);
            return (s, sp, through, after.Report.Health.WoundState, crit);
        }

        var c = Require(s, target.Id);
        var outcome = npcCombat.Damage(c, amount, location, halve, bypass, fromAttack, rules);
        notes.AddRange(outcome.Notes);
        var updated = outcome.Combatant;
        string? critName = null;
        if (!noCrit && (critical || (fromAttack && outcome.Before == WoundState.Mortally && outcome.Through > 0)))
        {
            var def = npcCombat.RollCritical(location, updated.Injuries.Where(i => i.Location == location).Select(i => i.Name), critRoll, dice);
            updated = npcCombat.AddCritical(updated, def, location);
            critName = def.Name;
            notes.Add(L.T($"Critical Injury: {def.Name}. {def.Effect} (+{characterRules.Document.Combat.CriticalInjury.Value.BonusDamage} no HP)", $"Critical Injury: {def.Name}. {L.D(def.Effect)} (+{characterRules.Document.Combat.CriticalInjury.Value.BonusDamage} to HP)"));
        }
        var after2 = npcCombat.Wound(updated);
        if (after2 != outcome.Before) notices.Add($"{c.Name}: {Translate(after2)}.");
        return (Replace(s, updated), outcome.Sp, outcome.Through, after2, critName);
    }

    private async Task<(EncounterState, string?)> AddNamedCriticalAsync(EncounterState s, FighterView target, string name, List<string> notes,
        CancellationToken ct, string? already, InjuryLocation location = InjuryLocation.Body, string? cause = null)
    {
        var def = characterRules.FindCriticalInjury(location, name) ?? characterRules.FindCriticalInjury(InjuryLocation.Body, name)
                  ?? characterRules.FindCriticalInjury(InjuryLocation.Head, name);
        if (def is null) { notes.Add($"{name}?"); return (s, already); }
        var where = characterRules.FindCriticalInjury(location, name) is null ? (location == InjuryLocation.Head ? InjuryLocation.Body : InjuryLocation.Head) : location;
        if (target.Kind == CombatantKind.Pc)
        {
            var sheet = await characters.GetAsync(target.CharacterId!.Value, ct);
            if (sheet.Sheet.Injuries.Any(i => i.Status != InjuryStatus.Healed && i.Name == name)) return (s, already);
            await characters.AddInjuryAsync(target.CharacterId.Value, new AddInjuryRequest(sheet.Version, where, name), ct);
        }
        else
        {
            var c = Require(s, target.Id);
            if (c.Injuries.Any(i => i.Name == name)) return (s, already);
            s = Replace(s, npcCombat.AddCritical(c, def, where));
        }
        var what = cause ?? L.T("Tiro na perna", "Shot to the leg");
        notes.Add(L.T($"{what}: {name}. {def.Effect}", $"{what}: {name}. {L.D(def.Effect)}"));
        return (s, already is null ? name : $"{already}, {name}");
    }

    // Costs an Action (CP:R p.171). PCs take the rounds from the sheet (loaded kind first); NPCs just get a full mag.
    public Task<EncounterDetailDto> ReloadAsync(int id, string combatantId, ReloadCombatantRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, async (s, _, notices) =>
        {
            var c = Require(s, combatantId);
            var fighters = await ViewsAsync(s, ct);
            var weapon = fighters[c.Id].Weapon(r.Weapon) ?? throw RequestValidationException.For("weapon", L.T("Arma não encontrada.", "Weapon not found."));
            // main magazine, or an extra one (Tommyknocker shotgun, Crowd Buster battery...)
            var magazine = weapon.Magazines?.FirstOrDefault(m => m.Id == r.Magazine)
                           ?? (r.Magazine is null && weapon.Magazine is { } capacity ? new MagazineView(null, L.T("Pente", "Magazine"), weapon.Rounds ?? 0, capacity, false) : null)
                           ?? throw RequestValidationException.For("weapon", L.T($"{weapon.Name} não tem esse pente.", $"{weapon.Name} has no such magazine."));
            if (magazine.Rounds >= magazine.Capacity)
                throw RequestValidationException.For("weapon", L.T($"{weapon.Name}: {magazine.Label} já está cheio.", $"{weapon.Name}: {magazine.Label} is already full."));
            if (c.Kind == CombatantKind.Pc)
            {
                var sheet = await characters.GetAsync(c.CharacterId!.Value, ct);
                notices.AddRange((await characters.ReloadAsync(c.CharacterId.Value, new ReloadRequest(sheet.Version, weapon.Key, Magazine: r.Magazine), ct)).Notices);
            }
            else
            {
                var key = r.Magazine is null ? weapon.Key : FighterViews.ExtraAmmoKey(weapon.Key, r.Magazine);
                s = Replace(s, c with { Ammo = new Dictionary<string, int>(c.Ammo) { [key] = magazine.Capacity } });
            }
            var what = r.Magazine is null ? weapon.Name : $"{weapon.Name} ({magazine.Label})";
            return Log(s, c.Id, "reload", L.T($"{c.Name} recarrega {what} (Ação).", $"{c.Name} reloads {what} (Action)."));
        }, ct);

    public Task<EncounterDetailDto> HealAsync(int id, string combatantId, HealCombatantRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, async (s, _, notices) =>
        {
            var c = Require(s, combatantId);
            if (c.Kind == CombatantKind.Pc)
            {
                var sheet = await characters.GetAsync(c.CharacterId!.Value, ct);
                notices.AddRange((await characters.HealAsync(c.CharacterId.Value, new HealRequest(sheet.Version, r.Amount, L.T("Mesa de combate", "Combat table")), ct)).Notices);
                return Log(s, c.Id, "heal", $"{c.Name} recuperou {r.Amount} HP.");
            }
            return Log(Replace(s, npcCombat.Heal(c, r.Amount)), c.Id, "heal", $"{c.Name} recuperou {r.Amount} HP.");
        }, ct);

    // never past full SP
    public Task<EncounterDetailDto> AdjustArmorAsync(int id, string combatantId, CombatantArmorRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, async (s, _, notices) =>
        {
            var c = Require(s, combatantId);
            var where = r.Location == Npcs.ArmorSlot.Head ? L.T("cabeça", "head") : L.T("corpo", "body");
            if (c.Kind == CombatantKind.Pc)
            {
                notices.AddRange((await characters.AdjustArmorAsync(c.CharacterId!.Value, r.Location, r.Delta, L.T("Mesa de combate", "Combat table"), ct)).Notices);
                return Log(s, c.Id, "armor", $"SP de {where} de {c.Name}: {(r.Delta > 0 ? "+" : "")}{r.Delta}.");
            }
            var snapshot = c.Snapshot ?? throw RequestValidationException.For("combatantId", L.T("Combatente sem ficha.", "Fighter without a sheet."));
            var next = r.Location == Npcs.ArmorSlot.Head
                ? c with { SpHead = Math.Clamp(c.SpHead + r.Delta, 0, snapshot.MaxSpHead) }
                : c with { SpBody = Math.Clamp(c.SpBody + r.Delta, 0, snapshot.MaxSpBody) };
            return Log(Replace(s, next), c.Id, "armor", $"SP de {where} de {c.Name}: {(r.Location == Npcs.ArmorSlot.Head ? next.SpHead : next.SpBody)}.");
        }, ct);

    public Task<EncounterDetailDto> StabilizeAsync(int id, string combatantId, EncounterVersionRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, async (s, _, notices) =>
        {
            var c = Require(s, combatantId);
            if (c.Kind == CombatantKind.Pc)
            {
                var sheet = await characters.GetAsync(c.CharacterId!.Value, ct);
                notices.AddRange((await characters.StabilizeAsync(c.CharacterId.Value, new VersionRequest(sheet.Version), ct)).Notices);
            }
            else s = Replace(s, npcCombat.Stabilize(c));
            return Log(s, c.Id, "stabilize", L.T($"{c.Name} foi estabilizado.", $"{c.Name} was stabilized."));
        }, ct);

    public Task<EncounterDetailDto> DeathSaveAsync(int id, string combatantId, DeathSaveCombatantRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, async (s, _, notices) =>
        {
            var c = Require(s, combatantId);
            if (c.Kind == CombatantKind.Pc)
            {
                var sheet = await characters.GetAsync(c.CharacterId!.Value, ct);
                var after = await characters.DeathSaveAsync(c.CharacterId.Value, new DeathSaveRequest(sheet.Version, r.Roll), ct);
                notices.AddRange(after.Notices);
                return Log(s, c.Id, "death-save", $"{c.Name}: {string.Join(" ", after.Notices)}");
            }
            var roll = r.Roll ?? dice.Roll(10);
            if (roll is < 1 or > 10) throw RequestValidationException.For("roll", "O d10 vai de 1 a 10.");
            var (next, survived, text) = npcCombat.DeathSave(c, roll);
            notices.Add($"{c.Name}: {(survived ? "sobreviveu" : "morreu")}.");
            return Log(Replace(s, next), c.Id, "death-save", $"{c.Name}: {text}");
        }, ct);

    // Flashbangs and other effects hand out Critical Injuries without a crit roll: PCs on their sheet, NPCs here.
    public Task<EncounterDetailDto> InjuryAsync(int id, string combatantId, CombatantInjuryRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, async (s, _, notices) =>
        {
            var c = Require(s, combatantId);
            var def = characterRules.FindCriticalInjury(r.Location, r.Name)
                      ?? throw RequestValidationException.For("name", L.T($"{r.Name} não está na tabela de Critical Injuries {(r.Location == InjuryLocation.Head ? "da cabeça" : "do corpo")}.", $"{r.Name} isn't on the {(r.Location == InjuryLocation.Head ? "head" : "body")} Critical Injury table."));
            if (c.Kind == CombatantKind.Pc)
            {
                var sheet = await characters.GetAsync(c.CharacterId!.Value, ct);
                notices.AddRange((await characters.AddInjuryAsync(c.CharacterId.Value, new AddInjuryRequest(sheet.Version, r.Location, def.Name, ApplyBonusDamage: r.BonusDamage), ct)).Notices);
            }
            else
            {
                if (c.Injuries.Any(i => i.Name.Equals(def.Name, StringComparison.OrdinalIgnoreCase)))
                    throw RequestValidationException.For("name", L.T($"{c.Name} já sofre de {def.Name}.", $"{c.Name} already has {def.Name}."));
                s = Replace(s, npcCombat.AddCritical(c, def, r.Location, r.BonusDamage));
            }
            return Log(s, c.Id, "injury", L.T($"{c.Name}: Critical Injury {def.Name}{(r.BonusDamage ? " (+5 de dano)" : "")}.", $"{c.Name}: Critical Injury {def.Name}{(r.BonusDamage ? " (+5 damage)" : "")}."));
        }, ct);

    public Task<EncounterDetailDto> ConditionAsync(int id, string combatantId, ConditionRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, (s, _, _) =>
        {
            var c = Require(s, combatantId);
            if (string.IsNullOrWhiteSpace(r.Condition)) throw RequestValidationException.For("condition", L.T("Informe a condição.", "Enter the condition."));
            var condition = r.Condition.Trim();
            var list = r.On ? c.Conditions.Where(x => !x.StartsWith("OnFire:") || !condition.StartsWith("OnFire:")).Append(condition).Distinct().ToList()
                            : c.Conditions.Where(x => x != condition).ToList();
            return Task.FromResult(Log(Replace(s, c with { Conditions = list }), c.Id, "condition", $"{c.Name}: {(r.On ? "+" : "−")} {condition}."));
        }, ct);

    // cover

    public Task<EncounterDetailDto> AddCoverAsync(int id, CoverRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, (s, _, _) =>
        {
            var hp = r.Hp ?? combat.CoverHp(r.Material, r.Thick);
            if (hp <= 0) throw RequestValidationException.For("material", L.T($"Isso não para bala: não é cobertura ({combat.Document.CoverRules.Source}).", $"That doesn't stop bullets: it isn't cover ({combat.Document.CoverRules.Source})."));
            var cover = new CoverPiece
            {
                Id = $"K{Enumerable.Range(1, 999).First(n => s.Covers.All(c => c.Id != $"K{n}"))}",
                Label = string.IsNullOrWhiteSpace(r.Label) ? "Cobertura" : Truncate(r.Label.Trim(), 60), Material = r.Material, Thick = r.Thick,
                MaxHp = hp, Hp = hp,
            };
            return Task.FromResult(Log(s with { Covers = [.. s.Covers, cover] }, null, "cover", $"Cobertura: {cover.Label} ({hp} HP)."));
        }, ct);

    public Task<EncounterDetailDto> RemoveCoverAsync(int id, string coverId, EncounterVersionRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, (s, _, _) => Task.FromResult(s with
        {
            Covers = s.Covers.Where(c => c.Id != coverId).ToList(),
            Combatants = s.Combatants.Select(c => c.CoverId == coverId ? c with { CoverId = null } : c).ToList(),
        }), ct);

    public Task<EncounterDetailDto> DamageCoverAsync(int id, string coverId, CoverDamageRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, (s, _, _) =>
        {
            var cover = s.Covers.FirstOrDefault(c => c.Id == coverId) ?? throw new NotFoundException(L.T("Cobertura não encontrada.", "Cover not found."));
            var hp = Math.Max(0, cover.Hp - Math.Max(0, r.Amount));
            s = ReplaceCover(s, cover with { Hp = hp });
            if (hp == 0) s = s with { Combatants = s.Combatants.Select(c => c.CoverId == coverId ? c with { CoverId = null } : c).ToList() };
            return Task.FromResult(Log(s, null, "cover", L.T($"{cover.Label}: {r.Amount} de dano, {hp} HP{(hp == 0 ? " (destruída)" : "")}.", $"{L.D(cover.Label)}: {r.Amount} damage, {hp} HP{(hp == 0 ? " (destroyed)" : "")}.")));
        }, ct);

    public Task<EncounterDetailDto> TakeCoverAsync(int id, string combatantId, TakeCoverRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, (s, _, _) =>
        {
            var c = Require(s, combatantId);
            if (r.CoverId is { } coverId && s.Covers.FirstOrDefault(x => x.Id == coverId) is not { Hp: > 0 })
                throw RequestValidationException.For("coverId", L.T("Essa cobertura não existe ou já foi destruída.", "That cover doesn't exist or was already destroyed."));
            var label = r.CoverId is null ? null : s.Covers.First(x => x.Id == r.CoverId).Label;
            return Task.FromResult(Log(Replace(s, c with { CoverId = r.CoverId }), c.Id, "cover",
                label is null ? L.T($"{c.Name} saiu da cobertura.", $"{c.Name} left cover.") : L.T($"{c.Name} está atrás de {label}.", $"{c.Name} is behind {L.D(label)}.")));
        }, ct);

    // Moving Combat Awareness points costs an Action (CP:R p.146). Just logged, the GM judges the Turn.
    public async Task LogAwarenessAsync(int characterId, CancellationToken ct)
    {
        var running = await db.Encounters.Where(e => e.Status == EncounterStatus.Active).ToListAsync(ct);
        foreach (var e in running)
        {
            if (Deserialize(e.StateJson).Combatants.FirstOrDefault(c => c.CharacterId == characterId) is not { } c) continue;
            try
            {
                await MutateAsync(e.Id, e.Version, (s, _, _) => Task.FromResult(Log(s, c.Id, "awareness",
                    L.T($"{c.Name} redistribui o Combat Awareness (gasta uma Ação, CP:R p.146).", $"{c.Name} redistributes Combat Awareness (spends an Action, CP:R p.146)."))),
                    ct, allowPending: true);
            }
            catch (ConflictException)
            {
                // the fight changed meanwhile: the split is saved anyway, we just lose the log line
            }
        }
    }

    // plumbing

    private async Task<EncounterDetailDto> MutateAsync(int id, int version,
        Func<EncounterState, Encounter, List<string>, Task<EncounterState>> operation, CancellationToken ct, bool allowPending = false, int? undone = null)
    {
        var entity = await FindAsync(id, ct);
        if (entity.Version != version)
            throw new ConflictException(L.T("Este combate foi alterado em outra janela. Recarregue para ver a versão atual.", "This fight was changed in another window. Reload to see the current version."));
        // a pending attack (dodge / crit roll) blocks everything except its own steps and the GM's cancel
        if (!allowPending && Deserialize(entity.StateJson).Pending is not null)
            throw new ConflictException(L.T("Há um ataque esperando decisão (esquiva ou Critical Injury). Resolva ou cancele antes.", "An attack is waiting for a decision (dodge or Critical Injury). Resolve or cancel it first."));
        var notices = new List<string>();
        _lastAttack = null;
        // sheets touched here don't broadcast themselves, the fight sends the result below
        EncounterState state;
        using (Table.CharacterBroadcast.Quiet())
        {
            // the undo only lasts until the next change
            state = await operation(Deserialize(entity.StateJson) with { Undo = null }, entity, notices);
            Apply(entity, state, DateTime.UtcNow);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                throw new ConflictException(L.T("Este combate foi alterado ao mesmo tempo em outra janela. Recarregue e tente de novo.", "This fight was changed at the same time in another window. Reload and try again."));
            }
        }
        var detail = await DetailAsync(entity, state, _lastAttack, notices, ct) with { UndoneAttack = undone };
        await observer.ChangedAsync(detail, ct);
        return detail;
    }

    private async Task<EncounterDetailDto> DetailAsync(Encounter e, EncounterState s, AttackResult? attack, IReadOnlyList<string> notices, CancellationToken ct)
    {
        var fighters = await ViewsAsync(s, ct);
        return new EncounterDetailDto(e.Id, e.Name, e.Version, e.Status, s.Round, s.ActiveId, e.CreatedAt, e.UpdatedAt,
            s.Queue.Select(c => fighters[c.Id]).ToList(), s.Covers, s.Log.TakeLast(200).ToList(), s.Notes, attack, notices,
            Pending: PendingViewOf(s.Pending, fighters));
    }

    // Only a PC has LUCK, and only what is left this session (CP:R p.130).
    private static void CheckLuck(Dictionary<string, FighterView> fighters, AttackRequest r)
    {
        if (r.Luck == 0 && !r.RerollLuck) return;
        if (r.Luck < 0) throw RequestValidationException.For("luck", L.T("A Sorte gasta não pode ser negativa.", "LUCK spent can't be negative."));
        var attacker = fighters.GetValueOrDefault(r.AttackerId);
        if (attacker?.LuckAvailable is not { } left)
            throw RequestValidationException.For("luck", L.T("Só personagens de jogador gastam Sorte.", "Only player characters spend LUCK."));
        if (r.Luck + (r.RerollLuck ? 1 : 0) > left)
            throw RequestValidationException.For("luck", L.T($"Sorte insuficiente: restam {left} pontos nesta sessão.", $"Not enough LUCK: {left} points left this session."));
    }

    // a PC whose sheet was deleted shows up as a placeholder
    private async Task<Dictionary<string, FighterView>> ViewsAsync(EncounterState s, CancellationToken ct)
    {
        var result = new Dictionary<string, FighterView>();
        foreach (var c in s.Combatants)
        {
            var dodgePenalty = -c.DodgesThisRound * combat.Document.DodgePenaltyPerAttempt.Value;
            if (c.Kind != CombatantKind.Pc) { result[c.Id] = views.ForNpc(c) with { DodgePenalty = dodgePenalty, QueueName = c.QueueName }; continue; }
            try
            {
                result[c.Id] = views.ForPc(c, await characters.GetAsync(c.CharacterId!.Value, ct)) with { RoundFlags = c.RoundFlags, DodgePenalty = dodgePenalty, QueueName = c.QueueName };
            }
            catch (NotFoundException)
            {
                result[c.Id] = new FighterView(c.Id, c.Kind, L.T($"{c.Name} (ficha apagada)", $"{c.Name} (sheet deleted)"), c.Side, c.Initiative, 0, 0, WoundState.Unhurt, 0, null,
                    0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, [], [], c.Conditions, 0, 0, false, true, false, c.CoverId, c.CharacterId, null, null);
            }
        }
        return result;
    }

    private Combatant Npc(EncounterState s, List<Combatant> added, string name, CombatSide side, CombatantKind kind, CombatSnapshot snapshot) => new()
    {
        Id = NextId(s, added), Kind = kind, Name = Truncate(name, 60), Side = side, Snapshot = snapshot,
        Hp = snapshot.MaxHp, SpBody = snapshot.MaxSpBody, SpHead = snapshot.MaxSpHead,
        Ammo = snapshot.Weapons.Where(w => w.Magazine is not null).ToDictionary(w => w.Key, w => w.Magazine!.Value),
    };

    // Ties roll again until someone wins (CP:R p.168). Ties already settled are kept, so changing someone else
    // doesn't reshuffle them.
    private List<Combatant> BreakTies(List<Combatant> list) =>
        list.Select(c => c.Initiative is null || list.Count(o => o.Initiative == c.Initiative) == 1 ? c with { TieBreak = 0 } : c)
            .GroupBy(c => c.Initiative).SelectMany(g =>
            {
                var group = g.ToList();
                if (g.Key is null || group.Count == 1) return group;
                if (group.All(c => c.TieBreak > 0) && group.Select(c => c.TieBreak).Distinct().Count() == group.Count) return group;
                var rolls = new HashSet<int>();
                return group.Select(c =>
                {
                    int roll;
                    do roll = dice.Roll(10) * 100 + dice.Roll(100); while (!rolls.Add(roll));
                    return c with { TieBreak = roll };
                }).ToList();
            })
            .OrderBy(c => list.FindIndex(o => o.Id == c.Id)).ToList();

    private static string NextId(EncounterState s, List<Combatant> added)
    {
        var used = s.Combatants.Concat(added).Select(c => c.Id).ToHashSet();
        return $"C{Enumerable.Range(1, 9999).First(n => !used.Contains($"C{n}"))}";
    }

    private static string NameOf(string name, int index, int count) => count > 1 ? $"{name} #{index + 1}" : name;

    private static Combatant Require(EncounterState s, string id) => s.Find(id) ?? throw new NotFoundException(L.T("Combatente não encontrado.", "Combatant not found."));

    private static EncounterState Replace(EncounterState s, Combatant c) =>
        s with { Combatants = s.Combatants.Select(x => x.Id == c.Id ? c : x).ToList() };

    private static EncounterState ReplaceCover(EncounterState s, CoverPiece c) =>
        s with { Covers = s.Covers.Select(x => x.Id == c.Id ? c : x).ToList() };

    private static EncounterState Log(EncounterState s, string? actor, string kind, string text) =>
        s with { Log = [.. s.Log, new CombatLogEntry(s.Round, actor, kind, text, DateTime.UtcNow)] };

    public static string ModeLabel(AttackMode mode) => mode switch
    {
        AttackMode.Autofire => "Autofire",
        AttackMode.AimedHead => L.T("mirado na cabeça", "aimed at the head"),
        AttackMode.AimedHand => L.T("mirado na mão", "aimed at the hand"),
        AttackMode.AimedLeg => L.T("mirado na perna", "aimed at the leg"),
        AttackMode.ShotgunShell => "Shotgun Shell",
        AttackMode.Explosive => "explosivo",
        AttackMode.Suppressive => "Suppressive Fire",
        _ => "tiro/golpe",
    };

    private static string Translate(WoundState w) => w switch
    {
        WoundState.Lightly => "Lightly Wounded",
        WoundState.Seriously => L.T("Seriously Wounded (−2 em tudo)", "Seriously Wounded (−2 to everything)"),
        WoundState.Mortally => L.T("Mortally Wounded (−4 em tudo, Death Save todo turno)", "Mortally Wounded (−4 to everything, Death Save every turn)"),
        _ => L.T("sem ferimentos", "unhurt"),
    };

    private static void Apply(Encounter entity, EncounterState state, DateTime now)
    {
        entity.Round = state.Round;
        entity.StateJson = JsonSerializer.Serialize(state, StateJson);
        entity.UpdatedAt = now;
        entity.Version++;
    }

    internal static EncounterState Deserialize(string json) =>
        JsonSerializer.Deserialize<EncounterState>(json, StateJson) ?? new EncounterState();

    private async Task<Encounter> FindAsync(int id, CancellationToken ct) =>
        await db.Encounters.FirstOrDefaultAsync(e => e.Id == id, ct) ?? throw new NotFoundException(L.T($"Combate {id} não encontrado.", $"Fight {id} not found."));

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}
