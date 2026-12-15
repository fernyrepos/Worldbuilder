using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Worldbuilder;

internal sealed class GenerationPreset : IExposable
{
    private const int CurrentVersion = 1;
    private int version;
    private int scale;
    private TechLevel techLevel;
    private float insectTerritoryScale = -1f;
    private bool includesPollution;
    private bool includesLandmarks;
    private bool includesAxialTilt;
    private WorldGenerationData settings = new();

    public void ExposeData()
    {
        Scribe_Values.Look(ref version, "version");
        Scribe_Values.Look(ref scale, "scale");
        Scribe_Values.Look(ref techLevel, "techLevel", TechLevel.Undefined);
        Scribe_Values.Look(ref insectTerritoryScale, "insectTerritoryScale", -1f);
        Scribe_Values.Look(ref includesPollution, "includesPollution");
        Scribe_Values.Look(ref includesLandmarks, "includesLandmarks");
        Scribe_Values.Look(ref includesAxialTilt, "includesAxialTilt");
        settings.ExposeData();
    }

    internal static GenerationPreset Capture(Page_CreateWorldParams page, bool saveSeed)
    {
        Page_CreateWorldParams_DoWindowContents_Patch.UpdateCurPreset(page);
        var captured = World_ExposeData_Patch.worldGenerationData.MakeCopy();
        captured.factionCounts = page.factions.Select(faction => faction.defName).ToList();
        if (!saveSeed)
            captured.seedString = null;

        ModCompatibilityHelper.TryGetWTL(out var currentTechLevel);
        return new GenerationPreset
        {
            version = CurrentVersion,
            settings = captured,
            scale = PlanetLayerSettingsDefOf.Surface.settings.subdivisions,
            techLevel = currentTechLevel,
            insectTerritoryScale = ModCompatibilityHelper.GetInsectTerritoryScale() ?? -1f,
            includesPollution = ModsConfig.BiotechActive,
            includesLandmarks = ModsConfig.OdysseyActive,
            includesAxialTilt = !ModCompat.MyLittlePlanetActive
        };
    }

    internal AcceptanceReport Apply(Page_CreateWorldParams page)
    {
        if (!ValidSettings())
            return "WB_GenerationPresetInvalidSettings".Translate().ToString();
        var roster = new List<FactionDef>(settings.factionCounts.Count);
        var missingFactions = new HashSet<string>();
        var rosterCheck = ResolveFactions(roster, missingFactions);
        if (!rosterCheck.Accepted)
            return rosterCheck;

        var next = settings.MakeCopy();
        next.factionCounts = roster.Select(faction => faction.defName).ToList();
        next.seedString ??= page.seedString;
        if (!includesPollution || !ModsConfig.BiotechActive)
            next.pollution = page.pollution;
        if (!includesLandmarks || !ModsConfig.OdysseyActive)
            next.landmarkDensity = page.landmarkDensity;
        if (!includesAxialTilt || ModCompat.MyLittlePlanetActive)
            next.axialTilt = World_ExposeData_Patch.worldGenerationData.axialTilt;
        next.biomeCommonalities.Clear();
        next.biomeScoreOffsets.Clear();
        foreach (var biome in Utils.GetValidBiomes())
        {
            next.biomeCommonalities[biome.defName] = settings.biomeCommonalities.GetValueOrDefault(biome.defName, 10);
            next.biomeScoreOffsets[biome.defName] = settings.biomeScoreOffsets.GetValueOrDefault(biome.defName, 0);
        }

        if (insectTerritoryScale >= 0f && ModsConfig.IsActive(ModCompatibilityHelper.VFEInsectoids2PackageId)
            && !ModCompatibilityHelper.TrySetInsectTerritoryScale(insectTerritoryScale))
            return "WB_GenerationPresetTerritoryUnavailable".Translate().ToString();

        if (techLevel != TechLevel.Undefined && ModCompatibilityHelper.TryGetWTL(out var currentTechLevel)
            && currentTechLevel != techLevel)
        {
            page.ResetFactionCounts();
            ModCompatibilityHelper.TrySetWTL(techLevel);
            ModCompatibilityHelper.ApplyWTLChanges(page);
        }

        // World Tech Level updates the page's roster and pollution when the tech limit changes.
        page.factions = roster;
        PlanetLayerSettingsDefOf.Surface.settings.subdivisions = scale;
        ModCompatibilityHelper.TrySetMLPSubcount(scale);
        World_ExposeData_Patch.worldGenerationData = next;
        Page_CreateWorldParams_DoWindowContents_Patch.ApplyChanges(page);
        if (missingFactions.Count > 0)
            Messages.Message("WB_GenerationPresetSkippedFactions".Translate(missingFactions.ToCommaList(useAnd: true)),
                MessageTypeDefOf.CautionInput, false);
        return true;
    }

    private AcceptanceReport ResolveFactions(List<FactionDef> roster, HashSet<string> missingFactions)
    {
        var counts = new Dictionary<FactionDef, int>();
        foreach (var name in settings.factionCounts)
        {
            if (string.IsNullOrWhiteSpace(name))
                return "WB_GenerationPresetInvalidSettings".Translate().ToString();
            var faction = DefDatabase<FactionDef>.GetNamedSilentFail(name);
            if (faction == null)
            {
                missingFactions.Add(name);
                continue;
            }
            int count = counts.GetValueOrDefault(faction) + 1;
            if (count > faction.maxConfigurableAtWorldCreation)
                return "WB_GenerationPresetFactionLimit".Translate(faction.LabelCap, faction.maxConfigurableAtWorldCreation).ToString();
            counts[faction] = count;
            roster.Add(faction);
        }
        return true;
    }

    private bool ValidSettings()
    {
        return version == CurrentVersion
            && scale >= Page_CreateWorldParams_DoWindowContents_Patch.MinScale
            && scale <= Page_CreateWorldParams_DoWindowContents_Patch.MaxScale
            && settings.factionCounts != null
            && settings.planetCoverage is >= 0.05f and <= 1f
            && settings.mountainDensity is >= 0f and <= 2f
            && settings.seaLevel is >= 0f and <= 2f
            && settings.ancientRoadDensity is >= 0f and <= 2f
            && settings.factionRoadDensity is >= 0f and <= 2f
            && settings.riverDensity is >= 0f and <= 2f
            && Enum.IsDefined(settings.rainfall) && Enum.IsDefined(settings.temperature) && Enum.IsDefined(settings.population)
            && (!includesAxialTilt || Enum.IsDefined(settings.axialTilt))
            && (!includesLandmarks || Enum.IsDefined(settings.landmarkDensity))
            && (!includesPollution || settings.pollution is >= 0f and <= 1f)
            && Enum.IsDefined(techLevel)
            && (insectTerritoryScale == -1f || insectTerritoryScale is >= 0f and <= 2f)
            && settings.biomeCommonalities?.Values.All(value => value is >= 0 and <= 20) == true
            && settings.biomeScoreOffsets?.Values.All(value => value is >= -99 and <= 99) == true;
    }
}
