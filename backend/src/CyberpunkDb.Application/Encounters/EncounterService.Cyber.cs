using CyberpunkDb.Application.Characters;
using CyberpunkDb.Application.Characters.Calculation;
using CyberpunkDb.Application.Characters.Roles;
using CyberpunkDb.Application.Common;
using CyberpunkDb.Application.Encounters.Combat;
using CyberpunkDb.Application.Encounters.Rules;
using CyberpunkDb.Application.Localization;

namespace CyberpunkDb.Application.Encounters;

// Cyberware at the table: implants switched on, no-damage effects (Flashbang, EMP, Sleep...) with their immunities,
// implants knocked out by EMP, and the timed effects that end with the Rounds.
public sealed partial class EncounterService
{
    // a minute of combat (CP:R p.126: a Round is 3 seconds)
    private const int MinuteRounds = 20;

    public static string CooldownKey(string slug) => $"cyber:{slug}";

    // character-rules.json cyberwareEffects.activate: Speedware raises the stored Initiative (without stacking with what it
    // excludes) until it runs out; Berserk drops the wound penalties; David's Sandevistan jumps to the top and costs
    // Humanity; toggles stay on until pressed again; area effects hit the chosen targets; the rest is a line for the chat.
    // Cooldowns run on the campaign clock and live on the PC sheet.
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
            {
                if (!a.Toggle)
                    throw RequestValidationException.For("slug", L.T($"{trait.Label} já está ligado.", $"{trait.Label} is already on."));
                s = Replace(s, c with { ActiveCyber = c.ActiveCyber.Where(x => x.Key != trait.Slug).ToDictionary(x => x.Key, x => x.Value) });
                return Log(s, c.Id, "cyber", L.T($"{trait.Label} desligado.", $"{trait.Label} switched off."));
            }
            if (a.Cooldown is not null && c.CharacterId is { } owner)
            {
                var sheet = await characters.GetAsync(owner, ct);
                var now = (await clock.GetAsync(ct)).Seconds;
                if (sheet.Sheet.Cooldowns.TryGetValue(CooldownKey(trait.Slug), out var ready) && ready > now)
                    throw RequestValidationException.For("slug", L.T($"{trait.Label} ainda não pode ser ativado: volta em {RoleAbilityOperations.Clock(ready - now)} do relógio da campanha.",
                        $"{trait.Label} can't be switched on yet: back in {RoleAbilityOperations.Clock(ready - now)} of campaign time."));
            }
            if (a.Effect == "area" && r.Targets is not { Count: > 0 })
                throw RequestValidationException.For("targets", L.T("Escolha o alvo.", "Pick the target."));

            // toggles last until switched off
            var until = a.Toggle ? int.MaxValue : s.Round + Math.Max(1, a.Rounds ?? 1) - 1;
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
                case "penalty":
                    c = c with { ActiveCyber = new(c.ActiveCyber) { [trait.Slug] = new ActiveCyberState(until) } };
                    line = L.T($"{a.Add} em todas as Ações até desligar. {trait.Note}", $"{a.Add} to every Action until switched off. {L.D(trait.Note)}");
                    break;
                case "move":
                    c = c with { ActiveCyber = new(c.ActiveCyber) { [trait.Slug] = new ActiveCyberState(until) } };
                    line = L.T($"MOVE {a.Add} até desligar. {trait.Note}", $"MOVE {a.Add} until switched off. {L.D(trait.Note)}");
                    break;
                case "toggle":
                    c = c with { ActiveCyber = new(c.ActiveCyber) { [trait.Slug] = new ActiveCyberState(until) } };
                    line = L.T($"Ligado até desligar. {trait.Note}", $"On until switched off. {L.D(trait.Note)}");
                    break;
                case "repairArmor":
                    line = await RepairImplantArmorAsync(c, trait.Label, ct) is { } repaired
                        ? L.T($"A armadura implantada volta à SP máxima ({repaired}).", $"The implant armor goes back to full SP ({repaired}).")
                        : L.T("Nenhuma armadura implantada para reparar.", "No implant armor to repair.");
                    if (c.Kind != CombatantKind.Pc) c = c with { SpBody = c.Snapshot?.MaxSpBody ?? c.SpBody, SpHead = c.Snapshot?.MaxSpHead ?? c.SpHead };
                    break;
                default:
                    line = trait.Note;
                    break;
            }
            s = Replace(s, c);
            if (a.Effect == "area" && a.Area is { } area)
            {
                var (next, result) = await AreaOnAsync(s, area, r.Targets!, r.Rolls, trait.Label, notices, ct);
                s = next;
                line = result;
            }
            if (s.ActiveId is null && c.Initiative is not null) s = s with { ActiveId = s.Queue.FirstOrDefault()?.Id };
            if (a.Cooldown is { } seconds && c.CharacterId is { } pcId)
            {
                await characters.StartCooldownAsync(pcId, CooldownKey(trait.Slug), seconds, trait.Label, ct);
                line += L.T($" Recarga: {RoleAbilityOperations.Clock(seconds)}.", $" Cooldown: {RoleAbilityOperations.Clock(seconds)}.");
            }
            return Log(s, c.Id, "cyber", line);
        }, ct);

    public Task<EncounterDetailDto> AreaEffectAsync(int id, AreaEffectRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, async (s, _, notices) =>
        {
            if (r.TargetIds is not { Count: > 0 }) throw RequestValidationException.For("targetIds", L.T("Escolha pelo menos um alvo.", "Pick at least one target."));
            var (next, line) = await AreaOnAsync(s, r.Effect, r.TargetIds, r.Rolls, string.IsNullOrWhiteSpace(r.Source) ? null : r.Source.Trim(), notices, ct);
            return Log(next, null, "area", line);
        }, ct);

    // the GM knocks an implant out (or brings it back); a hardened one still goes when the GM says so
    public Task<EncounterDetailDto> DisableCyberAsync(int id, string combatantId, DisableCyberRequest r, CancellationToken ct) =>
        MutateAsync(id, r.Version, async (s, _, _) =>
        {
            var c = Require(s, combatantId);
            var f = (await ViewsAsync(s, ct))[c.Id];
            var implant = f.Implants?.FirstOrDefault(i => i.Slug.Equals(r.Slug, StringComparison.OrdinalIgnoreCase))
                          ?? throw RequestValidationException.For("slug", L.T("Esse implante não está instalado.", "That implant isn't installed."));
            if (!r.Off)
            {
                s = Replace(s, c with { DisabledCyber = Without(c.DisabledCyber, implant.Slug) });
                return Log(s, c.Id, "cyber", L.T($"{c.Name}: {implant.Name} volta a funcionar.", $"{c.Name}: {implant.Name} works again."));
            }
            var until = s.Round + Math.Clamp(r.Rounds ?? MinuteRounds, 1, 999) - 1;
            s = Replace(s, c with { DisabledCyber = new(c.DisabledCyber, StringComparer.OrdinalIgnoreCase) { [implant.Slug] = until } });
            var hardened = implant.Hardened ? L.T(" (era blindado: decisão do Mestre)", " (it was hardened: the GM's call)") : "";
            return Log(s, c.Id, "cyber", L.T($"{c.Name}: {implant.Name} desligado até o fim da rodada {until}{hardened}.",
                $"{c.Name}: {implant.Name} is off until the end of Round {until}{hardened}."));
        }, ct);

    // Each target rolls STAT + Skill + 1d10 and must beat the DV (CP:R p.129); the immune skip it; failures get the effect.
    private async Task<(EncounterState State, string Line)> AreaOnAsync(EncounterState s, string effectId, IReadOnlyList<string> targetIds,
        Dictionary<string, int>? rolls, string? source, List<string> notices, CancellationToken ct)
    {
        var rule = combat.Document.AreaEffects.Value.FirstOrDefault(e => e.Id.Equals(effectId, StringComparison.OrdinalIgnoreCase))
                   ?? throw RequestValidationException.For("effect", L.T($"'{effectId}' não existe.", $"'{effectId}' doesn't exist."));
        var fighters = await ViewsAsync(s, ct);
        var lines = new List<string>();
        var until = rule.Rounds is { } rounds ? s.Round + rounds - 1 : (int?)null;
        foreach (var targetId in targetIds.Distinct())
        {
            var f = fighters.GetValueOrDefault(targetId) ?? throw new NotFoundException(L.T("Combatente não encontrado.", "Combatant not found."));
            if (f.Dead) continue;
            if (f.Immune(rule.Immune))
            {
                lines.Add(L.T($"{f.Name}: imune ({ImmuneBy(f, rule.Immune!)}).", $"{f.Name}: immune ({ImmuneBy(f, rule.Immune!)})."));
                continue;
            }
            if (rule.Ignite is { } env)
            {
                var c = Require(s, f.Id);
                s = Replace(s, c with { Conditions = c.Conditions.Where(x => !x.StartsWith("OnFire:")).Append($"OnFire:{env}").ToList() });
                lines.Add(L.T($"{f.Name} pega fogo (dano no fim de cada turno até gastar uma Ação para se apagar).", $"{f.Name} catches fire (damage at the end of each Turn until they spend an Action to put it out)."));
                continue;
            }
            var check = "";
            if (rule.Dv is { } dv && rule.Skill is { } skill)
            {
                var (total, label) = await CheckBaseAsync(f, skill, rule.Stat ?? "WILL", ct);
                var d10 = rolls?.GetValueOrDefault(f.Id) is int typed and >= 1 and <= 10 ? typed : dice.Roll(10);
                var sum = total + d10;
                check = $"{label} {total} + {d10} = {sum} vs DV{dv}";
                if (sum > dv)
                {
                    lines.Add(L.T($"{f.Name}: {check}, resiste.", $"{f.Name}: {check}, resists."));
                    continue;
                }
            }
            var parts = new List<string>();
            foreach (var injury in rule.Injuries)
            {
                if (f.Immune(injury.Immune))
                {
                    parts.Add(L.T($"sem {injury.Name} ({ImmuneBy(f, injury.Immune!)})", $"no {injury.Name} ({ImmuneBy(f, injury.Immune!)})"));
                    continue;
                }
                var (next, added) = await TimedInjuryAsync(s, f, injury, until, rule.Label, ct);
                s = next;
                parts.Add(added ?? L.T($"{injury.Name} (já tinha)", $"{injury.Name} (already had it)"));
            }
            foreach (var condition in rule.Conditions)
            {
                var c = Require(s, f.Id);
                var timed = until is { } u ? c.Timed.Append(new TimedCombatEffect("condition", condition, u, Source: rule.Label)).ToList() : c.Timed;
                s = Replace(s, c with { Conditions = c.Conditions.Append(condition).Distinct().ToList(), Timed = timed });
                parts.Add(condition);
            }
            if (rule.Damage is { } expression)
            {
                var rolled = AttackResolver.RollDice(expression, null, dice).Sum();
                var notes = new List<string>();
                // straight to HP, no ablation, no Critical Injury (CP:R p.345-346)
                var (next, _, _, after, _) = await DamageAsync(s, f, rolled, InjuryLocation.Body, false, true, false, null,
                    source ?? rule.Label, fromAttack: false, notes, notices, ct, new HitRules(false, true, true, null));
                s = next;
                parts.Add(L.T($"{rolled} de dano direto no HP ({Translate(after)})", $"{rolled} damage straight to HP ({Translate(after)})"));
            }
            if (rule.Disable > 0)
            {
                var (next, text) = Disable(s, f, rule.Disable, until ?? s.Round + MinuteRounds - 1);
                s = next;
                parts.Add(text);
            }
            lines.Add($"{f.Name}: {(check.Length > 0 ? check + " — " : "")}{string.Join(", ", parts)}.");
        }
        var head = source is null ? rule.Label : $"{source} ({rule.Label})";
        var span = until is { } end ? L.T($" Dura até o fim da rodada {end}.", $" Lasts until the end of Round {end}.") : "";
        var page = rule.Source is { } src ? $" ({src.Split(" (")[0]})" : "";
        return (s, $"{head}{page}: {string.Join(" ", lines)}{span}");
    }

    // STAT + Skill (with the wound and implant penalties), from the sheet for PCs
    private async Task<(int Total, string Label)> CheckBaseAsync(FighterView f, string skill, string stat, CancellationToken ct)
    {
        var name = characterRules.FindSkill(skill) is { } def ? L.SkillName(def.Name, def.NamePt) : skill;
        if (f.CharacterId is { } pc)
        {
            var r = (await characters.GetAsync(pc, ct)).Report;
            var line = r.Skills.FirstOrDefault(x => x.SkillId == skill && x.Specialization is null);
            return (line?.Total ?? (r.Stats.FirstOrDefault(x => x.Key.Equals(stat, StringComparison.OrdinalIgnoreCase))?.Effective ?? 0) + r.ActionPenalty, name);
        }
        var known = f.Skills?.FirstOrDefault(x => x.Id.Equals(skill, StringComparison.OrdinalIgnoreCase));
        return (known?.Value ?? (f.Stats?.FirstOrDefault(x => x.Id.Equals(stat, StringComparison.OrdinalIgnoreCase))?.Value ?? 0) + f.ActionPenalty, name);
    }

    // the injury without Bonus Damage, removed when it runs out (null = until treated); returns what was added
    private async Task<(EncounterState, string?)> TimedInjuryAsync(EncounterState s, FighterView f, AreaInjury injury, int? until, string source, CancellationToken ct)
    {
        var def = characterRules.FindCriticalInjury(injury.Location, injury.Name);
        if (def is null) return (s, null);
        var c = Require(s, f.Id);
        string? injuryId = null;
        if (c.Kind == CombatantKind.Pc)
        {
            var sheet = await characters.GetAsync(c.CharacterId!.Value, ct);
            if (sheet.Sheet.Injuries.Any(i => i.Status != InjuryStatus.Healed && i.Name.Equals(def.Name, StringComparison.OrdinalIgnoreCase))) return (s, null);
            var after = await characters.AddInjuryAsync(c.CharacterId.Value, new AddInjuryRequest(sheet.Version, injury.Location, def.Name, ApplyBonusDamage: false), ct);
            injuryId = after.Sheet.Injuries.LastOrDefault(i => i.Status != InjuryStatus.Healed && i.Name.Equals(def.Name, StringComparison.OrdinalIgnoreCase))?.Id;
            // an implant made it impossible (the sheet logged why)
            if (injuryId is null) return (s, L.T($"sem {def.Name} (imune)", $"no {def.Name} (immune)"));
        }
        else
        {
            if (c.Injuries.Any(i => i.Name.Equals(def.Name, StringComparison.OrdinalIgnoreCase))) return (s, null);
            if (ImmuneTo(f, def.Name) is { } immune) return (s, L.T($"sem {def.Name} ({immune})", $"no {def.Name} ({immune})"));
            c = npcCombat.AddCritical(c, def, injury.Location, bonusDamage: false);
        }
        if (until is { } u) c = c with { Timed = [.. c.Timed, new TimedCombatEffect("injury", def.Name, u, injury.Location, injuryId, source)] };
        return (Replace(s, c), def.Name);
    }

    // EMP: the GM picks 2 pieces (CP:R p.345); here the server picks among the ones that do something, never the hardened.
    // An FBC EMP Coating burns a layer instead (Interface RED 3 p.106).
    private (EncounterState, string) Disable(EncounterState s, FighterView f, int count, int until)
    {
        var c = Require(s, f.Id);
        if (f.EmpCoatingLeft > 0)
            return (Replace(s, c with { EmpCoatingUsed = c.EmpCoatingUsed + 1 }),
                L.T($"a FBC EMP Coating absorve o pulso ({f.EmpCoatingLeft - 1} camada(s) restante(s))", $"the FBC EMP Coating soaks the pulse ({f.EmpCoatingLeft - 1} layer(s) left)"));
        var open = (f.Implants ?? []).Where(i => i.DisabledUntil is null && !i.Hardened).ToList();
        if (open.Count == 0)
            return (s, (f.Implants ?? []).Count == 0
                ? L.T("sem cyberware: o Mestre escolhe 2 eletrônicos que carrega", "no cyberware: the GM picks 2 electronics they carry")
                : L.T("todo o cyberware é blindado", "all their cyberware is hardened"));
        bool Useful(ImplantView i) => (f.Traits?.Any(t => t.Slug.Equals(i.Slug, StringComparison.OrdinalIgnoreCase)) ?? false) || WeaponRuleBook.Embedded.Cyber(i.Slug) is not null;
        var picked = new List<ImplantView>();
        foreach (var pool in new[] { open.Where(Useful).ToList(), open.Where(i => !Useful(i)).ToList() })
            while (picked.Count < count && pool.Count > 0)
            {
                var pick = pool[dice.Roll(pool.Count) - 1];
                pool.Remove(pick);
                picked.Add(pick);
            }
        var off = new Dictionary<string, int>(c.DisabledCyber, StringComparer.OrdinalIgnoreCase);
        foreach (var p in picked) off[p.Slug] = until;
        var hardened = (f.Implants ?? []).Where(i => i.Hardened).Select(i => i.Name).ToList();
        return (Replace(s, c with { DisabledCyber = off }),
            L.T($"desliga {string.Join(" e ", picked.Select(p => p.Name))} até o fim da rodada {until}{(hardened.Count > 0 ? $" (blindados: {string.Join(", ", hardened)})" : "")}",
                $"knocks out {string.Join(" and ", picked.Select(p => p.Name))} until the end of Round {until}{(hardened.Count > 0 ? $" (hardened: {string.Join(", ", hardened)})" : "")}"));
    }

    // a new Round: implants come back, timed injuries and conditions end
    private async Task<EncounterState> ExpireTimedAsync(EncounterState s, int round, CancellationToken ct)
    {
        foreach (var c in s.Combatants.Where(c => c.DisabledCyber.Values.Any(u => u < round) || c.Timed.Any(t => t.UntilRound < round)).ToList())
        {
            var current = c;
            var back = current.DisabledCyber.Where(x => x.Value < round).Select(x => x.Key).ToList();
            if (back.Count > 0)
            {
                current = current with { DisabledCyber = current.DisabledCyber.Where(x => x.Value >= round).ToDictionary(x => x.Key, x => x.Value, StringComparer.OrdinalIgnoreCase) };
                s = Log(s, c.Id, "cyber", L.T($"{c.Name}: {string.Join(", ", back)} volta(m) a funcionar.", $"{c.Name}: {string.Join(", ", back)} work(s) again."));
            }
            foreach (var t in current.Timed.Where(t => t.UntilRound < round).ToList())
            {
                if (t.Kind == "condition")
                    current = current with { Conditions = current.Conditions.Where(x => x != t.Name).ToList() };
                else if (current.Kind == CombatantKind.Pc && t.InjuryId is { } injuryId && current.CharacterId is { } pc)
                {
                    try
                    {
                        var sheet = await characters.GetAsync(pc, ct);
                        if (sheet.Sheet.Injuries.Any(i => i.Id == injuryId && i.Status != InjuryStatus.Healed))
                            await characters.RemoveInjuryAsync(pc, injuryId, new VersionRequest(sheet.Version), ct);
                    }
                    catch (NotFoundException) { }
                }
                else if (current.Kind != CombatantKind.Pc)
                {
                    var index = current.Injuries.FindIndex(i => i.Name == t.Name);
                    if (index >= 0) current = current with { Injuries = current.Injuries.Where((_, i) => i != index).ToList() };
                }
                s = Log(s, c.Id, "timed", L.T($"{c.Name}: {t.Name} passou ({t.Source}).", $"{c.Name}: {t.Name} wore off ({t.Source})."));
            }
            current = current with { Timed = current.Timed.Where(t => t.UntilRound >= round).ToList() };
            s = Replace(s, current);
        }
        return s;
    }

    // Trauma Response Nanomatrix: every implant with SP back to full (Black Chrome p.22); null when there's none
    private async Task<string?> RepairImplantArmorAsync(Combatant c, string label, CancellationToken ct)
    {
        if (c.CharacterId is not { } pc) return c.Snapshot is { MaxSpBody: > 0 } ? label : null;
        var detail = await characters.GetAsync(pc, ct);
        var pieces = detail.Report.Cyberware.Where(x => characterRules.ImplantSp(x.Slug) is not null).ToList();
        foreach (var piece in pieces)
        {
            var fresh = await characters.GetAsync(pc, ct);
            await characters.RepairArmorAsync(pc, new RepairArmorRequest(fresh.Version, piece.InstanceId), ct);
        }
        return pieces.Count == 0 ? null : string.Join(", ", pieces.Select(p => p.Name));
    }

    // which implant gives the immunity (for the log)
    private static string ImmuneBy(FighterView f, string hazard) =>
        f.Traits?.FirstOrDefault(t => (t.Hazards?.Contains(hazard, StringComparer.OrdinalIgnoreCase) ?? false)
                                      || (t.Activate?.Grants.Contains(hazard, StringComparer.OrdinalIgnoreCase) ?? false))?.Label ?? hazard;

    // an implant that makes a Critical Injury impossible (Racer Bracer, Cyberspine, Reinforced limbs)
    private static string? ImmuneTo(FighterView f, string injury) =>
        f.Traits?.FirstOrDefault(t => t.Kind == "immune" && t.Injuries.Contains(injury, StringComparer.OrdinalIgnoreCase))?.Label;

    private static Dictionary<string, int> Without(Dictionary<string, int> map, string key) =>
        map.Where(x => !x.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).ToDictionary(x => x.Key, x => x.Value, StringComparer.OrdinalIgnoreCase);
}
