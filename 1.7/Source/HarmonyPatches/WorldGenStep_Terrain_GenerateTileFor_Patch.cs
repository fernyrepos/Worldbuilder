using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld.Planet;
using UnityEngine;
using Verse.Noise;

namespace Worldbuilder;

[HarmonyPatch(typeof(WorldGenStep_Terrain), nameof(WorldGenStep_Terrain.GenerateTileFor))]
public static class WorldGenStep_Terrain_GenerateTileFor_Patch
{
    internal static float Density => WorldGenerationData.Current?.mountainDensity ?? 1f;

    internal static float Scale(float sample, float density)
    {
        if (density == 1f)
            return sample;

        return density > 0f ? sample / density : 1f;
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var methodToHook = AccessTools.Method(typeof(ModuleBase), nameof(ModuleBase.GetValue), [typeof(Vector3)]);
        var noiseMountainLinesField =
            AccessTools.Field(typeof(WorldGenStep_Terrain), nameof(WorldGenStep_Terrain.noiseMountainLines));
        var codes = instructions.ToList();
        for (var i = 0; i < codes.Count; i++)
        {
            var code = codes[i];
            yield return code;
            if (i <= 2 || !code.Calls(methodToHook) || !codes[i - 2].LoadsField(noiseMountainLinesField))
            {
                continue;
            }

            yield return new CodeInstruction(OpCodes.Call,
                AccessTools.PropertyGetter(typeof(WorldGenStep_Terrain_GenerateTileFor_Patch), nameof(Density)));
            yield return new CodeInstruction(OpCodes.Call,
                AccessTools.Method(typeof(WorldGenStep_Terrain_GenerateTileFor_Patch), nameof(Scale)));
        }
    }
}
