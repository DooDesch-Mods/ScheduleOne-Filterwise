using System;
using Filterwise.Picker;
using HarmonyLib;
using Il2CppScheduleOne.UI.Items;

namespace Filterwise.Patches
{
    // One class per target: a Harmony patch class is all or nothing, and a target that fails to patch must not take
    // the others down with it.

    /// <summary>
    /// The picker's seam. <c>OpenSearch</c> has one caller, <c>AddClicked</c> (ScheduleOne.UI.Items/
    /// FilterConfigPanel.cs:335-339; IL2CPP CallerCount 1), and every filterable slot reaches that one window, so this
    /// is the only hook the picker needs. Vanilla's body still runs: it opens the search container, registers its
    /// UIScreen and clears the query (:546-557), which keeps Escape and the close logic vanilla's.
    /// </summary>
    [HarmonyPatch(typeof(FilterConfigPanel), nameof(FilterConfigPanel.OpenSearch))]
    internal static class Fw_FilterConfigPanel_OpenSearch_Patch
    {
        private static void Prefix(FilterConfigPanel __instance)
        {
            try { PickerController.BeforeOpenSearch(__instance); }
            catch (Exception e) { Core.Log.Error("OpenSearch prefix failed; the game's item window opens: " + e); }
        }

        private static void Postfix(FilterConfigPanel __instance)
        {
            try { PickerController.AfterOpenSearch(__instance); }
            catch (Exception e) { Core.Log.Error("OpenSearch postfix failed; the game's item window stays: " + e); }
        }
    }

    /// <summary>
    /// Holds back the game's item grid, which instantiates one prefab per filterable item from <c>Start</c> and on
    /// every open of the filter window (FilterConfigPanel.cs:156-159, :229, :271-293). It is built only when the
    /// game's window has to open. Only while the OpenSearch hook is in place: without it, holding the grid back would
    /// leave the game's window empty.
    /// </summary>
    [HarmonyPatch(typeof(FilterConfigPanel), nameof(FilterConfigPanel.UpdateSearch))]
    internal static class Fw_FilterConfigPanel_UpdateSearch_Patch
    {
        private static bool? _hooked;
        private static bool _announced;

        private static bool Prefix()
        {
            try
            {
                if (PickerController.AllowVanillaGrid || !PickerController.Enabled) return true;
                if (!OpenSearchHooked()) return true;
                PickerController.VanillaGridSuppressed++;
                if (!_announced)
                {
                    _announced = true;
                    Core.Log.Msg("The game's item grid is held back; it is built only when the game's own item window has to open.");
                }
                return false;
            }
            catch (Exception e)
            {
                Core.Log.Error("UpdateSearch prefix failed; the game builds its item grid: " + e);
                return true;
            }
        }

        private static bool OpenSearchHooked()
        {
            if (_hooked.HasValue) return _hooked.Value;
            bool ok = false;
            try
            {
                var target = AccessTools.Method(typeof(FilterConfigPanel), nameof(FilterConfigPanel.OpenSearch));
                var info = target != null ? HarmonyLib.Harmony.GetPatchInfo(target) : null;
                if (info != null)
                    foreach (var p in info.Prefixes)
                        if (p.PatchMethod != null && p.PatchMethod.DeclaringType == typeof(Fw_FilterConfigPanel_OpenSearch_Patch)) { ok = true; break; }
            }
            catch (Exception e) { Core.Log.Warning("Could not check the OpenSearch hook; the game's item grid is built as usual: " + e.Message); }

            if (!ok) Core.Log.Warning("The OpenSearch hook could not be confirmed, so the game's item grid is built as usual.");
            _hooked = ok;
            return ok;
        }
    }

    /// <summary>
    /// Escape and the window's own close both go through <c>CloseSearch</c> (FilterConfigPanel.cs:161-179, :248-269).
    /// The picker leaves with it. One of vanilla's five calls is compiled away in IL2CPP (the
    /// wrapper reports CallerCount 4), which <see cref="PickerController.Tick"/> catches.
    /// </summary>
    [HarmonyPatch(typeof(FilterConfigPanel), nameof(FilterConfigPanel.CloseSearch))]
    internal static class Fw_FilterConfigPanel_CloseSearch_Patch
    {
        private static void Postfix()
        {
            try { PickerController.OnVanillaSearchClosed(); }
            catch (Exception e) { Core.Log.Error("CloseSearch postfix failed: " + e); }
        }
    }

    /// <summary>
    /// The window closes itself on a mouse-up outside its own rect (FilterConfigPanel.cs:181-209), also when the press
    /// began inside, such as a scrollbar drag that ends beside the window. That one mouse-up is held back.
    /// </summary>
    [HarmonyPatch(typeof(FilterConfigPanel), "Update")]
    internal static class Fw_FilterConfigPanel_Update_Patch
    {
        private static bool Prefix() => !PickerController.HoldBackOutsideClick();
    }

    /// <summary>The window redraws its list on every change of the filter (FilterConfigPanel.cs:228, :450); the picker's
    /// ticks follow.</summary>
    [HarmonyPatch(typeof(FilterConfigPanel), nameof(FilterConfigPanel.RefreshDisplay))]
    internal static class Fw_FilterConfigPanel_RefreshDisplay_Patch
    {
        private static void Postfix() => PickerController.OnFilterChanged();
    }

    /// <summary>
    /// Diagnosis only. When Add was clicked and neither the picker nor the game's search opened, another mod's patch
    /// on the Add button took the click before <c>OpenSearch</c> ran.
    /// </summary>
    [HarmonyPatch(typeof(FilterConfigPanel), nameof(FilterConfigPanel.AddClicked))]
    internal static class Fw_FilterConfigPanel_AddClicked_Patch
    {
        private static bool _warned;

        private static void Postfix(FilterConfigPanel __instance)
        {
            try
            {
                if (PickerController.IsOpen) return;
                bool vanillaOpen = __instance.SearchContainer != null && __instance.SearchContainer.gameObject.activeSelf;
                if (vanillaOpen) return;
                PickerController.LastRoute = "other mod";
                PickerController.LastReason = "another mod's patch on the Add button took the click";
                if (_warned) return;
                _warned = true;
                Core.Log.Warning("Add was clicked, but neither the picker nor the game's item window opened: another mod's patch on the Add button took the click (Clipwise does this up to its Filterwise-aware release).");
            }
            catch (Exception e) { Core.Log.Warning("AddClicked check failed: " + e.Message); }
        }
    }
}
