using HarmonyLib;
using UnityEngine;
using Verse;
using RimWorld;
using RimWorld.Planet;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Reflection;
using System;

namespace Worldbuilder
{
    [HotSwappable]
    public class WorldbuilderMod : Mod
    {
        public static WorldbuilderSettings settings;
        public static Harmony harmony;
        public WorldbuilderMod(ModContentPack pack) : base(pack)
        {
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                settings = GetSettings<WorldbuilderSettings>();
            });
            harmony = new Harmony("WorldbuilderMod");
            harmony.PatchAll(typeof(WorldbuilderMod).Assembly);
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                ApplyGraphicPatches(harmony);
            });
        }

        public static void ApplyGraphicPatches(Harmony harmony)
        {
            var postfix = new HarmonyMethod(typeof(WorldbuilderMod), nameof(GraphicGetterPostfix));
            var thingType = typeof(Thing);
            int patchedCount = 0;

            var relevantTypes = GenTypes.AllSubclasses(thingType);
            foreach (var type in relevantTypes)
            {
                try
                {
                    var graphicProperty = type.GetProperty("Graphic", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (graphicProperty != null && graphicProperty.CanRead)
                    {
                        var getter = graphicProperty.GetGetMethod(true);
                        if (getter != null && getter.DeclaringType == type)
                        {
                            harmony.Patch(getter, postfix: postfix);
                            patchedCount++;
                        }
                    }
                }
                catch (Exception)
                {
                }
            }
        }

        public static void GraphicGetterPostfix(Thing __instance, ref Graphic __result)
        {
            var data = __instance.GetCustomizationData();
            if (data != null)
            {
                var customGraphic = data.GetGraphic(__instance);
                __instance.LogMessage("Applying customization data, customGraphic:" + customGraphic);
                if (customGraphic != null && customGraphic != __result)
                {
                    __result = customGraphic;
                }
            }
            else
            {
                __instance.LogMessage("No customization data");
            }
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            var listingStandard = new Listing_Standard();
            listingStandard.Begin(inRect);
            if (listingStandard.ButtonText("WB_SettingsResetPlayerDefaults".Translate()))
            {
                if (Current.Game == null)
                {
                    Find.WindowStack.Add(new Dialog_MessageBox("WB_SettingsResetNeedsSave".Translate()));
                }
                else
                {
                    var confirmationDialog = Dialog_MessageBox.CreateConfirmation(
                        "WB_SettingsResetPlayerDefaultsConfirm".Translate(),
                        () =>
                        {
                            CustomizationDataCollections.playerDefaultCustomizationData.Clear();
                            Messages.Message("WB_SettingsResetPlayerDefaultsDone".Translate(), MessageTypeDefOf.PositiveEvent);
                        }
                    );
                    Find.WindowStack.Add(confirmationDialog);
                }
            }
            listingStandard.Gap(12f);

            if (listingStandard.ButtonText("WB_SettingsDeletePreset".Translate()))
            {
                var userPresets = WorldPresetManager.GetAllPresets(includeModPresets: false).ToList();
                if (!userPresets.Any())
                {
                    Messages.Message("WB_SettingsNoPresetsToDelete".Translate(), MessageTypeDefOf.RejectInput);
                }
                else
                {
                    var options = new List<FloatMenuOption>();
                    foreach (var preset in userPresets)
                    {
                        WorldPreset localPreset = preset;
                        options.Add(new FloatMenuOption(localPreset.Label, () => ConfirmDeletePreset(localPreset)));
                    }
                    Find.WindowStack.Add(new FloatMenu(options));
                }
            }
            listingStandard.Gap(12f);

            if (Current.Game != null)
            {
                if (listingStandard.ButtonText("WB_SettingsResaveWorld".Translate()))
                {
                    var presetToResave = WorldPresetManager.CurrentlyLoadedPreset;
                    if (presetToResave != null)
                    {
                        SaveWorldDataToPreset(presetToResave);
                        if (WorldPresetManager.SavePreset(presetToResave, null, null))
                        {
                            Messages.Message("WB_WorldbuilderResaveSuccess".Translate(presetToResave.Label), MessageTypeDefOf.PositiveEvent);
                        }
                        else
                        {
                            Messages.Message("WB_WorldbuilderResaveFailed".Translate(presetToResave.Label), MessageTypeDefOf.NegativeEvent);
                        }
                    }
                    else
                    {
                        Messages.Message("WB_WorldbuilderNoPresetToResave".Translate(), MessageTypeDefOf.RejectInput);
                    }
                }
            }
            else
            {
                listingStandard.Label("WB_SettingsResaveWorldDesc".Translate());
            }
            listingStandard.CheckboxLabeled("WB_SettingsEnablePlanetGenOverhaul".Translate(), ref settings.enablePlanetGenOverhaul, "WB_SettingsEnablePlanetGenOverhaulDesc".Translate());

            listingStandard.Gap(24f);

            listingStandard.Label("WB_SettingsGizmoVisibilitySection".Translate());
            listingStandard.CheckboxLabeled("WB_SettingsShowGizmoThings".Translate(), ref settings.showCustomizeGizmoOnThings, "WB_SettingsShowGizmoThingsDesc".Translate());
            listingStandard.CheckboxLabeled("WB_SettingsShowGizmoPawns".Translate(), ref settings.showCustomizeGizmoOnPawns, "WB_SettingsShowGizmoPawnsDesc".Translate());
            listingStandard.CheckboxLabeled("WB_SettingsHideGizmoDraftedPawns".Translate(), ref settings.hideCustomizeGizmoOnDraftedPawns, "WB_SettingsHideGizmoDraftedPawnsDesc".Translate());
            listingStandard.CheckboxLabeled("WB_SettingsShowGizmoPlayerColony".Translate(), ref settings.showCustomizeGizmoOnPlayerColony, "WB_SettingsShowGizmoPlayerColonyDesc".Translate());
            listingStandard.CheckboxLabeled("WB_SettingsShowGizmoFactionBases".Translate(), ref settings.showCustomizeGizmoOnFactionBases, "WB_SettingsShowGizmoFactionBasesDesc".Translate());
            listingStandard.CheckboxLabeled("WB_SettingsShowGizmoMapMarkers".Translate(), ref settings.showCustomizeGizmoOnMapMarkers, "WB_SettingsShowGizmoMapMarkersDesc".Translate());
            listingStandard.CheckboxLabeled("WB_SettingsShowContentSourceOnScrollWindow".Translate(), ref settings.showContentSourceOnScrollWindow);
            listingStandard.CheckboxLabeled("WB_SettingsUseVefVariationNames".Translate(), ref settings.useVefVariationNames, "WB_SettingsUseVefVariationNamesDesc".Translate());

            listingStandard.Gap(24f);

            settings.pawnPortraitSize = listingStandard.SliderLabeled("WB_SettingsPawnPortraitSize".Translate() + ": " + settings.pawnPortraitSize.ToString("F0"), settings.pawnPortraitSize, 50f, 450f);

            listingStandard.End();
            base.DoSettingsWindowContents(inRect);
        }

        private void ConfirmDeletePreset(WorldPreset preset)
        {
            if (preset is null) return;

            var confirmationDialog = Dialog_MessageBox.CreateConfirmation(
                "WB_SettingsConfirmDeletePresetMessage".Translate(preset.Label),
                () =>
                {
                    if (WorldPresetManager.DeletePreset(preset))
                    {
                        Messages.Message("WB_SettingsPresetDeletedSuccess".Translate(preset.Label), MessageTypeDefOf.PositiveEvent);
                    }
                    else
                    {
                        Messages.Message("WB_SettingsPresetDeleteFailed".Translate(preset.Label), MessageTypeDefOf.NegativeEvent);
                    }
                }
            );
            Find.WindowStack.Add(confirmationDialog);
        }

        public override string SettingsCategory()
        {
            return Content.Name;
        }
        public static void SaveWorldDataToPreset(WorldPreset presetToSaveTo)
        {
            if (presetToSaveTo == null)
            {
                Messages.Message("Worldbuilder: Cannot save world data, preset is null.", MessageTypeDefOf.RejectInput);
                return;
            }
            if (Current.Game == null || Find.World == null || Find.WorldGrid == null)
            {
                Messages.Message("Worldbuilder: Cannot save world data, no active game found.", MessageTypeDefOf.RejectInput);
                return;
            }

            if (presetToSaveTo.saveGenerationParameters)
            {
                presetToSaveTo.generationData = World_ExposeData_Patch.worldGenerationData.MakeCopy();
                presetToSaveTo.generationData.seedString = null;
            }
            else
            {
                presetToSaveTo.generationData = null;
            }

            presetToSaveTo.myLittlePlanetSubcount = PlanetLayerSettingsDefOf.Surface.settings.subdivisions;

            if (presetToSaveTo.saveFactions)
            {
                presetToSaveTo.savedFactionDefs = Find.FactionManager.AllFactionsListForReading
                    .Where(f => !f.IsPlayer)
                    .Select(f => f.def.defName)
                    .Distinct()
                    .ToList();
            }

            if (presetToSaveTo.saveFactionCustomizations)
            {
                presetToSaveTo.factionNameOverrides = new Dictionary<string, string>();
                presetToSaveTo.factionDescriptionOverrides = new Dictionary<string, string>();
                presetToSaveTo.factionIconOverrides = new Dictionary<string, string>();
                presetToSaveTo.factionIdeoIconOverrides = new Dictionary<string, string>();
                presetToSaveTo.factionColorOverrides = new Dictionary<string, Color>();
                presetToSaveTo.factionPopulationOverrides = new Dictionary<string, FactionPopulationData>();

                foreach (var faction in Find.FactionManager.AllFactionsListForReading)
                {
                    if (faction.IsPlayer) continue;
                    string defName = faction.def.defName;

                    if (World_ExposeData_Patch.factionNamesById.TryGetValue(faction.loadID, out string customName))
                        presetToSaveTo.factionNameOverrides[defName] = customName;
                    else if (World_ExposeData_Patch.individualFactionNames.TryGetValue(faction.def, out string legacyName))
                        presetToSaveTo.factionNameOverrides[defName] = legacyName;

                    if (World_ExposeData_Patch.factionDescriptionsById.TryGetValue(faction.loadID, out string customDesc))
                        presetToSaveTo.factionDescriptionOverrides[defName] = customDesc;
                    else if (World_ExposeData_Patch.individualFactionDescriptions.TryGetValue(faction.def, out string defDesc))
                        presetToSaveTo.factionDescriptionOverrides[defName] = defDesc;

                    if (World_ExposeData_Patch.individualFactionIcons.TryGetValue(faction.def, out string iconPath))
                        presetToSaveTo.factionIconOverrides[defName] = iconPath;

                    if (World_ExposeData_Patch.individualFactionIdeoIcons.TryGetValue(faction.def, out IdeoIconDef ideoIcon))
                        presetToSaveTo.factionIdeoIconOverrides[defName] = ideoIcon.defName;

                    if (faction.color.HasValue && faction.color.Value != faction.def.DefaultColor)
                        presetToSaveTo.factionColorOverrides[defName] = faction.color.Value;

                    var popData = faction.GetPopulationData();
                    if (popData != null)
                    {
                        var copiedPopData = new FactionPopulationData {
                            pawnSingular = popData.pawnSingular,
                            pawnsPlural = popData.pawnsPlural,
                            leaderTitle = popData.leaderTitle,
                            techLevel = popData.techLevel,
                            permanentEnemy = popData.permanentEnemy,
                            disableMemeRequirements = popData.disableMemeRequirements,
                            forceXenotypeOverride = popData.forceXenotypeOverride,
                            xenotypeChances = popData.xenotypeChances?.Select(x => new ExposableXenotypeChance(x.xenotype, x.chance)).ToList()
                        };
                        presetToSaveTo.factionPopulationOverrides[defName] = copiedPopData;
                    }
                }
            }
            else
            {
                presetToSaveTo.factionNameOverrides?.Clear();
                presetToSaveTo.factionDescriptionOverrides?.Clear();
                presetToSaveTo.factionIconOverrides?.Clear();
                presetToSaveTo.factionIdeoIconOverrides?.Clear();
                presetToSaveTo.factionColorOverrides?.Clear();
                presetToSaveTo.factionPopulationOverrides?.Clear();
            }

            if (presetToSaveTo.saveIdeologies)
            {
                presetToSaveTo.savedIdeoFactionMapping = new Dictionary<string, IdeoFactionMapping>();
                try
                {
                    string presetDir = presetToSaveTo.PresetFolder;
                    var ideosDir = Path.Combine(presetDir, "CustomIdeos");

                    if (Directory.Exists(ideosDir))
                    {
                        var di = new DirectoryInfo(ideosDir);
                        foreach (var file in di.GetFiles("*.rid")) { file.Delete(); }
                    }
                    else { Directory.CreateDirectory(ideosDir); }

                    var allFactions = Find.FactionManager.AllFactionsListForReading;
                    foreach (var ideo in Find.IdeoManager.IdeosListForReading)
                    {
                        string safeName = GenText.SanitizeFilename(ideo.name + "_" + ideo.id);
                        string filePath = Path.Combine(ideosDir, safeName + GenFilePaths.IdeoExtension);
                        GameDataSaveLoader.SaveIdeo(ideo, filePath);
                        var associatedFactionDefNames = allFactions
                            .Where(f => f.ideos?.PrimaryIdeo == ideo)
                            .Select(f => f.def.defName)
                            .Distinct()
                            .ToList();

                        if (associatedFactionDefNames.Any())
                        {
                            var mapping = new IdeoFactionMapping();
                            mapping.factionDefNames = associatedFactionDefNames;
                            presetToSaveTo.savedIdeoFactionMapping[safeName] = mapping;
                        }
                    }
                }
                catch (System.Exception ex)
                {
                    Log.Error($"Worldbuilder: Error saving ideos/mapping for preset '{presetToSaveTo.Label}': {ex}");
                }
            }

            if (presetToSaveTo.saveStorykeeperEntries)
            {
                presetToSaveTo.presetStories = World_ExposeData_Patch.worldStories.ListFullCopy();
            }
            else { presetToSaveTo.presetStories?.Clear(); }

            if (presetToSaveTo.saveTerrain)
            {
                presetToSaveTo.worldInfo = Find.World.info;
                presetToSaveTo.biomes = Find.WorldGrid.Tiles
                    .Select(b => b.biome?.defName)
                    .Distinct()
                    .ToList();
                if (ModsConfig.OdysseyActive)
                {
                    presetToSaveTo.landmarks = Find.World.landmarks.landmarks
                        .Select(l => l.Value.def.defName)
                        .Distinct()
                        .ToList();
                }
                var surface = Find.WorldGrid.Surface;
                surface.TilesToRawData();
                presetToSaveTo.TerrainData.tileBiome = surface.tileBiome;
                presetToSaveTo.TerrainData.biomeBorders = GeologicalLandformsFeatures.CaptureBiomeBorders(Find.World);
                presetToSaveTo.TerrainData.tileElevation = surface.tileElevation;
                presetToSaveTo.TerrainData.tileHilliness = surface.tileHilliness;
                presetToSaveTo.TerrainData.tileTemperature = surface.tileTemperature;
                presetToSaveTo.TerrainData.tileRainfall = surface.tileRainfall;
                presetToSaveTo.TerrainData.tileSwampiness = surface.tileSwampiness;
                presetToSaveTo.TerrainData.tilePollution = surface.tilePollution;
                presetToSaveTo.TerrainData.tileFeature = surface.tileFeature;
                presetToSaveTo.TerrainData.tileRoadOrigins = surface.tileRoadOrigins;
                presetToSaveTo.TerrainData.tileRoadAdjacency = surface.tileRoadAdjacency;
                presetToSaveTo.TerrainData.tileRoadDef = surface.tileRoadDef;
                presetToSaveTo.TerrainData.tileRiverOrigins = surface.tileRiverOrigins;
                presetToSaveTo.TerrainData.tileRiverAdjacency = surface.tileRiverAdjacency;
                presetToSaveTo.TerrainData.tileRiverDef = surface.tileRiverDef;
                presetToSaveTo.TerrainData.tileRiverDistances = surface.tileRiverDistances;
                presetToSaveTo.TerrainData.tileMutatorTiles = surface.tileMutatorTiles;
                presetToSaveTo.TerrainData.tileMutatorDefs = surface.tileMutatorDefs;
                var mutatorHashes = new HashSet<ushort>();
                var mutatorData = surface.tileMutatorDefs;
                DataSerializeUtility.LoadUshort(mutatorData, (mutatorData?.Length ?? 0) / sizeof(ushort),
                    (_, hash) => mutatorHashes.Add(hash));
                presetToSaveTo.features = mutatorHashes
                    .Select(DefDatabase<TileMutatorDef>.GetByShortHash)
                    .Where(def => def != null)
                    .Select(def => def.defName)
                    .ToList();
                presetToSaveTo.TerrainData.rockTypeOverrides =
                    RockOverrideService.Get()?.CreateRecords() ??
                    new List<TileRockOverrideRecord>();
                presetToSaveTo.TerrainData.tileSpecies = WorldComponent_TileSpecies.For(Find.World)?.CreateRecords(surface);
                if (ModsConfig.OdysseyActive)
                {
                    presetToSaveTo.TerrainData.landmarks = Find.World.landmarks.landmarks
                        .ToDictionary(l => l.Key, l => l.Value);
                }
                presetToSaveTo.TerrainData.features = new List<WorldFeature>();
                foreach (var feature in Find.WorldFeatures.features)
                {
                    var clonedFeature = feature.Clone();
                    clonedFeature.layer = null;
                    presetToSaveTo.TerrainData.features.Add(clonedFeature);
                }
                WorldPresetManager.SaveTerrainData(presetToSaveTo, presetToSaveTo.TerrainData);
            }
            else
            {
                presetToSaveTo.features?.Clear();
                WorldPresetManager.DeleteTerrainData(presetToSaveTo);
            }
            if (presetToSaveTo.saveBases)
            {
                presetToSaveTo.savedSettlementsData = Utils.GetSurfaceWorldObjects<Settlement>()
                    .Select(s =>
                    {
                        var saveData = new SettlementSaveData
                        {
                            tileID = s.Tile,
                            faction = s.Faction?.def,
                            name = s.Name,
                            data = s.GetCustomizationData()?.Copy()
                        };
                        return saveData;
                    }).ToList();
            }
            else { presetToSaveTo.savedSettlementsData?.Clear(); }

            if (presetToSaveTo.saveMapMarkers)
            {
                presetToSaveTo.savedMapMarkersData = Utils.GetSurfaceWorldObjects<WorldObject_MapMarker>().Select(m =>
                {
                    var saveData = new MapMarkerSaveData
                    {
                        tileID = m.Tile,
                        markerData = MarkerDataManager.GetData(m)?.Copy()
                    };
                    return saveData;
                }).ToList();
            }
            else { presetToSaveTo.savedMapMarkersData?.Clear(); }

            if (presetToSaveTo.saveWorldFeatures)
            {
                presetToSaveTo.savedWorldFeaturesData = Find.World.features.features
                    .Where(f => f.def == DefsOf.WB_MapLabelFeature)
                    .Select(f => new MapTextSaveData { tileID = GetTileIdForFeature(f), labelText = f.name, maxDrawSizeInTiles = f.maxDrawSizeInTiles })
                    .ToList();
            }
            else { presetToSaveTo.savedWorldFeaturesData?.Clear(); }

            presetToSaveTo.myLittlePlanetSubcount = Find.WorldGrid.Surface.subdivisions;
            if (presetToSaveTo.saveWorldTechLevel)
            {
                if (ModCompatibilityHelper.TryGetWTL(out TechLevel wtlValue))
                {
                    presetToSaveTo.worldTechLevel = wtlValue;
                }
                else
                {
                    presetToSaveTo.worldTechLevel = TechLevel.Undefined;
                }
            }
            World_ExposeData_Patch.WorldPresetName = presetToSaveTo.name;
            presetToSaveTo.customizationDefaults = WorldPresetManager.CurrentlyLoadedPreset?.customizationDefaults?.ToDictionary(x => x.Key, x => x.Value.Copy()) ?? new Dictionary<string, CustomizationData>();
            ApplyCustomizationsToExistingThings();
        }

        public static void ApplyCustomizationsToExistingThings()
        {
            ThingDef targetDef = null;
            try
            {
                targetDef = Find.Selector.SingleSelectedThing?.def;
            }
            catch
            {
            }
            if (targetDef is null)
            {
                return;
            }
            LongEventHandler.ExecuteWhenFinished(delegate
            {
                LongEventHandler.toExecuteWhenFinished.Add(delegate
                {
                    foreach (var map in Find.Maps)
                    {
                        if (targetDef != null)
                        {
                            var thingsToUpdate = map.listerThings.ThingsOfDef(targetDef);
                            foreach (Thing thing in thingsToUpdate)
                            {
                                CustomizationData customizationData = thing.GetCustomizationData();
                                if (customizationData != null)
                                {
                                    customizationData.SetGraphic(thing);
                                }
                            }
                        }
                    }
                });
            });
        }

        private static int GetTileIdForFeature(WorldFeature feature)
        {
            if (feature == null) return -1;
            for (int i = 0; i < Find.WorldGrid.TilesCount; i++)
            {
                if (Find.WorldGrid[i].feature == feature) return i;
            }
            return -1;
        }
    }
}
