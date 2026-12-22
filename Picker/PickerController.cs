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
    /// Runs one open of the picker for the storage filter window: decides which list opens, holds the session, and
    /// writes every click to the slot at once.
    ///
    /// Contract with the game: the picker opens where <c>OpenSearch</c> runs and lets that method finish, so the search
    /// container, its UIScreen, Escape and the click outside stay the game's
    /// (ScheduleOne.UI.Items/FilterConfigPanel.cs:161-209, :546-567). Only the list inside the container is swapped.
    /// A click hands the complete item list to <c>ItemSlot.SetPlayerFilter</c>, with type and allowed qualities copied
    /// from the filter as it is (<c>SlotFilter.Clone</c>, ScheduleOne.ItemFramework/SlotFilter.cs:62-70).
    /// </summary>
    internal static class PickerController
    {
        /// <summary>When false the game's own window opens. Switched from the dev console.</summary>
        internal static bool Enabled = true;

        private static PickerSession _session;
        private static PickerWindow _window;
        private static PickerWindow _keptWindow;
        private static FilterConfigPanel _panel;
        private static ItemSlot _slot;
        private static IntPtr _slotPtr;
        private static PickerSession _preparedSession;
        private static PickerWindow _preparedWindow;
        private static bool _closingOurselves;

        // A client's write comes back from the host once per click. While clicks follow each other quickly an echo
        // can be older than the ticks on screen, so the filter is read back only after this pause.
        private const float EchoPause = 0.75f;
        private static float _lastWriteAt = float.NegativeInfinity;
        private static bool _readBack;

        private static bool _pressBeganInside;

        // Bypass for the UpdateSearch suppression: true while the game's own grid is wanted.
        internal static bool AllowVanillaGrid;

        // For the state command and the log.
        internal static string LastRoute = "none";
        internal static string LastReason = "the picker has not opened yet";
        internal static string LastWrite = "none";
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
                Core.LogDebug("Add was clicked while the picker was open; it opens again.");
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
                _readBack = false;
                _pressBeganInside = false;
                window.Open(session);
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
                + session.TickedCount + " ticked, " + window.PoolSize + " pooled rows, " + "catalogue "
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
            // Built once per filter window; a new save brings a new one.
            if (_keptWindow == null || !_keptWindow.BelongsTo(panel))
                _keptWindow = PickerWindow.Build(panel, OnItemClicked, OnFoldClicked, OnAllClicked, OnEnter);

            _preparedSession = session;
            _preparedWindow = _keptWindow;
        }

        private static void DropPrepared()
        {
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

        // ---- clicks --------------------------------------------------------------------------------------------

        private static void OnItemClicked(CatalogueEntry entry) => Act("item click", () => ToggleItem(entry));

        private static void OnFoldClicked(int row) => Act("heading click", () => ToggleFold(row));

        private static void OnAllClicked(int row) => Act("All click", () => ToggleAll(row));

        /// <summary>Enter in the search field ticks the first match and selects the text, so the next name can be typed.</summary>
        internal static void OnEnter() => Act("Enter", () =>
        {
            // Enter can arrive in the same frame as the last letter, before the session has seen it.
            if (_session.SetQuery(_window.SearchText)) _window.RowsChanged(true);
            CatalogueEntry first = _session.FirstMatch;
            if (first != null) ToggleItem(first);
            else Core.LogDebug("Enter without a match: nothing to tick.");
            _window.Focus(true);
        });

        private static void Act(string what, Action action)
        {
            if (!IsOpen) { Core.LogDebug("Picker " + what + " after the picker closed; ignored."); return; }
            try { action(); }
            catch (Exception e) { Core.Log.Error("Picker " + what + " failed; the filter may be unchanged: " + e); }
        }

        internal static void ToggleItem(CatalogueEntry entry)
        {
            _session.Toggle(entry);
            Changed();
            Answer(new List<CatalogueEntry> { entry });
        }

        internal static void ToggleFold(int row)
        {
            if (!HeaderAt(row, out PickerRow header)) return;
            _session.ToggleFold(header.Group);
            _window.RowsChanged(false);
        }

        internal static void ToggleAll(int row)
        {
            if (!HeaderAt(row, out PickerRow header)) return;
            // Taken before the change: only the items that go onto the filter hop.
            List<CatalogueEntry> open = header.Shown.FindAll(e => !_session.IsTicked(e));
            _session.ToggleAll(header);
            Changed();
            Answer(open);
        }

        /// <summary>The pen and a hop for what is ticked now, a soft tick when items came off.</summary>
        private static void Answer(List<CatalogueEntry> touched)
        {
            bool on = false;
            foreach (CatalogueEntry e in touched)
                if (_session.IsTicked(e)) { _window.Pop(e); on = true; }
            PickerSounds.Play(on ? PickerSounds.Mark : PickerSounds.Tick);
        }

        private static bool HeaderAt(int row, out PickerRow header)
        {
            bool ok = row >= 0 && row < _session.Rows.Count && _session.Rows[row].Kind == RowKind.Header;
            header = ok ? _session.Rows[row] : default;
            if (!ok) Core.Log.Warning("A picker heading was clicked that is bound to no row (" + row + "); ignored.");
            return ok;
        }

        private static void Changed()
        {
            _window.RowsChanged(false);
            WriteFilter();
            _window.ShowNewestSoon();
        }

        /// <summary>The filter window redrew itself because its filter changed: by the picker, its own remove buttons,
        /// or another player.</summary>
        internal static void OnFilterChanged()
        {
            if (IsOpen) _readBack = true;
        }

        private static void ReadBack()
        {
            if (!_readBack || Time.unscaledTime - _lastWriteAt < EchoPause) return;
            _readBack = false;
            SlotFilter filter = _slot != null ? _slot.PlayerFilter : null;
            if (filter == null) { Core.Log.Warning("The slot has no filter to read back; the ticks stay as they are."); return; }
            if (!_session.Adopt(ReadIds(filter))) return;
            Core.LogDebug("The filter changed outside the picker; ticks updated.");
            _window.RowsChanged(false);
        }

        // ---- close ---------------------------------------------------------------------------------------------

        /// <summary>Closes the picker and the game's search container with it.</summary>
        internal static void Close(string why)
        {
            if (!IsOpen) return;
            FilterConfigPanel panel = _panel;
            Core.LogDebug("Picker closed: " + why + ".");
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
            }
            catch (Exception e) { Core.Log.Warning("The filter window's search could not be closed after the picker; press Escape to close it: " + e.Message); }
            finally { _closingOurselves = false; }
        }

        /// <summary>CloseSearch postfix: Escape, the window closing, or another path closed the search.</summary>
        internal static void OnVanillaSearchClosed()
        {
            if (_closingOurselves || !IsOpen) return;
            Core.LogDebug("Picker closed with the filter window's search.");
            Teardown();
        }

        /// <summary>
        /// Per frame. Catches a close the CloseSearch hook did not see: one of vanilla's five calls to it is not a
        /// call at all in the IL2CPP build (the wrapper reports four callers), so a patch on it cannot see every close.
        /// </summary>
        internal static void Tick()
        {
            if (!IsOpen)
            {
                try { _keptWindow?.TickClosed(); }
                catch (Exception e)
                {
                    Core.Log.Error("The picker could not fold shut; it is built again on the next open: " + e);
                    _keptWindow = null;
                }
                return;
            }
            try
            {
                if (_window.IsGone)
                {
                    Core.LogDebug("The filter window went away with the picker open (scene change).");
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
                    Close(gone);
                    return;
                }

                // The picker is for keyboard and mouse; a gamepad gets the game's window on the next Add.
                if (!IsKeyboardMouse())
                {
                    Close("a switch to the gamepad");
                    return;
                }

                TrackMouse();
                ReadBack();
                _window.Tick();
            }
            catch (Exception e)
            {
                Core.Log.Error("The picker failed while open and is closed: " + e);
                Teardown();
            }
        }

        /// <summary>
        /// The game closes the window on a mouse-up outside it, wherever the press began. Dragging the scrollbar and
        /// letting go beside the window is not a click outside, so the press position decides.
        /// </summary>
        internal static bool HoldBackOutsideClick() => IsOpen && _pressBeganInside && Input.GetMouseButtonUp(0);

        private static void TrackMouse()
        {
            if (Input.GetMouseButtonDown(0)) _pressBeganInside = _window.Contains(Input.mousePosition);
            // A click on an item or heading takes the keyboard from the search field; it goes back for the next name.
            if (Input.GetMouseButtonUp(0) && _pressBeganInside && !_window.SearchFocused) _window.Focus(false);
        }

        /// <summary>
        /// Writes the complete list. Reads it back, because the write goes through the slot's owner
        /// (ScheduleOne.ItemFramework/ItemSlot.cs:361-378) and the owner decides what the slot holds.
        /// </summary>
        private static void WriteFilter()
        {
            ItemSlot slot = _slot;
            if (slot == null || _panel == null || _panel.OpenSlot == null || _panel.OpenSlot.Pointer != _slotPtr)
            {
                LastWrite = "failed: the slot is gone";
                Core.Log.Error("Filter not changed: the filter window no longer shows the slot the picker opened on; nothing was changed.");
                return;
            }

            SlotFilter before = slot.PlayerFilter;
            if (before == null)
            {
                LastWrite = "failed: the slot has no filter";
                Core.Log.Error("Filter not changed: the slot has no filter to change; nothing was changed.");
                return;
            }

            List<string> current = ReadIds(before);
            List<string> result = _session.BuildResult(current, out int added, out int removed, out int keptHidden);
            if (SameList(current, result))
            {
                LastWrite = "unchanged (" + result.Count + " items)";
                Core.LogDebug("The filter already holds this selection (" + result.Count + " items); nothing to write.");
                return;
            }

            SlotFilter.EType typeBefore = before.Type;
            int qualitiesBefore = before.AllowedQualities != null ? before.AllowedQualities.Count : -1;

            SlotFilter next = before.Clone();
            next.ItemIDs.Clear();
            foreach (string id in result) next.ItemIDs.Add(id);
            _lastWriteAt = Time.unscaledTime;
            slot.SetPlayerFilter(next);

            SlotFilter after = slot.PlayerFilter;
            List<string> readBack = after != null ? ReadIds(after) : new List<string>();
            int qualitiesAfter = after != null && after.AllowedQualities != null ? after.AllowedQualities.Count : -1;
            bool typeKept = after != null && after.Type == typeBefore;

            string summary = result.Count + " items (+" + added + " -" + removed
                + (keptHidden > 0 ? ", " + keptHidden + " kept that the list does not show" : "") + ")";

            if (SameList(readBack, result) && typeKept && qualitiesAfter == qualitiesBefore)
            {
                LastWrite = "wrote " + summary;
                Core.LogDebug("Filter now holds " + summary + "; type " + typeBefore + " and "
                    + qualitiesBefore + " allowed qualities untouched.");
            }
            else
            {
                LastWrite = "wrote, read back differs: " + readBack.Count + " items";
                Core.Log.Warning("The picker wrote " + summary + ", but the slot reads back " + readBack.Count
                    + " items, type " + (after != null ? after.Type.ToString() : "?") + ", " + qualitiesAfter
                    + " allowed qualities. On a client the host may still be applying it.");
            }
        }

        private static void Teardown()
        {
            try { _window?.Close(); }
            catch (Exception e) { Core.Log.Warning("The game's item window could not be put back to its own size; it stays large until the save is loaded again: " + e.Message); }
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
