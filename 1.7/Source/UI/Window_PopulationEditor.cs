using RimWorld;
using System.Linq;
using UnityEngine;
using Verse;

namespace Worldbuilder
{
    [HotSwappable]
    public partial class Window_PopulationEditor : Window
    {
        private readonly Faction faction;
        private string tempSingular;
        private string tempPlural;
        private string tempLeaderTitle;
        private TechLevel tempTechLevel;
        private Ideo tempIdeo;
        private int tempGoodwill;
        private bool tempPermanentEnemy;
        private bool tempDisableMemeRequirements;
        private bool tempForceXenotypeOverride;
        public override Vector2 InitialSize => new Vector2(750f, 650f);

        public Window_PopulationEditor(Faction faction)
        {
            this.faction = faction;
            InitializeTempValues();

            doCloseX = true;
            forcePause = true;
            closeOnClickedOutside = true;
            absorbInputAroundWindow = true;
        }

        private void InitializeTempValues()
        {
            var data = faction.GetPopulationData();

            if (ModsConfig.BiotechActive)
            {
                InitializeXenotypes(data);
            }

            tempSingular = data?.pawnSingular ?? faction.def.pawnSingular;
            tempPlural = data?.pawnsPlural ?? faction.def.pawnsPlural;
            tempLeaderTitle = data?.leaderTitle ?? faction.LeaderTitle;
            tempTechLevel = data?.techLevel ?? faction.def.techLevel;
            tempIdeo = faction.ideos?.PrimaryIdeo;
            tempGoodwill = faction.IsPlayer ? 0 : faction.PlayerGoodwill;
            tempPermanentEnemy = data?.permanentEnemy ?? faction.def.permanentEnemy;
            tempDisableMemeRequirements = data?.disableMemeRequirements ?? false;
            tempForceXenotypeOverride = data?.forceXenotypeOverride ?? false;
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width, 30f), "WB_EditPopulation".Translate() + ": " + faction.Name);
            Text.Font = GameFont.Small;

            var mainRect = new Rect(inRect.x, inRect.y + 40f, inRect.width, inRect.height - 95f);
            Widgets.DrawMenuSection(mainRect);

            var leftRect = new Rect(mainRect.x + 15, mainRect.y + 15, 300, mainRect.height - 30);
            var rightRect = new Rect(leftRect.xMax + 15, mainRect.y + 15, mainRect.width - leftRect.width - 45, mainRect.height - 30);
            if (ModsConfig.BiotechActive)
            {
                DrawXenotypeEditor(leftRect);
            }
            DrawDetailsEditor(rightRect);

            var bottomRect = new Rect(inRect.x, inRect.yMax - 35f, inRect.width, 35f);

            if (Widgets.ButtonText(new Rect(bottomRect.x, bottomRect.y, 150f, bottomRect.height), "Cancel".Translate()))
            {
                Close();
            }

            if (Widgets.ButtonText(new Rect(bottomRect.xMax - 150f, bottomRect.y, 150f, bottomRect.height), "Save".Translate()))
            {
                Save();
            }
        }

        private void DrawDetailsEditor(Rect rect)
        {
            var listing = new Listing_Standard();
            listing.Begin(rect);

            var singularLabelRect = listing.GetRect(24f);
            Widgets.Label(singularLabelRect, "WB_PopEditor_SingularMember".Translate());
            var singularFieldRect = listing.GetRect(30f);
            tempSingular = Widgets.TextField(singularFieldRect, tempSingular);

            var pluralLabelRect = listing.GetRect(24f);
            Widgets.Label(pluralLabelRect, "WB_PopEditor_PluralMember".Translate());
            var pluralFieldRect = listing.GetRect(30f);
            tempPlural = Widgets.TextField(pluralFieldRect, tempPlural);

            var leaderTitleLabelRect = listing.GetRect(24f);
            Widgets.Label(leaderTitleLabelRect, "WB_PopEditor_LeaderTitle".Translate());
            var leaderTitleFieldRect = listing.GetRect(30f);
            tempLeaderTitle = Widgets.TextField(leaderTitleFieldRect, tempLeaderTitle);
            listing.Gap();
            if (listing.ButtonTextLabeled("WB_PopEditor_TechLevel".Translate(), tempTechLevel.ToStringHuman().CapitalizeFirst()))
            {
                Find.WindowStack.Add(new FloatMenu(System.Enum.GetValues(typeof(TechLevel))
                    .Cast<TechLevel>()
                    .Where(t => t != TechLevel.Undefined)
                    .Select(t => new FloatMenuOption(t.ToStringHuman().CapitalizeFirst(), () => tempTechLevel = t))
                    .ToList()));
            }

            if (ModsConfig.IdeologyActive)
            {
                if (listing.ButtonTextLabeled("WB_PopEditor_Ideoligion".Translate(), tempIdeo?.name ?? "None".Translate()))
                {
                    Find.WindowStack.Add(new FloatMenu(Find.IdeoManager.IdeosListForReading
                        .OrderBy(i => i.name)
                        .Select(i => new FloatMenuOption(i.name, () => tempIdeo = i))
                        .ToList()));
                }
            }

            listing.Label("WB_PopEditor_Relations".Translate() + ": " + tempGoodwill);
            tempGoodwill = (int)listing.Slider(tempGoodwill, -100, 100);

            listing.CheckboxLabeled("WB_PopEditor_PermanentEnemy".Translate(), ref tempPermanentEnemy);
            listing.Gap(6f);

            var originalColor = GUI.color;

            if (ModsConfig.IdeologyActive)
            {
                listing.CheckboxLabeled("WB_PopEditor_DisablePreferences".Translate(), ref tempDisableMemeRequirements);
                GUI.color = Color.gray;
                Text.Font = GameFont.Tiny;
                listing.Label("WB_PopEditor_DisablePreferencesDesc".Translate());
                Text.Font = GameFont.Small;
                GUI.color = originalColor;
                listing.Gap(6f);
            }

            if (ModsConfig.BiotechActive)
            {
                listing.CheckboxLabeled("WB_PopEditor_ForceXenotype".Translate(), ref tempForceXenotypeOverride);
                GUI.color = Color.gray;
                Text.Font = GameFont.Tiny;
                listing.Label("WB_PopEditor_ForceXenotypeDesc".Translate());
                Text.Font = GameFont.Small;
                GUI.color = originalColor;
            }

            listing.End();
        }

        private void Save()
        {
            if (ModsConfig.BiotechActive && totalPercentage != 100)
            {
                Messages.Message("WB_XenotypeTotalError".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }

            var popData = faction.GetPopulationData() ?? new FactionPopulationData();

            popData.pawnSingular = tempSingular;
            popData.pawnsPlural = tempPlural;
            popData.leaderTitle = tempLeaderTitle;
            popData.techLevel = tempTechLevel;
            popData.permanentEnemy = tempPermanentEnemy;
            popData.disableMemeRequirements = tempDisableMemeRequirements;
            if (ModsConfig.BiotechActive)
            {
                popData.forceXenotypeOverride = tempForceXenotypeOverride;
                popData.xenotypeChances = XenotypeChancesToSave();
            }

            faction.SetPopulationData(popData);

            World_ExposeData_Patch.ApplyPopulationCustomization(faction.def, popData);

            if (faction.ideos != null && tempIdeo != null)
                faction.ideos.SetPrimary(tempIdeo);

            if (!faction.IsPlayer)
            {
                int goodwillDiff = tempGoodwill - faction.PlayerGoodwill;
                if (goodwillDiff != 0)
                    faction.TryAffectGoodwillWith(Faction.OfPlayer, goodwillDiff, canSendMessage: false);
            }

            Messages.Message("WB_PopulationSaveSuccess".Translate(faction.Name), MessageTypeDefOf.PositiveEvent);
            Close();
        }
    }
}
