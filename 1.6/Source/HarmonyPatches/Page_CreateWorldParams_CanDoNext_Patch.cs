using System;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Worldbuilder;

[HarmonyPatch(typeof(Page_CreateWorldParams), nameof(Page_CreateWorldParams.CanDoNext))]
public static class Page_CreateWorldParams_CanDoNext_Patch
{
    public static void Prefix()
    {
        if (!WorldbuilderMod.settings.enablePlanetGenOverhaul) return;

        var previewThread = Page_CreateWorldParams_DoWindowContents_Patch.thread;
        if (previewThread != null && previewThread.IsAlive)
        {
            // Thread.Abort throws PlatformNotSupportedException on .NET Core (RimWorld 1.7).
            // The preview stops at its next cancellation check. Waiting for it keeps its
            // cleanup of Current.CreatingWorld and Rand state out of the real generation.
            Page_CreateWorldParams_DoWindowContents_Patch.shouldCancelGeneration = true;
            if (previewThread.Join(TimeSpan.FromSeconds(30)))
            {
                Page_CreateWorldParams_DoWindowContents_Patch.shouldCancelGeneration = false;
            }
            else
            {
                Log.Warning("[Worldbuilder] World preview generation did not stop within 30 seconds.");
            }
        }

        Page_CreateWorldParams_DoWindowContents_Patch.thread = null;
        Page_CreateWorldParams_DoWindowContents_Patch.threadedWorld = null;
        Page_CreateWorldParams_DoWindowContents_Patch.generatingWorld = false;
    }
}
