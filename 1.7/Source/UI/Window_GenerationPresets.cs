using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace Worldbuilder;

internal sealed class Window_GenerationPresets : Window
{
    private const float RowHeight = 32f;
    private readonly Page_CreateWorldParams page;
    private readonly List<string> visibleNames = new();
    private List<string> names;
    private string listError;
    private string selected;
    private string search = "";
    private Vector2 scroll;

    internal Window_GenerationPresets(Page_CreateWorldParams page)
    {
        this.page = page;
        doCloseX = true;
        absorbInputAroundWindow = true;
        draggable = true;
        resizeable = true;
        forcePause = true;
    }

    public override Vector2 InitialSize => new(500f, 560f);

    public override void PreOpen()
    {
        base.PreOpen();
        RefreshNames();
    }

    public override void DoWindowContents(Rect inRect)
    {
        Text.Font = GameFont.Medium;
        Widgets.Label(new Rect(0f, 0f, inRect.width, RowHeight), "WB_GenerationPresets".Translate());
        Text.Font = GameFont.Small;

        var section = new Rect(0f, 42f, inRect.width, inRect.height - 86f);
        Widgets.DrawMenuSection(section);
        var inner = section.ContractedBy(8f);
        var label = new Rect(inner.x, inner.y + 4f, 62f, 28f);
        Widgets.Label(label, "WB_DefPickerSearch".Translate());
        var field = new Rect(label.xMax + 2f, inner.y, inner.width - label.width - 2f, 28f);
        string newSearch = Widgets.TextField(field, search);
        if (newSearch != search)
        {
            search = newSearch;
            scroll = Vector2.zero;
            FilterNames();
        }

        var rows = new Rect(inner.x, field.yMax + 8f, inner.width, inner.yMax - field.yMax - 8f);
        if (rows.height > 0f)
        {
            if (listError != null)
                Widgets.Label(rows, listError);
            else if (visibleNames.Count == 0)
                Widgets.Label(rows, (names.Count == 0 ? "WB_NoPresetsFound" : "WB_DefPickerNoMatches").Translate());
            else
                DrawRows(rows);
        }

        float half = (inRect.width - 8f) / 2f;
        var save = new Rect(0f, inRect.yMax - 36f, half, 36f);
        var load = new Rect(save.xMax + 8f, save.y, half, save.height);
        if (ActionButton(save, "Save".Translate(), listError == null))
            Find.WindowStack.Add(new NameDialog(this));
        if (ActionButton(load, "Load".Translate(), selected != null))
            LoadSelected();
    }

    private static bool ActionButton(Rect rect, string label, bool active)
    {
        var oldColor = GUI.color;
        if (!active)
            GUI.color = Color.gray;
        bool clicked = Widgets.ButtonText(rect, label, doMouseoverSound: active, active: active);
        GUI.color = oldColor;
        return clicked;
    }

    public override void OnAcceptKeyPressed()
    {
        Event.current.Use();
        if (selected != null)
            LoadSelected();
    }

    private void DrawRows(Rect area)
    {
        float height = visibleNames.Count * RowHeight;
        scroll.y = Mathf.Clamp(scroll.y, 0f, Mathf.Max(0f, height - area.height));
        var view = new Rect(0f, 0f, area.width - 16f, Mathf.Max(area.height, height));
        Widgets.BeginScrollView(area, ref scroll, view);
        int first = Mathf.Max(0, Mathf.FloorToInt(scroll.y / RowHeight));
        int end = Mathf.Min(visibleNames.Count, Mathf.CeilToInt((scroll.y + area.height) / RowHeight));
        for (int i = first; i < end; i++)
        {
            string name = visibleNames[i];
            var row = new Rect(0f, i * RowHeight, view.width, RowHeight - 2f);
            if (name == selected)
                Widgets.DrawHighlightSelected(row);
            else if (i % 2 == 1)
                Widgets.DrawLightHighlight(row);
            Widgets.DrawHighlightIfMouseover(row);

            var trash = new Rect(row.xMax - 26f, row.y + 3f, 24f, 24f);
            var entry = new Rect(row.x, row.y, trash.x - row.x, row.height);
            var label = entry.ContractedBy(4f);
            string displayName = GenText.Truncate(name, label.width);
            Widgets.Label(label, displayName);
            if (displayName != name)
                TooltipHandler.TipRegion(entry, name);
            TooltipHandler.TipRegion(trash, "Delete".Translate());
            if (Widgets.ButtonImage(trash, TexButton.Delete))
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("ConfirmDelete".Translate(name),
                    () => Delete(name), destructive: true));
            else if (Widgets.ButtonInvisible(entry))
                selected = name;
        }
        Widgets.EndScrollView();
    }

    private void RefreshNames()
    {
        GenerationPresetFiles.TryList(out names, out listError);
        FilterNames();
    }

    private void FilterNames()
    {
        visibleNames.Clear();
        if (listError == null)
        {
            string term = search.Trim();
            foreach (string name in names)
                if (name.Contains(term, StringComparison.OrdinalIgnoreCase))
                    visibleNames.Add(name);
        }
        if (selected != null && !visibleNames.Contains(selected))
            selected = null;
    }

    private void LoadSelected()
    {
        if (!GenerationPresetFiles.TryLoad(selected, out var preset, out string error))
        {
            Messages.Message(error, MessageTypeDefOf.RejectInput, false);
            RefreshNames();
            return;
        }
        var result = preset.Apply(page);
        if (!result.Accepted)
        {
            Messages.Message(result.Reason, MessageTypeDefOf.RejectInput, false);
            return;
        }
        Close();
    }

    private void Delete(string name)
    {
        if (!GenerationPresetFiles.TryDelete(name, out string error))
            Messages.Message(error, MessageTypeDefOf.RejectInput, false);
        RefreshNames();
    }

    private bool Save(string name, bool saveSeed)
    {
        if (!GenerationPresetFiles.TrySave(name, GenerationPreset.Capture(page, saveSeed), out string error))
        {
            Messages.Message(error, MessageTypeDefOf.RejectInput, false);
            return false;
        }
        if (!name.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase))
            search = "";
        selected = name;
        RefreshNames();
        scroll.y = Mathf.Max(0, visibleNames.IndexOf(name)) * RowHeight;
        return true;
    }

    private sealed class NameDialog : Window
    {
        private readonly Window_GenerationPresets owner;
        private string name = "";
        private bool saveSeed;
        private bool focused;

        internal NameDialog(Window_GenerationPresets owner)
        {
            this.owner = owner;
            doCloseX = true;
            absorbInputAroundWindow = true;
            forcePause = true;
        }

        public override Vector2 InitialSize => new(390f, 218f);

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, 0f, inRect.width, 32f), "WB_SavePreset".Translate());
            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(0f, 38f, inRect.width, 24f), "WB_GenerationPresetName".Translate());
            const string control = "WorldbuilderGenerationPresetName";
            GUI.SetNextControlName(control);
            name = Widgets.TextField(new Rect(0f, 62f, inRect.width, 30f), name);
            if (!focused)
            {
                UI.FocusControl(control, this);
                focused = true;
            }
            Widgets.CheckboxLabeled(new Rect(0f, 100f, inRect.width, 26f),
                "WB_GenerationPresetSaveSeed".Translate(), ref saveSeed, placeCheckboxNearText: true);
            float half = (inRect.width - 8f) / 2f;
            var cancel = new Rect(0f, inRect.yMax - 36f, half, 36f);
            if (Widgets.ButtonText(cancel, "Cancel".Translate()))
                Close();
            var save = new Rect(cancel.xMax + 8f, cancel.y, half, cancel.height);
            if (ActionButton(save, "Save".Translate(), !string.IsNullOrWhiteSpace(name)))
                Submit();
        }

        public override void OnAcceptKeyPressed()
        {
            Event.current.Use();
            Submit();
        }

        private void Submit()
        {
            string trimmed = name.Trim();
            if (trimmed.Length > 0 && owner.Save(trimmed, saveSeed))
                Close();
        }
    }
}
