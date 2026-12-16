using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace Worldbuilder
{
    public partial class Window_PopulationEditor
    {
        private sealed class XenotypeRow
        {
            internal readonly XenotypeDef Def;
            internal readonly float OriginalChance;
            internal int Percentage;
            internal string Buffer;
            internal string Label;

            internal XenotypeRow(XenotypeDef def, float chance)
            {
                Def = def;
                OriginalChance = float.IsFinite(chance) ? Mathf.Clamp01(chance) : 0f;
                Percentage = Mathf.RoundToInt(OriginalChance * 100f);
            }
        }

        private readonly List<XenotypeRow> xenotypes = new List<XenotypeRow>();
        private Vector2 scrollPosition;
        private bool preserveOriginalChances;
        private int totalPercentage;
        private string totalLabel;

        private void InitializeXenotypes(FactionPopulationData data)
        {
            if (data?.xenotypeChances != null)
            {
                foreach (var entry in data.xenotypeChances)
                {
                    if (entry?.xenotype != null)
                        xenotypes.Add(new XenotypeRow(entry.xenotype, entry.chance));
                }
            }
            else
            {
                var set = faction.def.xenotypeSet;
                var defaults = new List<XenotypeChance>();
                for (var i = 0; i < (set?.Count ?? 0); i++)
                {
                    var entry = set[i];
                    if (entry?.xenotype != null && entry.xenotype != XenotypeDefOf.Baseliner &&
                        float.IsFinite(entry.chance) && entry.chance >= 0f)
                        defaults.Add(entry);
                }

                var weight = defaults.Sum(entry => (double)entry.chance);
                var divisor = Math.Max(1d, weight);
                xenotypes.Add(new XenotypeRow(XenotypeDefOf.Baseliner, (float)Math.Max(0d, 1d - weight)));
                foreach (var entry in defaults)
                    xenotypes.Add(new XenotypeRow(entry.xenotype, (float)(entry.chance / divisor)));
            }

            preserveOriginalChances = Mathf.Approximately(xenotypes.Sum(row => row.OriginalChance), 1f);
            if (preserveOriginalChances)
                DistributePercentages(row => row.OriginalChance);
            UpdateXenotypeTotal();
        }

        private void DrawXenotypeEditor(Rect rect)
        {
            var listing = new Listing_Standard();
            listing.Begin(rect);
            var heading = listing.GetRect(Text.LineHeight);
            Widgets.Label(heading.LeftHalf(), "WB_PopEditor_Xenotypes".Translate());
            var oldAnchor = Text.Anchor;
            var oldColor = GUI.color;
            Text.Anchor = TextAnchor.UpperRight;
            GUI.color = totalPercentage == 100 ? Color.gray : Color.yellow;
            Widgets.Label(heading.RightHalf(), totalLabel);
            GUI.color = oldColor;
            Text.Anchor = oldAnchor;

            listing.Gap(4f);
            const float rowHeight = 32f;
            var scrollRect = listing.GetRect(rect.height - 132f);
            var view = new Rect(0f, 0f, scrollRect.width - 16f, xenotypes.Count * rowHeight);
            Widgets.BeginScrollView(scrollRect, ref scrollPosition, view);
            var first = Mathf.Max(0, Mathf.FloorToInt(scrollPosition.y / rowHeight));
            var end = Mathf.Min(xenotypes.Count, Mathf.CeilToInt((scrollPosition.y + scrollRect.height) / rowHeight));
            for (var i = end - 1; i >= first; i--)
                DrawXenotypeRow(i, new Rect(0f, i * rowHeight, view.width, rowHeight));
            Widgets.EndScrollView();

            listing.Gap(6f);
            var actions = listing.GetRect(30f);
            var balanceRect = actions.LeftHalf();
            balanceRect.xMax -= 3f;
            var addRect = actions.RightHalf();
            addRect.xMin += 3f;
            if (Widgets.ButtonText(balanceRect, "WB_PopEditor_BalanceTo100".Translate(), active: xenotypes.Count > 0))
            {
                DistributePercentages(row => row.Percentage);
                preserveOriginalChances = false;
                UpdateXenotypeTotal();
            }
            if (Widgets.ButtonText(addRect, "WB_PopEditor_AddNew".Translate()))
                OpenXenotypePicker();

            listing.Gap(6f);
            listing.Label("WB_PopEditor_XenotypeSaveWarning".Translate());
            listing.End();
        }

        private void DrawXenotypeRow(int index, Rect rect)
        {
            var row = xenotypes[index];
            if (index % 2 == 1)
                Widgets.DrawLightHighlight(rect);
            Widgets.DrawHighlightIfMouseover(rect);

            var icon = new Rect(rect.x + 4f, rect.y + 4f, 24f, 24f);
            var delete = new Rect(rect.xMax - 28f, icon.y, 24f, 24f);
            var percentSign = new Rect(delete.x - 18f, icon.y, 16f, 24f);
            var field = new Rect(percentSign.x - 58f, icon.y, 56f, 24f);
            var label = new Rect(icon.xMax + 6f, icon.y, field.x - icon.xMax - 10f, 24f);
            Widgets.DrawTextureFitted(icon, row.Def.Icon, 1f);
            row.Label ??= row.Def.LabelCap.ToString().Truncate(label.width);
            Widgets.Label(label, row.Label);
            TooltipHandler.TipRegion(label, row.Def.description);
            if (Widgets.ButtonImage(delete, TexButton.Delete))
            {
                xenotypes.RemoveAt(index);
                if (row.Percentage > 0 || row.OriginalChance > 0f)
                    preserveOriginalChances = false;
                UpdateXenotypeTotal();
                return;
            }

            var previous = row.Percentage;
            var previousText = row.Buffer;
            Widgets.TextFieldNumeric(field, ref row.Percentage, ref row.Buffer, 0f, 100f);
            if (row.Buffer.Length == 0)
                row.Percentage = 0;
            else if (row.Buffer != previousText && !int.TryParse(row.Buffer, out _))
                row.Buffer = row.Percentage.ToString();
            if (row.Percentage != previous)
            {
                preserveOriginalChances = false;
                UpdateXenotypeTotal();
            }
            Widgets.Label(percentSign, "%");
        }

        private void OpenXenotypePicker()
        {
            var selected = xenotypes.Select(row => row.Def).ToHashSet();
            Find.WindowStack.Add(new Window_DefPicker<XenotypeDef>(
                "WB_PopEditor_Xenotypes".Translate(),
                DefDatabase<XenotypeDef>.AllDefs.Where(def => !selected.Contains(def)),
                def => xenotypes.Add(new XenotypeRow(def, 0f)),
                "WB_DefPickerNoEntries".Translate(),
                new DefPickerPresentation<XenotypeDef>(iconGetter: def => def.Icon)));
        }

        private void DistributePercentages(Func<XenotypeRow, double> weight)
        {
            var total = xenotypes.Sum(weight);
            var remainders = new double[xenotypes.Count];
            var remaining = 100;
            for (var i = 0; i < xenotypes.Count; i++)
            {
                var row = xenotypes[i];
                var share = total > 0d ? weight(row) * 100d / total : 100d / xenotypes.Count;
                row.Percentage = (int)Math.Floor(share);
                remainders[i] = share - row.Percentage;
                remaining -= row.Percentage;
            }

            foreach (var i in Enumerable.Range(0, xenotypes.Count).OrderByDescending(i => remainders[i]).Take(remaining))
                xenotypes[i].Percentage++;
            foreach (var row in xenotypes)
                row.Buffer = row.Percentage.ToString();
        }

        private void UpdateXenotypeTotal()
        {
            totalPercentage = xenotypes.Sum(row => row.Percentage);
            totalLabel = "WB_PopEditor_XenotypesTotal".Translate(totalPercentage + "%");
        }

        private List<ExposableXenotypeChance> XenotypeChancesToSave()
        {
            var result = new List<ExposableXenotypeChance>();
            foreach (var row in xenotypes)
            {
                var chance = preserveOriginalChances ? row.OriginalChance : row.Percentage / 100f;
                if (chance > 0f)
                    result.Add(new ExposableXenotypeChance(row.Def, chance));
            }
            return result;
        }
    }
}
