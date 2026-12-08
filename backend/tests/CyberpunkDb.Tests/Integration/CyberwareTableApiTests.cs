using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using CyberpunkDb.Application.Characters;
using CyberpunkDb.Application.Characters.Roles;
using FluentAssertions;

namespace CyberpunkDb.Tests.Integration;

// Cyberware at the table: NPC implants, packages, no-damage effects with immunities, EMP and cooldowns
[Collection(ApiCollection.Name)]
public class CyberwareTableApiTests(ApiFactory factory)
{
    private readonly TableScenario _t = new(factory);

    private async Task<int> ItemId(string slug)
    {
        var page = (await _t.Gm.GetFromJsonAsync<StorePageDto>($"/api/characters/store?q={slug}&pageSize=50", TableScenario.Json))!;
        return page.Items.Single(i => i.Slug == slug).Id;
    }

    // a finalized Solo who bought and installed the implants at the clinic (the GM paid)
    private async Task<CharacterDetailDto> WithImplants(string name, params string[] slugs)
    {
        var c = await _t.FinalizedSolo(name);
        c = await _t.Send<CharacterDetailDto>(_t.Gm, HttpMethod.Post, $"/api/characters/{c.Id}/balance", new AdjustBalanceRequest(c.Version, 20000, "teste"));
        foreach (var slug in slugs)
            c = await _t.Send<CharacterDetailDto>(_t.Gm, HttpMethod.Post, $"/api/characters/{c.Id}/purchase",
                new PurchaseRequest(c.Version, await ItemId(slug), Install: true, Acknowledge: true));
        return c;
    }

    private async Task<(int Id, JsonNode Detail)> Fight(string name, params object[] combatants)
    {
        var e = await _t.Send<JsonNode>(_t.Gm, HttpMethod.Post, "/api/encounters", new { name }, expected: HttpStatusCode.Created);
        var id = e["id"]!.GetValue<int>();
        foreach (var c in combatants)
        {
            var body = JsonSerializer(c);
            body["version"] = e["version"]!.GetValue<int>();
            e = await _t.Send<JsonNode>(_t.Gm, HttpMethod.Post, $"/api/encounters/{id}/combatants", body);
        }
        return (id, e);
    }

    private static JsonObject JsonSerializer(object o) => (JsonObject)System.Text.Json.JsonSerializer.SerializeToNode(o, TableScenario.Json)!;

    private static JsonNode Fighter(JsonNode e, Func<JsonNode, bool> pick) => e["queue"]!.AsArray().First(f => pick(f!))!;

    [Fact]
    public async Task A_book_npc_gets_its_kerenzikov_and_its_immunities_from_the_printed_cyberware()
    {
        var (_, e) = await Fight("Vanisher", new { side = "Enemy", compendiumNpcId = "vanisher" });
        var v = Fighter(e, f => f["name"]!.GetValue<string>().Contains("Vanisher", StringComparison.OrdinalIgnoreCase));
        v["initiativeParts"]!.AsArray().Sum(p => p!["value"]!.GetValue<int>()).Should().Be(2, "Neural Link w/ ... Kerenzikov (CP:R p.359)");
        var hazards = v["hazards"]!.AsArray().Select(h => h!.GetValue<string>()).ToList();
        hazards.Should().Contain(["flash", "sound", "gas", "teargas"], "Anti-Dazzle, Level Damper, Nasal Filters and two Cybereyes");
        v["traits"]!.AsArray().Should().Contain(t => t!["kind"]!.GetValue<string>() == "ignoreSeriously");
    }

    [Fact]
    public async Task A_flashbang_skips_the_protected_senses_and_its_injuries_end_after_a_minute()
    {
        var (id, e) = await Fight("Clarão",
            new { side = "Enemy", compendiumNpcId = "vanisher" },
            new { side = "Enemy", generic = new { name = "Ganger" } });
        var vanisher = Fighter(e, f => f["name"]!.GetValue<string>().Contains("Vanisher", StringComparison.OrdinalIgnoreCase))["id"]!.GetValue<string>();
        var ganger = Fighter(e, f => f["name"]!.GetValue<string>() == "Ganger")["id"]!.GetValue<string>();
        e = await _t.Send<JsonNode>(_t.Gm, HttpMethod.Post, $"/api/encounters/{id}/initiative", new { version = e["version"]!.GetValue<int>() });

        e = await _t.Send<JsonNode>(_t.Gm, HttpMethod.Post, $"/api/encounters/{id}/area", new
        {
            version = e["version"]!.GetValue<int>(), effect = "flashbang", targetIds = new[] { vanisher, ganger },
            rolls = new Dictionary<string, int> { [vanisher] = 1, [ganger] = 1 },
        });
        Fighter(e, f => f["id"]!.GetValue<string>() == vanisher)["injuries"]!.AsArray().Should().BeEmpty("Anti-Dazzle and Level Damper (CP:R p.360, p.362)");
        var hurt = Fighter(e, f => f["id"]!.GetValue<string>() == ganger)["injuries"]!.AsArray().Select(i => i!["name"]!.GetValue<string>()).ToList();
        hurt.Should().BeEquivalentTo(["Damaged Eye", "Damaged Ear"]);
        e["log"]!.AsArray().Last()!["text"]!.GetValue<string>().Should().Contain("Anti-Dazzle");

        // 20 Rounds later the minute is over
        for (var round = e["round"]!.GetValue<int>(); round < 21; round = e["round"]!.GetValue<int>())
            e = await _t.Send<JsonNode>(_t.Gm, HttpMethod.Post, $"/api/encounters/{id}/next-turn", new { version = e["version"]!.GetValue<int>() });
        Fighter(e, f => f["id"]!.GetValue<string>() == ganger)["injuries"]!.AsArray().Should().BeEmpty();
    }

    [Fact]
    public async Task A_package_brings_its_pieces_and_emp_knocks_one_out_until_the_gm_brings_it_back()
    {
        var cat = await WithImplants("Felina", "bigkatt");
        cat.Report.Cyberware.Select(c => c.Slug).Should().Contain("bigkatt");
        cat.Report.Weapons.Should().Contain(w => w.Slug == "wolvers" && w.Cyberware, "BigKatt comes with Wolvers (Interface RED 2 p.69)");
        cat.Report.CyberTraits.Should().Contain(t => t.Slug == "sandevistan" && t.Activate != null);
        cat.Report.CyberTraits.Should().Contain(t => t.Kind == "dodgeAnyRef", "its Reflex Co-Processor");

        var (id, e) = await Fight("Felina", new { side = "Ally", characterId = cat.Id });
        var pc = Fighter(e, f => f["characterId"]?.GetValue<int?>() == cat.Id)["id"]!.GetValue<string>();
        e = await _t.Send<JsonNode>(_t.Gm, HttpMethod.Post, $"/api/encounters/{id}/combatants/{pc}/disable-cyber",
            new { version = e["version"]!.GetValue<int>(), slug = "wolvers", off = true });
        var me = Fighter(e, f => f["id"]!.GetValue<string>() == pc);
        me["weapons"]!.AsArray().Should().NotContain(w => w!["name"]!.GetValue<string>() == "Wolvers");
        me["implants"]!.AsArray().Single(i => i!["slug"]!.GetValue<string>() == "wolvers")!["disabledUntil"].Should().NotBeNull();

        e = await _t.Send<JsonNode>(_t.Gm, HttpMethod.Post, $"/api/encounters/{id}/combatants/{pc}/disable-cyber",
            new { version = e["version"]!.GetValue<int>(), slug = "wolvers", off = false });
        Fighter(e, f => f["id"]!.GetValue<string>() == pc)["weapons"]!.AsArray().Should().Contain(w => w!["name"]!.GetValue<string>() == "Wolvers");
    }

    [Fact]
    public async Task Sandevistan_starts_an_hour_cooldown_on_the_campaign_clock()
    {
        var speedy = await WithImplants("Veloz");
        var (id, e) = await Fight("Veloz", new { side = "Ally", characterId = speedy.Id }, new { side = "Enemy", generic = new { name = "Alvo" } });
        var pc = Fighter(e, f => f["characterId"]?.GetValue<int?>() == speedy.Id)["id"]!.GetValue<string>();
        e = await _t.Send<JsonNode>(_t.Gm, HttpMethod.Post, $"/api/encounters/{id}/initiative", new { version = e["version"]!.GetValue<int>() });
        var before = Fighter(e, f => f["id"]!.GetValue<string>() == pc)["initiative"]!.GetValue<int>();

        e = await _t.Send<JsonNode>(_t.Gm, HttpMethod.Post, $"/api/encounters/{id}/combatants/{pc}/cyber",
            new { version = e["version"]!.GetValue<int>(), slug = "sandevistan" });
        Fighter(e, f => f["id"]!.GetValue<string>() == pc)["initiative"]!.GetValue<int>().Should().Be(before + 3);

        var sheet = await _t.Send<CharacterDetailDto>(_t.Gm, HttpMethod.Get, $"/api/characters/{speedy.Id}");
        var clock = await _t.Send<GameClockDtoLike>(_t.Gm, HttpMethod.Get, "/api/table/clock");
        sheet.Sheet.Cooldowns.Should().ContainKey("cyber:sandevistan");
        (sheet.Sheet.Cooldowns["cyber:sandevistan"] - clock.Seconds).Should().Be(3660, "a minute on, then an hour off (CP:R p.359)");
    }

    [Fact]
    public async Task Enhanced_antibodies_heal_twice_the_body_per_day_of_rest()
    {
        var tough = await WithImplants("Resistente", "enhanced-antibodies");
        tough = await _t.Send<CharacterDetailDto>(_t.Gm, HttpMethod.Post, $"/api/characters/{tough.Id}/combat/damage",
            new DamageRequest(tough.Version, 20, BypassArmor: true, Description: "teste"));
        var hp = tough.Report.Health.CurrentHp;
        var body = tough.Report.Stats.First(s => s.Key == "BODY").Effective;
        var after = (await _t.Send<RoleActionResponse>(_t.Gm, HttpMethod.Post, $"/api/characters/{tough.Id}/rest", new RestRequest(tough.Version, 1))).Character;
        after.Report.Health.CurrentHp.Should().Be(Math.Min(after.Report.Health.MaxHp, hp + 2 * body), "CP:R p.362");
    }

    private sealed record GameClockDtoLike(long Seconds);
}
