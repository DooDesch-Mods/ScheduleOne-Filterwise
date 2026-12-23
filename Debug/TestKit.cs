#if DEBUG
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Filterwise.Catalogue;
using Filterwise.Picker;
using HarmonyLib;
using Il2CppScheduleOne.ItemFramework;
using Il2CppScheduleOne.PlayerScripts;
using Il2CppScheduleOne.Storage;
using StorageMenu = Il2CppScheduleOne.UI.StorageMenu;
using Il2CppScheduleOne.UI.Items;

namespace Filterwise.Debugging
{
    /// <summary>
    /// Dev-console commands for Filterwise. Console only, no hotkeys: a console command can be driven and checked by
    /// tooling, a key press cannot. Compiled into Debug builds only.
    ///
    ///   fwhelp       list the commands
    ///   fwheadings   every registered heading with its claims, asking each member provider once
    ///   fwselftest   bind the API bridge by reflection the way Filterwise.Api does, register a test heading,
    ///                check what comes back, and remove it again
    ///   fwpick       open the nearest storage filter and press Add; fwstate, fwui, fwdemo, fwpicker drive and
    ///                read the picker (see fwhelp)
    ///
    /// The console needs <c>Settings.ConsoleEnabled</c> and the host role (ScheduleOne.UI/ConsoleUI.cs:25-33); the
    /// flag is a live toggle in the settings window.
    /// </summary>
    internal static class TestKit
    {
        private const string SelfTestSource = "doodesch.fwselftest";

        internal static bool TryHandle(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return false;
            return Dispatch(raw.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries));
        }

        internal static bool TryHandle(Il2CppSystem.Collections.Generic.List<string> args)
        {
            if (args == null || args.Count == 0) return false;
            string[] parts = new string[args.Count];
            for (int i = 0; i < args.Count; i++) parts[i] = args[i];
            return Dispatch(parts);
        }

        private static int _lastFrame = -1;
        private static string _lastSig = "";

        /// <summary>True if the command was ours and is swallowed; false lets the game handle it.</summary>
        private static bool Dispatch(string[] parts)
        {
            if (parts.Length == 0) return false;
            string cmd = parts[0].ToLowerInvariant();
            if (cmd != "fwhelp" && cmd != "fwheadings" && cmd != "fwselftest" && cmd != "fwpick" && cmd != "fwstate"
                && cmd != "fwui" && cmd != "fwdemo" && cmd != "fwpicker" && cmd != "fwprod" && cmd != "fwdump"
                && cmd != "fwclear" && cmd != "fwscale") return false;

            // Both SubmitCommand overloads can fire for one submission (the string body calls the list body), so
            // the side effects run once per identical command and frame.
            string sig = string.Join(" ", parts);
            int frame = Time.frameCount;
            if (frame == _lastFrame && sig == _lastSig) return true;
            _lastFrame = frame; _lastSig = sig;

            try
            {
                switch (cmd)
                {
                    case "fwhelp": Help(); break;
                    case "fwheadings": ListHeadings(); break;
                    case "fwselftest": SelfTest(); break;
                    case "fwpick": Pick(parts); break;
                    case "fwstate": State(); break;
                    case "fwui": Ui(parts); break;
                    case "fwdemo": Demo(parts); break;
                    case "fwpicker": PickerSwitch(parts); break;
                    case "fwprod": Prod(parts); break;
                    case "fwdump": Dump(); break;
                    case "fwclear": Clear(); break;
                    case "fwscale": Scale(parts); break;
                }
            }
            catch (Exception e) { Complain("console command '" + cmd + "' failed: " + e); }
            return true;
        }

        private static void Help()
        {
            Say("Filterwise " + DooDesch.ModVersion.Current + " commands:\n"
              + "  fwhelp       this list\n"
              + "  fwheadings   registered headings and their claimed items\n"
              + "  fwselftest   register a test heading through the API bridge and check it\n"
              + "  fwpick [fail|pad]   open the nearest storage filter and press Add (fail: force the fallback, pad: route as gamepad)\n"
              + "  fwstate      which window opened and why, catalogue, ticked items, visible rows, last write\n"
              + "  fwui search <text> | enter | tick <itemId> | all <heading> | fold <heading> | scroll <n> | close   (tick, all and fold press the button on screen)\n"
              + "  fwdemo [off|<name>] a demo heading claiming ogkush and sourdiesel; cocaine and meth count as mod items (Other)\n"
              + "  fwclear      take every item off the filter of the open slot, with the picker closed\n"
              + "  fwscale <x>  the game's interface scale, 0.7 to 1.5, until the game restarts\n"
              + "  fwpicker on|off   use the picker or the game's own window\n"
              + "  fwprod on|off      switch the Products app filters on or off (on by default)\n"
              + "  fwprod state       switch, filter, rows shown, timing, selected product\n"
              + "  fwprod search <text> | type <drug|all> | listed on|unlisted|off | fav on|off | sort default|az|up|down | clear\n"
              + "  fwprod effect list | open | close | clear | <id or name> (ticks or unticks, several allowed)\n"
              + "  fwprod chip fav|type|mod|listed|sort|effect   press a chip through its click listener\n"
              + "  fwprod rank demo|off   register a test rank (ID length) for sort up/down, or drop it\n"
              + "  fwprod select <productId>\n"
              + "  fwdump       the filter window's objects with size, colour, sprite and font");
        }

        // ---- Products app ---------------------------------------------------------------------------------

        private static void Prod(string[] parts)
        {
            string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "state";
            string arg = parts.Length > 2 ? string.Join(" ", parts, 2, parts.Length - 2) : "";
            string a = arg.Trim().ToLowerInvariant();

            switch (sub)
            {
                case "on":
                case "off":
                    Filterwise.Products.ProductsController.SetEnabled(sub == "on");
                    Say("fwprod " + sub + ": " + Filterwise.Products.ProductsController.Status + ". " + Filterwise.Products.ProductsController.ResultLine());
                    return;
                case "state":
                    SayLines("fwprod state: ", Filterwise.Products.ProductsController.StateText());
                    return;
                case "search":
                {
                    // Typed into the field when it is there, so the field's own listener runs.
                    var bar = Filterwise.Products.ProductsController.Bar;
                    if (bar != null && bar.Type(arg.Trim()))
                    {
                        Say("fwprod search '" + arg.Trim() + "' typed into the field -> " + Filterwise.Products.ProductsController.ResultLine());
                        return;
                    }
                    Filterwise.Products.ProductFilterState.Search = arg.Trim();
                    ProdChanged("search '" + arg.Trim() + "' (no search field, set directly)");
                    return;
                }
                case "sort":
                {
                    Filterwise.Products.SortMode mode;
                    if (a == "" || a == "default" || a == "none") mode = Filterwise.Products.SortMode.Default;
                    else if (a == "az" || a == "a-z" || a == "name") mode = Filterwise.Products.SortMode.Name;
                    else if (a == "up" || a == "tierup" || a == "rankup") mode = Filterwise.Products.SortMode.RankUp;
                    else if (a == "down" || a == "tierdown" || a == "rankdown") mode = Filterwise.Products.SortMode.RankDown;
                    else { Complain("fwprod sort: use default, az, up or down."); return; }
                    if ((mode == Filterwise.Products.SortMode.RankUp || mode == Filterwise.Products.SortMode.RankDown) && !Filterwise.Products.ProductRank.Available)
                    {
                        Complain("fwprod sort " + a + ": no mod has registered a product rank; fwprod rank demo registers a test one.");
                        return;
                    }
                    Filterwise.Products.ProductsController.SetSort(mode);
                    Say("fwprod sort " + Filterwise.Products.ProductFilterState.SortWord(mode) + " -> " + Filterwise.Products.ProductsController.ResultLine());
                    return;
                }
                case "rank":
                    if (a == "demo")
                    {
                        // Through the bridge field, the way Filterwise.Api reaches it.
                        Filterwise.Bridge.FilterwiseBridge.RegisterProductRank?.Invoke("doodesch.fwdemo", "length", id => id != null ? id.Length : -1);
                        Say("fwprod rank demo: " + (Filterwise.Products.ProductRank.Available ? "rank '" + Filterwise.Products.ProductRank.Label + "' registered" : "NOT registered (bridge not installed?)"));
                    }
                    else if (a == "off")
                    {
                        Filterwise.Products.ProductRank.RankOf = null;
                        if (Filterwise.Products.ProductFilterState.Sort == Filterwise.Products.SortMode.RankUp || Filterwise.Products.ProductFilterState.Sort == Filterwise.Products.SortMode.RankDown)
                            Filterwise.Products.ProductsController.SetSort(Filterwise.Products.SortMode.Default);
                        Say("fwprod rank off: no product rank; sort is " + Filterwise.Products.ProductFilterState.SortWord(Filterwise.Products.ProductFilterState.Sort) + ".");
                    }
                    else Complain("fwprod rank: use demo or off.");
                    return;
                case "chip":
                {
                    var bar = Filterwise.Products.ProductsController.Bar;
                    if (bar == null) { Complain("fwprod chip: the chips are not there; fwprod on, then open the Products app."); return; }
                    if (!bar.PressChip(a)) { Complain("fwprod chip: no chip '" + a + "'; use fav, type, mod, listed, sort or effect."); return; }
                    Say("fwprod chip " + a + " pressed -> " + Filterwise.Products.ProductsController.ResultLine());
                    Say("fwprod controls: " + bar.Describe());
                    return;
                }
                case "type":
                    if (a == "" || a == "all" || a == "any") Filterwise.Products.ProductFilterState.Type = null;
                    else
                    {
                        Il2CppScheduleOne.Product.EDrugType? hit = null;
                        foreach (Il2CppScheduleOne.Product.EDrugType t in Enum.GetValues(typeof(Il2CppScheduleOne.Product.EDrugType)))
                            if (t.ToString().StartsWith(a, StringComparison.OrdinalIgnoreCase)) { hit = t; break; }
                        if (hit == null) { Complain("fwprod type: no drug type starts with '" + arg + "'; use " + string.Join(", ", Enum.GetNames(typeof(Il2CppScheduleOne.Product.EDrugType))) + " or all."); return; }
                        Filterwise.Products.ProductFilterState.Type = hit;
                    }
                    ProdChanged("type " + (Filterwise.Products.ProductFilterState.Type?.ToString() ?? "all"));
                    return;
                case "listed":
                    if (a == "on" || a == "listed") Filterwise.Products.ProductFilterState.Listed = Filterwise.Products.ListedMode.Listed;
                    else if (a == "unlisted") Filterwise.Products.ProductFilterState.Listed = Filterwise.Products.ListedMode.Unlisted;
                    else if (a == "off" || a == "any") Filterwise.Products.ProductFilterState.Listed = Filterwise.Products.ListedMode.Any;
                    else { Complain("fwprod listed: use on (listed only), unlisted, or off (any)."); return; }
                    ProdChanged("listed: " + Filterwise.Products.ProductFilterState.Listed.ToString().ToLowerInvariant());
                    return;
                case "fav":
                    if (a == "on") Filterwise.Products.ProductFilterState.FavouritesOnly = true;
                    else if (a == "off") Filterwise.Products.ProductFilterState.FavouritesOnly = false;
                    else { Complain("fwprod fav: use on or off."); return; }
                    ProdChanged("favourites " + (Filterwise.Products.ProductFilterState.FavouritesOnly ? "only" : "all"));
                    return;
                case "effect":
                {
                    int products = Filterwise.Products.ProductsController.EnsureAllFacts();
                    var names = Filterwise.Products.ProductFacts.EffectNames;
                    var bar = Filterwise.Products.ProductsController.Bar;
                    if (a == "" || a == "list")
                    {
                        var ids = new List<string>(names.Keys);
                        ids.Sort(StringComparer.OrdinalIgnoreCase);
                        Say("fwprod effect: " + ids.Count + " effects over " + products + " products: " + string.Join(", ", ids));
                        return;
                    }
                    if (a == "open" || a == "close")
                    {
                        if (bar == null) { Complain("fwprod effect " + a + ": the chips are not there; fwprod on, then open the Products app."); return; }
                        if (a == "open") bar.OpenEffects(); else bar.CloseEffects();
                        Say("fwprod effect " + a + ": " + bar.Describe());
                        return;
                    }
                    if (a == "all" || a == "any" || a == "clear")
                    {
                        Filterwise.Products.ProductFilterState.EffectIds.Clear();
                        ProdChanged("effects cleared");
                        return;
                    }
                    if (bar != null)
                    {
                        // Presses the real box in the tick list, so its click listener runs.
                        string pressed = bar.PressEffect(arg.Trim());
                        if (pressed == null) { Complain("fwprod effect: no box in the effect list matches '" + arg + "'; fwprod effect list shows the IDs."); return; }
                        Say("fwprod effect box " + pressed + " pressed, " + (Filterwise.Products.ProductFilterState.EffectIds.Contains(pressed) ? "ticked" : "unticked")
                            + " -> " + Filterwise.Products.ProductsController.ResultLine());
                        return;
                    }
                    string found = null;
                    foreach (var kv in names)
                        if (string.Equals(kv.Key, a, StringComparison.OrdinalIgnoreCase) || string.Equals(kv.Value, arg.Trim(), StringComparison.OrdinalIgnoreCase)) { found = kv.Key; break; }
                    if (found == null) { Complain("fwprod effect: no product in the app has the effect '" + arg + "'; fwprod effect list shows the IDs."); return; }
                    Filterwise.Products.ProductsController.ToggleEffect(found);
                    Say("fwprod effect " + found + " toggled (no effect list, set directly) -> " + Filterwise.Products.ProductsController.ResultLine());
                    return;
                }
                case "clear":
                    Filterwise.Products.ProductFilterState.Clear();
                    ProdChanged("clear");
                    return;
                case "select":
                {
                    string r = Filterwise.Products.ProductsController.DebugSelect(arg.Trim());
                    if (r == null) { Complain("fwprod select: no product '" + arg + "' in the app."); return; }
                    Say("fwprod select: " + r);
                    SayLines("fwprod state: ", Filterwise.Products.ProductsController.StateText());
                    return;
                }
                default:
                    Complain("fwprod: use on|off, state, search <text>, type <drug|all>, listed on|unlisted|off, fav on|off, sort default|az|up|down, effect list|open|close|clear|<id>, chip <word>, rank demo|off, clear, select <productId>.");
                    return;
            }
        }

        private static void ProdChanged(string what)
        {
            Filterwise.Products.ProductsController.Changed(what);
            Say("fwprod " + what + " -> " + Filterwise.Products.ProductsController.ResultLine());
        }

        // ---- picker ---------------------------------------------------------------------------------------

        private const string DemoSource = "doodesch.fwdemo";

        private static FilterConfigPanel Panel()
        {
            ItemUIManager ui = ItemUIManager.Instance;
            return ui != null ? ui.FilterConfigPanel : null;
        }

        private static int _pickStage;
        private static int _pickWait;
        private static StorageEntity _pickEntity;
        private static string _pickForce;

        /// <summary>
        /// Opens the storage menu on the nearest storage that has a filterable slot, clicks that slot's filter button,
        /// then presses Add - the same calls the buttons make (ScheduleOne.UI.Items/ItemSlotFilterButton.cs:54-67,
        /// FilterConfigPanel.cs:335-339). Spread over frames so each menu has drawn before the next step.
        ///
        /// The menu is opened through <c>StorageMenu.Open(entity)</c>, not <c>StorageEntity.Open()</c>: the latter
        /// registers the player as accessor, and the accessor's coroutine closes the menu at once when the player
        /// stands further than <c>MaxAccessDistance + 1</c> (6 m) away (ScheduleOne.Storage/StorageEntity.cs:130-141,
        /// :250-262). Nothing is sent over the network that way.
        /// </summary>
        private static void Pick(string[] parts)
        {
            string force = parts.Length > 1 ? parts[1].ToLowerInvariant() : null;
            if (force != null && force != "fail" && force != "pad") { Complain("fwpick: unknown option '" + parts[1] + "'; use fail or pad."); return; }
            if (PickerController.IsOpen) { Complain("fwpick: the picker is already open; fwui close closes it."); return; }
            if (_pickStage != 0) { Complain("fwpick: a pick is already running (step " + _pickStage + ")."); return; }
            _pickForce = force;

            FilterConfigPanel panel = Panel();
            if (panel == null) { Complain("fwpick: the filter window does not exist (ItemUIManager missing); load a save first."); return; }
            if (panel.IsOpen && panel.OpenSlot != null)
            {
                Say("fwpick: step 1 skipped, the filter window is already open; pressing Add.");
                _pickStage = 3; _pickWait = 1;
                return;
            }

            StorageMenu menu = StorageMenu.Instance;
            if (menu == null) { Complain("fwpick: the storage menu does not exist; load a save first."); return; }
            if (menu.IsOpen && menu.OpenedStorageEntity != null && HasFilterableSlot(menu.OpenedStorageEntity))
            {
                _pickEntity = menu.OpenedStorageEntity;
                Say("fwpick: step 1 skipped, the storage menu of '" + _pickEntity.StorageEntityName + "' is already open.");
                _pickStage = 2; _pickWait = 1;
                return;
            }
            if (menu.IsOpen) { Complain("fwpick: a storage menu without a filterable slot is open; close it first."); return; }

            Player player = Player.Local;
            if (player == null) { Complain("fwpick: no local player; load a save first."); return; }
            Vector3 at = player.transform.position;

            StorageEntity best = null;
            float bestDistance = float.MaxValue;
            int candidates = 0;
            foreach (StorageEntity e in UnityEngine.Object.FindObjectsOfType<StorageEntity>())
            {
                if (e == null || !HasFilterableSlot(e)) continue;
                candidates++;
                float d = Vector3.Distance(at, e.transform.position);
                if (d < bestDistance) { best = e; bestDistance = d; }
            }
            if (best == null) { Complain("fwpick: no storage with a filterable slot in this scene."); return; }

            Say("fwpick: step 1, opening the storage menu of '" + best.StorageEntityName + "', " + bestDistance.ToString("0.0") + " m away (" + candidates + " storages with a filter in the scene).");
            _pickEntity = best;
            menu.Open(best, (Il2CppSystem.Action)null);
            _pickStage = 2; _pickWait = 2;
        }

        private static bool HasFilterableSlot(StorageEntity e)
        {
            var slots = e.ItemSlots;
            if (slots == null) return false;
            for (int i = 0; i < slots.Count; i++)
                if (slots[i] != null && slots[i].CanPlayerSetFilter) return true;
            return false;
        }

        private static bool InEntity(ItemSlot slot, StorageEntity e)
        {
            if (slot == null || e == null) return false;
            var slots = e.ItemSlots;
            if (slots == null) return false;
            for (int i = 0; i < slots.Count; i++)
                if (slots[i] != null && slots[i].Pointer == slot.Pointer) return true;
            return false;
        }

        /// <summary>Per frame: the remaining steps of <see cref="Pick"/>.</summary>
        internal static void Tick()
        {
            if (_pickStage == 0) return;
            if (_pickWait-- > 0) return;
            try
            {
                switch (_pickStage)
                {
                    case 2:
                    {
                        StorageMenu menu = StorageMenu.Instance;
                        if (menu == null || !menu.IsOpen) { Complain("fwpick: step 2 stopped, the storage menu is not open (it closed again, or did not open)."); _pickStage = 0; return; }
                        ItemSlotFilterButton target = null;
                        int seen = 0;
                        foreach (ItemSlotFilterButton b in UnityEngine.Object.FindObjectsOfType<ItemSlotFilterButton>())
                        {
                            if (b == null || !b.gameObject.activeInHierarchy) continue;
                            seen++;
                            ItemSlot s = b.AssignedSlot;
                            if (s == null || !s.CanPlayerSetFilter || s.IsLocked) continue;
                            if (InEntity(s, _pickEntity)) { target = b; break; }
                        }
                        if (target == null) { Complain("fwpick: step 2 stopped, the storage menu is open but none of " + seen + " filter buttons on screen belongs to an unlocked filterable slot of '" + _pickEntity.StorageEntityName + "'."); _pickStage = 0; return; }
                        Say("fwpick: step 2, clicking the filter button of a slot in '" + _pickEntity.StorageEntityName + "'.");
                        target.Clicked();
                        _pickStage = 3; _pickWait = 2;
                        break;
                    }
                    case 3:
                    {
                        FilterConfigPanel panel = Panel();
                        if (panel == null || !panel.IsOpen) { Complain("fwpick: step 3 stopped, the filter window did not open."); _pickStage = 0; return; }
                        if (panel.OpenSlot == null) { Complain("fwpick: step 3 stopped, the filter window is open without a slot."); _pickStage = 0; return; }
                        Say("fwpick: step 3, pressing Add" + (_pickForce != null ? " (forced: " + _pickForce + ")" : "") + ".");
                        // Without a type the game covers the Add button.
                        if (panel.OpenSlot.PlayerFilter.Type == SlotFilter.EType.None) panel.FilterModeSelected(SlotFilter.EType.Whitelist);
                        PickerController.DebugForce = _pickForce;
                        panel.AddClicked();
                        _pickStage = 4; _pickWait = 2;
                        break;
                    }
                    default:
                        _pickStage = 0;
                        SayLines("fwpick: done. ", StateText());
                        break;
                }
            }
            catch (Exception e)
            {
                Complain("fwpick failed at step " + _pickStage + ": " + e);
                _pickStage = 0;
            }
        }

        /// <summary>The game's filter window and its row prefabs as a tree, for a control that has to match them.</summary>
        private static void Dump()
        {
            FilterConfigPanel panel = Panel();
            if (panel == null) { Complain("fwdump: the filter window does not exist; load a save first."); return; }
            Canvas canvas = panel.GetComponentInParent<Canvas>();
            Say("fwdump: canvas " + (canvas != null ? canvas.name + " " + canvas.renderMode + " scale " + canvas.scaleFactor + " order " + canvas.sortingOrder : "none"));
            Tree(panel.Rect, 0);
            Say("fwdump: --- category prefab");
            Tree(panel.CategoryPrefab.transform, 0);
            Say("fwdump: --- search item prefab");
            Tree(panel.SearchItemPrefab.transform, 0);
            Say("fwdump: --- item entry prefab");
            Tree(panel.ItemEntryPrefab.transform, 0);
        }

        private static void Tree(Transform t, int depth)
        {
            if (t == null || depth > 9) return;
            var sb = new StringBuilder("fwdump: ").Append(' ', depth * 2).Append(t.name).Append(t.gameObject.activeSelf ? "" : " (off)");
            RectTransform rt = t.GetComponent<RectTransform>();
            if (rt != null)
                sb.Append(" rect ").Append(rt.rect.width.ToString("0.#")).Append('x').Append(rt.rect.height.ToString("0.#"))
                  .Append(" at ").Append(rt.anchoredPosition.ToString()).Append(" anchors ").Append(rt.anchorMin.ToString()).Append(rt.anchorMax.ToString())
                  .Append(" pivot ").Append(rt.pivot.ToString());
            foreach (Component c in t.GetComponents<Component>())
            {
                if (c == null) continue;
                string type = c.GetIl2CppType().Name;
                if (type == "RectTransform" || type == "CanvasRenderer") continue;
                sb.Append(" [").Append(type);
                var img = c.TryCast<UnityEngine.UI.Image>();
                if (img != null) sb.Append(" #").Append(ColorUtility.ToHtmlStringRGBA(img.color)).Append(' ').Append(img.sprite != null ? img.sprite.name : "no sprite").Append(' ').Append(img.type).Append(" ppu ").Append(img.pixelsPerUnitMultiplier);
                var txt = c.TryCast<Il2CppTMPro.TextMeshProUGUI>();
                if (txt != null) sb.Append(" '").Append(txt.text).Append("' ").Append(txt.font != null ? txt.font.name : "no font").Append(' ').Append(txt.fontSize).Append(' ').Append(txt.fontStyle).Append(" #").Append(ColorUtility.ToHtmlStringRGBA(txt.color)).Append(' ').Append(txt.alignment);
                var grid = c.TryCast<UnityEngine.UI.GridLayoutGroup>();
                if (grid != null) sb.Append(" cell ").Append(grid.cellSize.ToString()).Append(" gap ").Append(grid.spacing.ToString());
                var btn = c.TryCast<UnityEngine.UI.Button>();
                if (btn != null) sb.Append(' ').Append(btn.transition).Append(" normal #").Append(ColorUtility.ToHtmlStringRGBA(btn.colors.normalColor)).Append(" hover #").Append(ColorUtility.ToHtmlStringRGBA(btn.colors.highlightedColor));
                sb.Append(']');
            }
            Say(sb.ToString());
            for (int i = 0; i < t.childCount; i++) Tree(t.GetChild(i), depth + 1);
        }

        private static void State() => SayLines("fwstate: ", StateText());

        /// <summary>One log line per text line, each with the prefix, so a log filter on "[Filterwise]" sees all of them.</summary>
        private static void SayLines(string prefix, string text)
        {
            foreach (string line in text.Split('\n'))
                if (line.Trim().Length > 0) Say(prefix + line.Trim());
        }

        private static string StateText()
        {
            var sb = new StringBuilder();
            sb.Append("picker ").Append(PickerController.IsOpen ? "open" : "closed")
              .Append(", switched ").Append(PickerController.Enabled ? "on" : "off")
              .Append(". Last route: ").Append(PickerController.LastRoute).Append(" (").Append(PickerController.LastReason).Append(")")
              .Append(". Opens ").Append(PickerController.Opens)
              .Append(", last open ").Append(PickerController.LastOpenMs.ToString("0.0")).Append(" ms")
              .Append(", game grid held back ").Append(PickerController.VanillaGridSuppressed).Append("x")
              .Append(". Last write: ").Append(PickerController.LastWrite).Append('.');

            FilterConfigPanel panel = Panel();
            if (panel != null)
            {
                bool searchActive = panel.SearchContainer != null && panel.SearchContainer.gameObject.activeSelf;
                sb.Append("\n  filter window ").Append(panel.IsOpen ? "open" : "closed")
                  .Append(", its search ").Append(searchActive ? "open" : "closed");
                if (panel.OpenSlot != null && panel.OpenSlot.PlayerFilter != null)
                {
                    SlotFilter f = panel.OpenSlot.PlayerFilter;
                    sb.Append(", slot filter ").Append(f.Type).Append(" with ").Append(f.ItemIDs != null ? f.ItemIDs.Count : 0)
                      .Append(" items, ").Append(f.AllowedQualities != null ? f.AllowedQualities.Count : 0).Append(" qualities");
                }
            }

            sb.Append("\n  sounds played: page ").Append(PickerSounds.Pages).Append(", tick ").Append(PickerSounds.Ticks)
              .Append(", mark ").Append(PickerSounds.Marks);
            sb.Append("\n  hooks: ").Append(HookState());

            PickerSession s = PickerController.Session;
            PickerWindow w = PickerController.Window;
            if (s != null && w != null)
            {
                sb.Append("\n  hover names: ").Append(w.DebugHoverNames());
                FilterCatalogue c = s.Catalogue;
                sb.Append("\n  catalogue ").Append(c.ItemCount).Append(" items, ").Append(c.Groups.Count).Append(" headings, ")
                  .Append(c.ClaimedCount).Append(" claimed, ").Append(c.OtherCount).Append(" under Other, built in ")
                  .Append(c.BuildMs.ToString("0.0")).Append(" ms");
                sb.Append("\n  headings:");
                foreach (CatalogueGroup g in c.Groups)
                    sb.Append(' ').Append(g.Label).Append('(').Append(g.Items.Count).Append(s.IsFolded(g) ? ",folded" : "").Append(')');
                sb.Append("\n  ticked ").Append(s.TickedCount).Append(", query '").Append(s.Query).Append("' -> ")
                  .Append(s.MatchCount).Append(" matches, ").Append(s.Rows.Count).Append(" rows, pool ")
                  .Append(w.PoolSize).Append(", window ").Append(w.PlaceText()).Append(", search ").Append(w.SearchFocused ? "has" : "without").Append(" the keyboard, Enter ticks ").Append(s.FirstMatch != null ? s.FirstMatch.Id : "nothing");
                w.VisibleRange(out int first, out int last);
                sb.Append("\n  on screen ").Append(first).Append("-").Append(last).Append(':');
                for (int i = first; i <= last && i < s.Rows.Count && i - first < 18; i++)
                {
                    PickerRow r = s.Rows[i];
                    sb.Append("\n    ").Append(i).Append(' ');
                    if (r.Kind == RowKind.Header)
                        sb.Append(s.IsFolded(r.Group) ? "[+] " : "[-] ").Append(r.Group.Label).Append(' ').Append(r.Ticked).Append('/').Append(r.Shown.Count);
                    else
                        for (int k = r.First; k < r.First + r.Count; k++)
                            sb.Append(s.IsTicked(r.Shown[k]) ? "[x]" : "").Append(r.Shown[k].Id).Append(' ');
                }
            }
            return sb.ToString();
        }

        private static string HookState()
        {
            string[] targets = { "OpenSearch", "UpdateSearch", "CloseSearch", "Update", "RefreshDisplay", "AddClicked" };
            var parts = new List<string>();
            foreach (string name in targets)
            {
                bool ours = false;
                int others = 0;
                try
                {
                    MethodBase m = AccessTools.Method(typeof(FilterConfigPanel), name);
                    HarmonyLib.Patches info = m != null ? HarmonyLib.Harmony.GetPatchInfo(m) : null;
                    if (info != null)
                    {
                        foreach (Patch p in info.Prefixes) { if (IsOurs(p)) ours = true; else others++; }
                        foreach (Patch p in info.Postfixes) { if (IsOurs(p)) ours = true; else others++; }
                    }
                }
                catch (Exception e) { parts.Add(name + " unreadable (" + e.Message + ")"); continue; }
                parts.Add(name + (ours ? " ok" : " MISSING") + (others > 0 ? " +" + others + " foreign" : ""));
            }
            return string.Join(", ", parts);
        }

        private static bool IsOurs(Patch p) => p.PatchMethod != null && p.PatchMethod.DeclaringType != null
            && p.PatchMethod.DeclaringType.Namespace == "Filterwise.Patches";

        private static void Ui(string[] parts)
        {
            PickerSession s = PickerController.Session;
            PickerWindow w = PickerController.Window;
            if (s == null || w == null) { Complain("fwui: the picker is not open; fwpick opens it."); return; }
            string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : "";
            string arg = parts.Length > 2 ? string.Join(" ", parts, 2, parts.Length - 2) : "";

            switch (sub)
            {
                case "search":
                    w.SearchText = arg;
                    if (s.SetQuery(arg)) w.RowsChanged(true);
                    Say("fwui: search '" + arg + "' -> " + s.MatchCount + " matches, " + s.Rows.Count + " rows.");
                    break;
                case "enter":
                    w.Search.onSubmit.Invoke(w.SearchText);
                    Say("fwui: Enter; " + s.TickedCount + " ticked. " + PickerController.LastWrite);
                    break;
                case "tick":
                {
                    if (!s.Catalogue.ById.TryGetValue(arg, out CatalogueEntry entry)) { Complain("fwui: '" + arg + "' is not in the picker's list."); return; }
                    int at = s.Rows.FindIndex(r => r.Kind == RowKind.Tiles && r.Shown.IndexOf(entry, r.First, r.Count) >= 0);
                    if (at < 0) { Complain("fwui: '" + arg + "' is folded away or does not match the search."); return; }
                    if (w.TileOf(entry) == null) w.ScrollToRow(at);
                    var tile = w.TileOf(entry);
                    if (tile == null) { Complain("fwui: no tile shows '" + arg + "' although row " + at + " is on screen."); return; }
                    tile.onClick.Invoke();
                    Say("fwui: " + entry.Id + " is now " + (s.IsTicked(entry) ? "ticked" : "unticked") + "; " + s.TickedCount + " ticked. " + PickerController.LastWrite);
                    break;
                }
                case "all":
                case "fold":
                {
                    int at = s.Rows.FindIndex(r => r.Kind == RowKind.Header && (string.Equals(r.Group.Label, arg, StringComparison.OrdinalIgnoreCase) || string.Equals(r.Group.Key, arg, StringComparison.OrdinalIgnoreCase)));
                    if (at < 0) { Complain("fwui: no heading '" + arg + "' in the list."); return; }
                    CatalogueGroup group = s.Rows[at].Group;
                    if (w.HeaderButton(group.Key, sub == "all") == null) w.ScrollToRow(at);
                    var button = w.HeaderButton(group.Key, sub == "all");
                    if (button == null) { Complain("fwui: heading '" + arg + "' has no button on screen."); return; }
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    button.onClick.Invoke();
                    Say("fwui: " + sub + " '" + group.Label + "', now " + (s.IsFolded(group) ? "folded" : "open") + "; " + s.TickedCount + " ticked, " + s.Rows.Count + " rows, " + sw.Elapsed.TotalMilliseconds.ToString("0.0") + " ms. " + PickerController.LastWrite);
                    break;
                }
                case "scroll":
                    if (!int.TryParse(arg, out int to)) { Complain("fwui: scroll needs a row number."); return; }
                    w.ScrollToRow(to);
                    w.VisibleRange(out int first, out int last);
                    Say("fwui: rows " + first + "-" + last + " on screen.");
                    break;
                case "sweep":
                    if (SweepTest.Running) { Complain("fwui: a sweep is running."); return; }
                    if (!float.TryParse(arg, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float seconds) || seconds <= 0f) seconds = 5f;
                    SweepTest.Start(seconds, Say);
                    Say("fwui: measuring " + seconds + " s at rest and " + seconds + " s of sweeping; the result follows in the log.");
                    break;
                case "pace":
                    if (!float.TryParse(arg, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float pace) || pace <= 0f) { Complain("fwui: pace needs a number above 0; 1 is real speed."); return; }
                    PickerMotion.Pace = pace;
                    Say("fwui: movement takes " + pace + " times as long.");
                    break;
                case "close":
                    PickerController.Close("fwui close");
                    Say("fwui: closed.");
                    break;
                default:
                    Complain("fwui: use search <text> | enter | tick <itemId> | all <heading> | fold <heading> | scroll <n> | pace <x> | sweep [seconds] | close.");
                    break;
            }
        }

        private static void Demo(string[] parts)
        {
            Headings.DebugForget(DemoSource);
            FilterCatalogue.DebugTreatAsModded.Clear();
            if (parts.Length > 1 && parts[1].ToLowerInvariant() == "off")
            {
                Say("fwdemo: demo heading removed; no item counts as a mod item.");
                return;
            }
            // With a name the heading stands alone, for public screenshots: no vanilla item is shown as a mod item.
            string name = parts.Length > 1 ? string.Join(" ", parts, 1, parts.Length - 1) : null;
            Headings.RegisterHeading(DemoSource, "demo", name ?? "Demo heading", 10);
            Headings.ClaimItem(DemoSource, "demo", "ogkush");
            Headings.ClaimItem(DemoSource, "demo", "sourdiesel");
            if (name != null)
            {
                Say("fwdemo: '" + name + "' claims ogkush and sourdiesel. Takes effect on the next open.");
                return;
            }
            FilterCatalogue.DebugTreatAsModded.Add("cocaine");
            FilterCatalogue.DebugTreatAsModded.Add("meth");
            Say("fwdemo: 'Demo heading' claims ogkush and sourdiesel; cocaine and meth count as mod items and go under Other. Takes effect on the next open.");
        }

        private static void Clear()
        {
            FilterConfigPanel panel = Panel();
            if (panel == null || !panel.IsOpen || panel.OpenSlot == null) { Complain("fwclear: no filter window is open; use fwpick first."); return; }
            if (PickerController.IsOpen) { Complain("fwclear: the picker is open; fwui close closes it."); return; }
            SlotFilter next = panel.OpenSlot.PlayerFilter.Clone();
            next.ItemIDs.Clear();
            panel.OpenSlot.SetPlayerFilter(next);
            panel.RefreshDisplay();
            Say("fwclear: the slot's filter holds no item.");
        }

        private static void Scale(string[] parts)
        {
            if (parts.Length < 2 || !float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float scale)) { Complain("fwscale: needs a number from 0.7 to 1.5."); return; }
            Il2CppScheduleOne.UI.CanvasScaler.SetScaleFactor(scale);
            Say("fwscale: interface scale " + scale + ".");
        }

        private static void PickerSwitch(string[] parts)
        {
            string v = parts.Length > 1 ? parts[1].ToLowerInvariant() : "";
            if (v == "on") PickerController.Enabled = true;
            else if (v == "off") PickerController.Enabled = false;
            else { Complain("fwpicker: use on or off. Now " + (PickerController.Enabled ? "on" : "off") + "."); return; }
            Say("fwpicker: " + (PickerController.Enabled ? "the picker opens behind Add." : "the game's own window opens behind Add."));
        }

        private static void ListHeadings()
        {
            Dictionary<string, string> claims = Headings.BuildClaims();
            var perHeading = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string key in claims.Values)
                perHeading[key] = perHeading.TryGetValue(key, out int n) ? n + 1 : 1;

            var sb = new StringBuilder();
            sb.Append("fwheadings: ").Append(Headings.Count).Append(" registered, ")
              .Append(claims.Count).Append(" claimed item(s), ")
              .Append(Headings.ProviderCount).Append(" member provider(s).");
            foreach (Heading h in Headings.Ordered())
            {
                perHeading.TryGetValue(h.Key, out int count);
                sb.Append("\n  ").Append(h.Key).Append("  '").Append(h.Shown).Append("'  sort ")
                  .Append(h.SortOrder == int.MaxValue ? "last" : h.SortOrder.ToString())
                  .Append(h.FoldedByDefault ? "  folded" : "")
                  .Append("  items ").Append(h.Key == Headings.OtherKey ? "(unclaimed)" : count.ToString());
            }
            Say(sb.ToString());
        }

        /// <summary>
        /// Runs the consumer side of the API against the live host: find the bridge by name, read the ABI, invoke
        /// the delegates. Expected: the heading exists, the fixed claim holds, the provider adds its second item,
        /// and the provider's attempt to claim the first item again loses to the fixed claim.
        /// </summary>
        private static void SelfTest()
        {
            var fails = new List<string>();

            Type bridge = Type.GetType("Filterwise.Bridge.FilterwiseBridge, Filterwise", false);
            if (bridge == null) { Complain("fwselftest FAIL: bridge type not found by name."); return; }

            object abi = bridge.GetField("AbiVersion", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
            var heading = Bound<Action<string, string, string, int>>(bridge, "RegisterHeading");
            var claim = Bound<Action<string, string, string>>(bridge, "ClaimItem");
            var members = Bound<Action<string, string, Func<string[]>>>(bridge, "RegisterMembers");
            if (heading == null) fails.Add("RegisterHeading is not bound");
            if (claim == null) fails.Add("ClaimItem is not bound");
            if (members == null) fails.Add("RegisterMembers is not bound");
            if (fails.Count > 0) { Complain("fwselftest FAIL (ABI " + abi + "): " + string.Join("; ", fails)); return; }

            Headings.DebugForget(SelfTestSource);
            heading(SelfTestSource, "demo", "Self test", 50);
            claim(SelfTestSource, "demo", "ogkush");
            members(SelfTestSource, "demo", () => new[] { "ogkush", "cocaine" });
            heading("filterwise", "spoof", "Must be rejected", 0);

            string key = SelfTestSource + ":demo";
            if (!Headings.TryGet(key, out Heading h)) fails.Add("heading " + key + " missing");
            else if (h.Label != "Self test" || h.SortOrder != 50) fails.Add("heading reads back as '" + h.Label + "' sort " + h.SortOrder);
            if (Headings.TryGet("filterwise:spoof", out _)) fails.Add("reserved source was accepted");

            Dictionary<string, string> claims = Headings.BuildClaims();
            if (!claims.TryGetValue("ogkush", out string a) || a != key) fails.Add("ogkush -> " + (a ?? "unclaimed"));
            if (!claims.TryGetValue("cocaine", out string b) || b != key) fails.Add("cocaine -> " + (b ?? "unclaimed"));

            int removed = Headings.DebugForget(SelfTestSource);
            if (fails.Count == 0) Say("fwselftest PASS: ABI " + abi + ", heading registered, fixed and live claims resolved, reserved source rejected, " + removed + " test heading removed.");
            else Complain("fwselftest FAIL: " + string.Join("; ", fails));
        }

        private static T Bound<T>(Type t, string field) where T : class
            => t.GetField(field, BindingFlags.Public | BindingFlags.Static)?.GetValue(null) as T;

        // ---- output ---------------------------------------------------------------------------------------

        private static readonly List<string> _pending = new();

        private static void Say(string message)
        {
            Core.Log.Msg(message);
            _pending.Add(message);
        }

        private static void Complain(string message)
        {
            Core.Log.Warning(message);
            _pending.Add(message);
        }

        /// <summary>
        /// Writes queued lines into the in-game console one frame after the command ran. Writing from inside
        /// <c>Console.SubmitCommand</c> re-enters the console mid-submit; a frame later it is idle.
        /// </summary>
        internal static void FlushToConsole()
        {
            if (_pending.Count == 0) return;
            string[] lines = _pending.ToArray();
            _pending.Clear();
            for (int i = 0; i < lines.Length; i++)
            {
                try { Il2CppScheduleOne.Console.Log(lines[i]); }
                catch (Exception e) { Core.Log.Warning("Could not write to the in-game console: " + e.Message); }
            }
        }
    }

    // Both overloads are patched: the console UI and scripted submitters do not agree on which one they take.
    [HarmonyPatch(typeof(Il2CppScheduleOne.Console), nameof(Il2CppScheduleOne.Console.SubmitCommand), new Type[] { typeof(string) })]
    internal static class Fw_Console_SubmitCommand_String_Patch
    {
        private static bool Prefix(string args)
        {
            try { return !TestKit.TryHandle(args); }
            catch (Exception e) { Core.Log.Error("Console patch (string) failed: " + e); return true; }
        }
    }

    [HarmonyPatch(typeof(Il2CppScheduleOne.Console), nameof(Il2CppScheduleOne.Console.SubmitCommand), new Type[] { typeof(Il2CppSystem.Collections.Generic.List<string>) })]
    internal static class Fw_Console_SubmitCommand_List_Patch
    {
        private static bool Prefix(Il2CppSystem.Collections.Generic.List<string> args)
        {
            try { return !TestKit.TryHandle(args); }
            catch (Exception e) { Core.Log.Error("Console patch (list) failed: " + e); return true; }
        }
    }
}
#endif
