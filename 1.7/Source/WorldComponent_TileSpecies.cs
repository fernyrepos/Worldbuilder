using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Waylith.Injection;

namespace Worldbuilder
{
    internal sealed class WorldComponent_TileSpecies : WorldComponent
    {
        private readonly Dictionary<(int Layer, int Tile, TileMutatorDef Feature), Def> choices = new();
        private List<TileSpeciesRecord> savedChoices;
        internal bool HasChoices => choices.Count != 0;

        public WorldComponent_TileSpecies(World world) : base(world)
        {
            TileSpeciesFields.Component(world) = this;
        }

        internal static WorldComponent_TileSpecies For(World world) =>
            world == null ? null : TileSpeciesFields.Component(world);

        public override void ExposeData()
        {
            base.ExposeData();
            if (Scribe.mode == LoadSaveMode.Saving)
                savedChoices = CreateRecords();

            Scribe_Collections.Look(ref savedChoices, "speciesChoices", LookMode.Deep);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                RestoreRecords(savedChoices);
            if (Scribe.mode == LoadSaveMode.Saving || Scribe.mode == LoadSaveMode.PostLoadInit)
                savedChoices = null;
        }

        internal Def Get(PlanetTile tile, TileMutatorDef feature)
        {
            if (choices.Count == 0 || !tile.Valid || feature == null)
                return null;
            choices.TryGetValue((LayerId(tile), tile.tileId, feature), out var species);
            return species;
        }

        internal bool Set(PlanetTile tile, TileMutatorDef feature, Def species)
        {
            if (!tile.Valid || feature == null)
                return false;
            var key = (LayerId(tile), tile.tileId, feature);
            if (species == null)
                return choices.Remove(key);
            if (species is not (ThingDef or PawnKindDef) || choices.TryGetValue(key, out var previous) && previous == species)
                return false;
            choices[key] = species;
            return true;
        }

        private int LayerId(PlanetTile tile) => tile.layerId < 0 ? world.grid.Surface.LayerID : tile.layerId;

        internal List<TileSpeciesRecord> CreateRecords(PlanetLayer onlyLayer = null)
        {
            var records = new List<TileSpeciesRecord>();
            foreach (var (key, species) in choices)
            {
                if ((onlyLayer == null || key.Layer == onlyLayer.LayerID) &&
                    world.grid.PlanetLayers.TryGetValue(key.Layer, out var layer) &&
                    HasFeature(layer, key.Tile, key.Feature))
                {
                    records.Add(new TileSpeciesRecord
                    {
                        layerId = key.Layer,
                        tileId = key.Tile,
                        featureName = key.Feature.defName,
                        plantName = (species as ThingDef)?.defName,
                        animalName = (species as PawnKindDef)?.defName,
                    });
                }
            }
            return records;
        }

        internal void RestoreRecords(List<TileSpeciesRecord> records, PlanetLayer targetLayer = null)
        {
            if (targetLayer == null)
                choices.Clear();
            else
                foreach (var key in choices.Keys)
                    if (key.Layer == targetLayer.LayerID)
                        choices.Remove(key);

            if (records == null)
                return;
            foreach (var record in records)
            {
                if (record == null || string.IsNullOrEmpty(record.featureName))
                    continue;
                var layer = targetLayer;
                if (layer == null && !world.grid.PlanetLayers.TryGetValue(record.layerId, out layer))
                    continue;
                var feature = DefDatabase<TileMutatorDef>.GetNamedSilentFail(record.featureName);
                if (feature == null || !HasFeature(layer, record.tileId, feature))
                    continue;
                Def species = record.ResolveSpecies();
                if (species != null)
                    choices[(layer.LayerID, record.tileId, feature)] = species;
            }
        }

        private static bool HasFeature(PlanetLayer layer, int tileId, TileMutatorDef feature) =>
            tileId >= 0 && tileId < layer.Tiles.Count && layer.Tiles[tileId].mutatorsNullable?.Contains(feature) == true;
    }

    internal static class TileSpeciesFields
    {
        [InjectedField]
        internal static ref WorldComponent_TileSpecies Component(World world) =>
            throw new InvalidOperationException("Worldbuilder tile species field was not injected.");
    }

    internal sealed class TileSpeciesRecord : IExposable
    {
        internal int layerId;
        internal int tileId;
        internal string featureName;
        internal string plantName;
        internal string animalName;

        internal Def ResolveSpecies()
        {
            if (!string.IsNullOrEmpty(plantName))
                return DefDatabase<ThingDef>.GetNamedSilentFail(plantName);
            if (!string.IsNullOrEmpty(animalName))
                return DefDatabase<PawnKindDef>.GetNamedSilentFail(animalName);
            return null;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref layerId, "layer");
            Scribe_Values.Look(ref tileId, "tile", -1);
            Scribe_Values.Look(ref featureName, "feature");
            Scribe_Values.Look(ref plantName, "plant");
            Scribe_Values.Look(ref animalName, "animal");
        }
    }
}
