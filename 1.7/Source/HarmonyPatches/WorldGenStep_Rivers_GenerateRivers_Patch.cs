using HarmonyLib;
using RimWorld;
using RimWorld.Planet;

namespace Worldbuilder;

public static class WorldGenStep_Rivers_GenerateRivers_Patch
{
    private static float RiverDensity => World_ExposeData_Patch.worldGenerationData?.riverDensity ?? 1f;

    [HarmonyPatch(typeof(WorldGenStep_Rivers), nameof(WorldGenStep_Rivers.CreateRivers))]
    private static class RiverStart
    {
        [HarmonyPostfix, HarmonyInfix(typeof(RiverDef), nameof(RiverDef.spawnChance), InnerTargetKind.FieldRead)]
        private static void ScaleChance(ref float __result)
        {
            __result *= RiverDensity;
        }
    }

    [HarmonyPatch(typeof(WorldGenStep_Rivers), nameof(WorldGenStep_Rivers.ExtendRiver))]
    private static class RiverBranch
    {
        [HarmonyPostfix, HarmonyInfix(typeof(RiverDef.Branch), nameof(RiverDef.Branch.chance), InnerTargetKind.FieldRead)]
        private static void ScaleChance(ref float __result)
        {
            __result *= RiverDensity;
        }
    }
}
