using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using Verse;

namespace Worldbuilder
{
    internal sealed partial class TileBrushController
    {
        private const float DefaultRiverSpeed = 2f;
        private readonly HashSet<IntVec3> newRiverCells = new HashSet<IntVec3>();

        internal bool ApplyWaterCurrent(
            IntVec3 cell,
            bool wasRiver,
            WaterCurrentDirection direction)
        {
            if (!Map.terrainGrid.BaseTerrainAt(cell).IsRiver)
            {
                return false;
            }

            if (!CanEditWaterFlow(Map))
            {
                Log.WarningOnce(
                    $"Worldbuilder: Cannot edit river currents on map {Map.uniqueID}. " +
                    "Its river flow grid does not match the map size.",
                    Gen.HashCombineInt(1099583417, Map.uniqueID));
                return false;
            }

            if (direction == WaterCurrentDirection.KeepExisting)
            {
                if (!wasRiver && Map.waterInfo.riverFlowMap is { Count: > 0 })
                {
                    newRiverCells.Add(cell);
                }
                return false;
            }

            var original = ReadWaterFlow(Map, cell);
            var speed = original.magnitude;
            if (!float.IsFinite(speed) || speed <= 0f)
            {
                speed = DefaultRiverSpeed;
            }
            var selected = direction switch
            {
                WaterCurrentDirection.North => Vector2.up * speed,
                WaterCurrentDirection.South => Vector2.down * speed,
                WaterCurrentDirection.East => Vector2.right * speed,
                WaterCurrentDirection.West => Vector2.left * speed,
                WaterCurrentDirection.Stagnant => Vector2.zero,
                _ => original
            };
            if (SameWaterFlow(original, selected))
            {
                return false;
            }

            CaptureBeforeCellChange(cell);
            WriteWaterFlow(cell, selected);
            return true;
        }

        private static bool CanEditWaterFlow(Map map)
        {
            if (map.waterInfo == null)
            {
                return false;
            }
            var count = map.waterInfo.riverFlowMap?.Count ?? 0;
            return count == 0 || count == 2 * map.cellIndices.NumGridCells;
        }

        private static int WaterFlowIndex(Map map, IntVec3 cell)
        {
            return 2 * (cell.x * map.Size.z + cell.z);
        }

        private static Vector2 ReadWaterFlow(Map map, IntVec3 cell)
        {
            var grid = map.waterInfo?.riverFlowMap;
            var i = WaterFlowIndex(map, cell);
            return grid == null || i + 1 >= grid.Count
                ? Vector2.zero
                : new Vector2(grid[i], grid[i + 1]);
        }

        private static bool SameWaterFlow(Vector2 a, Vector2 b)
        {
            return a.x.Equals(b.x) && a.y.Equals(b.y);
        }

        private void WriteWaterFlow(IntVec3 cell, Vector2 value)
        {
            if (SameWaterFlow(ReadWaterFlow(Map, cell), value))
            {
                return;
            }
            var grid = Map.waterInfo.riverFlowMap;
            if (grid == null || grid.Count == 0)
            {
                var count = 2 * Map.cellIndices.NumGridCells;
                grid = new List<float>(count);
                CollectionsMarshal.SetCount(grid, count);
                Map.waterInfo.riverFlowMap = grid;
            }
            var i = WaterFlowIndex(Map, cell);
            grid[i] = value.x;
            grid[i + 1] = value.y;
            waterFlowDirty = true;
        }

        private void FinishWaterFlow()
        {
            if (newRiverCells.Count == 0)
            {
                return;
            }
            if (!CanEditWaterFlow(Map))
            {
                newRiverCells.Clear();
                return;
            }

            // Advance one ring at a time so the drag direction cannot select a donor.
            var frontier = new HashSet<IntVec3>(newRiverCells);
            var sources = new Dictionary<IntVec3, Vector2>();
            var ring = new List<KeyValuePair<IntVec3, Vector2>>();
            while (frontier.Count > 0)
            {
                foreach (var cell in frontier)
                {
                    if (Map.terrainGrid.BaseTerrainAt(cell).IsRiver &&
                        TryFindRiverFlow(cell, sources, out var source))
                    {
                        ring.Add(new KeyValuePair<IntVec3, Vector2>(cell, source));
                    }
                }
                frontier.Clear();
                foreach (var entry in ring)
                {
                    sources.Add(entry.Key, entry.Value);
                }
                foreach (var entry in ring)
                {
                    foreach (var offset in GenAdj.AdjacentCells)
                    {
                        var next = entry.Key + offset;
                        if (newRiverCells.Contains(next) && !sources.ContainsKey(next))
                        {
                            frontier.Add(next);
                        }
                    }
                }
                ring.Clear();
            }

            foreach (var change in activeRecord.Changes)
            {
                var cell = change.Cell;
                if (!newRiverCells.Contains(cell) ||
                    !Map.terrainGrid.BaseTerrainAt(cell).IsRiver)
                {
                    continue;
                }
                var original = ReadWaterFlow(Map, cell);
                var selected = original;
                if (sources.TryGetValue(cell, out var source) &&
                    !FlowsAgree(original, source))
                {
                    selected = source;
                }
                else if (!float.IsFinite(original.x) || !float.IsFinite(original.y))
                {
                    selected = Vector2.zero;
                }
                if (!SameWaterFlow(original, selected))
                {
                    WriteWaterFlow(cell, selected);
                    change.SetAfterWaterFlow(selected);
                }
            }
            newRiverCells.Clear();
        }

        private bool TryFindRiverFlow(
            IntVec3 cell,
            Dictionary<IntVec3, Vector2> sources,
            out Vector2 flow)
        {
            flow = Vector2.zero;
            Span<Vector2> donors = stackalloc Vector2[8];
            var count = 0;
            foreach (var offset in GenAdj.AdjacentCells)
            {
                var neighbor = cell + offset;
                if (!neighbor.InBounds(Map))
                {
                    continue;
                }

                Vector2 donor;
                if (newRiverCells.Contains(neighbor))
                {
                    if (!sources.TryGetValue(neighbor, out donor))
                    {
                        continue;
                    }
                }
                else
                {
                    if (!Map.terrainGrid.BaseTerrainAt(neighbor).IsRiver)
                    {
                        continue;
                    }
                    donor = ReadWaterFlow(Map, neighbor);
                }
                var speed = donor.magnitude;
                if (!float.IsFinite(speed) || speed <= 0f)
                {
                    continue;
                }
                var direction = donor / speed;
                for (var i = 0; i < count; i++)
                {
                    if (!DirectionsAgree(donors[i], direction))
                    {
                        return false;
                    }
                }
                donors[count++] = direction;
                flow += donor;
            }
            if (count == 0)
            {
                return false;
            }
            flow /= count;
            return float.IsFinite(flow.x) && float.IsFinite(flow.y);
        }

        private static bool FlowsAgree(Vector2 a, Vector2 b)
        {
            var speed = a.magnitude;
            return float.IsFinite(speed) && speed > 0f &&
                   DirectionsAgree(a / speed, b / b.magnitude);
        }

        private static bool DirectionsAgree(Vector2 a, Vector2 b)
        {
            const float cos45 = 0.70710677f;
            return Vector2.Dot(a, b) >= cos45;
        }

        private void FlushWaterFlow()
        {
            if (!waterFlowDirty)
            {
                return;
            }
            waterFlowDirty = false;
            if (CanEditWaterFlow(Map) && Map.waterInfo.riverFlowTexture != null)
            {
                UnityEngine.Object.Destroy(Map.waterInfo.riverFlowTexture);
                Map.waterInfo.riverFlowTexture = null;
            }
        }
    }
}
