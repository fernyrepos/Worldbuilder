using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace Worldbuilder
{
    public static partial class Page_CreateWorldParams_DoWindowContents_Patch
    {
        [System.ThreadStatic]
        private static GameFont? populationListFont;
        [System.ThreadStatic]
        private static TextAnchor populationListAnchor;

        private static void DrawFactionSelection(
            Page_CreateWorldParams page,
            Rect rect)
        {
            var previousFloatMenu = Find.WindowStack.FloatMenu;
            var previousScope = populationListFont;
            var previousScopeAnchor = populationListAnchor;
            var listFont = Text.Font;
            var listAnchor = Text.Anchor;
            bool clipAtFooter = MyMapsButton.Available;
            if (clipAtFooter)
            {
                // Vanilla reserves one text line below Add in addition to its measured warnings.
                var content = new Rect(0f, 0f, rect.width, rect.height + Text.LineHeight);
                Widgets.BeginGroup(rect);
                rect = content;
            }
            populationListFont = listFont;
            populationListAnchor = listAnchor;
            try
            {
                Text.Font = GameFont.Medium;
                WorldFactionsUIUtility.DoWindowContents(rect, page.factions, true);
            }
            finally
            {
                populationListFont = previousScope;
                populationListAnchor = previousScopeAnchor;
                Text.Font = listFont;
                Text.Anchor = listAnchor;
                if (clipAtFooter)
                    Widgets.EndGroup();
            }

            var openedFloatMenu = Find.WindowStack.FloatMenu;
            if (openedFloatMenu == null ||
                ReferenceEquals(openedFloatMenu, previousFloatMenu))
            {
                return;
            }

            Find.WindowStack.TryRemove(
                openedFloatMenu,
                doCloseSound: false);
            OpenFactionPicker(page.factions);
        }

        private static void OpenFactionPicker(List<FactionDef> factions)
        {
            FactionDefPicker.Open(
                faction =>
                {
                    if (CanAddFaction(faction, factions))
                    {
                        factions.Add(faction);
                    }
                },
                faction => CanAddFaction(faction, factions),
                faction => factions.Count(
                    selectedFaction => selectedFaction == faction),
                closeOnSelect: false);
        }

        private static AcceptanceReport CanAddFaction(
            FactionDef faction,
            List<FactionDef> factions)
        {
            if (factions.Count(
                    selectedFaction => selectedFaction == faction) >=
                faction.maxConfigurableAtWorldCreation)
            {
                return "MaxFactionsForType"
                    .Translate(faction.maxConfigurableAtWorldCreation)
                    .ToString()
                    .UncapitalizeFirst();
            }

            return true;
        }

        [HarmonyPatch(typeof(WorldFactionsUIUtility), nameof(WorldFactionsUIUtility.DoWindowContents))]
        private static class PopulationHeading
        {
            [HarmonyPostfix, HarmonyInfix("Factions")]
            private static void ReplaceKey(ref string __result)
            {
                if (populationListFont.HasValue)
                {
                    __result = "WB_Population";
                    Text.Anchor = TextAnchor.UpperCenter;
                }
            }

            // The second read reserves the heading height above the faction rows.
            [HarmonyPostfix, HarmonyInfix(typeof(Text), nameof(Text.LineHeight), InnerTargetKind.Getter, Positions = new[] { 2 })]
            private static void RestoreListFont()
            {
                if (populationListFont is GameFont font)
                {
                    Text.Font = font;
                    Text.Anchor = populationListAnchor;
                }
            }
        }
    }
}
