using UnityEngine;
using HarmonyLib;
using Verse;

namespace Worldbuilder
{
    [HotSwappable]
    [HarmonyPatch(typeof(Printer_Plane), nameof(Printer_Plane.PrintPlane))]
    public static class Printer_Plane_PrintPlane_Patch
    {
        public static void Prefix(ref Vector3 center, ref Vector2 size, ref bool flipUv, ref Vector2[] uvs)
        {
            var customData = Graphic_Customized.currentPrintingData;
            if (customData == null) return;

            center += new Vector3(customData.drawOffset.x, 0, customData.drawOffset.y);

            if (customData.drawScale != 1f)
            {
                size *= customData.drawScale;
            }

            if (customData.mirrorHorizontally)
            {
                if (uvs == null)
                {
                    flipUv = !flipUv;
                }
                else if (uvs.Length == 4)
                {
                    uvs = new Vector2[] { uvs[3], uvs[2], uvs[1], uvs[0] };
                }
            }

            if (customData.altitudeLayer.HasValue)
            {
                center.y = Altitudes.AltitudeFor(customData.altitudeLayer.Value);
            }
        }
    }
}
