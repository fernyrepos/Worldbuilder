using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using GeologicalLandforms;
using GeologicalLandforms.GraphEditor;
using HarmonyLib;
using MapPreview;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.Noise;

namespace Worldbuilder;

internal static class GeologicalLandformsFeatures
{
    private static bool Active;
    private static Type biomeGridType;
    private static FieldInfo walkableEdgeCellsCache;
    private static FieldInfo unroofedCellsCache;

    internal static bool CanRefreshMapCells => Active && (walkableEdgeCellsCache != null || unroofedCellsCache != null);

    internal static void PatchTerrain(Harmony harmony)
    {
        var assembly = FindAssembly();
        Active = assembly != null;
        if (!Active)
            return;

        biomeGridType = assembly.GetType("GeologicalLandforms.BiomeGrid");
        walkableEdgeCellsCache = FindMapCache("WalkableEdgeCellsCache", typeof(ushort[]));
        unroofedCellsCache = FindMapCache("UnroofedCellsCache", typeof(IntVec3[]));

        var terrain = assembly.GetType("GeologicalLandforms.Patches.Patch_RimWorld_WorldGenStep_Terrain");
        const BindingFlags methods = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;
        var caveSystems = terrain?.GetMethod("CalcCaveSystems", methods,
            null, [typeof(ModuleBase), typeof(ModuleBase)], null);
        if (caveSystems == null || caveSystems.ReturnType != typeof(void) || caveSystems.GetParameters()[0].Name != "hillinessModule")
        {
            Log.Warning("Worldbuilder: Geological Landforms cave generation could not be found. Cave systems will use their original mountain density.");
        }
        else
        {
            harmony.Patch(caveSystems, prefix: new HarmonyMethod(typeof(GeologicalLandformsFeatures), nameof(AdjustCaveMountains)));
        }

        var border = terrain?.GetMethod("CheckIsTransition", methods, null,
            [typeof(WorldGenStep_Terrain), typeof(int), typeof(int), typeof(BiomeDef), typeof(BiomeDef)], null);
        if (border?.ReturnType != typeof(bool))
        {
            Log.Warning("Worldbuilder: Geological Landforms' one-way border calculation could not be found. Generated borders will use the original biome scores.");
            return;
        }

        harmony.CreateProcessor(border).AddInnerPostfix(AccessTools.Method(typeof(GeologicalLandformsFeatures),
            nameof(AdjustBorderScore))).Patch();
    }

    [HarmonyInfix(typeof(BiomeWorker), nameof(BiomeWorker.GetScore), typeof(BiomeDef), typeof(Tile), typeof(PlanetTile))]
    private static void AdjustBorderScore(BiomeDef biome, ref float __result) =>
        __result = WorldGenStep_Terrain_BiomeFrom_Patch.GetScoreAdjusted(biome, __result);

    private static Assembly FindAssembly()
    {
        if (!LoadedModManager.RunningModsListForReading.Exists(mod =>
                string.Equals(mod.PackageIdPlayerFacing, "m00nl1ght.GeologicalLandforms", StringComparison.OrdinalIgnoreCase)))
            return null;

        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (assembly.GetName().Name == "GeologicalLandforms")
                return assembly;
        }

        Log.Warning("Worldbuilder: Geological Landforms is active but its feature API is unavailable.");
        return null;
    }

    private static void AdjustCaveMountains(ref ModuleBase hillinessModule)
    {
        float density = WorldGenStep_Terrain_GenerateTileFor_Patch.Density;
        if (density == 1f)
            return;

        hillinessModule = density <= 0f
            ? new Const(WorldGenStep_Terrain_GenerateTileFor_Patch.Scale(0f, density))
            : new MountainNoise(hillinessModule, density);
    }

    private sealed class MountainNoise(ModuleBase source, float density) : ModuleBase(0)
    {
        public override double GetValue(double x, double y, double z) =>
            WorldGenStep_Terrain_GenerateTileFor_Patch.Scale((float)source.GetValue(x, y, z), density);
    }

    internal static bool CanEdit(Tile tile) => Active && tile.tile.tileId >= 0 && tile.Layer.IsRootSurface;

    internal static bool IsOrdinaryFeature(TileMutatorDef def) =>
        def != null && (!Active || Api.IsOrdinaryFeature(def));

    internal static bool HasPresetFeature(string defName) =>
        Active && !string.IsNullOrEmpty(defName) && Api.HasPresetFeature(defName);

    internal static void AddPickerLandforms(List<TileMutatorDef> features)
    {
        if (Active)
            Api.AddPickerLandforms(features);
    }

    internal static void CopyLandforms(Tile tile, List<TileMutatorDef> features)
    {
        if (CanEdit(tile))
            Api.CopyLandforms(tile.tile.tileId, features);
    }

    internal static List<string> GetSelectedLandforms(List<TileMutatorDef> selected) =>
        Active ? Api.GetSelectedLandforms(selected) : null;

    internal static bool ReplaceLandforms(Tile tile, List<string> selectedIds, bool refreshTerrain = false) =>
        CanEdit(tile) && Api.ReplaceLandforms(tile.tile.tileId, selectedIds, refreshTerrain);

    internal static void InvalidateTile(Tile tile)
    {
        if (CanEdit(tile))
            Api.InvalidateTile(tile.tile.tileId);
    }

    internal static void RefreshTerrain(HashSet<int> tileIds, bool worldChanged, HashSet<int> changedBiomeTiles)
    {
        if (Active)
            Api.RefreshTerrain(tileIds, worldChanged, changedBiomeTiles);
    }

    private static FieldInfo FindMapCache(string name, Type expectedType)
    {
        var field = biomeGridType?.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (field?.FieldType == expectedType && !field.IsInitOnly)
            return field;

        Log.Warning($"Worldbuilder: Geological Landforms' {name} field is unavailable or incompatible. The local brush cannot refresh it.");
        return null;
    }

    internal static void RefreshMapCells(Map map, bool walkableEdges, bool unroofedCells)
    {
        if (!CanRefreshMapCells || (!walkableEdges && !unroofedCells))
            return;

        var grid = map.GetComponent(biomeGridType);
        if (grid == null)
            return;

        if (walkableEdges)
            walkableEdgeCellsCache?.SetValue(grid, null);
        if (unroofedCells)
            unroofedCellsCache?.SetValue(grid, null);
    }

    internal static byte[] CaptureBiomeBorders(World world) => Active ? Api.CaptureBiomeBorders(world) : null;

    internal static HashSet<int> FindPresetBiomeChanges(World world, WorldPresetTerrainData terrain) =>
        Active ? Api.FindPresetBiomeChanges(world, terrain) : null;

    internal static void RestoreBiomeBorders(World world, byte[] savedBorders, HashSet<int> changedBiomes)
    {
        if (Active)
            Api.RestoreBiomeBorders(world, savedBorders, changedBiomes);
    }

    // Keep optional assembly references behind the active-mod check.
    private static class Api
    {
        private const int BordersPerTile = 6;
        private static readonly FieldInfo TransitionFlags =
            typeof(LandformData).GetField("_biomeTransitions", BindingFlags.NonPublic | BindingFlags.Instance);

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool IsOrdinaryFeature(TileMutatorDef def) =>
            def.Worker is not TileMutatorWorker_Landform && !TileMutatorsCustomization.IsTileMutatorDisabled(def);

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool HasPresetFeature(string defName)
        {
            foreach (var landform in LandformManager.LandformsById.Values)
            {
                if (string.Equals(landform.TileMutatorDef?.defName, defName, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        private static string EditableId(TileMutatorDef def)
        {
            if (def?.Worker is not TileMutatorWorker_Landform worker)
                return null;

            var current = LandformManager.FindById(worker.Landform?.Id);
            return current != null && !current.IsInternal && GeologicalLandformsAPI.LandformEnabled.Apply(current)
                ? current.Id
                : null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void AddPickerLandforms(List<TileMutatorDef> features)
        {
            foreach (var landform in LandformManager.LandformsById.Values)
            {
                if (EditableId(landform.TileMutatorDef) != null)
                    features.Add(landform.TileMutatorDef);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void CopyLandforms(int tileId, List<TileMutatorDef> features)
        {
            var landforms = WorldTileInfo.Get(tileId).Landforms;
            if (landforms == null)
                return;

            foreach (var landform in landforms)
            {
                var def = landform.TileMutatorDef;
                if (EditableId(def) != null)
                    features.Add(def);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static List<string> GetSelectedLandforms(List<TileMutatorDef> selected)
        {
            List<string> ids = null;
            foreach (var def in selected)
            {
                var id = EditableId(def);
                if (id == null)
                    continue;

                ids ??= new List<string>();
                if (!ids.Contains(id))
                    ids.Add(id);
            }
            return ids;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool ReplaceLandforms(int tileId, List<string> selectedIds, bool refreshTerrain)
        {
            if (refreshTerrain)
                TileMutatorsCustomization.TileHasChanged(tileId);
            var info = WorldTileInfo.Get(tileId, !refreshTerrain);
            bool matches = true;
            if (info.Landforms != null)
            {
                foreach (var landform in info.Landforms)
                {
                    var id = EditableId(landform.TileMutatorDef);
                    if (id != null && (selectedIds == null || !selectedIds.Contains(id)))
                    {
                        matches = false;
                        break;
                    }
                }
            }
            if (matches && selectedIds != null)
            {
                foreach (var id in selectedIds)
                {
                    if (!info.HasLandform(LandformManager.FindById(id)))
                    {
                        matches = false;
                        break;
                    }
                }
            }

            if (matches)
                return false;

            var component = Find.World.LandformData();
            if (component == null)
            {
                Log.ErrorOnce("Worldbuilder: Geological Landforms has no landform data for this world.", 142013107);
                return false;
            }

            if (!component.TryGet(tileId, out var data))
                data = new LandformData.TileData(info);

            data.Landforms ??= new List<string>();
            bool changed = false;
            for (int i = data.Landforms.Count - 1; i >= 0; i--)
            {
                var id = data.Landforms[i];
                if (EditableId(LandformManager.FindById(id)?.TileMutatorDef) != null
                    && (selectedIds == null || !selectedIds.Contains(id)))
                {
                    data.Landforms.RemoveAt(i);
                    changed = true;
                }
            }
            if (selectedIds != null)
            {
                foreach (var id in selectedIds)
                {
                    if (!data.Landforms.Contains(id))
                    {
                        data.Landforms.Add(id);
                        changed = true;
                    }
                }
            }

            if (!changed)
                return false;

            component.CommitDirectly(tileId, data);
            WorldTileInfo.InvalidateCache(tileId);
            return true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void InvalidateTile(int tileId) => TileMutatorsCustomization.TileHasChanged(tileId);

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void RefreshTerrain(HashSet<int> tileIds, bool worldChanged, HashSet<int> changedBiomeTiles)
        {
            if (changedBiomeTiles.Count != 0)
                UpdateBiomeBorders(Find.World, changedBiomeTiles);

            if (worldChanged)
                MapPreviewAPI.NotifyWorldChanged();
            else
                foreach (int tileId in tileIds)
                    WorldTileInfo.InvalidateCache(tileId);

            var surface = Find.WorldGrid.Surface;
            surface.SetDirty<WorldLayer_Landforms>();
            if (changedBiomeTiles.Count != 0)
                surface.SetDirty<WorldLayer_BiomeTransitions>();
        }

        private static bool[] GetBiomeBorders(World world)
        {
            var data = world.LandformData();
            if (data == null || !data.HasBiomeTransitions())
                return null;

            if (TransitionFlags?.FieldType != typeof(bool[]) || TransitionFlags.GetValue(data) is not bool[] flags
                || flags.Length != world.grid.TilesCount * BordersPerTile)
            {
                Log.ErrorOnce("Worldbuilder: Could not read Geological Landforms' saved biome borders. The border data layout is unsupported.", 142013108);
                return null;
            }
            return flags;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static byte[] CaptureBiomeBorders(World world)
        {
            var flags = GetBiomeBorders(world);
            if (flags == null)
                return null;

            var packed = new byte[(flags.Length + 7) / 8];
            new BitArray(flags).CopyTo(packed, 0);
            return packed;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static HashSet<int> FindPresetBiomeChanges(World world, WorldPresetTerrainData terrain)
        {
            var surface = world.grid.Surface;
            if (terrain.biomeBorders != null)
            {
                if (terrain.biomeBorders.Length == (surface.TilesCount * BordersPerTile + 7) / 8)
                    return null;
                Log.Warning("Worldbuilder: The terrain preset's biome border data does not match the world grid. Changed borders will be recalculated.");
            }
            if (world.LandformData()?.HasBiomeTransitions() != true)
                return null;

            var changed = new HashSet<int>();
            DataSerializeUtility.LoadUshort(terrain.tileBiome, surface.TilesCount, (tileId, biomeHash) =>
            {
                var restored = DefDatabase<BiomeDef>.GetByShortHash(biomeHash) ?? surface.def.DefaultBiome;
                if (surface[tileId].PrimaryBiome != restored)
                    changed.Add(tileId);
            });
            return changed;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void RestoreBiomeBorders(World world, byte[] packed, HashSet<int> changed)
        {
            int count = world.grid.TilesCount * BordersPerTile;
            if (packed != null && packed.Length == (count + 7) / 8 && world.LandformData() is { } data)
            {
                var flags = new bool[count];
                new BitArray(packed) { Length = count }.CopyTo(flags, 0);
                data.SetBiomeTransitions(flags);
            }
            else if (changed is { Count: > 0 })
                UpdateBiomeBorders(world, changed);
            else
                return;

            MapPreviewAPI.NotifyWorldChanged();
            world.grid.Surface.SetDirty<WorldLayer_BiomeTransitions>();
        }

        private static void UpdateBiomeBorders(World world, HashSet<int> changedTiles)
        {
            var flags = GetBiomeBorders(world);
            if (flags == null)
                return;

            var surface = world.grid.Surface;
            foreach (int tileId in changedTiles)
            {
                var tile = surface[tileId];
                int neighborCount = surface.GetTileNeighborCount(tileId);
                for (int slot = 0; slot < neighborCount; slot++)
                {
                    int neighborId = surface.GetTileNeighbor(tileId, slot).tileId;
                    if (neighborId < tileId && changedTiles.Contains(neighborId))
                        continue;

                    int reverseSlot = surface.GetNeighborId(neighborId, tileId);
                    if ((uint)reverseSlot >= BordersPerTile)
                    {
                        Log.ErrorOnce("Worldbuilder: Could not find the opposite side of a Geological Landforms biome border.", 142013109);
                        continue;
                    }

                    var neighbor = surface[neighborId];
                    bool differentBiomes = tile.PrimaryBiome != null && neighbor.PrimaryBiome != null
                        && tile.PrimaryBiome != neighbor.PrimaryBiome;
                    bool receivesNeighbor = differentBiomes && (tileId < neighborId
                        ? HigherTileBiomeWins(tile, neighbor)
                        : !HigherTileBiomeWins(neighbor, tile));
                    flags[tileId * BordersPerTile + slot] = receivesNeighbor;
                    flags[neighborId * BordersPerTile + reverseSlot] = differentBiomes && !receivesNeighbor;
                }
            }
        }

        private static bool HigherTileBiomeWins(Tile lower, Tile higher)
        {
            Rand.PushState(Gen.HashCombineInt(lower.tile.tileId, higher.tile.tileId));
            try
            {
                bool higherWinsTie = Rand.Bool;
                var scoringTile = higherWinsTie ? higher : lower;
                // Generation noise is unavailable after loading. Sample the two saved tiles at their shared edge.
                var midpoint = new SurfaceTile(scoringTile.tile)
                {
                    elevation = (lower.elevation + higher.elevation) * 0.5f,
                    temperature = (lower.temperature + higher.temperature) * 0.5f,
                    rainfall = (lower.rainfall + higher.rainfall) * 0.5f,
                    swampiness = (lower.swampiness + higher.swampiness) * 0.5f,
                    pollution = (lower.pollution + higher.pollution) * 0.5f,
                    hilliness = scoringTile.hilliness,
                    PrimaryBiome = scoringTile.PrimaryBiome
                };
                float higherScore = BorderScore(higher.PrimaryBiome, midpoint);
                float lowerScore = BorderScore(lower.PrimaryBiome, midpoint);
                if (higherScore > lowerScore)
                    return true;
                if (lowerScore > higherScore)
                    return false;
                return higherWinsTie;
            }
            finally
            {
                Rand.PopState();
            }
        }

        private static float BorderScore(BiomeDef biome, Tile midpoint)
        {
            float score = biome.Worker.GetScore(biome, midpoint, midpoint.tile);
            return WorldGenStep_Terrain_BiomeFrom_Patch.GetScoreAdjusted(biome, score);
        }
    }
}
