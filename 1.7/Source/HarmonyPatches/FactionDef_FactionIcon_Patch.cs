using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Worldbuilder
{
    [HotSwappable]
    [HarmonyPatch(typeof(FactionDef), nameof(FactionDef.FactionIcon), MethodType.Getter)]
    public static class FactionDef_FactionIcon_Patch
    {
        public static void Postfix(FactionDef __instance, ref Texture2D __result)
        {
            Texture2D icon = null;
            if (World_ExposeData_Patch.individualFactionIcons.TryGetValue(__instance, out string path) && !path.NullOrEmpty())
            {
                icon = ContentFinder<Texture2D>.Get(path, false);
            }
            else if (World_ExposeData_Patch.individualFactionIdeoIcons.TryGetValue(__instance, out IdeoIconDef iconDef) && iconDef != null)
            {
                icon = iconDef.Icon;
            }

            if (icon != null)
            {
                __result = icon;
            }
        }
    }
}
