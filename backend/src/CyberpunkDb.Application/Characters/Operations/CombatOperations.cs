using CyberpunkDb.Application.Characters.Calculation;
using CyberpunkDb.Application.Characters.Rules;
using CyberpunkDb.Application.Npcs;
using CyberpunkDb.Domain.Enums;
using CyberpunkDb.Application.Localization;

namespace CyberpunkDb.Application.Characters.Operations;

// Combat actions (CP:R p.186-188). Nothing moves on its own: the Death Save Penalty only grows when a save is
// recorded or a Mortally Wounded PC takes damage.
public sealed class CombatOperations(CharacterRuleBook rules, CharacterCalculator calculator, IDiceRoller dice)
{
    private const string Cracked = "Cracked Skull";

    // Location SP is subtracted unless the damage ignores armor. Head doubles (triples with Cracked Skull).
    public CharacterSheet Damage(CharacterSheet sheet, DamageRequest request, CharacterChange change)
    {
        if (request.Amount < 0) throw CharacterChange.Refuse("amount", L.T("Dano não pode ser negativo.", "Damage can't be negative."));
        var before = calculator.Calculate(sheet, change.Catalog);
        var slot = request.Location == InjuryLocation.Head ? ArmorSlot.Head : ArmorSlot.Body;
        var sp = DamageMath.EffectiveSp(slot == ArmorSlot.Head ? before.Armor.Head.Sp : before.Armor.Body.Sp, request.HalveArmor, request.BypassArmor);
        var cracked = sheet.Injuries.Any(i => i.Status == InjuryStatus.Active && i.Name.Equals(Cracked, StringComparison.OrdinalIgnoreCase));
        // Cyberskull (Interface RED 3 p.91): head hits aren't doubled
        var skull = slot == ArmorSlot.Head ? before.CyberTraits?.FirstOrDefault(t => t.Kind == "noHeadDouble") : null;
        if (skull is not null) change.Notices.Add(L.T($"{skull.Label}: dano na cabeça não dobra.", $"{skull.Label}: head damage isn't doubled."));
        var through = DamageMath.Through(request.Amount, sp, slot == ArmorSlot.Head && skull is null, cracked);

        var hp = before.Health.CurrentHp;
        var after = Math.Max(0, hp - through);
        // stun weapons: Unconscious at 1 HP instead of lower
        var knockedOut = request.Knockout && hp >= 1 && hp - through < 1;
        if (knockedOut) after = 1;
        var where = slot == ArmorSlot.Head ? L.T("cabeça", "head") : "corpo";
        change.Log(CharacterEventKind.Combat, "damage",
            (request.Description is { Length: > 0 } d ? d + ": " : "") +
            L.T($"{request.Amount} de dano no {where}, SP {sp}{(request.BypassArmor ? " ignorado" : request.HalveArmor ? " (metade, corpo a corpo)" : "")}; {through} passaram.", $"{request.Amount} damage to the {where}, SP {sp}{(request.BypassArmor ? " ignored" : request.HalveArmor ? " (half, melee)" : "")}; {through} got through."),
            -through, hp.ToString(), after.ToString());

        // natural healing only starts after stabilizing (CP:R p.222)
        var combat = sheet.Combat with { CurrentHp = after, Stabilized = through == 0 && sheet.Combat.Stabilized };
        if (knockedOut)
        {
            combat = combat with { Conditions = combat.Conditions.Append("Inconsciente").Distinct().ToList() };
            change.Notices.Add(L.T("Inconsciente com 1 HP (dano não letal).", "Unconscious at 1 HP (non-lethal damage)."));
        }
        if (before.Health.WoundState == WoundState.Mortally && through > 0)
        {
            // Mortally Wounded + hit = crit and +1 Death Save Penalty (CP:R p.187)
            var penalty = rules.Document.Derived.DeathSave.Value.PenaltyPerDamageWhileMortal;
            combat = combat with { DeathSavePenalty = combat.DeathSavePenalty + penalty };
            change.Log(CharacterEventKind.Combat, "death-save-penalty", L.T($"Dano enquanto Mortally Wounded: penalidade de Death Save +{penalty}.", $"Damage while Mortally Wounded: Death Save penalty +{penalty}."), penalty);
            change.Notices.Add(L.T("Mortally Wounded e atingido: registre uma Critical Injury (CP:R p.187).", "Mortally Wounded and hit: record a Critical Injury (CP:R p.187)."));
        }
        sheet = sheet with { Combat = combat };

        if (through > 0 && !request.BypassArmor && !request.NoAblation)
            sheet = Ablate(sheet, slot, request.Ablation ?? rules.Document.Combat.AblationPerDamagingHit.Value, L.T("dano que passou do SP", "damage that got past SP"), change);

        var now = calculator.WoundStateFor(after, before.Health.MaxHp);
        if (now != before.Health.WoundState)
            change.Notices.Add(now switch
            {
                WoundState.Seriously => L.T("Seriously Wounded: -2 em todas as Ações (CP:R p.186).", "Seriously Wounded: -2 to all Actions (CP:R p.186)."),
                WoundState.Mortally => L.T("Mortally Wounded: -4 em todas as Ações, -6 em MOVE e Death Save no início de cada turno (CP:R p.186).", "Mortally Wounded: -4 to all Actions, -6 to MOVE and a Death Save at the start of each turn (CP:R p.186)."),
                WoundState.Lightly => L.T("Lightly Wounded: sem penalidade; estabilizar DV10 (CP:R p.186).", "Lightly Wounded: no penalty; stabilize DV10 (CP:R p.186)."),
                _ => L.T("Sem ferimentos.", "Unhurt."),
            });
        return sheet;
    }

    // Mortally Wounded has to be stabilized first.
    public CharacterSheet Heal(CharacterSheet sheet, HealRequest request, CharacterChange change)
    {
        if (request.Amount <= 0) throw CharacterChange.Refuse("amount", L.T("Informe quanto HP recuperar.", "Enter how much HP to recover."));
        var report = calculator.Calculate(sheet, change.Catalog);
        if (report.Health.WoundState == WoundState.Mortally)
            throw CharacterChange.Refuse("amount", L.T($"Mortally Wounded: estabilize primeiro (DV{report.Health.StabilizationDv}, CP:R p.186).", $"Mortally Wounded: stabilize first (DV{report.Health.StabilizationDv}, CP:R p.186)."));
        var after = Math.Min(report.Health.MaxHp, report.Health.CurrentHp + request.Amount);
        change.Log(CharacterEventKind.Combat, "heal",
            (request.Description is { Length: > 0 } d ? d + ": " : "") + $"recuperou {after - report.Health.CurrentHp} HP.",
            after - report.Health.CurrentHp, report.Health.CurrentHp.ToString(), after.ToString());
        return sheet with { Combat = sheet.Combat with { CurrentHp = after == report.Health.MaxHp ? null : after } };
    }

    // Mortally Wounded goes to 1 HP, out for a minute, penalty back to the injury base (CP:R p.188, p.222).
    public CharacterSheet Stabilize(CharacterSheet sheet, CharacterChange change)
    {
        var report = calculator.Calculate(sheet, change.Catalog);
        var combat = sheet.Combat with { Stabilized = true };
        if (report.Health.WoundState == WoundState.Mortally)
        {
            combat = combat with
            {
                CurrentHp = 1,
                DeathSavePenalty = 0,
                Conditions = combat.Conditions.Append("Inconsciente").Distinct().ToList(),
            };
            change.Log(CharacterEventKind.Combat, "stabilize",
                L.T("Estabilizado: 1 HP, inconsciente por 1 minuto; penalidade de Death Save volta à base.", "Stabilized: 1 HP, unconscious for 1 minute; the Death Save penalty goes back to base."), 1 - report.Health.CurrentHp,
                report.Health.CurrentHp.ToString(), "1");
        }
        else
            change.Log(CharacterEventKind.Combat, "stabilize", L.T("Estabilizado: a cura natural pode começar.", "Stabilized: natural healing can begin."));
        return sheet with { Combat = combat };
    }

    // 1d10 + penalty under BODY, natural 10 always fails, each save adds +1 (CP:R p.188).
    public CharacterSheet DeathSave(CharacterSheet sheet, DeathSaveRequest request, CharacterChange change)
    {
        var report = calculator.Calculate(sheet, change.Catalog);
        if (!report.Health.MustRollDeathSave)
            throw CharacterChange.Refuse("roll", L.T("Death Save só é rolado por quem está Mortally Wounded (CP:R p.188).", "Only someone Mortally Wounded rolls a Death Save (CP:R p.188)."));
        if (sheet.Combat.Conditions.Contains("Morto")) throw CharacterChange.Refuse("roll", L.T("O personagem já falhou um Death Save.", "The character already failed a Death Save."));
        var roll = request.Roll ?? dice.Roll(10);
        if (roll is < 1 or > 10) throw CharacterChange.Refuse("roll", L.T("O d10 vai de 1 a 10.", "The d10 goes from 1 to 10."));

        var rule = rules.Document.Derived.DeathSave.Value;
        var penalty = report.Health.DeathSavePenalty;
        var total = roll + penalty;
        var success = !(rule.NaturalTenFails && roll == 10) && total < report.Health.DeathSave;
        var combat = sheet.Combat with { DeathSavePenalty = sheet.Combat.DeathSavePenalty + rule.PenaltyPerSave };
        if (!success) combat = combat with { Conditions = combat.Conditions.Append("Morto").Distinct().ToList() };

        change.Log(CharacterEventKind.Combat, "death-save",
            $"Death Save: d10 {roll} + {penalty} = {total} contra BODY {report.Health.DeathSave}: {(success ? "sobreviveu" : "falhou")}." +
            (roll == 10 ? L.T(" (10 natural sempre falha)", " (a natural 10 always fails)") : ""),
            rule.PenaltyPerSave, penalty.ToString(), (penalty + rule.PenaltyPerSave).ToString(), manual: request.Roll is not null);
        change.Notices.Add(success ? L.T($"Sobreviveu. Próximo Death Save com +{penalty + rule.PenaltyPerSave}.", $"Survived. Next Death Save at +{penalty + rule.PenaltyPerSave}.") : "Falhou o Death Save: o personagem morreu (CP:R p.188).");
        return sheet with { Combat = combat };
    }

    // armor

    public CharacterSheet AblateManual(CharacterSheet sheet, AblateRequest request, CharacterChange change)
    {
        if (request.Amount < 1) throw CharacterChange.Refuse("amount", L.T("Informe quanto SP reduzir.", "Enter how much SP to reduce."));
        return Ablate(sheet, request.Location, request.Amount, request.Description ?? L.T("ablação manual", "manual ablation"), change);
    }

    // everything on the location ablates together, implants included (CP:R p.184); an implant only on the location hit
    private CharacterSheet Ablate(CharacterSheet sheet, ArmorSlot slot, int amount, string reason, CharacterChange change)
    {
        var inventory = sheet.Inventory.Select(e =>
        {
            if (e.State != ItemState.Equipped || e.Worn != slot || change.Catalog.Find(e.ItemId)?.Armor is not { Type: ArmorType.BodyArmor, Sp: { } max } armor)
                return e;
            var current = e.CurrentSp ?? max;
            var next = Math.Max(0, current - amount);
            if (next != current)
                change.Log(CharacterEventKind.Combat, "ablation", $"{change.Item(e.ItemId).Name} ablada ({reason}).", next - current, current.ToString(), next.ToString());
            return e with { CurrentSp = next };
        }).ToList();

        var cyberware = sheet.Cyberware.Select(c =>
        {
            if (change.Catalog.Find(c.ItemId) is not { } item || rules.Shared.CyberwareStoppingPower(item.Slug) is not { } max) return c;
            var head = slot == ArmorSlot.Head;
            var current = (head ? c.CurrentSpHead : c.CurrentSp) ?? max;
            var next = Math.Max(0, current - amount);
            if (next != current)
                change.Log(CharacterEventKind.Combat, "ablation", $"{item.Name} ablado na {(head ? "cabeça" : "corpo")} ({reason}).", next - current, current.ToString(), next.ToString());
            return head ? c with { CurrentSpHead = next } : c with { CurrentSp = next };
        }).ToList();
        return sheet with { Inventory = inventory, Cyberware = cyberware };
    }

    public CharacterSheet RepairArmor(CharacterSheet sheet, RepairArmorRequest request, CharacterChange change)
    {
        if (sheet.Inventory.FirstOrDefault(e => e.InstanceId == request.InstanceId) is { } entry)
        {
            var max = change.Item(entry.ItemId).Armor?.Sp ?? throw CharacterChange.Refuse("instanceId", L.T("Esse item não tem SP.", "That item has no SP."));
            var sp = Bounded(request.Sp, max);
            change.Log(CharacterEventKind.Combat, "repair", $"{change.Item(entry.ItemId).Name} reparada.", sp - (entry.CurrentSp ?? max),
                (entry.CurrentSp ?? max).ToString(), sp.ToString());
            return sheet with { Inventory = sheet.Inventory.Select(e => e.InstanceId == entry.InstanceId ? e with { CurrentSp = sp == max ? null : sp } : e).ToList() };
        }
        var piece = sheet.Cyberware.FirstOrDefault(c => c.InstanceId == request.InstanceId)
                    ?? throw CharacterChange.Refuse("instanceId", L.T("Armadura não encontrada.", "Armor not found."));
        var item = change.Item(piece.ItemId);
        var implantMax = rules.Shared.CyberwareStoppingPower(item.Slug) ?? throw CharacterChange.Refuse("instanceId", L.T("Esse implante não tem SP.", "That implant has no SP."));
        var value = Bounded(request.Sp, implantMax);
        int? stored = value == implantMax ? null : value;
        var before = request.Location == ArmorSlot.Head ? piece.CurrentSpHead ?? implantMax : piece.CurrentSp ?? implantMax;
        change.Log(CharacterEventKind.Combat, "repair", $"{item.Name} recuperado.", value - before, before.ToString(), value.ToString());
        var repaired = request.Location switch
        {
            ArmorSlot.Head => piece with { CurrentSpHead = stored },
            ArmorSlot.Body => piece with { CurrentSp = stored },
            _ => piece with { CurrentSp = stored, CurrentSpHead = stored },
        };
        return sheet with { Cyberware = sheet.Cyberware.Select(c => c.InstanceId == piece.InstanceId ? repaired : c).ToList() };

        static int Bounded(int? sp, int max) => sp is { } v ? Math.Clamp(v, 0, max) : max;
    }

    // critical injuries

    // Same injury can't stack (CP:R p.187). The 5 bonus damage goes straight to HP, no ablation.
    public CharacterSheet AddInjury(CharacterSheet sheet, AddInjuryRequest request, CharacterChange change)
    {
        var def = rules.FindCriticalInjury(request.Location, request.Name)
                  ?? throw CharacterChange.Refuse("name", L.T($"{request.Name} não está na tabela de Critical Injuries {(request.Location == InjuryLocation.Head ? "da cabeça" : "do corpo")}.", $"{request.Name} isn't on the {(request.Location == InjuryLocation.Head ? "head" : "body")} Critical Injury table."));
        if (sheet.Injuries.Any(i => i.Status != InjuryStatus.Healed && i.Location == request.Location && i.Name.Equals(def.Name, StringComparison.OrdinalIgnoreCase)))
            throw CharacterChange.Refuse("name", L.T($"O personagem já sofre de {def.Name}; role de novo na tabela (CP:R p.187).", $"The character already has {def.Name}; roll again on the table (CP:R p.187)."));

        change.Sheet = sheet;
        // implants that make it impossible (Racer Bracer, Cyberspine, Reinforced limbs): no injury, the bonus damage still lands
        var immune = calculator.Calculate(sheet, change.Catalog).CyberTraits?
            .FirstOrDefault(t => t.Kind == "immune" && t.Injuries.Contains(def.Name, StringComparer.OrdinalIgnoreCase));
        if (immune is not null)
        {
            change.Log(CharacterEventKind.Injury, "critical-immune", L.T($"{def.Name} não acontece: {immune.Label}.", $"{def.Name} doesn't happen: {immune.Label}."));
            change.Notices.Add(L.T($"Imune a {def.Name} ({immune.Label}).", $"Immune to {def.Name} ({immune.Label})."));
        }
        var record = new CriticalInjuryRecord
        {
            Id = change.NewId("inj"), Name = def.Name, Location = request.Location, Detail = request.Detail, ReceivedAt = change.Now,
        };
        if (immune is null)
        {
            change.Log(CharacterEventKind.Injury, "critical-injury", $"Critical Injury: {def.Name}. {def.Effect}");
            sheet = sheet with { Injuries = [.. sheet.Injuries, record] };
        }

        if (request.ApplyBonusDamage)
        {
            var bonus = rules.Document.Combat.CriticalInjury.Value.BonusDamage;
            var report = calculator.Calculate(sheet, change.Catalog);
            var after = Math.Max(0, report.Health.CurrentHp - bonus);
            change.Log(CharacterEventKind.Combat, "critical-bonus-damage", L.T($"Dano bônus de {def.Name}, direto no HP ({CharacterRuleBook.Page(rules.Document.Combat.CriticalInjury.Reference)}).", $"{def.Name} bonus damage, straight to HP ({CharacterRuleBook.Page(rules.Document.Combat.CriticalInjury.Reference)})."),
                after - report.Health.CurrentHp, report.Health.CurrentHp.ToString(), after.ToString());
            sheet = sheet with { Combat = sheet.Combat with { CurrentHp = after, Stabilized = false } };
        }
        return sheet;
    }

    // Quick Fix suspends it for the day (or heals it if the table says so), Treatment heals it (CP:R p.222).
    // "N/A" Quick Fix means treat only.
    public CharacterSheet UpdateInjury(CharacterSheet sheet, string id, UpdateInjuryRequest request, CharacterChange change)
    {
        var record = sheet.Injuries.FirstOrDefault(i => i.Id == id) ?? throw CharacterChange.Refuse("id", L.T("Lesão não encontrada.", "Injury not found."));
        var def = rules.FindCriticalInjury(record.Location, record.Name);
        if (record.Status == InjuryStatus.Healed) throw CharacterChange.Refuse("status", L.T("Essa lesão já foi tratada.", "That injury was already treated."));

        var updated = request.Status switch
        {
            InjuryStatus.QuickFixed when def?.QuickFix is null =>
                throw CharacterChange.Refuse("status", L.T($"{record.Name} não tem Quick Fix; só Treatment ({def?.Treatment}).", $"{record.Name} has no Quick Fix; Treatment only ({def?.Treatment}).")),
            InjuryStatus.QuickFixed when def!.QuickFixHeals =>
                record with { Status = InjuryStatus.Healed, QuickFixedAt = change.Now, ResolvedAt = change.Now, QuickFixNote = request.Note },
            InjuryStatus.QuickFixed => record with { Status = InjuryStatus.QuickFixed, QuickFixedAt = change.Now, QuickFixNote = request.Note },
            InjuryStatus.Healed => record with { Status = InjuryStatus.Healed, ResolvedAt = change.Now, TreatmentNote = request.Note },
            _ => record with { Status = InjuryStatus.Active },
        };
        change.Log(CharacterEventKind.Injury, "injury-status", updated.Status switch
        {
            InjuryStatus.Healed when request.Status == InjuryStatus.QuickFixed => L.T($"{record.Name}: o Quick Fix removeu o efeito de vez.", $"{record.Name}: the Quick Fix removed the effect for good."),
            InjuryStatus.Healed => $"{record.Name}: tratada ({def?.Treatment}).",
            InjuryStatus.QuickFixed => L.T($"{record.Name}: Quick Fix ({def?.QuickFix}); efeito suspenso pelo resto do dia.", $"{record.Name}: Quick Fix ({def?.QuickFix}); effect suspended for the rest of the day."),
            _ => L.T($"{record.Name}: efeito ativo de novo.", $"{record.Name}: effect active again."),
        }, manual: true);
        return sheet with { Injuries = sheet.Injuries.Select(i => i.Id == id ? updated : i).ToList() };
    }

    // Hospital (CP:R p.225): the tier paid treats every open injury whose Treatment DV is at or below it.
    public CharacterSheet TreatInjuries(CharacterSheet sheet, TreatInjuriesRequest request, CharacterChange change)
    {
        var rule = rules.Document.Combat.HospitalTreatment;
        var tier = rule.Value.FirstOrDefault(t => t.Dv == request.Dv)
                   ?? throw CharacterChange.Refuse("dv", L.T("Escolha um nível de tratamento da tabela (DV10, 13, 15 ou 17+).", "Pick a treatment tier from the table (DV10, 13, 15 or 17+)."));
        var open = sheet.Injuries.Where(i => i.Status != InjuryStatus.Healed).ToList();
        int TreatmentDv(CriticalInjuryRecord i) => rules.TreatmentDv(rules.FindCriticalInjury(i.Location, i.Name));
        var treated = open.Where(i => TreatmentDv(i) <= tier.Dv).ToList();
        if (treated.Count == 0)
            throw CharacterChange.Refuse("dv", open.Count == 0
                ? L.T("Nenhuma lesão aberta para tratar.", "No open injury to treat.")
                : L.T($"Nenhuma lesão sai com DV{tier.Dv}: a menor pede DV{open.Min(TreatmentDv)}.", $"No injury is treated at DV{tier.Dv}: the lowest needs DV{open.Min(TreatmentDv)}."));
        var names = string.Join(", ", treated.Select(i => i.Name));
        var page = CharacterRuleBook.Page(rule.Reference);
        if (request.Paid)
            sheet = Payments.Charge(rules, sheet, BudgetPool.Balance, tier.Price, L.T($"Hospital, tratamento DV{tier.Dv} ({names})", $"Hospital, DV{tier.Dv} treatment ({names})"), change);
        var ids = treated.Select(i => i.Id).ToHashSet();
        change.Log(CharacterEventKind.Injury, "injury-treat", (request.Paid
            ? L.T($"Tratamento DV{tier.Dv} no hospital ({tier.Price}eb, {page}): {names}.", $"DV{tier.Dv} treatment at the hospital ({tier.Price}eb, {page}): {names}.")
            : L.T($"Tratamento DV{tier.Dv} sem custo: {names}.", $"DV{tier.Dv} treatment, free: {names}.")) + (request.Note is { Length: > 0 } n ? $" {n.Trim()}" : ""), manual: true);
        return sheet with
        {
            Injuries = sheet.Injuries.Select(i => ids.Contains(i.Id) ? i with { Status = InjuryStatus.Healed, ResolvedAt = change.Now, TreatmentNote = request.Note } : i).ToList(),
        };
    }

    // entered by mistake, logged as manual
    public static CharacterSheet RemoveInjury(CharacterSheet sheet, string id, CharacterChange change)
    {
        var record = sheet.Injuries.FirstOrDefault(i => i.Id == id) ?? throw CharacterChange.Refuse("id", L.T("Lesão não encontrada.", "Injury not found."));
        change.Log(CharacterEventKind.Injury, "injury-removed", L.T($"{record.Name} removida do registro (lançamento corrigido).", $"{record.Name} removed from the record (entry corrected)."), manual: true);
        return sheet with { Injuries = sheet.Injuries.Where(i => i.Id != id).ToList() };
    }

    public static CharacterSheet ClearConditions(CharacterSheet sheet, CharacterChange change)
    {
        if (sheet.Combat.Conditions.Count == 0) return sheet;
        change.Log(CharacterEventKind.Combat, "conditions-cleared", L.T($"Condições removidas: {string.Join(", ", sheet.Combat.Conditions)}.", $"Conditions removed: {string.Join(", ", sheet.Combat.Conditions)}."), manual: true);
        return sheet with { Combat = sheet.Combat with { Conditions = [] } };
    }
}
