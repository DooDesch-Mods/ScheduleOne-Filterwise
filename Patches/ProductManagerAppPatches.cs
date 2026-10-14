using System;
using Filterwise.Products;
using HarmonyLib;
using PMApp = Il2CppScheduleOne.UI.Phone.ProductManagerApp.ProductManagerApp;

namespace Filterwise.Patches
{
    // One class per target, like the filter window's patches: a Harmony patch class is all or nothing.
    // The three hooks of DESIGN.md section 3, "Products integration hooks". Each only reads the app and hands over to
    // ProductsController; vanilla's body always runs in full.

    /// <summary>Every entry exists after vanilla's Start (ScheduleOne.UI.Phone.ProductManagerApp/ProductManagerApp.cs:44-62).</summary>
    [HarmonyPatch(typeof(PMApp), nameof(PMApp.Start))]
    internal static class Fw_ProductManagerApp_Start_Patch
    {
        private static void Postfix(PMApp __instance)
        {
            try { ProductsController.OnAppStarted(__instance); }
            catch (Exception e) { Core.Log.Error("ProductManagerApp.Start postfix failed; the Products app stays as the game built it: " + e); }
        }
    }

    /// <summary>Opening the app re-reads listing state (ProductManagerApp.cs:168-185); the filter is applied after it.</summary>
    [HarmonyPatch(typeof(PMApp), nameof(PMApp.SetOpen))]
    internal static class Fw_ProductManagerApp_SetOpen_Patch
    {
        private static void Postfix(PMApp __instance, bool open)
        {
            try { ProductsController.OnAppSetOpen(__instance, open); }
            catch (Exception e) { Core.Log.Error("ProductManagerApp.SetOpen postfix failed; the Products filters may be out of date until the next change: " + e); }
        }
    }

    /// <summary>A newly discovered product gets an entry here (ProductManagerApp.cs:80-90) and must get the filter too.</summary>
    [HarmonyPatch(typeof(PMApp), nameof(PMApp.CreateEntry))]
    internal static class Fw_ProductManagerApp_CreateEntry_Patch
    {
        private static void Postfix()
        {
            try { ProductsController.OnEntryCreated(); }
            catch (Exception e) { Core.Log.Error("ProductManagerApp.CreateEntry postfix failed: " + e); }
        }
    }
}
