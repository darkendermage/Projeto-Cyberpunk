using System.Text.Json;
using CyberpunkDb.Application.Characters.Vehicles;
using FluentAssertions;

namespace CyberpunkDb.Tests.Unit.Characters;

// vehicle-rules.json points at catalog items by slug: a typo would silently drop a rule
public class VehicleRulesTests
{
    private static readonly Dictionary<string, string> Catalog = LoadCatalog();

    private static Dictionary<string, string> LoadCatalog()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Seed", "01-compendium.json")));
        return doc.RootElement.EnumerateArray()
            .ToDictionary(i => i.GetProperty("slug").GetString()!, i => i.GetProperty("category").GetString()!);
    }

    private static VehicleDocument Doc => VehicleRuleBook.Embedded.Document;

    [Fact]
    public void Every_upgrade_rule_is_a_catalog_vehicle_upgrade()
    {
        foreach (var (slug, rule) in Doc.Upgrades)
        {
            Catalog.GetValueOrDefault(slug).Should().Be("vehicle-upgrades", $"{slug} está nas regras");
            foreach (var other in rule.Requires.Concat(rule.Conflicts).Concat(rule.RequiresFor.Values.SelectMany(v => v)))
                Catalog.GetValueOrDefault(other).Should().Be("vehicle-upgrades", $"{slug} cita {other}");
            if (rule.Weapon is { } w) Catalog.GetValueOrDefault(w.Slug).Should().Be("weapons", $"{slug} dispara {w.Slug}");
            foreach (var free in rule.FreeWeapons) Catalog.GetValueOrDefault(free).Should().Be("weapons");
        }
    }

    [Fact]
    public void Every_vehicle_rule_names_catalog_vehicles_and_upgrades()
    {
        foreach (var (slug, rule) in Doc.Vehicles)
        {
            Catalog.GetValueOrDefault(slug).Should().Be("vehicles", $"{slug} está nas regras");
            foreach (var u in rule.Included.Select(i => i.Slug).Concat(rule.Incompatible))
                Catalog.GetValueOrDefault(u).Should().Be("vehicle-upgrades", $"{slug} cita {u}");
        }
        foreach (var slug in Doc.Moto.Tiers.SelectMany(t => t.Vehicles).Concat(Doc.Moto.Excluded).Append(Doc.HqGarage.Vehicle))
            Catalog.GetValueOrDefault(slug).Should().Be("vehicles", slug);
    }

    [Fact]
    public void Every_vehicle_type_has_a_class_in_a_domain()
    {
        var classes = Doc.Classes.Domains.Values.SelectMany(v => v).ToHashSet();
        Doc.Classes.ByType.Values.Concat(Doc.Classes.BySlug.Values).Should().OnlyContain(c => classes.Contains(c));
        Enum.GetNames<CyberpunkDb.Domain.Enums.VehicleType>().Should().OnlyContain(t => Doc.Classes.ByType.ContainsKey(t));
    }
}
