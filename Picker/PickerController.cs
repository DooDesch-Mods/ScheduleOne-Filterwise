using System;
using System.Collections.Generic;
using System.Diagnostics;
using Filterwise.Catalogue;
using Il2CppScheduleOne.ItemFramework;
using Il2CppScheduleOne.UI.Items;
using GameInput = Il2CppScheduleOne.GameInput;

namespace Filterwise.Picker
{
    /// <summary>
    /// Runs one open of the picker for the storage filter window: decides which window opens, holds the session, and
    /// writes the result to the slot.
    ///
    /// Contract with the window: the picker opens where vanilla's <c>OpenSearch</c> runs and lets that method finish,
    /// so the search container, its UIScreen and the Escape handling stay vanilla's
    /// (ScheduleOne.UI.Items/FilterConfigPanel.cs:161-179, :546-567). The vanilla grid is hidden, not removed. The
    /// picker ends in exactly one of two ways: Apply hands the complete item list to <c>ItemSlot.SetPlayerFilter</c>
    /// once, with type and allowed qualities copied from the filter as it is (<c>SlotFilter.Clone</c>,
    /// ScheduleOne.ItemFramework/SlotFilter.cs:62-70); anything else - Cancel, Escape, the window closing - writes
    /// nothing.
    /// </summary>
    internal static class PickerController
    {
        /// <summary>When false the game's own window opens. Switched from the dev console.</summary>
        internal static bool Enabled = true;

        private static PickerSession _session;
        private static PickerWindow _window;
        private static FilterConfigPanel _panel;
        private static ItemSlot _slot;
        private static IntPtr _slotPtr;
        private static PickerSession _preparedSession;
        private static PickerWindow _preparedWindow;
        private static bool _closingOurselves;

        // Vanilla state the picker changes while it is up, put back on close.
        private static CanvasGroup _hiddenGroup;
        private static bool _addedGroup;
        private static float _groupAlpha;
        private static bool _groupBlocks;
        private static bool _groupInteractable;
        private static bool _searchInputWasEnabled;
        private static bool _searchInputTouched;

        // Bypass for the UpdateSearch suppression: true while the game's own grid is wanted.
        internal static bool AllowVanillaGrid;

        // For the state command and the log.
        internal static string LastRoute = "none";
        internal static string LastReason = "the picker has not opened yet";
        internal static string LastApply = "none";
        internal static double LastOpenMs;
        internal static int Opens;
        internal static int VanillaGridSuppressed;

#if DEBUG
        /// <summary>One-shot test route: "fail" makes the next open fail, "pad" routes it as a gamepad.</summary>
        internal static string DebugForce;
#endif

        internal static bool IsOpen => _window != null;
        internal static PickerSession Session => _session;
        internal static PickerWindow Window => _window;

        // ---- open ----------------------------------------------------------------------------------------------

        /// <summary>
        /// OpenSearch prefix. Builds the picker, or decides for the game's window and builds its grid. Never throws:
        /// whatever goes wrong here opens the game's window and says why.
        /// </summary>
        internal static void BeforeOpenSearch(FilterConfigPanel panel)
        {
            _preparedSession = null;
            _preparedWindow = null;

            if (IsOpen)
            {
                Core.Log.Warning("Add was clicked while the picker was still open; the open picker is closed without changes first.");
                LastApply = "cancelled (reopened)";
                Teardown();
            }

            string why = null;
            bool failure = false;
            var sw = Stopwatch.StartNew();

            if (!Enabled) why = "the picker is switched off (fwpicker on)";
            else if (!IsKeyboardMouse()) why = "the input device is a gamepad";
#if DEBUG
            string force = DebugForce;
            DebugForce = null;
            if (why == null && force == "pad") why = "the input device is a gamepad (forced by fwpick pad)";
#endif

            if (why == null)
            {
                try
                {
#if DEBUG
                    if (force == "fail") throw new InvalidOperationException("forced by fwpick fail");
#endif
                    Prepare(panel);
                }
                catch (Exception e)
                {
                    failure = true;
                    why = "the picker could not be built: " + e;
                    DropPrepared();
                }
            }

            if (why == null)
            {
                LastOpenMs = sw.Elapsed.TotalMilliseconds;
                return;
            }

            LastRoute = "vanilla";
            LastReason = why;
            if (failure) Core.Log.Error("The game's item window opens instead of the picker: " + why);
            else Core.Log.Msg("The game's item window opens instead of the picker: " + why + ".");
            BuildVanillaGrid(panel);
        }

        /// <summary>OpenSearch postfix: vanilla has opened its search container; the prepared picker takes over.</summary>
        internal static void AfterOpenSearch(FilterConfigPanel panel)
        {
            if (_preparedWindow == null) return;

            PickerSession session = _preparedSession;
            PickerWindow window = _preparedWindow;
            _preparedSession = null;
            _preparedWindow = null;

            var sw = Stopwatch.StartNew();
            try
            {
                _panel = panel;
                _slot = panel.OpenSlot;
                _slotPtr = _slot != null ? _slot.Pointer : IntPtr.Zero;
                _session = session;
                _window = window;
                HideVanillaSearch(panel);
                window.Show();
            }
            catch (Exception e)
            {
                Core.Log.Error("The picker could not be shown; the game's item window opens instead: " + e);
                LastRoute = "vanilla";
                LastReason = "the picker could not be shown: " + e.Message;
                Teardown();
                BuildVanillaGrid(panel);
                try
                {
                    panel.RefreshSearchResults();
                    if (panel.SearchInput != null && IsKeyboardMouse()) panel.SearchInput.ActivateInputField();
                }
                catch (Exception e2) { Core.Log.Error("The game's item window could not be refreshed after the fallback: " + e2); }
                return;
            }

            LastOpenMs += sw.Elapsed.TotalMilliseconds;
            Opens++;
            LastRoute = "filterwise";
            LastReason = "keyboard and mouse";
            FilterCatalogue cat = session.Catalogue;
            Core.Log.Msg("Picker open: " + cat.ItemCount + " items under " + cat.Groups.Count + " headings ("
                + cat.ClaimedCount + " claimed by mods, " + cat.OtherCount + " under Other), "
                + session.TickedCount + " ticked, " + window.PoolSize + " pooled rows, catalogue "
                + cat.BuildMs.ToString("0.0") + " ms, open " + LastOpenMs.ToString("0.0") + " ms.");
        }

        private static void Prepare(FilterConfigPanel panel)
        {
            if (panel == null) throw new InvalidOperationException("the filter window is missing");
            ItemSlot slot = panel.OpenSlot;
            if (slot == null) throw new InvalidOperationException("the filter window has no open slot");
            SlotFilter filter = slot.PlayerFilter;
            if (filter == null) throw new InvalidOperationException("the slot has no filter");

            List<string> current = ReadIds(filter);
            FilterCatalogue cat = FilterCatalogue.Build();
            if (cat.ItemCount == 0) throw new InvalidOperationException("the catalogue is empty");

            var session = new PickerSession(cat, current);
            string title = filter.Type == SlotFilter.EType.Blacklist ? "Unallowed Items" : "Allowed Items";
            PickerWindow window = PickerWindow.Build(title, session, OnRowClicked,
                () => Close(true, "Apply"), () => Close(false, "Cancel"));

            _preparedSession = session;
            _preparedWindow = window;
        }

        private static void DropPrepared()
        {
            try { _preparedWindow?.Destroy(); }
            catch (Exception e) { Core.Log.Warning("A half-built picker could not be removed: " + e.Message); }
            _preparedWindow = null;
            _preparedSession = null;
        }

        /// <summary>Builds the game's own item grid, which the UpdateSearch patch holds back while the picker is in
        /// charge. The game builds it incrementally, so a second call only adds what is new.</summary>
        private static void BuildVanillaGrid(FilterConfigPanel panel)
        {
            if (panel == null) return;
            AllowVanillaGrid = true;
            try { panel.UpdateSearch(); }
            catch (Exception e) { Core.Log.Error("The game's item grid could not be built; its window may open empty: " + e); }
            finally { AllowVanillaGrid = false; }
        }

        // ---- rows ----------------------------------------------------------------------------------------------

        private static void OnRowClicked(int poolIndex)
        {
            try
            {
                if (_window == null || _session == null) return;
                int idx = _window.BoundIndexOf(poolIndex);
                if (idx < 0 || idx >= _session.Rows.Count)
                {
                    Core.Log.Warning("A picker row was clicked that is bound to nothing (pool " + poolIndex + ", row " + idx + "); ignored.");
                    return;
                }
                ActivateRow(idx);
            }
            catch (Exception e) { Core.Log.Error("A picker row click failed: " + e); }
        }

        /// <summary>A heading folds or unfolds; an item ticks or unticks.</summary>
        internal static void ActivateRow(int idx)
        {
            PickerRow row = _session.Rows[idx];
            if (row.Kind == RowKind.Header) _session.ToggleFold(row.Group);
            else _session.Toggle(row.Entry);
            _window.RowsChanged(false);
        }

        // ---- close ---------------------------------------------------------------------------------------------

        /// <summary>Apply or Cancel from the picker itself. Closes vanilla's search container too.</summary>
        internal static void Close(bool apply, string why)
        {
            if (!IsOpen) return;
            FilterConfigPanel panel = _panel;

            if (apply)
            {
                try { WriteFilter(); }
                catch (Exception e)
                {
                    LastApply = "failed: " + e.Message;
                    Core.Log.Error("Apply failed; the filter may be unchanged: " + e);
                }
            }
            else
            {
                LastApply = "cancelled (" + why + ")";
                Core.Log.Msg("Picker closed by " + why + ": nothing changed.");
            }

            Teardown();
            CloseVanillaSearch(panel);
        }

        /// <summary>Closes vanilla's search container behind the picker, which keeps its UIScreen bookkeeping vanilla's.</summary>
        private static void CloseVanillaSearch(FilterConfigPanel panel)
        {
            if (panel == null) return;
            try
            {
                if (panel.SearchContainer != null && panel.SearchContainer.gameObject.activeSelf)
                {
                    _closingOurselves = true;
                    panel.CloseSearch();
                }
                // The click that closed the picker ends in a mouse-up; the window must not read it as a click outside.
                panel.mouseUp = false;
            }
            catch (Exception e) { Core.Log.Warning("The filter window's search could not be closed after the picker; press Escape to close it: " + e.Message); }
            finally { _closingOurselves = false; }
        }

        /// <summary>CloseSearch postfix: Escape, the window closing, or another path closed the search.</summary>
        internal static void OnVanillaSearchClosed()
        {
            if (_closingOurselves || !IsOpen) return;
            LastApply = "cancelled (search closed)";
            Core.Log.Msg("Picker closed with the filter window's search (Escape or the window closed): nothing changed.");
            Teardown();
        }

        /// <summary>
        /// Per frame. Catches a close the CloseSearch hook did not see: one of vanilla's five calls to it is not a
        /// call at all in the IL2CPP build (the wrapper reports four callers), so a patch on it cannot see every close.
        /// </summary>
        internal static void Tick()
        {
            if (!IsOpen) return;
            try
            {
                if (_window.IsGone)
                {
                    Core.Log.Warning("The picker's window was destroyed from outside (scene change?); nothing was changed.");
                    LastApply = "cancelled (window destroyed)";
                    Teardown();
                    return;
                }

                string gone = null;
                if (_panel == null) gone = "the filter window is gone";
                else if (!_panel.IsOpen) gone = "the filter window closed";
                else if (_panel.SearchContainer == null || !_panel.SearchContainer.gameObject.activeSelf) gone = "the filter window's search closed";
                else
                {
                    ItemSlot slot = _panel.OpenSlot;
                    if (slot == null || slot.Pointer != _slotPtr) gone = "the filter window switched to another slot";
                }

                if (gone != null)
                {
                    Core.Log.Warning("Picker closed because " + gone + " by a path the hooks did not see; nothing was changed.");
                    LastApply = "cancelled (" + gone + ")";
                    FilterConfigPanel panel = _panel;
                    Teardown();
                    CloseVanillaSearch(panel);
                    return;
                }

                // The picker is for keyboard and mouse; a gamepad gets the game's window on the next Add.
                if (!IsKeyboardMouse())
                {
                    Close(false, "a switch to the gamepad");
                    return;
                }

                _window.Tick();
            }
            catch (Exception e)
            {
                Core.Log.Error("The picker failed while open and is closed without changes: " + e);
                LastApply = "cancelled (error)";
                Teardown();
            }
        }

        /// <summary>
        /// Writes the complete list once. Reads it back, because the write goes through the slot's owner
        /// (ScheduleOne.ItemFramework/ItemSlot.cs:361-378) and the owner decides what the slot holds.
        /// </summary>
        private static void WriteFilter()
        {
            ItemSlot slot = _slot;
            if (slot == null || _panel == null || _panel.OpenSlot == null || _panel.OpenSlot.Pointer != _slotPtr)
            {
                LastApply = "failed: the slot is gone";
                Core.Log.Error("Apply failed: the filter window no longer shows the slot the picker opened on; nothing was changed.");
                return;
            }

            SlotFilter before = slot.PlayerFilter;
            if (before == null)
            {
                LastApply = "failed: the slot has no filter";
                Core.Log.Error("Apply failed: the slot has no filter to change; nothing was changed.");
                return;
            }

            List<string> current = ReadIds(before);
            List<string> result = _session.BuildResult(current, out int added, out int removed, out int keptHidden);
            if (SameList(current, result))
            {
                LastApply = "unchanged (" + result.Count + " items)";
                Core.Log.Msg("Apply: the filter already holds this selection (" + result.Count + " items); nothing to write.");
                return;
            }

            SlotFilter.EType typeBefore = before.Type;
            int qualitiesBefore = before.AllowedQualities != null ? before.AllowedQualities.Count : -1;

            SlotFilter next = before.Clone();
            next.ItemIDs.Clear();
            foreach (string id in result) next.ItemIDs.Add(id);
            slot.SetPlayerFilter(next);

            SlotFilter after = slot.PlayerFilter;
            List<string> readBack = after != null ? ReadIds(after) : new List<string>();
            int qualitiesAfter = after != null && after.AllowedQualities != null ? after.AllowedQualities.Count : -1;
            bool typeKept = after != null && after.Type == typeBefore;

            string summary = result.Count + " items (+" + added + " -" + removed
                + (keptHidden > 0 ? ", " + keptHidden + " kept that the list does not show" : "") + ")";

            if (SameList(readBack, result) && typeKept && qualitiesAfter == qualitiesBefore)
            {
                LastApply = "applied " + summary;
                Core.Log.Msg("Apply: filter now holds " + summary + "; type " + typeBefore + " and "
                    + qualitiesBefore + " allowed qualities untouched.");
            }
            else
            {
                LastApply = "applied, read back differs: " + readBack.Count + " items";
                Core.Log.Warning("Apply wrote " + summary + ", but the slot reads back " + readBack.Count
                    + " items, type " + (after != null ? after.Type.ToString() : "?") + ", " + qualitiesAfter
                    + " allowed qualities. On a client the host may still be applying it.");
            }
        }

        // ---- vanilla state -------------------------------------------------------------------------------------

        /// <summary>
        /// Hides the vanilla grid without closing its container: vanilla's Escape and close logic key on that
        /// container being active. Its search field loses the keyboard focus OpenSearch queued for it.
        /// </summary>
        private static void HideVanillaSearch(FilterConfigPanel panel)
        {
            GameObject container = panel.SearchContainer.gameObject;
            _hiddenGroup = container.GetComponent<CanvasGroup>();
            _addedGroup = _hiddenGroup == null;
            if (_addedGroup) _hiddenGroup = container.AddComponent<CanvasGroup>();
            _groupAlpha = _hiddenGroup.alpha;
            _groupBlocks = _hiddenGroup.blocksRaycasts;
            _groupInteractable = _hiddenGroup.interactable;
            _hiddenGroup.alpha = 0f;
            _hiddenGroup.blocksRaycasts = false;
            _hiddenGroup.interactable = false;

            var input = panel.SearchInput;
            if (input != null)
            {
                _searchInputTouched = true;
                _searchInputWasEnabled = input.enabled;
                input.DeactivateInputField(false);
                input.enabled = false;
            }
        }

        private static void RestoreVanillaSearch()
        {
            try
            {
                if (_hiddenGroup != null)
                {
                    if (_addedGroup) UnityEngine.Object.Destroy(_hiddenGroup);
                    else
                    {
                        _hiddenGroup.alpha = _groupAlpha;
                        _hiddenGroup.blocksRaycasts = _groupBlocks;
                        _hiddenGroup.interactable = _groupInteractable;
                    }
                }
            }
            catch (Exception e) { Core.Log.Warning("The game's item grid could not be made visible again; it may stay hidden until the game restarts: " + e.Message); }

            try
            {
                if (_searchInputTouched && _panel != null && _panel.SearchInput != null)
                    _panel.SearchInput.enabled = _searchInputWasEnabled;
            }
            catch (Exception e) { Core.Log.Warning("The game's search field could not be switched back on: " + e.Message); }

            _hiddenGroup = null;
            _addedGroup = false;
            _searchInputTouched = false;
        }

        private static void Teardown()
        {
            try { _window?.Destroy(); }
            catch (Exception e) { Core.Log.Warning("The picker window could not be destroyed cleanly: " + e.Message); }
            RestoreVanillaSearch();
            _window = null;
            _session = null;
            _panel = null;
            _slot = null;
            _slotPtr = IntPtr.Zero;
        }

        // ---- helpers -------------------------------------------------------------------------------------------

        internal static bool IsKeyboardMouse()
        {
            try { return GameInput.GetCurrentInputDeviceIsKeyboardMouse(); }
            catch (Exception e)
            {
                if (!_deviceWarned)
                {
                    _deviceWarned = true;
                    Core.Log.Warning("The input device could not be read; the picker assumes keyboard and mouse: " + e.Message);
                }
                return true;
            }
        }

        private static bool _deviceWarned;

        // Read element by element: an interop list compares wrappers, not string contents.
        internal static List<string> ReadIds(SlotFilter filter)
        {
            var ids = new List<string>();
            var list = filter != null ? filter.ItemIDs : null;
            if (list == null) return ids;
            for (int i = 0; i < list.Count; i++) ids.Add(list[i]);
            return ids;
        }

        private static bool SameList(List<string> a, List<string> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (!string.Equals(a[i], b[i], StringComparison.Ordinal)) return false;
            return true;
        }
    }
}
