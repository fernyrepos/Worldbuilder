using Verse;
using UnityEngine;
using RimWorld;
using RimWorld.Planet;
using System.Collections.Generic;
using System.Linq;

namespace Worldbuilder
{
    public enum MapEditingMode
    {
        Paint,
        Copy
    }

    [HotSwappable]
    public partial class Window_MapEditor : Window
    {
        public MapEditingMode currentMode;
        public BiomeDef selectedBiome;
        public Hilliness selectedHilliness = Hilliness.Flat;
        public List<LandmarkDef> selectedLandmarks = new List<LandmarkDef>();
        public List<TileMutatorDef> selectedFeatures = new List<TileMutatorDef>();
        public PlanetTile copiedTileID = PlanetTile.Invalid;
        public PlanetTile selectedTileID = PlanetTile.Invalid;
        public LandmarkDef selectedLandmarkEntry;
        public TileMutatorDef selectedFeatureEntry;
        public Vector2 biomeScrollPosition = Vector2.zero;
        public Vector2 landmarksScrollPosition = Vector2.zero;
        public Vector2 featuresScrollPosition = Vector2.zero;
        public bool dragging = false;
        public int brushSize = 0;
        private const int MaxBrushSize = 500;
        private static readonly int[] BrushSizePresets = { 1, 20, 150, 500 };
        private static readonly HashSet<System.Type> DryBiomeWorkers = new()
        {
            typeof(BiomeWorker_AridShrubland), typeof(BiomeWorker_BorealForest),
            typeof(BiomeWorker_ColdBog), typeof(BiomeWorker_Desert),
            typeof(BiomeWorker_ExtremeDesert), typeof(BiomeWorker_GlacialPlain),
            typeof(BiomeWorker_Glowforest), typeof(BiomeWorker_Grasslands),
            typeof(BiomeWorker_IceSheet), typeof(BiomeWorker_LavaField),
            typeof(BiomeWorker_Scarlands), typeof(BiomeWorker_TemperateForest),
            typeof(BiomeWorker_TemperateSwamp), typeof(BiomeWorker_TropicalRainforest),
            typeof(BiomeWorker_TropicalSwamp), typeof(BiomeWorker_Tundra)
        };
        private string brushSizeBuffer;
        private int brushSizeBufferValue = -1;
        private PlanetTile previewCenterTile = PlanetTile.Invalid;
        private int previewBrushSize = -1;
        private List<PlanetTile> tmpTiles = new List<PlanetTile>();
        private HashSet<PlanetTile> tilesInCurrentPaintOperation = new HashSet<PlanetTile>();
        public bool paintLandmarks = false;
        public bool paintFeatures = false;
        public bool paintBiomes = false;
        public bool paintTerrain = false;
        private bool editingRoads = false;
        private bool editingRivers = false;
        private RoadDef selectedRoadDef = null;
        private RiverDef selectedRiverDef = null;
        private PlanetTile pathStartTile = PlanetTile.Invalid;
        private List<PlanetTile> previewPath = new List<PlanetTile>();
        private WorldDrawLayer_SelectedTiles pathPreviewLayer;
        private PlanetTile lastPreviewTile = PlanetTile.Invalid;
        private bool rightClickDragging = false;
        public override void SetInitialSizeAndPosition()
        {
            windowRect = new Rect(0f, 0f, InitialSize.x, InitialSize.y).Rounded();
        }

        public override Vector2 InitialSize =>
            new Vector2(
                420f,
                ModsConfig.OdysseyActive ? 840f : 700f);
        public Window_MapEditor()
        {
            forcePause = true;
            doCloseX = false;
            absorbInputAroundWindow = false;
            preventCameraMotion = false;
            draggable = true;
            currentMode = MapEditingMode.Copy;
            if (Find.WorldSelector.selectedTile.Valid)
            {
                CopyTileProperties(Find.WorldSelector.selectedTile);
            }
        }

        public static HashSet<PlanetTile> tilesToDraw = new HashSet<PlanetTile>();
        public override void OnCancelKeyPressed()
        {
            if (pendingSpeciesFeature != null)
            {
                Event.current.Use();
                ResumeSpeciesPicker(PlanetTile.Invalid);
                return;
            }
            if (pollutionBrushMode != WorldPollutionBrushMode.None)
            {
                ExitPollutionBrush();
                Event.current.Use();
                return;
            }

            if (editingRivers || editingRoads)
            {
                var modeType = editingRivers ? "WB_River".Translate() : "WB_Road".Translate();
                CancelEditing();
                Event.current.Use();
                Messages.Message("WB_EditModeLeft".Translate(modeType), MessageTypeDefOf.NeutralEvent);
                return;
            }

            base.OnCancelKeyPressed();
        }

        public override void ExtraOnGUI()
        {
            base.ExtraOnGUI();

            if (Event.current.button == 0 && Event.current.rawType == EventType.MouseUp)
            {
                dragging = false;
                EndRockStroke();
                FinishTerrainStroke();
            }
            if (rightClickDragging && Event.current.button == 1 && Event.current.rawType == EventType.MouseUp)
            {
                rightClickDragging = false;
                lastPreviewTile = PlanetTile.Invalid;
                FinishTerrainStroke();
            }

            if (HandlePollutionBrushInput())
            {
                return;
            }

            if (editingRivers || editingRoads)
            {
                HandlePathEditing();
                return;
            }

            EventType eventType = Event.current.type;

            bool startingStroke = eventType == EventType.MouseDown && Event.current.button == 0 && !dragging;
            if (startingStroke)
            {
                if (pendingSpeciesFeature != null)
                {
                    if (Find.WindowStack.GetWindowAt(UI.MousePosUIInvertedUseEventIfCan) == null)
                    {
                        var target = GenWorld.TileAt(UI.MousePositionOnUI);
                        Find.WorldSelector.dragBox.active = false;
                        Event.current.Use();
                        if (target.Valid) ResumeSpeciesPicker(target);
                    }
                    return;
                }
                dragging = true;
                tilesInCurrentPaintOperation.Clear();
                BeginRockStroke();

                Find.WorldSelector.dragBox.active = false;
            }
            if (dragging)
            {
                Find.WorldSelector.dragBox.active = false;

                var tile = GenWorld.TileAt(UI.MousePositionOnUI);

                bool repaintSelectedTile = startingStroke && (paintBiomes || paintTerrain || paintFeatures || currentMode == MapEditingMode.Copy);
                if (tile.Valid && (selectedTileID != tile || repaintSelectedTile))
                {
                    selectedTileID = tile;
                    if (currentMode == MapEditingMode.Paint)
                    {
                        PaintTile(tile);
                        Find.World.renderer.GetLayer<WorldDrawLayer_SelectedTiles>(tile.Layer)?.RegenerateNow();
                        update = true;
                    }
                    else if (currentMode == MapEditingMode.Copy)
                    {
                        CopyTileProperties(tile);
                    }
                }

                if (Event.current.isMouse)
                {
                    Event.current.Use();
                }
            }
            else if (update)
            {
                FinishBrushRedraw();
            }

            if (Event.current.type == EventType.Repaint)
            {
                if (dragging)
                {
                    previewCenterTile = PlanetTile.Invalid;
                    previewBrushSize = -1;
                }
                else
                {
                    UpdateBrushPreview();
                }
            }
        }

        public override void DoWindowContents(Rect inRect)
        {
            if (WorldRendererUtility.WorldRendered is false)
            {
                Close();
                return;
            }
            var panelRect = new Rect(inRect.x, inRect.y, inRect.width, inRect.height - 45f);
            float curY = panelRect.y;
            Text.Font = GameFont.Small;

            float iconSize = 24f;
            float buttonHeight = 30f;
            float buttonSpacing = 5f;

            float labelWidth = 100f;
            float dropdownWidth = panelRect.width - 20f - labelWidth - 10f;

            DrawModeButton(ref curY, panelRect, buttonHeight, buttonSpacing, iconSize, "Worldbuilder/UI/MapEditor/paint", "WB_MapEditorPaintTile".Translate(), MapEditingMode.Paint);
            DrawModeButton(ref curY, panelRect, buttonHeight, buttonSpacing, iconSize, "Worldbuilder/UI/MapEditor/copy", "WB_MapEditorCopyTile".Translate(), MapEditingMode.Copy);

            DrawBrushSizeControls(ref curY, panelRect);

            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(panelRect.x, curY - 5, panelRect.width - 20f, Text.LineHeight), "WB_MapEditorBrushProperties".Translate());
            curY += Text.LineHeight;
            Text.Font = GameFont.Small;

            var paintBiomesRect = new Rect(panelRect.x, curY, panelRect.width - 20f, 24f);
            Widgets.Checkbox(paintBiomesRect.x, paintBiomesRect.y + 3f, ref paintBiomes);
            var paintBiomesLabelRect = new Rect(paintBiomesRect.x + 28f, paintBiomesRect.y + 5f, 100f, paintBiomesRect.height);
            Widgets.Label(paintBiomesLabelRect, "WB_MapEditorPaintBiomes".Translate());
            if (Widgets.ButtonInvisible(paintBiomesLabelRect))
            {
                paintBiomes = !paintBiomes;
            }

            var biomeDropdownRect = new Rect(paintBiomesLabelRect.xMax + 10f, curY, panelRect.width - paintBiomesLabelRect.xMax - 30f, 24f);
            if (Widgets.ButtonText(
                    biomeDropdownRect,
                    selectedBiome != null
                        ? DefDisplayLabel(selectedBiome)
                        : "WB_Select".Translate()))
            {
                OpenDefPicker(
                    "WB_MapEditorSelectBiome".Translate(),
                    Utils.GetValidBiomes(),
                    biome => selectedBiome = biome);
            }

            curY += 30f;

            var paintTerrainRect = new Rect(panelRect.x, curY, panelRect.width - 20f, 24f);
            Widgets.Checkbox(paintTerrainRect.x, paintTerrainRect.y + 3f, ref paintTerrain);
            var paintTerrainLabelRect = new Rect(paintTerrainRect.x + 28f, paintTerrainRect.y + 5f, 100f, paintTerrainRect.height);
            Widgets.Label(paintTerrainLabelRect, "WB_MapEditorPaintTerrain".Translate());
            if (Widgets.ButtonInvisible(paintTerrainLabelRect))
            {
                paintTerrain = !paintTerrain;
            }

            var hillinessDropdownRect = new Rect(paintTerrainLabelRect.xMax + 10f, curY, panelRect.width - paintTerrainLabelRect.xMax - 30f, 24f);
            if (Widgets.ButtonText(hillinessDropdownRect, selectedHilliness.GetLabelCap()))
            {
                var options = new List<FloatMenuOption>();
                foreach (Hilliness hilliness in System.Enum.GetValues(typeof(Hilliness)))
                {
                    if (hilliness != Hilliness.Undefined)
                    {
                        options.Add(new FloatMenuOption(hilliness.GetLabelCap(), () => selectedHilliness = hilliness));
                    }
                }
                Find.WindowStack.Add(new FloatMenu(options));
            }

            curY += 30f;

            Text.Font = GameFont.Tiny;
            Widgets.Label(new Rect(panelRect.x, curY, panelRect.width - 20f, Text.LineHeight * 2), "WB_MapEditorTerrainPropertiesNote".Translate());
            curY += Text.LineHeight * 2;
            Text.Font = GameFont.Small;
            if (ModsConfig.OdysseyActive)
            {
                var paintLandmarksRect = new Rect(panelRect.x, curY, panelRect.width - 20f, 24f);
                Widgets.Checkbox(paintLandmarksRect.x, paintLandmarksRect.y + 3f, ref paintLandmarks);
                var paintLandmarksLabelRect = new Rect(paintLandmarksRect.x + 28f, paintLandmarksRect.y + 5f, paintLandmarksRect.width - 28f, paintLandmarksRect.height);
                Widgets.Label(paintLandmarksLabelRect, "WB_MapEditorPaintLandmarks".Translate());
                if (Widgets.ButtonInvisible(paintLandmarksLabelRect))
                {
                    paintLandmarks = !paintLandmarks;
                }
                curY += 30f;
                DrawDefListSection(ref curY, panelRect, selectedLandmarks, ref selectedLandmarkEntry, ref landmarksScrollPosition,
                    "WB_MapEditorSelectLandmark".Translate(),
                    (LandmarkDef l) => DefDisplayLabel(l),
                    () => DefDatabase<LandmarkDef>.AllDefs.OrderBy(l => l.label),
                    (LandmarkDef l) => selectedLandmarks.Add(l),
                    (LandmarkDef l) => selectedLandmarks.Remove(l));
                curY += 10f;
            }
            var paintFeaturesRect = new Rect(panelRect.x, curY, panelRect.width - 20f, 24f);
            Widgets.Checkbox(paintFeaturesRect.x, paintFeaturesRect.y + 3f, ref paintFeatures);
            var paintFeaturesLabelRect = new Rect(paintFeaturesRect.x + 28f, paintFeaturesRect.y + 5f, paintFeaturesRect.width - 28f, paintFeaturesRect.height);
            Widgets.Label(paintFeaturesLabelRect, "WB_MapEditorPaintFeatures".Translate());
            if (Widgets.ButtonInvisible(paintFeaturesLabelRect))
            {
                paintFeatures = !paintFeatures;
            }
            curY += 30f;
            DrawEditorList(ref curY, panelRect, selectedFeatures, ref selectedFeatureEntry, ref featuresScrollPosition,
                FeatureBrushLabel, OpenFeaturePicker, RemoveBrushFeature);
            curY += 30f;
            DrawRockTypesSection(ref curY, panelRect);

            float doneButtonWidth = 120f;
            float doneButtonHeight = 35f;
            var doneButtonRect = new Rect(inRect.width - doneButtonWidth, inRect.y, doneButtonWidth, doneButtonHeight);
            if (Widgets.ButtonText(doneButtonRect, "DoneButton".Translate()))
            {
                Close();
            }

            float bottomY = inRect.yMax - 40f;
            float buttonWidth =
                (inRect.width - 3f * 6f) / 4f;
            float bottomButtonHeight = 35f;
            float spacing = 6f;

            var riversButtonRect = new Rect(inRect.x, bottomY, buttonWidth, bottomButtonHeight);
            if (Widgets.ButtonText(riversButtonRect, "WB_EditRivers".Translate()))
            {
                ExitPollutionBrush();
                ShowRiverDefMenu();
            }

            var mapTextButtonRect = new Rect(riversButtonRect.xMax + spacing, bottomY, buttonWidth, bottomButtonHeight);
            if (Widgets.ButtonText(mapTextButtonRect, "WB_EditMapText".Translate()))
            {
                ExitPollutionBrush();
                Window_MapTextCanvas.Open(this);
            }

            var roadsButtonRect = new Rect(mapTextButtonRect.xMax + spacing, bottomY, buttonWidth, bottomButtonHeight);
            if (Widgets.ButtonText(roadsButtonRect, "WB_EditRoads".Translate()))
            {
                ExitPollutionBrush();
                ShowRoadDefMenu();
            }

            var pollutionButtonRect = new Rect(
                roadsButtonRect.xMax + spacing,
                bottomY,
                buttonWidth,
                bottomButtonHeight);
            if (Widgets.ButtonText(
                    pollutionButtonRect,
                    "WB_MapEditorEditPollution".Translate(),
                    active: ModsConfig.BiotechActive))
            {
                ShowPollutionBrushMenu();
            }
            if (pollutionBrushMode != WorldPollutionBrushMode.None)
            {
                Widgets.DrawHighlightSelected(pollutionButtonRect);
            }
            TooltipHandler.TipRegion(
                pollutionButtonRect,
                ModsConfig.BiotechActive
                    ? "WB_MapEditorPollutionDescription".Translate()
                    : "WB_MapEditorBiotechRequired".Translate());
        }

        private void DrawBrushSizeControls(ref float curY, Rect panelRect)
        {
            float width = panelRect.width - 20f;
            float rowHeight = 26f;

            if (brushSizeBufferValue != brushSize)
            {
                brushSizeBufferValue = brushSize;
                brushSizeBuffer = brushSize.ToString();
            }

            var labelRect = new Rect(panelRect.x, curY, 78f, rowHeight);
            Text.Anchor = TextAnchor.MiddleLeft;
            Widgets.Label(labelRect, "WB_MapEditorBrushSize".Translate());
            Text.Anchor = TextAnchor.UpperLeft;

            var fieldRect = new Rect(labelRect.xMax + 4f, curY, 56f, rowHeight);
            int typedBrushSize = brushSize;
            Widgets.TextFieldNumeric(fieldRect, ref typedBrushSize, ref brushSizeBuffer, 0f, MaxBrushSize);
            if (typedBrushSize != brushSize)
            {
                brushSize = typedBrushSize;
                brushSizeBufferValue = typedBrushSize;
            }

            float spacing = 4f;
            float presetsLeft = fieldRect.xMax + spacing;
            float presetWidth = (panelRect.x + width - presetsLeft - spacing * (BrushSizePresets.Length - 1)) / BrushSizePresets.Length;
            float x = presetsLeft;
            foreach (var preset in BrushSizePresets)
            {
                var presetRect = new Rect(x, curY, presetWidth, rowHeight);
                if (Widgets.ButtonText(presetRect, preset.ToString()))
                {
                    brushSize = preset;
                }

                if (brushSize == preset)
                {
                    Widgets.DrawHighlightSelected(presetRect);
                }

                x += presetWidth + spacing;
            }

            curY += rowHeight + 4f;

            if (!Input.GetMouseButton(0))
            {
                Widgets.sliderDraggingID = 0;
            }

            var sliderRect = new Rect(panelRect.x, curY, width, 20f);
            brushSize = (int)Widgets.HorizontalSlider(sliderRect, brushSize, 0f, MaxBrushSize, roundTo: 1f);
            curY += 26f;
        }

        private void UpdateBrushPreview()
        {
            if (currentMode != MapEditingMode.Paint || editingRivers || editingRoads ||
                pollutionBrushMode != WorldPollutionBrushMode.None)
            {
                ClearBrushPreview();
                return;
            }

            if (Find.WindowStack.GetWindowAt(UI.MousePositionOnUIInverted) != null)
            {
                ClearBrushPreview();
                return;
            }

            var tile = GenWorld.TileAt(UI.MousePositionOnUI);
            if (!tile.Valid)
            {
                ClearBrushPreview();
                return;
            }

            if (tile == previewCenterTile && brushSize == previewBrushSize)
            {
                return;
            }

            previewCenterTile = tile;
            previewBrushSize = brushSize;

            tilesToDraw.Clear();
            if (brushSize == 0)
            {
                tilesToDraw.Add(tile);
            }
            else
            {
                foreach (var previewTile in GetTilesInRadius(tile, brushSize, excludePainted: false))
                {
                    tilesToDraw.Add(previewTile);
                }
            }

            Find.World.renderer.GetLayer<WorldDrawLayer_SelectedTiles>(tile.Layer)?.RegenerateNow();
        }

        private void ClearBrushPreview()
        {
            if (!previewCenterTile.Valid)
            {
                return;
            }

            var layerTile = previewCenterTile;
            ResetBrushPreview();
            Find.World?.renderer?.GetLayer<WorldDrawLayer_SelectedTiles>(layerTile.Layer)?.RegenerateNow();
        }

        private void ResetBrushPreview()
        {
            previewCenterTile = PlanetTile.Invalid;
            previewBrushSize = -1;
            tilesToDraw.Clear();
        }

        private void FinishBrushRedraw()
        {
            update = false;
            var tile = selectedTileID.Valid ? selectedTileID : tilesToDraw.FirstOrDefault(PlanetTile.Invalid);
            ResetBrushPreview();
            if (!tile.Valid || Find.World?.renderer is not { } renderer)
                return;

            var layer = tile.Layer;
            renderer.GetLayer<WorldDrawLayer_Terrain>(layer)?.RegenerateNow();
            renderer.GetLayer<WorldDrawLayer_Landmarks>(layer)?.RegenerateNow();
            renderer.GetLayer<WorldDrawLayer_Hills>(layer)?.RegenerateNow();
            renderer.GetLayer<WorldDrawLayer_SelectedTiles>(layer)?.RegenerateNow();
        }

        private List<PlanetTile> GetTilesInRadius(PlanetTile centerTile, int radius, bool excludePainted = true)
        {
            if (radius < 0) return new List<PlanetTile> { centerTile };

            var result = new List<PlanetTile>();
            centerTile.Layer.Filler.FloodFill(centerTile, (PlanetTile x) => true, delegate (PlanetTile tile, int dist)
            {
                if (dist <= radius && (!excludePainted || !tilesInCurrentPaintOperation.Contains(tile)))
                {
                    result.Add(tile);
                }
            }, radius);

            return result;
        }

        private static bool? BiomeWaterCoverage(BiomeDef biome)
        {
            if (biome.workerClass == typeof(BiomeWorker_Ocean) || biome.workerClass == typeof(BiomeWorker_SeaIce))
                return true;
            if (!biome.isWaterBiome && DryBiomeWorkers.Contains(biome.workerClass))
                return false;
            return null;
        }

        public void PaintTile(PlanetTile tile)
        {
            tmpTiles.Clear();
            if (brushSize == 0)
            {
                tmpTiles.Add(tile);
            }
            else
            {
                tmpTiles = GetTilesInRadius(tile, brushSize);
            }

            var ordinaryFeatures = paintFeatures ? GetOrdinarySelection(selectedFeatures) : null;
            var landforms = paintFeatures ? GeologicalLandformsFeatures.GetSelectedLandforms(selectedFeatures) : null;
            if (paintFeatures || paintBiomes)
                BeginSpeciesStroke();
            var tileSpecies = paintFeatures ? WorldComponent_TileSpecies.For(Find.World) : null;
            bool? desiredWaterCoverage = paintBiomes && selectedBiome != null && tile.Layer is SurfaceLayer
                ? BiomeWaterCoverage(selectedBiome) : null;
            foreach (var t in tmpTiles)
            {
                tilesInCurrentPaintOperation.Add(t);
                Tile tileData = Find.WorldGrid[t];
                bool terrainChanged = false;
                bool waterCoverageChanged = false;
                bool biomeChanged = paintBiomes && selectedBiome != null && tileData.PrimaryBiome != selectedBiome;
                if (paintFeatures || biomeChanged)
                    RememberLoadedMapPlants(tileData);
                if (biomeChanged)
                {
                    tileData.PrimaryBiome = selectedBiome;
                    terrainChanged = true;
                }
                if (desiredWaterCoverage.HasValue && tileData is SurfaceTile && tileData.WaterCovered != desiredWaterCoverage.Value)
                {
                    tileData.elevation = desiredWaterCoverage.Value ? 0f : 1f;
                    waterCoverageChanged = true;
                    terrainChanged = true;
                    changedWaterLayers.Add(t.Layer);
                }
                if (paintTerrain && selectedHilliness != Hilliness.Undefined && tileData.hilliness != selectedHilliness)
                {
                    tileData.hilliness = selectedHilliness;
                    tileData.hillinessLabelCached = null;
                    terrainChanged = true;
                }
                if (paintLandmarks && ModsConfig.OdysseyActive)
                {
                    if (Find.World.landmarks[t] != null)
                    {
                        Find.World.landmarks.RemoveLandmark(tileData.tile);
                    }
                    foreach (LandmarkDef landmarkDef in selectedLandmarks)
                    {
                        if (landmarkDef.IsValidTile(tileData.tile, tileData.Layer))
                        {
                            Find.World.landmarks.AddLandmark(landmarkDef, tileData.tile, tileData.Layer, true);
                        }
                        else
                        {
                            Messages.Message("WB_MapEditorLandmarkInvalidTile".Translate(landmarkDef.label), MessageTypeDefOf.RejectInput);
                        }
                    }
                }
                if (terrainChanged)
                    RecordTerrainChange(tileData, biomeChanged, waterCoverageChanged);
                tilesToDraw.Add(t);
            }
            if (paintFeatures)
            {
                bool editLandforms = GeologicalLandformsFeatures.CanEdit(Find.WorldGrid[tile]);
                foreach (var t in tmpTiles)
                {
                    var tileData = Find.WorldGrid[t];
                    if (!PaintTileFeatures(tileData, ordinaryFeatures, landforms is { Count: > 0 }, tileSpecies) || !editLandforms)
                        continue;
                    bool refreshTerrain = (paintBiomes || paintTerrain) &&
                        (refreshAllLandforms || changedTerrainTiles.Contains(t.tileId));
                    refreshAllLandforms |= GeologicalLandformsFeatures.ReplaceLandforms(tileData, landforms, refreshTerrain);
                }
            }
            PaintRockTypes(tmpTiles);
            if (!dragging)
            {
                FinishTerrainStroke();
            }
            update = true;
        }

        public static bool update;
        public void CopyTileProperties(PlanetTile tile)
        {
            Tile tileData = Find.WorldGrid[tile];
            selectedBiome = tileData.biome;
            selectedHilliness = tileData.hilliness;
            selectedLandmarks.Clear();
            if (ModsConfig.OdysseyActive)
            {
                Landmark landmark = Find.World.landmarks[tile];
                if (landmark != null)
                {
                    selectedLandmarks.Add(landmark.def);
                }
            }
            CopyFeatures(tileData);
            CopyRockTypes(tile);
        }

        private void DrawModeButton(ref float curY, Rect panelRect, float buttonHeight, float buttonSpacing, float iconSize, string texturePath, string label, MapEditingMode mode)
        {
            var buttonRect = new Rect(panelRect.x, curY, panelRect.width - 200f, buttonHeight);
            var iconRect = new Rect(buttonRect.x, buttonRect.y + (buttonHeight - iconSize) / 2, iconSize, iconSize);
            var labelRect = new Rect(iconRect.xMax + 5f, buttonRect.y, buttonRect.width - iconSize - 5f, buttonHeight);

            Widgets.DrawHighlightIfMouseover(buttonRect);
            if (currentMode == mode) Widgets.DrawHighlightSelected(buttonRect);
            GUI.DrawTexture(iconRect, ContentFinder<Texture2D>.Get(texturePath));
            Widgets.Label(labelRect, label);
            if (Widgets.ButtonInvisible(buttonRect))
            {
                CancelPendingSpeciesSelection();
                if (editingRoads || editingRivers)
                    CancelEditing();
                currentMode = mode;
            }
            curY += buttonHeight + buttonSpacing;
        }

        private void DrawDefListSection<T>(ref float curY, Rect panelRect, List<T> selectedDefs, ref T selectedEntry, ref Vector2 scrollPosition,
            TaggedString pickerTitle,
            System.Func<T, string> labelSelector, System.Func<IEnumerable<T>> allDefsSelector, System.Action<T> addAction, System.Action<T> removeAction) where T : Def
        {
            DrawEditorList(ref curY, panelRect, selectedDefs, ref selectedEntry, ref scrollPosition, labelSelector,
                () => OpenDefPicker(pickerTitle, allDefsSelector().Where(def => !selectedDefs.Contains(def)), addAction), removeAction);
        }

        private void DrawEditorList<T>(ref float curY, Rect panelRect, List<T> selectedDefs, ref T selectedEntry, ref Vector2 scrollPosition,
            System.Func<T, string> labelSelector, System.Action openPicker, System.Action<T> removeAction) where T : Def
        {
            var listRect = new Rect(panelRect.x, curY, panelRect.width - 20f, 100f);
            Widgets.DrawMenuSection(listRect);

            var viewRect = new Rect(0, 0, listRect.width - 16f, selectedDefs.Count * 24f);
            Widgets.BeginScrollView(listRect, ref scrollPosition, viewRect);
            float currentDefY = 0;
            for (int i = 0; i < selectedDefs.Count; i++)
            {
                var rowRect = new Rect(0, currentDefY, viewRect.width, 24f);
                Widgets.DrawHighlightIfMouseover(rowRect);
                if (EqualityComparer<T>.Default.Equals(selectedEntry, selectedDefs[i])) Widgets.DrawHighlightSelected(rowRect);
                Widgets.Label(new Rect(rowRect.x + 5f, rowRect.y, rowRect.width - 5f, rowRect.height), labelSelector(selectedDefs[i]));
                if (Widgets.ButtonInvisible(rowRect))
                {
                    selectedEntry = selectedDefs[i];
                }
                currentDefY += 24f;
            }
            Widgets.EndScrollView();
            curY += 100f + 5f;

            var buttonsRect = new Rect(panelRect.x, curY, panelRect.width - 20f, 24f);
            var removeButtonRect = new Rect(buttonsRect.xMax - 48f, buttonsRect.y, 24f, 24f);
            var addButtonRect = new Rect(buttonsRect.xMax - 24f, buttonsRect.y, 24f, 24f);

            if (selectedEntry != null && Widgets.ButtonImage(removeButtonRect, TexButton.Minus))
            {
                removeAction(selectedEntry);
                selectedEntry = default(T);
            }
            if (Widgets.ButtonImage(addButtonRect, TexButton.Plus))
            {
                openPicker();
            }
        }

        private void ShowRiverDefMenu()
        {
            var options = new List<FloatMenuOption>();

            foreach (var riverDef in DefDatabase<RiverDef>.AllDefs.OrderBy(r => r.label))
            {
                options.Add(new FloatMenuOption(riverDef.LabelCap, () => {
                    CancelEditing();
                    ClearBrushPreview();
                    selectedRiverDef = riverDef;
                    editingRivers = true;
                    Messages.Message("WB_RiverEditModeEntered".Translate(riverDef.LabelCap), MessageTypeDefOf.NeutralEvent);
                }));
            }

            Find.WindowStack.Add(new FloatMenu(options));
        }

        private void ShowRoadDefMenu()
        {
            var options = new List<FloatMenuOption>();

            foreach (var roadDef in DefDatabase<RoadDef>.AllDefs.OrderBy(r => r.label))
            {
                options.Add(new FloatMenuOption(roadDef.LabelCap, () => {
                    CancelEditing();
                    ClearBrushPreview();
                    selectedRoadDef = roadDef;
                    editingRoads = true;
                    Messages.Message("WB_RoadEditModeEntered".Translate(roadDef.LabelCap), MessageTypeDefOf.NeutralEvent);
                }));
            }

            Find.WindowStack.Add(new FloatMenu(options));
        }

        private void HandlePathEditing()
        {
            EventType eventType = Event.current.type;

            var windowUnderMouse = Find.WindowStack.GetWindowAt(UI.MousePositionOnUIInverted);
            if (windowUnderMouse == this || windowUnderMouse is FloatMenu)
            {
                if (!rightClickDragging)
                    ClearPathPreview();
                if (Event.current.rawType == EventType.MouseUp && Event.current.button == 1)
                {
                    rightClickDragging = false;
                    lastPreviewTile = PlanetTile.Invalid;
                }
                return;
            }
            var mouseTile = GenWorld.TileAt(UI.MousePositionOnUI);
            if (mouseTile.Valid && (mouseTile.Layer is not SurfaceLayer || mouseTile.Layer != PlanetLayer.Selected))
                mouseTile = PlanetTile.Invalid;
            if (pathStartTile.Valid && pathStartTile.Layer != PlanetLayer.Selected)
            {
                ClearPathPreview();
                pathStartTile = PlanetTile.Invalid;
            }

            if (eventType == EventType.MouseDown && Event.current.button == 1)
            {
                if (pathStartTile.Valid)
                {
                    ClearPathPreview();
                    pathStartTile = PlanetTile.Invalid;
                }

                if (mouseTile.Valid)
                {
                    rightClickDragging = true;
                    DeleteSegmentsAtTile(mouseTile);
                    lastPreviewTile = mouseTile;
                    Event.current.Use();
                }
                return;
            }

            if (eventType == EventType.MouseUp && Event.current.button == 1)
            {
                rightClickDragging = false;
                lastPreviewTile = PlanetTile.Invalid;
                Event.current.Use();
                return;
            }

            if (rightClickDragging && mouseTile.Valid && mouseTile != lastPreviewTile)
            {
                DeleteSegmentsAtTile(mouseTile);
                lastPreviewTile = mouseTile;
                Event.current.Use();
                return;
            }

            if (!rightClickDragging && pathStartTile.Valid && mouseTile.Valid &&
                mouseTile.Layer == pathStartTile.Layer && mouseTile != pathStartTile)
            {
                if (mouseTile != lastPreviewTile)
                {
                    previewPath = FindPathBetweenTiles(pathStartTile, mouseTile);
                    pathPreviewLayer = pathStartTile.Layer.GetLayer<WorldDrawLayer_SelectedTiles>();
                    pathPreviewLayer?.SetPathPreview(previewPath, selectedRoadDef, selectedRiverDef);
                    lastPreviewTile = mouseTile;
                }
            }
            else if (!rightClickDragging)
            {
                ClearPathPreview();
            }

            if (eventType == EventType.MouseDown && Event.current.button == 0)
            {
                if (!mouseTile.Valid)
                {
                    Event.current.Use();
                    return;
                }

                if (!pathStartTile.Valid)
                {
                    pathStartTile = mouseTile;
                    previewPath.Clear();
                    lastPreviewTile = PlanetTile.Invalid;
                }
                else
                {
                    if (previewPath.Count > 0)
                    {
                        bool changed;
                        if (editingRivers)
                        {
                            if (!TryPaintRiver(previewPath, out changed))
                            {
                                Event.current.Use();
                                return;
                            }
                        }
                        else
                        {
                            changed = CreatePathLinks(previewPath);
                        }
                        FinishTerrainStroke();
                        ClearPathPreview();
                        pathStartTile = mouseTile;

                        if (changed)
                            RegenerateActiveLayer(mouseTile);
                    }
                }

                Event.current.Use();
            }
        }

        private List<PlanetTile> FindPathBetweenTiles(PlanetTile start, PlanetTile end)
        {
            var path = new List<PlanetTile>();
            var layer = start.Layer;
            var neighbors = new List<PlanetTile>(6);

            var cameFrom = new Dictionary<PlanetTile, PlanetTile>();
            var frontier = new Queue<PlanetTile>();
            frontier.Enqueue(start);
            cameFrom[start] = PlanetTile.Invalid;

            while (frontier.Count > 0)
            {
                var current = frontier.Dequeue();

                if (current == end)
                {
                    var tile = end;
                    while (tile.Valid && tile != start)
                    {
                        path.Add(tile);
                        tile = cameFrom[tile];
                    }
                    path.Add(start);
                    path.Reverse();
                    return path;
                }

                layer.GetTileNeighbors(current, neighbors);

                foreach (var next in neighbors)
                {
                    if (!cameFrom.ContainsKey(next))
                    {
                        frontier.Enqueue(next);
                        cameFrom[next] = current;
                    }
                }
            }

            return path;
        }

        private bool CreatePathLinks(List<PlanetTile> path)
        {
            var surfaceLayer = (SurfaceLayer)path[0].Layer;
            bool changed = false;
            for (int i = 0; i < path.Count - 1; i++)
            {
                var fromTile = surfaceLayer[path[i]];
                var toTile = surfaceLayer[path[i + 1]];

                if (editingRivers)
                {
                    changed |= SetRiverLink(fromTile, toTile, selectedRiverDef);
                }
                else if (editingRoads)
                {
                    changed |= SetRoadLink(fromTile, toTile, selectedRoadDef);
                }
            }
            return changed;
        }

        private bool TryPaintRiver(List<PlanetTile> path, out bool changed)
        {
            var layer = (SurfaceLayer)path[0].Layer;
            changed = false;
            if (!TryPlanRiverFlow(layer, path, out var distances, out var rejectionKey))
            {
                Messages.Message(rejectionKey.Translate(), MessageTypeDefOf.RejectInput, historical: false);
                return false;
            }

            changed = CreatePathLinks(path);
            foreach (var (tile, distance) in distances)
                layer[tile].riverDist = distance;
            changed |= distances.Count != 0;
            foreach (var tile in path)
                changed |= RefreshRiverFeature(layer[tile]);

            if (changed && GeologicalLandformsFeatures.CanEdit(layer[path[0]]))
                refreshAllLandforms = true;
            return true;
        }

        private bool SetRiverLink(SurfaceTile from, SurfaceTile to, RiverDef river)
        {
            SurfaceTile.RiverLink? forward = river == null ? null : new SurfaceTile.RiverLink { neighbor = to.tile, river = river };
            SurfaceTile.RiverLink? reverse = river == null ? null : new SurfaceTile.RiverLink { neighbor = from.tile, river = river };
            bool changed = SetLink(ref from.potentialRivers, to.tile, forward, static link => link.neighbor);
            changed |= SetLink(ref to.potentialRivers, from.tile, reverse, static link => link.neighbor);
            return changed;
        }

        private bool SetRoadLink(SurfaceTile from, SurfaceTile to, RoadDef road)
        {
            SurfaceTile.RoadLink? forward = road == null ? null : new SurfaceTile.RoadLink { neighbor = to.tile, road = road };
            SurfaceTile.RoadLink? reverse = road == null ? null : new SurfaceTile.RoadLink { neighbor = from.tile, road = road };
            bool changed = SetLink(ref from.potentialRoads, to.tile, forward, static link => link.neighbor);
            changed |= SetLink(ref to.potentialRoads, from.tile, reverse, static link => link.neighbor);
            if (changed)
            {
                RecordTerrainChange(from, biomeChanged: false, waterCoverageChanged: false);
                RecordTerrainChange(to, biomeChanged: false, waterCoverageChanged: false);
            }
            return changed;
        }

        private static bool SetLink<T>(ref List<T> links, PlanetTile neighbor, T? desired, System.Func<T, PlanetTile> getNeighbor) where T : struct
        {
            bool retained = false;
            bool changed = false;
            if (links != null)
            {
                for (int i = links.Count - 1; i >= 0; i--)
                {
                    if (getNeighbor(links[i]) != neighbor)
                        continue;
                    if (!retained && desired.HasValue && EqualityComparer<T>.Default.Equals(links[i], desired.Value))
                    {
                        retained = true;
                        continue;
                    }
                    links.RemoveAt(i);
                    changed = true;
                }
            }
            if (desired.HasValue && !retained)
            {
                links ??= new List<T>();
                links.Add(desired.Value);
                return true;
            }
            if (changed && links.Count == 0)
                links = null;
            return changed;
        }

        public override void WindowUpdate()
        {
            base.WindowUpdate();
            if (previewPath.Count < 2 || pathPreviewLayer?.HasPathMesh == true || !WorldRendererUtility.WorldRendered ||
                pathStartTile.Layer != PlanetLayer.Selected)
                return;

            var layer = pathStartTile.Layer;
            Vector3 previous = layer.GetTileCenter(previewPath[0]);
            previous += previous.normalized * 0.08f + layer.Origin;
            for (int i = 1; i < previewPath.Count; i++)
            {
                Vector3 next = layer.GetTileCenter(previewPath[i]);
                next += next.normalized * 0.08f + layer.Origin;
                GenDraw.DrawWorldLineBetween(previous, next);
                previous = next;
            }
        }

        private void ClearPathPreview()
        {
            previewPath.Clear();
            pathPreviewLayer?.SetPathPreview(null, null, null);
            pathPreviewLayer = null;
            lastPreviewTile = PlanetTile.Invalid;
        }

        private void CancelEditing()
        {
            CancelPendingSpeciesSelection();
            FinishTerrainStroke();
            ClearPathPreview();
            pathStartTile = PlanetTile.Invalid;
            rightClickDragging = false;
            editingRoads = false;
            editingRivers = false;
            selectedRoadDef = null;
            selectedRiverDef = null;
        }

        private void DeleteSegmentsAtTile(PlanetTile tile)
        {
            var surfaceLayer = (SurfaceLayer)tile.Layer;
            var tileData = surfaceLayer[tile];

            if (editingRivers)
            {
                if (tileData.potentialRivers is { Count: > 0 })
                {
                    var neighbors = tileData.potentialRivers.Select(r => r.neighbor).ToList();

                    foreach (var neighbor in neighbors)
                    {
                        var neighborTile = surfaceLayer[neighbor];
                        SetRiverLink(tileData, neighborTile, null);
                    }

                    tileData.riverDist = 0;
                    RefreshRiverFeature(tileData);
                    foreach (var neighbor in neighbors)
                    {
                        var neighborTile = surfaceLayer[neighbor];
                        if (neighborTile.potentialRivers.NullOrEmpty())
                            neighborTile.riverDist = 0;
                        RefreshRiverFeature(neighborTile);
                    }
                    if (GeologicalLandformsFeatures.CanEdit(tileData))
                        refreshAllLandforms = true;
                    RegenerateActiveLayer(tile);
                }
            }
            else if (editingRoads)
            {
                if (tileData.potentialRoads is { Count: > 0 })
                {
                    var neighbors = tileData.potentialRoads.Select(r => r.neighbor).ToList();

                    foreach (var neighbor in neighbors)
                    {
                        var neighborTile = surfaceLayer[neighbor];
                        SetRoadLink(tileData, neighborTile, null);
                    }

                    RegenerateActiveLayer(tile);
                }
            }
        }

        private void RegenerateActiveLayer(PlanetTile tile)
        {
            if (editingRivers)
            {
                Find.World.renderer.GetLayer<WorldDrawLayer_Rivers>(tile.Layer)?.RegenerateNow();
            }
            else if (editingRoads)
            {
                Find.World.renderer.GetLayer<WorldDrawLayer_Roads>(tile.Layer)?.RegenerateNow();
            }
        }

        public override void Close(bool doCloseSound = true)
        {
            EndRockStroke();
            ExitPollutionBrush();

            base.Close(doCloseSound);
        }
    }
}
