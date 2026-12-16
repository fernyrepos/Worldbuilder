using System.Collections.Generic;
using UnityEngine;
using Verse;
using RimWorld;
using RimWorld.Planet;
using System.Collections;
using System.Linq;

namespace Worldbuilder
{
    public class WorldDrawLayer_SelectedTiles : WorldDrawLayer
    {
        private List<Vector3> verts = new List<Vector3>();
        private IReadOnlyList<PlanetTile> previewPath;
        private RoadDef previewRoad;
        private RiverDef previewRiver;
        internal bool HasPathMesh { get; private set; }

        internal void SetPathPreview(IReadOnlyList<PlanetTile> path, RoadDef road, RiverDef river)
        {
            previewPath = path;
            previewRoad = road;
            previewRiver = river;
            RegenerateNow();
        }

        public override bool ShouldRegenerate
        {
            get
            {
                return false;
            }
        }

        protected Material Material => WorldMaterials.SelectedTile;

        internal void ClearBrushHighlight()
        {
            foreach (var mesh in subMeshes)
            {
                if (mesh.finalized && mesh.material == Material)
                    mesh.Clear(MeshParts.All);
            }
        }

        public override IEnumerable Regenerate()
        {
            foreach (var step in base.Regenerate())
                yield return step;
            DrawPathPreview();

            var tilesSnapshot = Window_MapEditor.tilesToDraw.ToList();

            if (!tilesSnapshot.Any())
            {
                FinalizeMesh(MeshParts.All);
                yield break;
            }

            var subMesh = GetSubMesh(Material);
            foreach (var tile in tilesSnapshot)
            {
                if (tile.Valid && tile.Layer == planetLayer)
                {
                    if (subMesh.verts.Count > 39000) subMesh = GetSubMesh(Material);

                    Find.WorldGrid.GetTileVertices(tile, verts);
                    int count = subMesh.verts.Count;
                    for (int i = 0; i < verts.Count; i++)
                    {
                        subMesh.verts.Add(verts[i] + verts[i].normalized * 0.02f);
                        subMesh.uvs.Add((GenGeo.RegularPolygonVertexPosition(verts.Count, i) + Vector2.one) / 2f);
                        if (i < verts.Count - 2)
                        {
                            subMesh.tris.Add(count + i + 2);
                            subMesh.tris.Add(count + i + 1);
                            subMesh.tris.Add(count);
                        }
                    }
                }
            }
            FinalizeMesh(MeshParts.All);
        }

        private void DrawPathPreview()
        {
            HasPathMesh = false;
            if (previewPath == null || previewPath.Count < 2)
                return;

            if (previewRiver != null && planetLayer.GetLayer<WorldDrawLayer_Rivers>() is { } rivers)
            {
                DrawPathLayer(rivers, WorldMaterials.RiversBorder, rivers.riverColor, previewRiver.widthOnWorld);
                DrawPathLayer(rivers, WorldMaterials.Rivers, rivers.riverColor, previewRiver.widthOnWorld - 0.2f);
            }
            else if (previewRoad != null && planetLayer.GetLayer<WorldDrawLayer_Roads>() is { } roads)
            {
                foreach (var layer in DefDatabase<RoadWorldLayerDef>.AllDefs.OrderBy(def => def.order))
                {
                    float width = previewRoad.GetLayerWidth(layer);
                    if (width > 0f)
                        DrawPathLayer(roads, WorldMaterials.Roads, layer.color, width);
                }
            }
        }

        private void DrawPathLayer(WorldDrawLayer_Paths renderer, Material material, Color32 color, float width)
        {
            var directions = new List<WorldDrawLayer_Paths.OutputDirection>(2);
            var direction = new WorldDrawLayer_Paths.OutputDirection
            {
                width = width,
                distortionFrequency = previewRoad?.distortionFrequency ?? 0f,
                distortionIntensity = previewRoad?.distortionIntensity ?? 0f
            };
            var mesh = GetSubMesh(material);
            for (int i = 0; i < previewPath.Count; i++)
            {
                var tile = previewPath[i];
                if (previewRoad != null && planetLayer[tile].WaterCovered)
                    continue;

                directions.Clear();
                if (i > 0)
                {
                    direction.neighbor = previewPath[i - 1];
                    directions.Add(direction);
                }
                if (i + 1 < previewPath.Count)
                {
                    direction.neighbor = previewPath[i + 1];
                    directions.Add(direction);
                }
                if (mesh.verts.Count >= 40000)
                    mesh = GetSubMesh(material);
                renderer.GeneratePaths(mesh, tile, directions, color, allowSmoothTransition: true);
                HasPathMesh = true;
            }
        }
    }
}
