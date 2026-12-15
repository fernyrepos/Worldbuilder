using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Worldbuilder;

[StaticConstructorOnStartup]
internal static class MyMapsButton
{
    private static readonly FieldInfo handledByExternalMod;
    private static readonly Action<Page_CreateWorldParams> openBrowser;
    private static readonly Func<bool> hasPending;

    internal static bool Available { get; private set; }

    static MyMapsButton()
    {
        if (!ModsConfig.IsActive("HoloceneHorror.MyMaps"))
            return;

        const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
        var type = AccessTools.TypeByName("MyMaps.Patch_Page_CreateWorldParams_DoWindowContents");
        var field = type?.GetField("HandledByExternalMod", flags);
        var open = type?.GetMethod("OpenBrowserFromCreateWorld", flags, [typeof(Page_CreateWorldParams)]);
        if (field?.FieldType != typeof(bool) || field.IsInitOnly || field.IsLiteral ||
            open?.ReturnType != typeof(void) || open.ContainsGenericParameters)
        {
            Log.Warning("Worldbuilder: My Maps does not expose its button API. Leaving button placement to My Maps.");
            return;
        }

        openBrowser = open.CreateDelegate<Action<Page_CreateWorldParams>>();
        handledByExternalMod = field;
        var pending = type.Assembly.GetType("MyMaps.MyMapsSession")?.GetProperty("HasPending", flags)?.GetMethod;
        if (pending?.ReturnType == typeof(bool) && pending.GetParameters().Length == 0)
            hasPending = pending.CreateDelegate<Func<bool>>();
    }

    internal static void SetHandled(bool handled)
    {
        if (handledByExternalMod == null || Available == handled)
            return;
        if (handled && (bool)handledByExternalMod.GetValue(null))
            return;

        handledByExternalMod.SetValue(null, handled);
        Available = handled;
    }

    internal static void DrawButton(Page_CreateWorldParams page, Rect rect)
    {
        bool ready = hasPending?.Invoke() == true;
        using (new TextBlock(ready ? new Color(0.66f, 1f, 0.74f) : GUI.color))
        {
            if (!Widgets.ButtonText(rect, (ready ? "MM_MyMapsReady" : "MM_MyMaps").Translate()))
                return;
        }
        openBrowser(page);
    }
}
