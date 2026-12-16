using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Worldbuilder
{
    [HarmonyPatch]
    internal static class TilePlantSpecies
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(TileMutatorWorker_WildPlants), nameof(TileMutatorWorker_WildPlants.GetPlantKind));
            yield return AccessTools.DeclaredMethod(typeof(TileMutatorWorker_PlantGrove), nameof(TileMutatorWorker_PlantGrove.GetPlantKind));
        }

        private static bool Prefix(TileMutatorWorker __instance, PlanetTile tile, ref ThingDef __result)
        {
            if (TileFeatureSpecies.GetOverride(__instance.def, tile) is not ThingDef plant)
                return true;
            __result = plant;
            return false;
        }
    }

    [HarmonyPatch(typeof(TileMutatorWorker_AnimalHabitat), nameof(TileMutatorWorker_AnimalHabitat.GetAnimalKind))]
    internal static class TileAnimalSpecies
    {
        private static bool Prefix(TileMutatorWorker_AnimalHabitat __instance, PlanetTile tile, ref PawnKindDef __result)
        {
            if (TileFeatureSpecies.GetOverride(__instance.def, tile) is not PawnKindDef animal)
                return true;
            __result = animal;
            return false;
        }
    }
}
