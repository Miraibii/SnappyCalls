namespace SnappyCalls.Core;

/// <summary>Identifies the observation adapter required by an encounter.</summary>
internal enum UltimateModuleKind { CastPack, UmadP4 }

/// <summary>A stable configuration group. Shared cast IDs are grouped explicitly rather than assigned a guessed phase.</summary>
internal sealed record UltimatePhaseDefinition(string Id, string Name);

/// <summary>A source-reviewed call. Action and actor IDs must both match; UMAD calls use their existing dedicated solver.</summary>
internal sealed record UltimateCallDefinition(string Id, string PhaseId, string Text, uint[] ActionIds,
    uint[] ActorBaseIds, string SourceUrl, string ActorSourceUrl)
{
    internal string Verification => "Source reviewed; live unverified";
}

/// <summary>A bounded, explicitly described call pack. Basic packs do not claim assignment or position solving.</summary>
internal sealed record UltimateEncounterDefinition(string Id, string Name, uint Territory, UltimateModuleKind Kind,
    IReadOnlyList<UltimatePhaseDefinition> Phases, IReadOnlyList<UltimateCallDefinition> Calls, string SourceUrl,
    string CoverageDescription)
{
    internal string Verification => "Source reviewed; live unverified";
}

/// <summary>
/// Pinned encounter facts reviewed against cactbot and BossMod. No third-party implementation is embedded.
/// These basic cast packs intentionally omit unobservable, strategy-dependent and assignment-dependent mechanics.
/// </summary>
internal static class UltimateCatalog
{
    private const string Cactbot = "https://github.com/OverlayPlugin/cactbot/blob/36b206c78a6615bbedfaa9e0b74be24e0d2a9175/";
    private const string BossMod = "https://github.com/awgil/ffxiv_bossmod/blob/e1da3f58d13b0da1ebfe8b4d96495bf40f382e26/";
    internal const string TerritorySourceUrl = Cactbot + "resources/zone_id.ts";
    private const string BasicCoverage = "Basic cast announcements only. No assignment, movement-path or complete encounter solver. Real-duty execution remains unverified.";

    internal static IReadOnlyList<UltimateEncounterDefinition> Encounters { get; } = Array.AsReadOnly(new[]
    {
        BuildUcob(), BuildUwu(), BuildTea(), BuildDsr(), BuildTop(), BuildFru(), BuildUmad(),
    });

    internal static UltimateEncounterDefinition? Find(string encounterId)
        => Encounters.FirstOrDefault(e => string.Equals(e.Id, encounterId, StringComparison.OrdinalIgnoreCase));

    internal static UltimateEncounterDefinition? ForTerritory(uint territory)
        => Encounters.FirstOrDefault(e => e.Territory == territory);

    private static UltimateEncounterDefinition BuildUcob()
    {
        const string trigger = Cactbot + "ui/raidboss/data/04-sb/ultimate/unending_coil_ultimate.ts";
        const string actors = BossMod + "BossMod.Ultimate/Stormblood/Ultimate/UCOB/UCOBEnums.cs";
        return new("ucob", "The Unending Coil of Bahamut (UCOB)", 733, UltimateModuleKind.CastPack,
            [new("shared", "P1 / P2 / P4 shared boss casts"), new("p3", "P3 - Bahamut Prime"), new("p4", "P4 - Adds"), new("p5", "P5 - Golden Bahamut")],
            [
                // Death Sentence and Ravensbeak are reused by the adds. A cast alone cannot identify their phase.
                Call("death-sentence", "shared", "Death Sentence - tankbuster", 9897, 0x1FDF, trigger, actors),
                Call("ravensbeak", "shared", "Ravensbeak - tankbuster", 9910, 0x1FE1, trigger, actors),
                Call("gigaflare", "p3", "Gigaflare - raidwide", 9942, 0x1FE8, trigger, actors),
                Call("twin-fury", "p4", "Twin Fury - enrage", 9907, 0x1FDF, actors, actors),
                Call("white-fury", "p4", "White Fury - enrage", 9924, 0x1FE1, actors, actors),
                Call("morn-afah", "p5", "Morn Afah - stack", 9964, 0x1FE8, actors, actors),
                Call("akh-morn", "p5", "Akh Morn - multi-hit tankbuster", 9962, 0x1FE8, actors, actors),
                Call("exaflare", "p5", "Exaflare", 9967, 0x1FE8, actors, actors),
            ], trigger, BasicCoverage);
    }

    private static UltimateEncounterDefinition BuildUwu()
    {
        const string trigger = Cactbot + "ui/raidboss/data/04-sb/ultimate/ultima_weapon_ultimate.ts";
        const string actors = BossMod + "BossMod.Ultimate/Stormblood/Ultimate/UWU/UWUEnums.cs";
        return new("uwu", "The Weapon's Refrain (UWU)", 777, UltimateModuleKind.CastPack,
            [new("p1", "P1 - Garuda"), new("p2", "P2 - Ifrit"), new("p3", "P3 - Titan"), new("intermission", "Intermission - Lahabrea"), new("p4", "P4 - Ultima Weapon")],
            [
                Call("aerial-blast", "p1", "Aerial Blast - raidwide", 11093, 0x2212, trigger, actors),
                Call("hellfire", "p2", "Hellfire - raidwide", 11102, 0x221A, trigger, actors),
                Call("earthen-fury", "p3", "Earthen Fury - raidwide", 11152, 0x2217, actors, actors),
                Call("dark", "intermission", "Dark - kill Lahabrea before enrage", 11124, 0x221C, actors, actors),
                Call("ultima", "p4", "Ultima - prepare Tank LB3", 11147, 0x221E, actors, actors),
                Call("tank-purge", "p4", "Tank Purge - raidwide", 11143, 0x221E, actors, actors),
                Call("homing-lasers", "p4", "Homing Lasers - tankbuster", 11131, 0x221E, actors, actors),
            ], trigger, BasicCoverage + " This is not a Melon import or a Titan gaol assignment solver.");
    }

    private static UltimateEncounterDefinition BuildTea()
    {
        const string trigger = Cactbot + "ui/raidboss/data/05-shb/ultimate/the_epic_of_alexander.ts";
        const string actors = BossMod + "BossMod.Ultimate/Shadowbringers/Ultimate/TEA/TEAEnums.cs";
        return new("tea", "The Epic of Alexander (TEA)", 887, UltimateModuleKind.CastPack,
            [new("p1", "P1 - Living Liquid"), new("p2", "P2 - Brute Justice / Cruise Chaser"), new("p3", "P3 - Alexander Prime"), new("p4", "P4 - Perfect Alexander")],
            [
                Call("cascade", "p1", "Cascade - raidwide", 18470, 0x2C47, trigger, actors),
                Call("whirlwind", "p2", "Whirlwind - raidwide", 18882, 0x2C4E, trigger, actors),
                Call("mega-holy", "p3", "Mega Holy - raidwide", 19075, 0x2C53, trigger, actors),
                Call("ordained-punishment", "p4", "Ordained Punishment - tankbuster", 18577, 0x2C55, trigger, actors),
                Call("ordained-motion", "p4", "Ordained Motion - move for resolution", 18558, 0x2C55, actors, actors),
                Call("ordained-stillness", "p4", "Ordained Stillness - stop movement and actions for resolution", 18559, 0x2C55, actors, actors),
            ], trigger, BasicCoverage);
    }

    private static UltimateEncounterDefinition BuildDsr()
    {
        const string trigger = Cactbot + "ui/raidboss/data/06-ew/ultimate/dragonsongs_reprise_ultimate.ts";
        const string door = BossMod + "BossMod.Ultimate/Endwalker/Ultimate/DSW1/DSW1Enums.cs";
        const string actors = BossMod + "BossMod.Ultimate/Endwalker/Ultimate/DSW2/DSW2Enums.cs";
        return new("dsr", "Dragonsong's Reprise (DSR)", 968, UltimateModuleKind.CastPack,
            [new("p1", "P1 - Knights"), new("p2", "P2 - King Thordan"), new("p3", "P3 - Nidhogg"), new("p4", "P4 - Eyes"),
             new("p5", "P5 - King Thordan"), new("p6", "P6 - Hraesvelgr / Nidhogg"), new("p7", "P7 - Dragon-king Thordan")],
            [
                Call("holiest-of-holy", "p1", "Holiest of Holy - raidwide", 0x62D4, 0x3139, trigger, door),
                Call("ancient-quaga", "p2", "Ancient Quaga - raidwide", 0x63C6, 0x313C, trigger, actors),
                Call("heavenly-heel", "p2", "Heavenly Heel - tankbuster", 0x63C7, 0x313C, trigger, actors),
                // The boss visual 0x670B is earlier than the helper's 0x670C damage cast.
                Call("drachenlance", "p3", "Drachenlance - get behind", 0x670B, 0x313D, actors, actors),
                new("steep-in-rage", "p4", "Steep in Rage - raidwide", [26813], [0x3141, 0x3142], actors, actors),
                Call("wrath-of-the-heavens", "p5", "Wrath of the Heavens", 27529, 0x3143, actors, actors),
                Call("death-of-the-heavens", "p5", "Death of the Heavens", 27538, 0x3143, actors, actors),
                // Nidhogg has a simultaneous second action. One source avoids duplicate group stack calls.
                Call("akh-afah", "p6", "Akh Afah - party stacks", 27969, 0x3145, actors, actors),
                Call("exaflares-edge", "p7", "Exaflare's Edge", 28059, 0x3148, actors, actors),
                Call("gigaflares-edge", "p7", "Gigaflare's Edge - proximity", 28057, 0x3148, actors, actors),
                Call("akh-morns-edge", "p7", "Akh Morn's Edge - towers", 28051, 0x3148, actors, actors),
            ], trigger, BasicCoverage);
    }

    private static UltimateEncounterDefinition BuildTop()
    {
        const string trigger = Cactbot + "ui/raidboss/data/06-ew/ultimate/the_omega_protocol.ts";
        const string actors = BossMod + "BossMod.Ultimate/Endwalker/Ultimate/TOP/TOPEnums.cs";
        return new("top", "The Omega Protocol (TOP)", 1122, UltimateModuleKind.CastPack,
            [new("p1", "P1 - Omega"), new("p2", "P2 - Omega-M / Omega-F"), new("p3", "P3 - Omega"), new("p4", "P4 - Blue Screen"),
             new("p5", "P5 - Run: Mi"), new("p6", "P6 - Alpha Omega")],
            [
                Call("program-loop", "p1", "Program Loop", 31491, 0x3D5C, actors, actors),
                Call("pantokrator", "p1", "Pantokrator", 31499, 0x3D5C, actors, actors),
                Call("cosmo-memory-p2", "p2", "Cosmo Memory - raidwide", 0x7B22, 0x3D62, trigger, actors),
                Call("hello-world", "p3", "Hello World - raidwide", 31573, 0x3D65, actors, actors),
                Call("critical-error", "p3", "Critical Error - raidwide", 31588, 0x3D65, actors, actors),
                Call("wave-cannon", "p4", "Wave Cannon", 31617, 0x3D65, actors, actors),
                Call("run-mi-delta", "p5", "Run: Mi Delta - raidwide", 31624, 0x3D68, actors, actors),
                Call("run-mi-sigma", "p5", "Run: Mi Sigma - raidwide", 32788, 0x3D68, actors, actors),
                Call("run-mi-omega", "p5", "Run: Mi Omega - raidwide", 32789, 0x3D68, actors, actors),
                Call("cosmo-memory-p6", "p6", "Cosmo Memory - prepare Tank LB3", 31649, 0x3D6D, trigger, actors),
            ], trigger, BasicCoverage);
    }

    private static UltimateEncounterDefinition BuildFru()
    {
        const string trigger = Cactbot + "ui/raidboss/data/07-dt/ultimate/futures_rewritten.ts";
        const string actors = BossMod + "BossMod.Ultimate/Dawntrail/Ultimate/FRU/FRUEnums.cs";
        return new("fru", "Futures Rewritten (FRU)", 1238, UltimateModuleKind.CastPack,
            [new("p1", "P1 - Fatebreaker"), new("p2", "P2 - Usurper of Frost"), new("p3", "P3 - Oracle of Darkness"),
             new("p4", "P4 - Usurper / Oracle"), new("p5", "P5 - Pandora")],
            [
                Call("powder-mark-trail", "p1", "Powder Mark Trail - tankbuster", 40168, 0x459B, trigger, actors),
                Call("burnished-glory", "p1", "Burnished Glory - bleed raidwide", 40170, 0x459B, trigger, actors),
                Call("diamond-dust", "p2", "Diamond Dust - raidwide", 40197, 0x459F, trigger, actors),
                Call("ultimate-relativity", "p3", "Ultimate Relativity - raidwide", 40266, 0x45A7, trigger, actors),
                Call("darklit-dragonsong", "p4", "Darklit Dragonsong - raidwide", 40239, 0x45A9, actors, actors),
                Call("crystallize-time", "p4", "Crystallize Time - raidwide", 40298, 0x45AB, actors, actors),
                Call("fulgent-blade", "p5", "Fulgent Blade - raidwide", 40306, 0x45AF, actors, actors),
                Call("pandoras-box", "p5", "Pandora's Box - prepare Tank LB3", 40326, 0x45AF, actors, actors),
            ], trigger, BasicCoverage);
    }

    private static UltimateEncounterDefinition BuildUmad()
    {
        const string source = "https://github.com/anomek/AnoMech/tree/75bbf5edf2ba6e57d27283f8f7d491df1c218e28/AnoMech/Scenarios/Umad/P4KefkaSays";
        return new("umad", "Dancing Mad (UMAD / DMU)", 1363, UltimateModuleKind.UmadP4,
            [new("p4", "P4 - Kefka Says")],
            [
                new("gaze:0", "p4", "First set gaze (Look / Look Away)", [], [], source, source),
                new("gaze:1", "p4", "Second set gaze (Look / Look Away)", [], [], source, source),
                new("inferno", "p4", "Inferno (AOE / Donut)", [], [], source, source),
                new("tsunami", "p4", "Tsunami (Donut / AOE)", [], [], source, source),
                new("thunder", "p4", "Thunder (REAL / FAKE)", [], [], source, source),
                new("ice", "p4", "Ice (REAL / FAKE)", [], [], source, source),
            ], source, "Dedicated six-call P4 solver with source-reviewed live data and replay coverage. Other UMAD phases are not implemented. Real-duty execution remains unverified.");
    }

    private static UltimateCallDefinition Call(string id, string phase, string text, uint action, uint actor, string source, string actorSource)
        => new(id, phase, text, [action], [actor], source, actorSource);
}
