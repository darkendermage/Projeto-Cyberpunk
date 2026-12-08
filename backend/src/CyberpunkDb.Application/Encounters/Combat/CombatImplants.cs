using System.Text.RegularExpressions;
using CyberpunkDb.Application.Characters.Calculation;
using CyberpunkDb.Application.Characters.Rules;
using CyberpunkDb.Application.Npcs;
using CyberpunkDb.Domain.Enums;

namespace CyberpunkDb.Application.Encounters.Combat;

// The implants a fighter carries, packages opened (BigKatt -> Wolvers, Sandevistan...), for table effects and EMP.
public static partial class CombatImplants
{
    public static List<CombatImplant> From(IEnumerable<CatalogItem> items, CharacterRuleBook rules, NpcCatalog catalog) =>
        rules.WithBundles(items, catalog).Select(i => new CombatImplant(i.Slug, i.Name, i.Cyber?.Type, i.Cyber?.Effect)).ToList();

    // a PC's report (the sheet's own cyberware lines)
    public static List<CombatImplant> FromReport(IEnumerable<CyberLine> lines, CharacterRuleBook rules, NpcCatalog? catalog) =>
        lines.SelectMany(l => rules.BundlePieces(l.Slug)
            .Select(p => catalog?.Find(p) is { } i ? new CombatImplant(i.Slug, i.Name, i.Cyber?.Type, i.Cyber?.Effect) : new CombatImplant(p, Pretty(p)))
            .Prepend(new CombatImplant(l.Slug, l.Name, l.Type, l.Effect))).ToList();

    // Book stat blocks print "Cybereye x2 w/ Low Light/Infrared/UV x2", "Neural Link w/ Chipware Socket, Kerenzikov & Pain Editor",
    // "Upgraded Megabite (Package containing Vampyres w/ Suction Pump, ...)". Names that aren't in the catalog are skipped.
    public static List<CombatImplant> FromCompendium(IEnumerable<string> printed, CharacterRuleBook rules, NpcCatalog catalog)
    {
        var byName = new Dictionary<string, CatalogItem>(StringComparer.Ordinal);
        foreach (var item in catalog.Items.Where(i => i.Category == ItemCategory.Cyberware))
        {
            byName.TryAdd(Key(item.Name), item);
            byName.TryAdd(Key(item.Slug), item);
            // convert.mjs tags Mission Kit items with " (2077)"
            byName.TryAdd(Key(item.Name.Replace(" (2077)", "")), item);
        }
        var found = new List<CatalogItem>();
        foreach (var line in printed)
        foreach (var token in Tokens(line))
        {
            var (name, count) = Count(token);
            if (Match(name, byName) is { } item)
                found.AddRange(Enumerable.Repeat(item, count));
            else if (name.Contains(" and ", StringComparison.OrdinalIgnoreCase))
                foreach (var part in name.Split(" and ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                    if (Match(part, byName) is { } piece) found.Add(piece);
        }
        return From(found, rules, catalog);
    }

    private static IEnumerable<string> Tokens(string line) =>
        TokenSplit().Split(line.Replace("Muscle & Bone", "Muscle and Bone").Replace("(", ",").Replace(")", ",")
                .Replace("Package containing", ",", StringComparison.OrdinalIgnoreCase))
            .Select(t => t.Trim())
            .Select(t => t.StartsWith("and ", StringComparison.OrdinalIgnoreCase) ? t[4..].Trim() : t)
            .Where(t => t.Length > 0);

    private static (string Name, int Count) Count(string token)
    {
        var m = TimesSuffix().Match(token);
        return m.Success ? (token[..m.Index].Trim(), int.Parse(m.Groups[1].Value)) : (token, 1);
    }

    private static CatalogItem? Match(string name, Dictionary<string, CatalogItem> byName) => byName.GetValueOrDefault(Key(name));

    private static string Key(string text) =>
        NotAlphanumeric().Replace(text.Replace("&", "and").Replace("™", "").Replace("®", "").ToLowerInvariant(), "");

    private static string Pretty(string slug) =>
        string.Join(' ', slug.Split('-').Select(w => w.Length == 0 ? w : char.ToUpperInvariant(w[0]) + w[1..]));

    // EMP hardening by implant type (Black Chrome p.17-20, CP:R p.367): eye, internal, limb, borgware
    public static bool Hardened(CombatImplant implant, IEnumerable<CyberTraitLine> traits)
    {
        var scopes = traits.Where(t => t.Kind == "hardened").Select(t => t.Scope).ToHashSet();
        if (traits.Any(t => t.Kind == "hardened" && t.Slug.Equals(implant.Slug, StringComparison.OrdinalIgnoreCase))) return true;
        return implant.Type switch
        {
            CyberwareType.Cyberoptics => scopes.Contains("eye"),
            CyberwareType.InternalBody => scopes.Contains("internal"),
            CyberwareType.Cyberlimb or CyberwareType.LimbOption or CyberwareType.Cyberfinger => scopes.Contains("limb"),
            CyberwareType.Borgware => scopes.Contains("borgware"),
            _ => false,
        };
    }

    // "w/" with or without the spaces ("Cyberleg w/Jump Booster x2")
    [GeneratedRegex(@"\s*\bw/\s*|,|\s*&\s*")]
    private static partial Regex TokenSplit();

    [GeneratedRegex(@"\s*x(\d+)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex TimesSuffix();

    [GeneratedRegex("[^a-z0-9]")]
    private static partial Regex NotAlphanumeric();
}
