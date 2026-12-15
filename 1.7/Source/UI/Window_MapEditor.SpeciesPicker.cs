using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Worldbuilder
{
    public partial class Window_MapEditor
    {
        private readonly Dictionary<TileMutatorDef, Def> brushSpecies = new();
        private TileMutatorDef pendingSpeciesFeature;
        private Window_DefPicker<TileMutatorDef> pendingSpeciesPicker;

        private void OpenFeaturePicker()
        {
            CancelPendingSpeciesSelection();
            Window_DefPicker<TileMutatorDef> picker = null;
            var presentation = new DefPickerPresentation<TileMutatorDef>
            {
                HasDropdown = TileFeatureSpecies.Supports,
                DropdownOptions = feature => SpeciesOptions(feature, picker)
            };
            var features = GetFeatureChoices().Where(feature =>
                !selectedFeatures.Contains(feature) || TileFeatureSpecies.Supports(feature));
            picker = new Window_DefPicker<TileMutatorDef>(
                "WB_MapEditorSelectTileFeature".Translate(), features,
                feature => SetBrushSpecies(feature, null), "WB_DefPickerNoEntries".Translate(), presentation);
            Find.WindowStack.Add(picker);
        }

        private string FeatureBrushLabel(TileMutatorDef feature)
        {
            var label = DefDisplayLabel(feature);
            return brushSpecies.TryGetValue(feature, out var species) ? $"{label} ({species.LabelCap})" : label;
        }

        private void SetBrushSpecies(TileMutatorDef feature, Def species)
        {
            if (!selectedFeatures.Contains(feature)) selectedFeatures.Add(feature);
            selectedFeatureEntry = feature;
            if (species == null) brushSpecies.Remove(feature);
            else brushSpecies[feature] = species;
        }

        private void RemoveBrushFeature(TileMutatorDef feature)
        {
            selectedFeatures.Remove(feature);
            brushSpecies.Remove(feature);
            if (pendingSpeciesFeature == feature) CancelPendingSpeciesSelection();
        }

        private IReadOnlyList<DefPickerOption> SpeciesOptions(TileMutatorDef feature, Window_DefPicker<TileMutatorDef> picker)
        {
            var options = new List<DefPickerOption>
            {
                new("WB_TileSpeciesAutomatic".Translate(), () => SetBrushSpecies(feature, null))
            };
            var target = selectedTileID;
            if (!target.Valid || target.Layer != Find.WorldSelector.SelectedLayer)
                target = Find.WorldSelector.selectedTile;
            if (target.Valid && target.Layer != Find.WorldSelector.SelectedLayer)
                target = PlanetTile.Invalid;
            bool hasGroveBiome = paintBiomes && selectedBiome != null && TileFeatureSpecies.IsPlantFeature(feature);
            if (TileFeatureSpecies.NeedsTile(feature) && !target.Valid && !hasGroveBiome)
            {
                options.Add(new DefPickerOption("WB_TileSpeciesPickTile".Translate(), () =>
                {
                    if (editingRoads || editingRivers) CancelEditing();
                    ExitPollutionBrush();
                    pendingSpeciesFeature = feature;
                    pendingSpeciesPicker = picker;
                    Messages.Message("WB_TileSpeciesChooseTile".Translate(), MessageTypeDefOf.NeutralEvent, false);
                }));
                return options;
            }
            var tile = target.Valid ? target.Tile : null;
            var biome = paintBiomes && selectedBiome != null ? selectedBiome : tile?.PrimaryBiome;
            bool coastal = tile != null && !TileFeatureSpecies.IsPlantFeature(feature) && tile.IsCoastal;
            foreach (var species in TileFeatureSpecies.Choices(feature, biome, coastal)
                         .OrderBy(def => def.LabelCap.ToString(), StringComparer.CurrentCultureIgnoreCase))
            {
                options.Add(new DefPickerOption(species.LabelCap, () => SetBrushSpecies(feature, species)));
            }
            if (options.Count == 1)
                options.Add(new DefPickerOption("WB_TileSpeciesNone".Translate(), null));
            return options;
        }

        private void ResumeSpeciesPicker(PlanetTile tile)
        {
            var picker = pendingSpeciesPicker;
            var feature = pendingSpeciesFeature;
            CancelPendingSpeciesSelection();
            if (tile.Valid) selectedTileID = tile;
            var previousRect = picker.windowRect;
            Find.WindowStack.Add(picker);
            picker.windowRect = previousRect;
            picker.ExpandDropdown(feature);
        }

        private void CancelPendingSpeciesSelection()
        {
            pendingSpeciesFeature = null;
            pendingSpeciesPicker = null;
        }
    }
}
