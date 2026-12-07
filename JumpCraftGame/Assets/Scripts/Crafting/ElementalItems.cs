/// <summary>
/// The crafting materials skeletons drop and the elemental staffs they make, in one place so the
/// HUD, the drop buttons, the crafting recipes and the pickup notifications agree on the IDs.
///
///   Ember Core    + Ashen Branch  = Fire Staff
///   Glacial Shard + Frozen Heart  = Ice Staff
///   Gale Feather  + Stormwood     = Wind Staff
///   Stormglass    + Lightning Rod = Electric Staff
///
/// IDs are lowercase with no spaces; Normalize turns "Ember Core" or "ember_core" into "embercore".
/// </summary>
public static class ElementalItems
{
    public readonly struct Material
    {
        public readonly string id;
        public readonly string name;
        public readonly Element element;

        public Material(string id, string name, Element element)
        {
            this.id = id;
            this.name = name;
            this.element = element;
        }
    }

    /// <summary>Every material, two per element, in the wand belt's order (fire, ice, lightning, wind).</summary>
    public static readonly Material[] Materials =
    {
        new("embercore", "Ember Core", Element.Fire),
        new("ashenbranch", "Ashen Branch", Element.Fire),
        new("glacialshard", "Glacial Shard", Element.Ice),
        new("frozenheart", "Frozen Heart", Element.Ice),
        new("stormglass", "Stormglass", Element.Lightning),
        new("lightningrod", "Lightning Rod", Element.Lightning),
        new("galefeather", "Gale Feather", Element.Wind),
        new("stormwood", "Stormwood", Element.Wind),
    };

    public static string Normalize(string id) =>
        string.IsNullOrWhiteSpace(id) ? "" : id.Trim().ToLowerInvariant().Replace(" ", "").Replace("_", "").Replace("-", "");

    public static bool IsMaterial(string id) => TryGetMaterial(id, out _);

    public static bool TryGetMaterial(string id, out Material material)
    {
        var clean = Normalize(id);
        foreach (var m in Materials)
        {
            if (m.id != clean) continue;
            material = m;
            return true;
        }
        material = default;
        return false;
    }

    public static string StaffId(Element e) => e switch
    {
        Element.Fire => "firestaff",
        Element.Ice => "icestaff",
        Element.Lightning => "electricstaff",
        _ => "windstaff",
    };

    public static string StaffName(Element e) => e switch
    {
        Element.Fire => "Fire Staff",
        Element.Ice => "Ice Staff",
        Element.Lightning => "Electric Staff",
        _ => "Wind Staff",
    };

    /// <summary>True if id is one of the crafted elemental staffs, and which element it pours.</summary>
    public static bool TryGetStaff(string id, out Element element)
    {
        switch (Normalize(id))
        {
            case "firestaff": element = Element.Fire; return true;
            case "icestaff": element = Element.Ice; return true;
            case "electricstaff":
            case "lightningstaff": element = Element.Lightning; return true;
            case "windstaff": element = Element.Wind; return true;
        }
        element = default;
        return false;
    }
}
