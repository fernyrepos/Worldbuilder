using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;

namespace Worldbuilder
{
    public partial class Window_MapEditor
    {
        private sealed class RiverFlowNode
        {
            public readonly SurfaceTile Tile;
            public readonly List<RiverFlowNode> Downstream = new();
            public int UpstreamCount;
            public int MaximumDistance = byte.MaxValue;
            public int Distance;

            public RiverFlowNode(SurfaceTile tile)
            {
                Tile = tile;
            }

            public void AddDownstream(RiverFlowNode neighbor)
            {
                if (Downstream.Contains(neighbor))
                    return;

                Downstream.Add(neighbor);
                neighbor.UpstreamCount++;
            }
        }

        private static bool TryPlanRiverFlow(SurfaceLayer layer, List<PlanetTile> path,
            out Dictionary<PlanetTile, int> distances, out string rejectionKey)
        {
            distances = new Dictionary<PlanetTile, int>();
            rejectionKey = null;
            bool needsDistances = false;
            for (int i = 0; i < path.Count; i++)
            {
                int distance = layer[path[i]].riverDist;
                if (distance < 0 || distance > byte.MaxValue || (i > 0 && layer[path[i - 1]].riverDist <= distance))
                {
                    needsDistances = true;
                    break;
                }
            }
            if (!needsDistances)
                return true;

            var nodes = new Dictionary<int, RiverFlowNode>();
            var pending = new Queue<RiverFlowNode>();
            RiverFlowNode GetNode(PlanetTile tile)
            {
                if (!nodes.TryGetValue(tile.tileId, out var node))
                {
                    node = new RiverFlowNode(layer[tile]);
                    nodes.Add(tile.tileId, node);
                    pending.Enqueue(node);
                }
                return node;
            }

            var drawn = new HashSet<(int from, int to)>();
            for (int i = 1; i < path.Count; i++)
            {
                drawn.Add((path[i - 1].tileId, path[i].tileId));
                GetNode(path[i - 1]).AddDownstream(GetNode(path[i]));
            }

            while (pending.TryDequeue(out var node))
            {
                if (node.Tile.potentialRivers == null)
                    continue;

                foreach (var link in node.Tile.potentialRivers)
                {
                    var other = layer[link.neighbor];
                    // Equal legacy ranks record no direction to preserve.
                    if (node.Tile.riverDist == other.riverDist)
                        continue;
                    var neighbor = GetNode(link.neighbor);
                    var upstream = node.Tile.riverDist > other.riverDist ? node : neighbor;
                    var downstream = upstream == node ? neighbor : node;
                    if (!drawn.Contains((downstream.Tile.tile.tileId, upstream.Tile.tile.tileId)))
                        upstream.AddDownstream(downstream);
                }
            }

            foreach (var node in nodes.Values)
                if (node.UpstreamCount == 0)
                    pending.Enqueue(node);

            var ordered = new List<RiverFlowNode>(nodes.Count);
            while (pending.TryDequeue(out var node))
            {
                ordered.Add(node);
                foreach (var downstream in node.Downstream)
                {
                    downstream.MaximumDistance = Math.Min(downstream.MaximumDistance, node.MaximumDistance - 1);
                    if (--downstream.UpstreamCount == 0)
                        pending.Enqueue(downstream);
                }
            }
            if (ordered.Count != nodes.Count)
            {
                rejectionKey = "WB_RiverFlowLoop";
                return false;
            }
            foreach (var node in ordered)
            {
                if (node.MaximumDistance < 0)
                {
                    rejectionKey = "WB_RiverFlowLength";
                    return false;
                }
            }

            // Reserve space for upstream tiles, then keep existing ranks wherever they still fit.
            for (int i = ordered.Count - 1; i >= 0; i--)
            {
                var node = ordered[i];
                bool endsHere = node.Tile.tile == path[^1] && node.Downstream.Count == 0;
                node.Distance = endsHere ? 0 : Math.Clamp(node.Tile.riverDist, 0, node.MaximumDistance);
                foreach (var downstream in node.Downstream)
                    node.Distance = Math.Max(node.Distance, downstream.Distance + 1);
                if (node.Distance != node.Tile.riverDist)
                    distances.Add(node.Tile.tile, node.Distance);
            }
            return true;
        }
    }
}
