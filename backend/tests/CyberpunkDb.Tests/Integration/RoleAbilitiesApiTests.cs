using System.Net;
using System.Text.Json.Nodes;
using CyberpunkDb.Application.Characters;
using CyberpunkDb.Application.Characters.Roles;
using CyberpunkDb.Application.Table;
using FluentAssertions;

namespace CyberpunkDb.Tests.Integration;

// Role Abilities with mechanics (CP:R p.144-162) and the campaign clock
[Collection(ApiCollection.Name)]
public class RoleAbilitiesApiTests(ApiFactory factory)
{
    private readonly TableScenario _t = new(factory);

    // a finalized Streetrat turned into the Role by a GM adjustment
    private async Task<CharacterDetailDto> WithRole(string name, string role, int rank)
    {
        var c = await _t.FinalizedSolo(name);
        return await _t.Send<CharacterDetailDto>(_t.Gm, HttpMethod.Put, $"/api/characters/{c.Id}",
            new SaveSheetRequest(c.Version, c.Sheet with { Roles = [new CharacterRole { Role = role, Rank = rank }] }, "teste"));
    }

    private Task<RoleActionResponse> Act(int id, string path, object body) =>
        _t.Send<RoleActionResponse>(_t.Gm, HttpMethod.Post, $"/api/characters/{id}/{path}", body);

    private Task<GameClockDto> Advance(long seconds) =>
        _t.Send<GameClockDto>(_t.Gm, HttpMethod.Post, "/api/table/clock", new ClockRequest(Advance: seconds));

    [Fact]
    public async Task Medtech_synthesizes_a_stim_that_wears_off_when_the_clock_passes_an_hour()
    {
        var med = await WithRole("Doutora", "Medtech", 4);
        med = await _t.Send<CharacterDetailDto>(_t.Gm, HttpMethod.Post, $"/api/characters/{med.Id}/role-split",
            new RoleSplitRequest(med.Version, "Medtech", new Dictionary<string, int> { ["surgery"] = 2, ["pharmaceuticals"] = 2 }));
        med.Report.Skills.Should().Contain(s => s.SkillId == "surgery" && s.Level == 4, "Surgery gets 2 per point (CP:R p.149)");
        med.Report.Skills.Should().Contain(s => s.SkillId == "medical-tech" && s.Level == 2);

        var r = await Act(med.Id, "role/medtech/known", new KnownPharmaRequest(med.Version, ["stim", "speedheal"]));
        r = await Act(med.Id, "role/medtech/synthesize", new SynthesizeRequest(r.Character.Version, "stim", Roll: 10));
        r.Result!.Success.Should().BeTrue();
        RoleState.Get<MedtechData>(r.Character.Sheet, RoleState.Medtech).Doses["stim"].Should().Be(2, "doses = the Medical Tech level per 200eb");

        r = await Act(med.Id, "role/medtech/dose", new DoseRequest(r.Character.Version, "stim"));
        r.Character.Sheet.Effects.Should().ContainSingle(e => e.Kind == "stim");
        var again = await _t.Raw(_t.Gm, HttpMethod.Post, $"/api/characters/{med.Id}/role/medtech/dose", new DoseRequest(r.Character.Version, "stim"));
        again.StatusCode.Should().Be(HttpStatusCode.BadRequest, "one Stim a day");

        await Advance(3601);
        var after = await _t.Send<CharacterDetailDto>(_t.Gm, HttpMethod.Get, $"/api/characters/{med.Id}");
        after.Sheet.Effects.Should().BeEmpty("the Stim lasts an hour");
    }

    [Fact]
    public async Task Exec_hires_a_team_member_whose_loyalty_moves_and_who_joins_a_fight()
    {
        var exec = await WithRole("Executiva", "Exec", 5);
        var r = await Act(exec.Id, "role/exec/hire", new HireRequest(exec.Version, "bodyguard", "Bruno", StatRoll: 1, LoyaltyRoll: 3));
        var member = RoleState.Get<ExecData>(r.Character.Sheet, RoleState.Exec).Team.Single();
        member.Loyalty.Should().Be(4, "1d6 + 1");
        member.Stats["BODY"].Should().Be(8);

        r = await Act(exec.Id, "role/exec/loyalty", new LoyaltyRequest(r.Character.Version, member.Id, 4, "bônus"));
        r = await Act(exec.Id, "role/exec/end-session", new RoleEntryRequest(r.Character.Version, ""));
        RoleState.Get<ExecData>(r.Character.Sheet, RoleState.Exec).Team.Single().Loyalty.Should().Be(8, "gained this session, so no -1");
        r = await Act(exec.Id, "role/exec/end-session", new RoleEntryRequest(r.Character.Version, ""));
        RoleState.Get<ExecData>(r.Character.Sheet, RoleState.Exec).Team.Single().Loyalty.Should().Be(7, "a session without gains costs 1");

        var e = await _t.Send<JsonNode>(_t.Gm, HttpMethod.Post, "/api/encounters", new { name = "Escolta" }, expected: HttpStatusCode.Created);
        e = await _t.Send<JsonNode>(_t.Gm, HttpMethod.Post, $"/api/encounters/{e["id"]!.GetValue<int>()}/combatants",
            new { version = e["version"]!.GetValue<int>(), side = "Ally", teamMember = new { characterId = exec.Id, memberId = member.Id } });
        var fighter = e["queue"]!.AsArray().Single(f => f!["name"]!.GetValue<string>() == "Bruno")!;
        fighter["maxHp"]!.GetValue<int>().Should().Be(45, "10 + 5 x ceil((BODY 8 + WILL 6) / 2)");
    }

    [Fact]
    public async Task Lawman_backup_arrives_on_its_round_and_the_round_moves_the_clock()
    {
        var law = await WithRole("Xerife", "Lawman", 4);
        var e = await _t.Send<JsonNode>(_t.Gm, HttpMethod.Post, "/api/encounters", new { name = "Patrulha" }, expected: HttpStatusCode.Created);
        var id = e["id"]!.GetValue<int>();
        e = await _t.Send<JsonNode>(_t.Gm, HttpMethod.Post, $"/api/encounters/{id}/combatants", new { version = e["version"]!.GetValue<int>(), side = "Ally", characterId = law.Id });
        e = await _t.Send<JsonNode>(_t.Gm, HttpMethod.Post, $"/api/encounters/{id}/combatants", new { version = e["version"]!.GetValue<int>(), side = "Enemy", generic = new { name = "Booster" } });
        e = await _t.Send<JsonNode>(_t.Gm, HttpMethod.Post, $"/api/encounters/{id}/initiative", new { version = e["version"]!.GetValue<int>() });
        var pc = e["queue"]!.AsArray().First(f => f!["characterId"]?.GetValue<int?>() == law.Id)!["id"]!.GetValue<string>();

        e = await _t.Send<JsonNode>(_t.Gm, HttpMethod.Post, $"/api/encounters/{id}/combatants/{pc}/backup", new { version = e["version"]!.GetValue<int>(), roll = 2, arrivalRoll = 1 });
        e["queue"]!.AsArray().Should().HaveCount(2, "they are still on the way");

        var before = await _t.Send<GameClockDto>(_t.Gm, HttpMethod.Get, "/api/table/clock");
        var round = e["round"]!.GetValue<int>();
        for (var i = 0; i < 4 && e["round"]!.GetValue<int>() == round; i++)
            e = await _t.Send<JsonNode>(_t.Gm, HttpMethod.Post, $"/api/encounters/{id}/next-turn", new { version = e["version"]!.GetValue<int>() });

        e["queue"]!.AsArray().Count(f => f!["name"]!.GetValue<string>().StartsWith("Local Beat Cops")).Should().Be(4, "Rank 3-4: four beat cops (CP:R p.158)");
        (await _t.Send<GameClockDto>(_t.Gm, HttpMethod.Get, "/api/table/clock")).Seconds.Should().Be(before.Seconds + 3, "a Round is 3 seconds (CP:R p.126)");
    }

    [Fact]
    public async Task Rockerboy_fans_and_a_failed_favor_are_blocked_for_a_week()
    {
        var rocker = await WithRole("Roqueira", "Rockerboy", 1);
        var r = await Act(rocker.Id, "role/rockerboy/fans", new WinFansRequest(rocker.Version, "Despedida de solteira", "small", Roll: 10));
        r.Result!.Success.Should().BeTrue("1 + 10 beats DV10");
        var fan = RoleState.Get<RockerboyData>(r.Character.Sheet, RoleState.Rockerboy).Fans.Single();

        r = await Act(rocker.Id, "role/rockerboy/favor", new FavorRequest(r.Character.Version, fan.Id, "Pagar a tequila", Roll: 1));
        r.Result!.Success.Should().BeFalse();
        var blocked = await _t.Raw(_t.Gm, HttpMethod.Post, $"/api/characters/{rocker.Id}/role/rockerboy/favor", new FavorRequest(r.Character.Version, fan.Id, "Pagar a tequila", Roll: 10));
        blocked.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Media_story_believability_and_no_repeat_without_new_information()
    {
        var media = await WithRole("Repórter", "Media", 1);
        var r = await Act(media.Id, "role/media/publish", new PublishRequest(media.Version, "Arasaka mente", "arasaka", Roll: 2));
        r.Result!.Success.Should().BeTrue("Rank 1-2: 2 in 10 (CP:R p.152)");
        (await _t.Raw(_t.Gm, HttpMethod.Post, $"/api/characters/{media.Id}/role/media/publish", new PublishRequest(r.Character.Version, "De novo", "Arasaka", Roll: 1)))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        r = await Act(media.Id, "role/media/publish", new PublishRequest(r.Character.Version, "Provas novas", "Arasaka", EasyEvidence: true, NewInformation: true, Roll: 3));
        r.Result!.Success.Should().BeTrue("+1 for easy evidence");
    }

    [Fact]
    public async Task Fixer_grease_gives_a_language_at_level_four_within_the_rank()
    {
        var fixer = await WithRole("Negociante", "Fixer", 3);
        var r = await Act(fixer.Id, "role/fixer/grease", new GreaseRequest(fixer.Version, ["Comunidade japonesa"], ["Japanese"]));
        r.Character.Report.Skills.Should().Contain(s => s.SkillId == "language" && s.Specialization == "Japanese" && s.Level + s.Modifier >= 4);
        (await _t.Raw(_t.Gm, HttpMethod.Post, $"/api/characters/{fixer.Id}/role/fixer/grease", new GreaseRequest(r.Character.Version, ["A", "B"], [])))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest, "Rank 3-4: one more culture");
    }

    [Fact]
    public async Task The_seat_reads_the_campaign_clock()
    {
        var c = await _t.FinalizedSolo("Relógio");
        var seat = await _t.Send<SeatDto>(_t.Gm, HttpMethod.Post, "/api/table/seats", new CreateSeatRequest("Lugar relógio", c.Id), expected: HttpStatusCode.Created);
        (await _t.Raw(_t.Player, HttpMethod.Get, "/api/characters/clock", seat: seat.Token)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await _t.Raw(_t.Player, HttpMethod.Post, "/api/table/clock", new ClockRequest(Advance: 60), seat.Token)).IsSuccessStatusCode.Should().BeFalse("only the GM moves it");
    }
}
