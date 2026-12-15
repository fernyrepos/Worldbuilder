using HarmonyLib;
using RimWorld;

namespace Worldbuilder;

[HarmonyPatch(typeof(Page_CreateWorldParams), nameof(Page_CreateWorldParams.CanDoNext))]
public static class Page_CreateWorldParams_CanDoNext_Patch
{
    public static void Prefix()
    {
        Page_CreateWorldParams_DoWindowContents_Patch.FinishPreviewBeforeGeneration();
    }
}
