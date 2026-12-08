using CyberpunkDb.Application.Characters.Calculation;
using CyberpunkDb.Application.Characters.Operations;
using CyberpunkDb.Application.Characters.Rules;
using CyberpunkDb.Application.Localization;
using CyberpunkDb.Domain.Enums;

namespace CyberpunkDb.Application.Characters.Roles;

// The Role Abilities that act on the sheet (CP:R p.144-162). Checks beat the DV (a tie fails, CP:R p.128).
public sealed class RoleAbilityOperations(CharacterRuleBook rules, CharacterCalculator calculator, InventoryOperations inventory, CombatOperations combat, IDiceRoller dice)
{
    public const long Day = 86400;
    private RoleAbilityRules R => rules.Document.RoleAbilities;

    // shared

    private static int Rank(CharacterSheet sheet, string role) =>
        sheet.Roles.FirstOrDefault(r => r.Role.Equals(role, StringComparison.OrdinalIgnoreCase))?.Rank
        ?? throw CharacterChange.Refuse("role", L.T($"O personagem não tem a Role {role}.", $"The character doesn't have the {role} Role."));

    private static void RequireFinalized(CharacterSheet sheet)
    {
        if (!sheet.Creation.Finalized) throw CharacterChange.Refuse("creation", L.T("Conclua a criação primeiro.", "Finish creation first."));
    }

    // a d10 Check: 10 adds a d10, 1 subtracts one (CP:R p.130); a typed roll is taken as is
    private (int Roll, string Dice) Check(int? typed)
    {
        if (typed is { } t) return (t, t.ToString());
        var d = dice.Roll(10);
        if (d == 10) { var x = dice.Roll(10); return (10 + x, $"10+{x}"); }
        if (d == 1) { var x = dice.Roll(10); return (1 - x, $"1-{x}"); }
        return (d, d.ToString());
    }

    private static CharacterSheet SpendLuck(CharacterSheet sheet, int luck, CharacterChange change)
    {
        if (luck <= 0) return sheet;
        var available = sheet.Stat("LUCK") - sheet.Combat.LuckSpent;
        if (luck > available) throw CharacterChange.Refuse("luck", L.T($"Só há {available} de LUCK.", $"Only {available} LUCK left."));
        return InventoryOperations.SetLuckSpent(sheet, sheet.Combat.LuckSpent + luck, change);
    }

    private static string Outcome(bool success) => success ? L.T("sucesso", "success") : L.T("falha", "failure");

    // Rockerboy: Charismatic Impact (CP:R p.144-145)

    public CharacterSheet WinFans(CharacterSheet sheet, WinFansRequest r, CharacterChange change, out RoleRollResult result)
    {
        RequireFinalized(sheet);
        var rank = Rank(sheet, "Rockerboy");
        var rb = R.Rockerboy;
        var size = (r.Size ?? "").Trim().ToLowerInvariant();
        if (!rb.Dvs.TryGetValue(size, out var dv)) throw CharacterChange.Refuse("size", L.T("Escolha uma pessoa, um grupo pequeno ou uma multidão.", "Pick a single person, a small group or a huge group."));
        if (string.IsNullOrWhiteSpace(r.Name)) throw CharacterChange.Refuse("name", L.T("Diga quem são os fãs.", "Say who the fans are."));
        sheet = SpendLuck(sheet, r.Luck, change);
        var (roll, rolled) = Check(r.Roll);
        var total = rank + roll + r.Luck;
        var success = total > dv;
        var data = RoleState.Get<RockerboyData>(sheet, RoleState.Rockerboy);
        if (success) data = data with { Fans = [.. data.Fans, new FanGroup(RoleState.NewId("fan"), r.Name.Trim(), size, null, change.GameNow)] };
        var label = L.T($"Charismatic Impact: conquistar fãs ({r.Name.Trim()})", $"Charismatic Impact: win fans ({r.Name.Trim()})");
        change.Log(CharacterEventKind.Role, "fans", $"{label}: {rank} + {rolled}{(r.Luck > 0 ? $" + {r.Luck} LUCK" : "")} = {total} vs DV{dv}, {Outcome(success)}.");
        result = new RoleRollResult(label, roll, rank + r.Luck, total, dv, success,
            success ? L.T("Viraram seus fãs.", "They became your fans.") : L.T("Não viraram fãs desta vez.", "They didn't become fans this time."));
        return RoleState.With(sheet, RoleState.Rockerboy, data);
    }

    public CharacterSheet Favor(CharacterSheet sheet, FavorRequest r, CharacterChange change, out RoleRollResult result)
    {
        RequireFinalized(sheet);
        var rank = Rank(sheet, "Rockerboy");
        var rb = R.Rockerboy;
        var data = RoleState.Get<RockerboyData>(sheet, RoleState.Rockerboy);
        data = data with { Locks = data.Locks.Where(l => l.Until > change.GameNow).ToList() };
        var fan = data.Fans.FirstOrDefault(f => f.Id == r.FanId) ?? throw CharacterChange.Refuse("fanId", L.T("Fãs não encontrados.", "Fans not found."));
        var favor = (r.Favor ?? "").Trim();
        if (favor.Length == 0) throw CharacterChange.Refuse("favor", L.T("Diga qual é o favor.", "Say what the favor is."));
        if (data.Locks.Any(l => l.FanId == fan.Id && l.Favor.Equals(favor, StringComparison.OrdinalIgnoreCase)))
            throw CharacterChange.Refuse("favor", L.T($"Esse favor falhou com esses fãs; só daqui a uma semana ({rb.FavorLockDays.Source}).", $"That favor failed with these fans; only in a week ({rb.FavorLockDays.Source})."));
        var band = RoleAbilityRules.Band(rb.Bands, rank);
        var power = fan.Size switch { "single" => band.Single, "small" => band.Small, _ => band.Huge };
        var label = L.T($"Charismatic Impact: favor de {fan.Name}", $"Charismatic Impact: favor from {fan.Name}");
        if (fan.Size == "huge" && band.HugeImpossible)
        {
            result = new RoleRollResult(label, 0, 0, 0, null, false, L.T($"No Rank {rank} não existe multidão de fãs: falha automática ({rb.Source}).", $"At Rank {rank} there are no huge groups of fans: automatic failure ({rb.Source})."));
            return sheet;
        }
        var dv = rb.Dvs[fan.Size];
        sheet = SpendLuck(sheet, r.Luck, change);
        var (roll, rolled) = Check(r.Roll);
        var total = rank + roll + r.Luck;
        var success = total > dv;
        if (!success) data = data with { Locks = [.. data.Locks, new FavorLock(fan.Id, favor, change.GameNow + rb.FavorLockDays.Value * Day)] };
        change.Log(CharacterEventKind.Role, "favor", $"{label} ({favor}): {rank} + {rolled}{(r.Luck > 0 ? $" + {r.Luck} LUCK" : "")} = {total} vs DV{dv}, {Outcome(success)}.");
        result = new RoleRollResult($"{label}: {favor}", roll, rank + r.Luck, total, dv, success,
            success ? L.T($"Os fãs se empenham no favor. No seu Rank: {L.D(power)}", $"The fans put their best effort into it. At your Rank: {L.D(power)}")
                    : L.T("Falhou: esse favor fica bloqueado com esses fãs por uma semana.", "Failed: that favor is blocked with these fans for a week."));
        return RoleState.With(sheet, RoleState.Rockerboy, data);
    }

    public CharacterSheet RemoveFans(CharacterSheet sheet, RoleEntryRequest r, CharacterChange change)
    {
        var data = RoleState.Get<RockerboyData>(sheet, RoleState.Rockerboy);
        var fan = data.Fans.FirstOrDefault(f => f.Id == r.Id) ?? throw CharacterChange.Refuse("id", L.T("Fãs não encontrados.", "Fans not found."));
        change.Log(CharacterEventKind.Role, "fans-remove", L.T($"Fãs removidos: {fan.Name}.", $"Fans removed: {fan.Name}."), manual: true);
        return RoleState.With(sheet, RoleState.Rockerboy, data with { Fans = data.Fans.Where(f => f.Id != r.Id).ToList(), Locks = data.Locks.Where(l => l.FanId != r.Id).ToList() });
    }

    // Media: Credibility (CP:R p.151-153)

    // the GM's secret passive check: the highest Passive DV beaten tells which rumor the Media hears
    public CharacterSheet RumorCheck(CharacterSheet sheet, RumorCheckRequest r, CharacterChange change, out RoleRollResult result)
    {
        RequireFinalized(sheet);
        var rank = Rank(sheet, "Media");
        var m = R.Media;
        var (roll, rolled) = Check(r.Roll);
        var total = rank + roll;
        var best = m.Rumors.Where(x => total > x.Passive).OrderByDescending(x => x.Passive).FirstOrDefault();
        var data = RoleState.Get<MediaData>(sheet, RoleState.Media);
        data = data with { RumorChecks = [.. data.RumorChecks.Where(t => t > change.GameNow - 30 * Day), change.GameNow] };
        var label = L.T("Credibility: boatos da semana", "Credibility: this week's rumors");
        change.Log(CharacterEventKind.Role, "rumor-check", $"{label}: {rank} + {rolled} = {total}{(best is null ? "" : $" ({L.D(best.Label)})")}.");
        result = new RoleRollResult(label, roll, rank, total, best?.Passive, best is not null,
            best is null ? L.T("Nenhum boato chega ao Media.", "No rumor reaches the Media.")
                         : L.T($"O Media fica sabendo de um {L.D(best.Label).ToLowerInvariant()}: {L.D(best.Text)}", $"The Media hears a {L.D(best.Label).ToLowerInvariant()}: {L.D(best.Text)}"),
            Secret: true);
        return RoleState.With(sheet, RoleState.Media, data);
    }

    public CharacterSheet AddRumor(CharacterSheet sheet, AddRumorRequest r, CharacterChange change)
    {
        Rank(sheet, "Media");
        var tier = R.Media.Rumors.FirstOrDefault(x => x.Id.Equals(r.Tier, StringComparison.OrdinalIgnoreCase))
                   ?? throw CharacterChange.Refuse("tier", L.T("Escolha o nível do boato.", "Pick the rumor's tier."));
        if (string.IsNullOrWhiteSpace(r.Text)) throw CharacterChange.Refuse("text", L.T("Escreva o boato.", "Write the rumor."));
        var data = RoleState.Get<MediaData>(sheet, RoleState.Media);
        change.Log(CharacterEventKind.Role, "rumor", L.T($"Boato ({L.D(tier.Label)}) anotado.", $"Rumor ({L.D(tier.Label)}) noted."), manual: true);
        return RoleState.With(sheet, RoleState.Media, data with { Rumors = [new RumorEntry(RoleState.NewId("rumor"), tier.Id, r.Text.Trim(), change.GameNow, true), .. data.Rumors] });
    }

    public CharacterSheet RemoveRumor(CharacterSheet sheet, RoleEntryRequest r, CharacterChange change)
    {
        var data = RoleState.Get<MediaData>(sheet, RoleState.Media);
        if (data.Rumors.All(x => x.Id != r.Id)) throw CharacterChange.Refuse("id", L.T("Boato não encontrado.", "Rumor not found."));
        return RoleState.With(sheet, RoleState.Media, data with { Rumors = data.Rumors.Where(x => x.Id != r.Id).ToList() });
    }

    // Believability: 1d10 under the Rank's chance, +1 for easy evidence, +2 for more than 4 pieces; no LUCK (CP:R p.152)
    public CharacterSheet Publish(CharacterSheet sheet, PublishRequest r, CharacterChange change, out RoleRollResult result)
    {
        RequireFinalized(sheet);
        var rank = Rank(sheet, "Media");
        var m = R.Media;
        var title = (r.Title ?? "").Trim();
        var topic = (r.Topic ?? "").Trim();
        if (title.Length == 0 || topic.Length == 0) throw CharacterChange.Refuse("title", L.T("Dê título e tema à matéria.", "Give the story a title and a topic."));
        var data = RoleState.Get<MediaData>(sheet, RoleState.Media);
        if (!r.NewInformation && data.Stories.Any(s => s.Topic.Equals(topic, StringComparison.OrdinalIgnoreCase)))
            throw CharacterChange.Refuse("topic", L.T($"Já saiu matéria sobre \"{topic}\": só com informação nova ({m.Source}).", $"A story on \"{topic}\" is already out: only with new information ({m.Source})."));
        var band = RoleAbilityRules.Band(m.Bands, rank);
        var chance = band.Believability + (r.EasyEvidence ? m.Evidence.Easy : 0) + (r.HardEvidence > m.Evidence.ManyOver ? m.Evidence.Many : 0);
        var roll = r.Roll is { } typed ? typed : dice.Roll(10);
        var believed = roll <= chance;
        data = data with { Stories = [new StoryEntry(RoleState.NewId("story"), title, topic, chance, roll, believed, Math.Max(0, r.HardEvidence), change.GameNow), .. data.Stories] };
        var label = L.T($"Credibility: matéria \"{title}\"", $"Credibility: story \"{title}\"");
        change.Log(CharacterEventKind.Role, "publish", $"{label}: d10 {roll} ≤ {chance}? {(believed ? L.T("o público acredita", "the audience buys it") : L.T("o público não compra", "the audience doesn't buy it"))}.");
        result = new RoleRollResult(label, roll, 0, roll, chance, believed,
            (believed ? L.T("O público acredita. ", "The audience buys it. ") : L.T("O público não acredita. ", "The audience doesn't buy it. "))
            + L.T($"Alcance: {L.D(band.Audience)} Impacto: {L.D(band.Impact)}", $"Audience: {L.D(band.Audience)} Impact: {L.D(band.Impact)}"));
        return RoleState.With(sheet, RoleState.Media, data);
    }

    // Exec: Teamwork (CP:R p.153-157)

    public CharacterSheet Hire(CharacterSheet sheet, HireRequest r, CharacterChange change)
    {
        RequireFinalized(sheet);
        var rank = Rank(sheet, "Exec");
        var e = R.Exec;
        var data = RoleState.Get<ExecData>(sheet, RoleState.Exec);
        var slots = e.Slots(rank);
        if (data.Team.Count >= slots)
            throw CharacterChange.Refuse("job", slots == 0
                ? L.T($"Team Members chegam no Rank 3 ({e.Source}).", $"Team Members come at Rank 3 ({e.Source}).")
                : L.T($"No Rank {rank} a equipe tem {slots} vaga(s).", $"At Rank {rank} the team has {slots} slot(s)."));
        var job = e.Jobs.FirstOrDefault(j => j.Id.Equals(r.Job, StringComparison.OrdinalIgnoreCase))
                  ?? throw CharacterChange.Refuse("job", L.T("Escolha a função do Team Member.", "Pick the Team Member's job."));
        var member = Roll(job, r.StatRoll, r.LoyaltyRoll is { } lr ? lr + 1 : dice.Roll(6) + 1) with
        {
            Id = RoleState.NewId("tm"),
            Name = string.IsNullOrWhiteSpace(r.Name) ? $"{job.Label} {data.Team.Count + 1}" : r.Name.Trim(),
        };
        change.Log(CharacterEventKind.Role, "hire", L.T($"Team Member contratado: {member.Name} ({job.Label}, linha {member.Roll}, Loyalty {member.Loyalty}).",
            $"Team Member hired: {member.Name} ({job.Label}, row {member.Roll}, Loyalty {member.Loyalty})."));
        return RoleState.With(sheet, RoleState.Exec, data with { Team = [.. data.Team, member] });
    }

    // STATs from the d6 row, skills/cyberware/gear from the company package (CP:R p.155-157)
    private TeamMember Roll(TeamJob job, int? statRoll, int loyalty)
    {
        var row = statRoll ?? dice.Roll(6);
        if (row < 1 || row > job.Stats.Length) throw CharacterChange.Refuse("statRoll", L.T($"A linha vai de 1 a {job.Stats.Length}.", $"The row goes from 1 to {job.Stats.Length}."));
        var skills = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var (level, names) in job.Skills)
            foreach (var name in names) skills[name] = int.Parse(level);
        return new TeamMember
        {
            Job = job.Id, Cover = job.Cover, Roll = row,
            Stats = new Dictionary<string, int>(job.Stats[row - 1], StringComparer.OrdinalIgnoreCase),
            Skills = skills, Cyberware = [.. job.Cyberware], Gear = [.. job.Gear], Loyalty = loyalty,
        };
    }

    private static (ExecData Data, TeamMember Member) Member(CharacterSheet sheet, string id)
    {
        var data = RoleState.Get<ExecData>(sheet, RoleState.Exec);
        var member = data.Team.FirstOrDefault(m => m.Id == id) ?? throw CharacterChange.Refuse("memberId", L.T("Team Member não encontrado.", "Team Member not found."));
        return (data, member);
    }

    private static CharacterSheet Put(CharacterSheet sheet, ExecData data, TeamMember member) =>
        RoleState.With(sheet, RoleState.Exec, data with { Team = data.Team.Select(m => m.Id == member.Id ? member : m).ToList() });

    // no cap during a session; the cap and the -1 come with EndSession (CP:R p.154)
    public CharacterSheet Loyalty(CharacterSheet sheet, LoyaltyRequest r, CharacterChange change)
    {
        var (data, member) = Member(sheet, r.MemberId);
        if (r.Delta == 0) throw CharacterChange.Refuse("delta", L.T("Informe quanto muda.", "Enter how much it changes."));
        var after = member.Loyalty + r.Delta;
        change.Log(CharacterEventKind.Role, "loyalty", L.T($"Loyalty de {member.Name}: {member.Loyalty} → {after}", $"{member.Name}'s Loyalty: {member.Loyalty} → {after}") +
            (string.IsNullOrWhiteSpace(r.Reason) ? "." : $" ({r.Reason.Trim()})."), r.Delta, member.Loyalty.ToString(), after.ToString(), manual: true);
        return Put(sheet, data, member with { Loyalty = after, GainedThisSession = member.GainedThisSession || r.Delta > 0 });
    }

    // 1d6 under the current Loyalty (CP:R p.154)
    public CharacterSheet LoyaltySave(CharacterSheet sheet, LoyaltySaveRequest r, CharacterChange change, out RoleRollResult result)
    {
        var (_, member) = Member(sheet, r.MemberId);
        var roll = r.Roll ?? dice.Roll(6);
        if (roll < 1 || roll > 6) throw CharacterChange.Refuse("roll", L.T("O d6 vai de 1 a 6.", "The d6 goes from 1 to 6."));
        var success = roll < member.Loyalty;
        var label = L.T($"Loyalty Save de {member.Name}", $"{member.Name}'s Loyalty Save");
        change.Log(CharacterEventKind.Role, "loyalty-save", $"{label}: d6 {roll} < {member.Loyalty}? {Outcome(success)}.");
        result = new RoleRollResult(label, roll, 0, roll, member.Loyalty, success,
            success ? L.T("Cumpre a tarefa.", "Carries out the task.")
                    : member.Loyalty <= 0 ? L.T("Loyalty 0 ou menos: tenta trair o Exec.", "Loyalty 0 or lower: tries to betray the Exec.")
                    : L.T("Recusa, estraga a tarefa ou se volta contra o Exec.", "Refuses, botches the task or turns on the Exec."));
        return sheet;
    }

    public CharacterSheet UpdateMember(CharacterSheet sheet, UpdateMemberRequest r, CharacterChange change)
    {
        var (data, member) = Member(sheet, r.MemberId);
        var updated = member with
        {
            Name = string.IsNullOrWhiteSpace(r.Name) ? member.Name : r.Name.Trim(),
            Notes = r.Notes is null ? member.Notes : (string.IsNullOrWhiteSpace(r.Notes) ? null : r.Notes.Trim()),
            Hp = r.Hp is { } hp ? Math.Clamp(hp, 0, TeamHp(member)) : member.Hp,
        };
        return Put(sheet, data, updated);
    }

    public int TeamHp(TeamMember m) => calculator.HitPoints(m.Stats.GetValueOrDefault("BODY"), m.Stats.GetValueOrDefault("WILL"));

    // end of a game session: -1 without gains, cap at 10, below 0 they leave (CP:R p.154)
    public CharacterSheet EndSession(CharacterSheet sheet, CharacterChange change)
    {
        var e = R.Exec;
        var data = RoleState.Get<ExecData>(sheet, RoleState.Exec);
        var notes = new List<string>();
        var team = data.Team.Select(m =>
        {
            if (m.Lost) return m;
            var loyalty = m.Loyalty + (m.GainedThisSession ? 0 : e.NoGainLoss.Value);
            if (loyalty < 0)
            {
                notes.Add(L.T($"{m.Name} saiu (Loyalty {loyalty}).", $"{m.Name} left (Loyalty {loyalty})."));
                return m with { Loyalty = loyalty, Lost = true, GainedThisSession = false };
            }
            var capped = Math.Min(e.LoyaltyCap.Value, loyalty);
            if (capped != m.Loyalty) notes.Add($"{m.Name}: {m.Loyalty} → {capped}");
            return m with { Loyalty = capped, GainedThisSession = false };
        }).ToList();
        change.Log(CharacterEventKind.Role, "team-session", L.T("Fim de sessão da equipe", "End of the team's session") + (notes.Count == 0 ? "." : $": {string.Join("; ", notes)}."));
        return RoleState.With(sheet, RoleState.Exec, data with { Team = team });
    }

    // HR replaces a lost member next session: new STATs, Loyalty 1, 200eb in "hiring fees" (CP:R p.154)
    public CharacterSheet Replace(CharacterSheet sheet, MemberRequest r, CharacterChange change)
    {
        var (data, member) = Member(sheet, r.MemberId);
        if (!member.Lost) throw CharacterChange.Refuse("memberId", L.T("Só se repõe quem foi perdido.", "Only a lost member is replaced."));
        var e = R.Exec;
        var fee = e.ReplacementFee.Value;
        if (sheet.Wallet.Balance < fee) throw CharacterChange.Refuse("memberId", L.T($"A reposição custa {fee}eb.", $"The replacement costs {fee}eb."));
        var job = e.Jobs.First(j => j.Id == member.Job);
        var fresh = Roll(job, null, 1) with { Id = member.Id, Name = member.Name + L.T(" (novo)", " (new)") };
        change.Log(CharacterEventKind.Ledger, "team-replace", L.T($"Reposição de {member.Name} pelo RH ({e.ReplacementFee.Source}).", $"HR replaced {member.Name} ({e.ReplacementFee.Source})."),
            -fee, sheet.Wallet.Balance.ToString(), (sheet.Wallet.Balance - fee).ToString());
        sheet = sheet with { Wallet = sheet.Wallet with { Balance = sheet.Wallet.Balance - fee } };
        return Put(sheet, data, fresh);
    }

    public CharacterSheet Dismiss(CharacterSheet sheet, MemberRequest r, CharacterChange change)
    {
        var (data, member) = Member(sheet, r.MemberId);
        change.Log(CharacterEventKind.Role, "team-dismiss", L.T($"{member.Name} saiu da equipe.", $"{member.Name} left the team."), manual: true);
        return RoleState.With(sheet, RoleState.Exec, data with { Team = data.Team.Where(m => m.Id != member.Id).ToList() });
    }

    // Signing Bonus: the four Businesswear pieces, once (CP:R p.153)
    public CharacterSheet Suit(CharacterSheet sheet, int version, CharacterChange change)
    {
        RequireFinalized(sheet);
        var rank = Rank(sheet, "Exec");
        var e = R.Exec;
        var data = RoleState.Get<ExecData>(sheet, RoleState.Exec);
        if (rank < e.Suit.Rank) throw CharacterChange.Refuse("suit", L.T($"O terno vem no Rank {e.Suit.Rank}.", $"The suit comes at Rank {e.Suit.Rank}."));
        if (data.SuitGiven) throw CharacterChange.Refuse("suit", L.T("O terno já foi entregue.", "The suit was already given."));
        foreach (var slug in e.Suit.Slugs)
            if (change.Catalog.Find(slug) is { } item)
                sheet = inventory.Purchase(sheet, new PurchaseRequest(version, item.Id, Received: ItemOrigin.Gift, Note: $"Signing Bonus ({e.Suit.Source})"), change);
        return RoleState.With(sheet, RoleState.Exec, data with { SuitGiven = true });
    }

    // Corporate Housing: rent free while with the company; the Lifestyle is still paid (CP:R p.153)
    public CharacterSheet CorporateHousing(CharacterSheet sheet, ExecHousingRequest r, CharacterChange change)
    {
        var rank = Rank(sheet, "Exec");
        var entry = R.Exec.Housing.Where(h => rank >= h.Rank).OrderByDescending(h => h.Rank).FirstOrDefault()
                    ?? throw CharacterChange.Refuse("option", L.T("A moradia corporativa vem no Rank 2.", "Corporate housing comes at Rank 2."));
        var option = r.Option ?? entry.Options[0];
        if (!entry.Options.Contains(option, StringComparer.OrdinalIgnoreCase))
            throw CharacterChange.Refuse("option", L.T($"No seu Rank: {string.Join(" ou ", entry.Options)}.", $"At your Rank: {string.Join(" or ", entry.Options)}."));
        change.Log(CharacterEventKind.Role, "corporate-housing", L.T($"Moradia corporativa: {option}, sem aluguel ({entry.Source}).", $"Corporate housing: {option}, rent free ({entry.Source})."));
        return sheet with { Housing = sheet.Housing with { HousingId = option, RentOverride = 0 } };
    }

    // Fixer: Operator (CP:R p.159-161)

    public CharacterSheet Contact(CharacterSheet sheet, ContactRequest r, CharacterChange change)
    {
        Rank(sheet, "Fixer");
        if (string.IsNullOrWhiteSpace(r.Name)) throw CharacterChange.Refuse("name", L.T("Dê um nome ao contato.", "Give the contact a name."));
        var data = RoleState.Get<FixerData>(sheet, RoleState.Fixer);
        var contact = new FixerContact(r.Id ?? RoleState.NewId("ct"), r.Name.Trim(), Blank(r.Who), Blank(r.Notes));
        var list = data.Contacts.Any(c => c.Id == contact.Id) ? data.Contacts.Select(c => c.Id == contact.Id ? contact : c).ToList() : [.. data.Contacts, contact];
        return RoleState.With(sheet, RoleState.Fixer, data with { Contacts = list });
    }

    public CharacterSheet RemoveContact(CharacterSheet sheet, RoleEntryRequest r, CharacterChange change)
    {
        var data = RoleState.Get<FixerData>(sheet, RoleState.Fixer);
        return RoleState.With(sheet, RoleState.Fixer, data with { Contacts = data.Contacts.Where(c => c.Id != r.Id).ToList() });
    }

    // Grease: cultures and one language at level 4 for each new culture, by Rank
    public CharacterSheet Grease(CharacterSheet sheet, GreaseRequest r, CharacterChange change)
    {
        var rank = Rank(sheet, "Fixer");
        var band = RoleAbilityRules.Band(R.Fixer.Bands, rank);
        var cultures = (r.Cultures ?? []).Select(c => c.Trim()).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var languages = (r.Languages ?? []).Select(c => c.Trim()).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (cultures.Count > band.Cultures) throw CharacterChange.Refuse("cultures", L.T($"No Rank {rank}: até {band.Cultures} cultura(s) além do bairro ({R.Fixer.Source}).", $"At Rank {rank}: up to {band.Cultures} culture(s) beyond your neighborhood ({R.Fixer.Source})."));
        if (languages.Count > band.Languages) throw CharacterChange.Refuse("languages", L.T($"No Rank {rank}: até {band.Languages} idioma(s) no nível 4.", $"At Rank {rank}: up to {band.Languages} language(s) at level 4."));
        var data = RoleState.Get<FixerData>(sheet, RoleState.Fixer);
        change.Log(CharacterEventKind.Role, "grease", L.T($"Grease: {string.Join(", ", cultures.DefaultIfEmpty("—"))}; idiomas: {string.Join(", ", languages.DefaultIfEmpty("—"))}.",
            $"Grease: {string.Join(", ", cultures.DefaultIfEmpty("—"))}; languages: {string.Join(", ", languages.DefaultIfEmpty("—"))}."), manual: true);
        return RoleState.With(sheet, RoleState.Fixer, data with { Cultures = cultures, Languages = languages });
    }

    public CharacterSheet MarkNightMarket(CharacterSheet sheet, bool midnight, CharacterChange change, out int rank)
    {
        RequireFinalized(sheet);
        rank = Rank(sheet, "Fixer");
        var nm = R.Fixer.NightMarket;
        if (rank < nm.Rank) throw CharacterChange.Refuse("rank", L.T($"Organizar um Night Market pede Operator {nm.Rank} ({nm.Source}).", $"Setting up a Night Market needs Operator {nm.Rank} ({nm.Source})."));
        if (midnight && rank < nm.MidnightRank) throw CharacterChange.Refuse("midnight", L.T($"O Midnight Market pede Operator {nm.MidnightRank}.", $"A Midnight Market needs Operator {nm.MidnightRank}."));
        var data = RoleState.Get<FixerData>(sheet, RoleState.Fixer);
        if (data.LastNightMarketAt is { } last && change.GameNow - last < nm.Days * Day)
            throw CharacterChange.Refuse("rank", L.T($"Um Night Market por mês: o próximo sai no dia {(last + nm.Days * Day) / Day + 1} da campanha.", $"One Night Market a month: the next one is on campaign day {(last + nm.Days * Day) / Day + 1}."));
        change.Log(CharacterEventKind.Role, "night-market", L.T($"Organizou um Night Market{(midnight ? " com Midnight Market" : "")}.", $"Set up a Night Market{(midnight ? " with a Midnight Market" : "")}."));
        return RoleState.With(sheet, RoleState.Fixer, data with { LastNightMarketAt = change.GameNow });
    }

    // Medtech: Medicine (CP:R p.149-150)

    private static int MedSplit(CharacterSheet sheet, string key) =>
        sheet.Roles.FirstOrDefault(r => r.Role.Equals("Medtech", StringComparison.OrdinalIgnoreCase))?.Split.GetValueOrDefault(key) ?? 0;

    public CharacterSheet KnownPharma(CharacterSheet sheet, KnownPharmaRequest r, CharacterChange change)
    {
        Rank(sheet, "Medtech");
        var points = MedSplit(sheet, "pharmaceuticals");
        var drugs = (r.Drugs ?? []).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (drugs.Any(d => R.Medtech.Find(d) is null)) throw CharacterChange.Refuse("drugs", L.T("Fármaco desconhecido.", "Unknown pharmaceutical."));
        if (drugs.Count > points) throw CharacterChange.Refuse("drugs", L.T($"Um fármaco por ponto em Pharmaceuticals ({points}).", $"One pharmaceutical per Pharmaceuticals point ({points})."));
        var data = RoleState.Get<MedtechData>(sheet, RoleState.Medtech);
        return RoleState.With(sheet, RoleState.Medtech, data with { Known = drugs.Select(d => R.Medtech.Find(d)!.Id).ToList() });
    }

    // DV13 Medical Tech; 200eb of materials give doses equal to the Medical Tech level, in 1 hour; a failure wastes them
    public CharacterSheet Synthesize(CharacterSheet sheet, SynthesizeRequest r, CharacterChange change, out RoleRollResult result)
    {
        RequireFinalized(sheet);
        Rank(sheet, "Medtech");
        var med = R.Medtech;
        var drug = med.Find(r.Drug) ?? throw CharacterChange.Refuse("drug", L.T("Fármaco desconhecido.", "Unknown pharmaceutical."));
        var data = RoleState.Get<MedtechData>(sheet, RoleState.Medtech);
        if (!data.Known.Contains(drug.Id, StringComparer.OrdinalIgnoreCase))
            throw CharacterChange.Refuse("drug", L.T($"Você não conhece {drug.Name}: escolha-o nos fármacos do Pharmaceuticals.", $"You don't know {drug.Name}: pick it among your Pharmaceuticals."));
        var batches = Math.Clamp(r.Batches, 1, 10);
        var cost = med.Synthesis.Cost * batches;
        if (sheet.Wallet.Balance < cost) throw CharacterChange.Refuse("batches", L.T($"O material custa {cost}eb.", $"The materials cost {cost}eb."));
        var report = calculator.Calculate(sheet, change.Catalog);
        var skill = report.Skills.FirstOrDefault(s => s.SkillId == "medical-tech");
        var level = skill?.Level ?? 0;
        if (level <= 0) throw CharacterChange.Refuse("drug", L.T("Sem Medical Tech não dá para sintetizar.", "Without Medical Tech you can't synthesize."));
        var (roll, rolled) = Check(r.Roll);
        var total = (skill?.Total ?? 0) + roll;
        var success = total > med.Synthesis.Dv;
        var made = success ? level * batches : 0;
        sheet = sheet with { Wallet = sheet.Wallet with { Balance = sheet.Wallet.Balance - cost } };
        change.Log(CharacterEventKind.Ledger, "synthesize", L.T($"Material para {drug.Name} ({batches}×{med.Synthesis.Cost}eb).", $"Materials for {drug.Name} ({batches}×{med.Synthesis.Cost}eb)."),
            -cost, (sheet.Wallet.Balance + cost).ToString(), sheet.Wallet.Balance.ToString());
        if (made > 0)
        {
            var doses = new Dictionary<string, int>(data.Doses, StringComparer.OrdinalIgnoreCase) { [drug.Id] = data.Doses.GetValueOrDefault(drug.Id) + made };
            data = data with { Doses = doses };
        }
        var label = L.T($"Medical Tech: sintetizar {drug.Name}", $"Medical Tech: synthesize {drug.Name}");
        change.Log(CharacterEventKind.Role, "synthesize", $"{label}: {skill?.Total} + {rolled} = {total} vs DV{med.Synthesis.Dv}, {Outcome(success)}{(made > 0 ? $" (+{made})" : "")}.");
        result = new RoleRollResult(label, roll, skill?.Total ?? 0, total, med.Synthesis.Dv, success,
            success ? L.T($"{made} dose(s) prontas em {batches} hora(s).", $"{made} dose(s) ready in {batches} hour(s).") : L.T("O material foi perdido.", "The materials are wasted."));
        return RoleState.With(sheet, RoleState.Medtech, data);
    }

    public CharacterSheet TakeDose(CharacterSheet sheet, string drugId, CharacterChange change, out Pharmaceutical drug)
    {
        Rank(sheet, "Medtech");
        drug = R.Medtech.Find(drugId) ?? throw CharacterChange.Refuse("drug", L.T("Fármaco desconhecido.", "Unknown pharmaceutical."));
        var data = RoleState.Get<MedtechData>(sheet, RoleState.Medtech);
        var left = data.Doses.GetValueOrDefault(drug.Id);
        if (left <= 0) throw CharacterChange.Refuse("drug", L.T($"Sem doses de {drug.Name}.", $"No doses of {drug.Name}."));
        var doses = new Dictionary<string, int>(data.Doses, StringComparer.OrdinalIgnoreCase) { [drug.Id] = left - 1 };
        return RoleState.With(sheet, RoleState.Medtech, data with { Doses = doses });
    }

    public CharacterSheet ReturnDose(CharacterSheet sheet, string drugId)
    {
        var data = RoleState.Get<MedtechData>(sheet, RoleState.Medtech);
        var doses = new Dictionary<string, int>(data.Doses, StringComparer.OrdinalIgnoreCase) { [drugId] = data.Doses.GetValueOrDefault(drugId) + 1 };
        return RoleState.With(sheet, RoleState.Medtech, data with { Doses = doses });
    }

    // the dose's effect on whoever receives it (the Medtech or another character)
    public CharacterSheet ApplyPharma(CharacterSheet sheet, Pharmaceutical drug, string from, CharacterChange change, out string text)
    {
        var key = $"pharma:{drug.Id}";
        if (sheet.Cooldowns.TryGetValue(key, out var until) && until > change.GameNow)
            throw CharacterChange.Refuse("drug", L.T($"{drug.Name} só de novo no dia {until / Day + 1} da campanha, às {Clock(until)}.", $"{drug.Name} only again on campaign day {until / Day + 1}, at {Clock(until)}."));
        switch (drug.Id)
        {
            case "speedheal":
            {
                var report = calculator.Calculate(sheet, change.Catalog);
                if (report.Health.WoundState == WoundState.Mortally)
                    throw CharacterChange.Refuse("drug", L.T("Speedheal não funciona em Mortally Wounded.", "Speedheal doesn't work on the Mortally Wounded."));
                var heal = report.Stats.First(s => s.Key == "BODY").Effective + report.Stats.First(s => s.Key == "WILL").Effective;
                sheet = report.Health.CurrentHp >= report.Health.MaxHp ? sheet : combat.Heal(sheet, new HealRequest(0, heal, $"Speedheal ({from})"), change);
                text = L.T($"Speedheal: até {heal} HP recuperados.", $"Speedheal: up to {heal} HP healed.");
                break;
            }
            case "rapidetox":
            {
                var purged = sheet.Effects.Where(e => e.Kind.StartsWith("drug:") || e.Kind.StartsWith("poison")).ToList();
                sheet = sheet with { Effects = sheet.Effects.Except(purged).ToList() };
                text = purged.Count == 0 ? L.T("Rapidetox: nenhuma droga ou veneno ativo.", "Rapidetox: no active drug or poison.")
                                         : L.T($"Rapidetox: {string.Join(", ", purged.Select(p => p.Label))} eliminado(s).", $"Rapidetox: {string.Join(", ", purged.Select(p => p.Label))} purged.");
                break;
            }
            default:
            {
                if (drug.Id == "antibiotic" && sheet.Effects.Any(e => e.Kind == "antibiotic"))
                    throw CharacterChange.Refuse("drug", L.T("Só um Antibiotic por vez.", "Only one Antibiotic at a time."));
                var effect = new TimedEffect
                {
                    Id = RoleState.NewId("fx"), Kind = drug.Id, Label = drug.Name, Source = R.Medtech.Source, StartedAt = change.GameNow,
                    ExpiresAt = change.GameNow + (drug.Duration ?? 0), Note = drug.Effect, From = from,
                };
                sheet = sheet with { Effects = [.. sheet.Effects.Where(e => e.Kind != drug.Id), effect] };
                text = L.T($"{drug.Name} ativo até o dia {effect.ExpiresAt / Day + 1}, {Clock(effect.ExpiresAt)}.", $"{drug.Name} active until day {effect.ExpiresAt / Day + 1}, {Clock(effect.ExpiresAt)}.");
                break;
            }
        }
        if (drug.Cooldown is { } cd)
            sheet = sheet with { Cooldowns = new Dictionary<string, long>(sheet.Cooldowns, StringComparer.OrdinalIgnoreCase) { [key] = change.GameNow + cd } };
        change.Log(CharacterEventKind.Role, "pharma", L.T($"Dose de {drug.Name} ({from}). {text}", $"Dose of {drug.Name} ({from}). {text}"));
        return sheet;
    }

    // natural healing: BODY per full day of rest (2x with Enhanced Antibodies, CP:R p.362), +2 a day with Antibiotic (CP:R p.150, p.222-223)
    public CharacterSheet Rest(CharacterSheet sheet, RestRequest r, CharacterChange change)
    {
        RequireFinalized(sheet);
        var days = Math.Clamp(r.Days, 1, 60);
        var report = calculator.Calculate(sheet, change.Catalog);
        if (report.Health.CurrentHp >= report.Health.MaxHp) throw CharacterChange.Refuse("days", L.T("O HP já está cheio.", "HP is already full."));
        var body = report.Stats.First(s => s.Key == "BODY").Effective;
        var antibioticDays = sheet.Effects.FirstOrDefault(e => e.Kind == "antibiotic") is { } ab
            ? (int)Math.Min(days, Math.Max(0, (ab.ExpiresAt - change.GameNow + Day - 1) / Day)) : 0;
        var antibodies = report.CyberTraits?.FirstOrDefault(t => t.Kind == "healing");
        var heal = body * (antibodies?.Value ?? 1) * days + 2 * antibioticDays;
        var extra = (antibioticDays > 0 ? $", Antibiotic +{2 * antibioticDays}" : "") + (antibodies is null ? "" : $", {antibodies.Label} ×{antibodies.Value}");
        return combat.Heal(sheet, new HealRequest(0, heal, L.T($"Descanso de {days} dia(s) ({R.Medtech.NaturalHealing.Source}{extra})",
            $"{days} day(s) of rest ({R.Medtech.NaturalHealing.Source}{extra})")), change);
    }

    public static string Clock(long seconds)
    {
        var t = TimeSpan.FromSeconds(seconds % Day);
        return $"{t.Hours:00}:{t.Minutes:00}";
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
