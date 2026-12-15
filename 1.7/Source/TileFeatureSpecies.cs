using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Worldbuilder
{
    internal static class TileFeatureSpecies
    {
        internal static bool IsPlantFeature(TileMutatorDef feature) =>
            feature?.workerClass == typeof(TileMutatorWorker_WildPlants) ||
            feature?.workerClass == typeof(TileMutatorWorker_PlantGrove);

        internal static bool Supports(TileMutatorDef feature) =>
            ModsConfig.OdysseyActive && (feature?.workerClass == typeof(TileMutatorWorker_AnimalHabitat) ||
            (IsPlantFeature(feature) && feature.plantKinds?.Count > 1));

        internal static bool NeedsTile(TileMutatorDef feature) =>
            feature?.workerClass == typeof(TileMutatorWorker_AnimalHabitat) ||
            feature?.workerClass == typeof(TileMutatorWorker_PlantGrove);

        private static bool AllowsBiome(TileMutatorDef feature, BiomeDef biome) =>
            biome != null && (feature.biomeWhitelistSet == null || feature.biomeWhitelistSet.Contains(biome)) &&
            feature.biomeBlacklistSet?.Contains(biome) != true &&
            feature.plantDensityRange.Includes(biome.plantDensity) && feature.animalDensityRange.Includes(biome.animalDensity);

        private static bool HabitatAnimal(PawnKindDef kind, BiomeDef biome, bool coastal, Tile tile = null) =>
            biome.CommonalityOfAnimal(kind) > 0.1f ||
            (biome.CommonalityOfCoastalAnimal(kind) > 0.1f && (coastal || tile?.IsCoastal == true));

        internal static IEnumerable<Def> Choices(TileMutatorDef feature, BiomeDef biome, bool coastal)
        {
            if (!Supports(feature) || (biome == null ? NeedsTile(feature) : !AllowsBiome(feature, biome)))
                yield break;

            if (feature.workerClass == typeof(TileMutatorWorker_AnimalHabitat))
            {
                foreach (var kind in biome.AllWildAnimals)
                    if (HabitatAnimal(kind, biome, coastal))
                        yield return kind;
            }
            else
            {
                bool grove = feature.workerClass == typeof(TileMutatorWorker_PlantGrove);
                foreach (var plant in feature.plantKinds)
                    if (plant?.plant != null && (!grove || biome.CommonalityOfPlant(plant) > 0f))
                        yield return plant;
            }
        }

        internal static bool Eligible(TileMutatorDef feature, Def species, Tile tile)
        {
            var biome = tile?.PrimaryBiome;
            if (!Supports(feature) || !AllowsBiome(feature, biome))
                return false;
            if (feature.workerClass == typeof(TileMutatorWorker_AnimalHabitat))
                return species is PawnKindDef kind && HabitatAnimal(kind, biome, false, tile);
            return species is ThingDef plant && plant.plant != null && feature.plantKinds.Contains(plant) &&
                (feature.workerClass != typeof(TileMutatorWorker_PlantGrove) || biome.CommonalityOfPlant(plant) > 0f);
        }

        internal static Def GetOverride(TileMutatorDef feature, PlanetTile tile)
        {
            var species = WorldComponent_TileSpecies.For(Find.World)?.Get(tile, feature);
            if (species == null)
                return null;
            return Eligible(feature, species, tile.Tile) ? species : null;
        }

        internal static Def Current(TileMutatorDef feature, PlanetTile tile)
        {
            if (!Supports(feature) || !tile.Valid || Find.World?.grid == null || !tile.Layer.InBounds(tile))
                return null;
            var saved = GetOverride(feature, tile);
            if (saved != null)
                return saved;

            var biome = tile.Tile.PrimaryBiome;
            switch (feature.Worker)
            {
                case TileMutatorWorker_WildPlants wild:
                    return wild.GetPlantKind(tile);
                case TileMutatorWorker_PlantGrove grove when biome != null:
                    bool hasPlants = TileMutatorWorker_PlantGrove.cachedPlantKinds.TryGetValue(biome, out var plants)
                        ? plants.Count > 0 : biome.AllWildPlants.Any(feature.plantKinds.Contains);
                    return hasPlants ? grove.GetPlantKind(tile) : null;
                case TileMutatorWorker_AnimalHabitat habitat when biome != null:
                    bool coastal = tile.Tile.IsCoastal;
                    return biome.AllWildAnimals.Any(kind => HabitatAnimal(kind, biome, coastal))
                        ? habitat.GetAnimalKind(tile) : null;
                default:
                    return null;
            }
        }

        internal static void RefreshPlants(Map map)
        {
            var spawner = map?.wildPlantSpawner;
            if (spawner == null)
                return;
            spawner.cachedWildPlants = null;
            spawner.cachedMutatorWildPlants = null;
            spawner.cachedPlantCommonalities = null;
            spawner.cachedPlantsCommonalitiesSum = null;
            spawner.cachedCavePlantsCommonalitiesSum = null;
            spawner.cachedHaveAnyPlantsWhichIgnoreFertility = null;
        }
    }
}
