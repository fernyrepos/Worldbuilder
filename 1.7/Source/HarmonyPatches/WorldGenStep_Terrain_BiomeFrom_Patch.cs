using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;

namespace Worldbuilder;

[HarmonyPatch(typeof(WorldGenStep_Terrain), nameof(WorldGenStep_Terrain.BiomeFrom))]
public static class WorldGenStep_Terrain_BiomeFrom_Patch
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var codes = instructions.ToList();
        var getScore = AccessTools.Method(typeof(BiomeWorker), nameof(BiomeWorker.GetScore));
        for (int i = 3; i + 1 < codes.Count; i++)
        {
            if (!codes[i].Calls(getScore) || !codes[i - 3].IsLdloc() || !codes[i - 2].IsLdarg(1)
                || !codes[i - 1].IsLdarg(2) || !codes[i + 1].IsStloc())
                continue;

            int biome = codes[i - 3].LocalIndex();
            int score = codes[i + 1].LocalIndex();
            codes.InsertRange(i + 2, [
                CodeInstruction.LoadLocal(biome),
                CodeInstruction.LoadLocal(score),
                CodeInstruction.Call(typeof(WorldGenStep_Terrain_BiomeFrom_Patch), nameof(GetScoreAdjusted)),
                CodeInstruction.StoreLocal(score)
            ]);
            return codes;
        }

        Verse.Log.Warning("Worldbuilder: Could not find the native biome score in BiomeFrom. Biome placement will use the existing scoring rules.");
        return codes;
    }

    internal static float GetScoreAdjusted(BiomeDef biome, float score)
    {
        var settings = WorldGenerationData.Current;
        if (settings == null)
            return score;

        int offset = settings.biomeScoreOffsets?.GetValueOrDefault(biome.defName) ?? 0;
        int commonality = settings.biomeCommonalities?.GetValueOrDefault(biome.defName, 10) ?? 10;
        if (commonality == 0)
            return offset == 0 ? -999f : offset;

        score += offset;
        if (commonality == 10)
            return score;

        float multiplier = commonality / 10f;
        return score < 0f ? score / multiplier : score * multiplier;
    }
}
