using HarmonyLib;
using RimWorld.Planet;
using Verse;
using Verse.Noise;

namespace Worldbuilder;

[HarmonyPatch(typeof(WorldGenStep_Terrain), nameof(WorldGenStep_Terrain.SetupElevationNoise))]
public static class WorldGenStep_Terrain_SetupElevationNoise_Patch
{
    public static void Prefix()
    {
        if (World_ExposeData_Patch.worldGenerationData is null)
        {
            World_ExposeData_Patch.worldGenerationData = new WorldGenerationData();
            World_ExposeData_Patch.worldGenerationData.Init();
        }
    }

    public static void Postfix(ModuleBase ___noiseElevation)
    {
        var seaLevel = World_ExposeData_Patch.worldGenerationData.seaLevel;
        if (seaLevel == 1f)
        {
            return;
        }

        if (___noiseElevation is not ScaleBias elevation)
        {
            Log.Error("Worldbuilder: Cannot adjust sea level because elevation noise is not ScaleBias.");
            return;
        }

        var min = elevation.Bias;
        var max = min + elevation.Scale;
        if (min >= 0d || max <= 0d)
        {
            return;
        }

        var adjustedMin = min * seaLevel;
        elevation.Scale = max - adjustedMin;
        elevation.Bias = adjustedMin;
    }
}
