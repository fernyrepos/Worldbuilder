using System;
using UnityEngine;
using Verse;

namespace Worldbuilder
{
    public class Graphic_Customized : Graphic
    {
        [ThreadStatic]
        public static CustomizationData currentPrintingData;

        public Graphic subGraphic;
        public CustomizationData customData;

        public Graphic_Customized(Graphic subGraphic, CustomizationData data)
        {
            this.subGraphic = subGraphic;
            this.customData = data;
            this.color = subGraphic.color;
            this.drawSize = subGraphic.drawSize;
            this.path = subGraphic.path;
            this.data = subGraphic.data;
        }

        public override Material MatSingle => subGraphic.MatSingle;
        public override Material MatWest => subGraphic.MatWest;
        public override Material MatSouth => subGraphic.MatSouth;
        public override Material MatEast => subGraphic.MatEast;
        public override Material MatNorth => subGraphic.MatNorth;

        public override Material MatAt(Rot4 rot, Thing thing = null) => subGraphic.MatAt(rot, thing);
        public override Material MatSingleFor(Thing thing) => subGraphic.MatSingleFor(thing);

        public override Graphic GetColoredVersion(Shader newShader, Color newColor, Color newColorTwo)
        {
            return new Graphic_Customized(subGraphic.GetColoredVersion(newShader, newColor, newColorTwo), customData);
        }

        public override void DrawWorker(Vector3 loc, Rot4 rot, ThingDef thingDef, Thing thing, float extraRotation)
        {
            if (subGraphic == null) return;

            if (customData.altitudeLayer.HasValue)
            {
                loc.y = Altitudes.AltitudeFor(customData.altitudeLayer.Value);
                if (thing != null) loc.y += thing.thingIDNumber * 0.0001f;
            }

            float totalAngle = extraRotation + customData.rotation;

            var finalOffset = new Vector3(customData.drawOffset.x, 0, customData.drawOffset.y);
            loc += finalOffset;

            float scale = customData.drawScale;
            bool mirror = customData.mirrorHorizontally;
            if (scale == 1f && mirror is false)
            {
                subGraphic.DrawWorker(loc, rot, thingDef, thing, totalAngle);
                return;
            }

            Quaternion quat = subGraphic.QuatFromRot(rot);
            if (totalAngle != 0f)
            {
                quat *= Quaternion.Euler(Vector3.up * totalAngle);
            }
            if (scale == 1f)
            {
                loc += subGraphic.DrawOffset(rot);
                if (subGraphic.data?.addTopAltitudeBias == true)
                {
                    quat *= Quaternion.Euler(Vector3.left * 2f);
                }
            }
            Graphics.DrawMesh(mirror ? MirroredMeshAt(rot) : subGraphic.MeshAt(rot), Matrix4x4.TRS(loc, quat, new Vector3(scale, 1f, scale)),
                subGraphic.MatAt(rot, thing), 0);
            if (subGraphic.ShadowGraphic != null)
            {
                subGraphic.ShadowGraphic.DrawWorker(loc, rot, thingDef, thing, totalAngle);
            }
        }

        private Mesh MirroredMeshAt(Rot4 rot)
        {
            var size = subGraphic.drawSize;
            if (rot.IsHorizontal && subGraphic.ShouldDrawRotated is false)
            {
                size = size.Rotated();
            }
            bool flipped = (rot == Rot4.West && subGraphic.WestFlipped) || (rot == Rot4.East && subGraphic.EastFlipped);
            return MeshPool.GridPlane(size, flipped is false);
        }

        public override void Print(SectionLayer layer, Thing thing, float extraRotation)
        {
            var previous = currentPrintingData;
            currentPrintingData = customData;
            try
            {
                subGraphic.Print(layer, thing, extraRotation + customData.rotation);
            }
            finally
            {
                currentPrintingData = previous;
            }
        }
    }
}
