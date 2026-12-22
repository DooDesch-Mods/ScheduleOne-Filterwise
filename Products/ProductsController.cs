using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using Il2CppScheduleOne.Product;
using UnityEngine.UI;
using PMApp = Il2CppScheduleOne.UI.Phone.ProductManagerApp.ProductManagerApp;
using TypeContainer = Il2CppScheduleOne.UI.Phone.ProductManagerApp.ProductTypeContainer;

namespace Filterwise.Products
{
    /// <summary>
    /// View filters for the vanilla Products phone app (DESIGN.md section 3).
    ///
    /// A filter only switches existing <c>ProductEntry</c> objects on and off, and the sort only changes their order
    /// inside their group; nothing is destroyed, replaced or written. Regular and favourite entries are filtered alike,
    /// because a favourite is a second entry for the same product
    /// (ScheduleOne.UI.Phone.ProductManagerApp/ProductManagerApp.cs:102-113). A group whose entries are all hidden is
    /// hidden as a whole: vanilla's "None" line counts children, not visible children (ProductTypeContainer.cs:39-43),
    /// and would otherwise leave an empty heading. Groups are found by component, so a group another mod adds to the
    /// app is filtered the same way as the game's.
    ///
    /// The selected product and the details pane are never touched, so a product the filter hides stays in the details
    /// pane until the player picks another one.
    ///
    /// Listing and favourite changes are noticed by comparing the sizes of the game's listed and favourite lists each
    /// frame while the app is open (every change adds or removes exactly one product), instead of subscribing to
    /// ProductManager's events: no IL2CPP delegate has to be kept alive or removed again (DESIGN.md section 5,
    /// "Event delegates").
    ///
    /// Headings registered through the API are a filter here too (<see cref="ProductGroups"/>): the Mod chip shows the
    /// products of one mod, or only the game's.
    /// </summary>
    internal static class ProductsController
    {
        /// <summary>
        /// On by default: a mod with its own Products bar steps aside while Filterwise is installed, so off would
        /// leave the app without filters. <c>fwprod off</c> (Debug builds) switches it off for a test. Other mods read
        /// it through the API (<c>Filters.ProductFiltersOn</c>).
        /// </summary>
        internal static bool Enabled = true;

        private static PMApp _app;
        private static IntPtr _appPtr;
        private static ProductsToolbar _bar;
        private static ScrollRect _scroll;
        private static RectTransform _content;
        private static readonly List<TypeContainer> _groups = new();
        private static readonly Dictionary<IntPtr, bool> _originallyActive = new();

        private static bool _dirty;
        private static bool _groupsStale = true;
        private static bool _scrollTop;
        private static int _seenEntries = -1, _seenFavEntries = -1, _seenListed = -1, _seenFavourited = -1;
        private static bool _tickFailed;

        // For the state command and the log.
        internal static string Status = "waiting for the Products app";
        internal static int Shown, Total, FavShown, FavTotal, GroupsShown, GroupsTotal, Applies, LastMoved;
        internal static double LastFilterMs, LastLayoutMs;
        internal static string LastWhy = "none";

        internal static bool IsAttached => _bar != null && !_bar.IsGone;
        internal static bool AppOpen => AppAlive && _app.isOpen;
        // UnityEngine.Object's == null also answers true for a destroyed native object.
        private static bool AppAlive => _app != null;

        // ---- hooks ---------------------------------------------------------------------------------------------

        /// <summary>ProductManagerApp.Start postfix: vanilla has built every entry (ProductManagerApp.cs:44-62).</summary>
        internal static void OnAppStarted(PMApp app)
        {
            if (app == null) { Core.Log.Warning("Products filters: the Products app started without an instance; nothing attached."); return; }
            if (_appPtr != IntPtr.Zero && _appPtr != app.Pointer) Forget("a new Products app started (another save)");
            Adopt(app);
            if (!Enabled)
            {
                Status = "switched off (fwprod on)";
                Core.LogDebug("Products app started; the Products filters are switched off.");
                return;
            }
            Attach("app started");
        }

        /// <summary>ProductManagerApp.SetOpen postfix.</summary>
        internal static void OnAppSetOpen(PMApp app, bool open)
        {
            if (!open)
            {
                if (IsAttached) _bar.CloseEffects();
                return;
            }
            if (app == null) return;
            if (_appPtr != app.Pointer)
            {
                if (_appPtr != IntPtr.Zero) Forget("the Products app was replaced");
                Adopt(app);
            }
            if (!Enabled) return;
            if (!IsAttached) Attach("first open");
            if (!IsAttached) return;
            _groupsStale = true;
            RefreshGroupKeys();
            _bar.Sync();
            Apply(_scrollTop, "app opened");
        }

        /// <summary>ProductManagerApp.CreateEntry postfix: a newly discovered product gets the current filter and order.</summary>
        internal static void OnEntryCreated()
        {
            _dirty = true;
            _groupsStale = true;
        }

        private static void Adopt(PMApp app)
        {
            _app = app;
            _appPtr = app.Pointer;
            ProductFacts.Clear();
            ProductOrder.Forget();
        }

        // ---- attach / detach -----------------------------------------------------------------------------------

        private static PMApp FindApp()
        {
            if (AppAlive) return _app;
            PMApp found = UnityEngine.Object.FindObjectOfType<PMApp>();
            if (found != null) Adopt(found);
            return found;
        }

        /// <summary>Console switch. On attaches to the app if it exists; off puts the app back as vanilla built it.</summary>
        internal static void SetEnabled(bool on)
        {
            Enabled = on;
            if (!on)
            {
                Detach("switched off");
                Status = "switched off (fwprod on)";
                return;
            }
            if (FindApp() == null)
            {
                Status = "switched on, waiting for the Products app";
                return;
            }
            if (!IsAttached) Attach("switched on");
            if (IsAttached && AppOpen) Apply(true, "switched on");
        }

        private static void Attach(string why)
        {
            if (!AppAlive) { Status = "the Products app is gone"; Core.Log.Warning("Products filters: no Products app to attach to (" + why + ")."); return; }

            ProductsToolbar bar = null;
            try
            {
                TypeContainer anyGroup = FirstListGroup();
                Transform content = anyGroup != null ? anyGroup.transform.parent : null;
                if (content == null) Core.Log.Warning("Products filters: no product group in the scroll list; the 'No products match.' line is left out.");
                ScrollRect scroll = FindScroll(anyGroup != null ? anyGroup.transform : null);
                if (scroll == null) Core.Log.Warning("Products filters: no scroll view above the product groups; a changed filter does not scroll the list to the top.");

                bar = ProductsToolbar.Build(_app, content);

                _bar = bar;
                _scroll = scroll;
                _content = content != null ? content.GetComponent<RectTransform>() : null;
                _groups.Clear();
                _originallyActive.Clear();
                _groupsStale = true;
                RefreshGroups();
                _dirty = true;
                _tickFailed = false;
                _bar.SettleColumn();
                Status = "attached (" + why + ")";

                var entries = _app.entries;
                Core.Log.Msg("Products filters attached (" + why + "): search field " + (bar.HasSearchField ? "cloned" : "MISSING")
                    + ", chips under it, " + _groups.Count + " product groups, " + (entries != null ? entries.Count : 0)
                    + " products. Filter: " + ProductFilterState.Describe() + ".");
            }
            catch (Exception e)
            {
                Core.Log.Error("Products filters could not be attached; the Products app stays as the game built it: " + e);
                Status = "attach failed: " + e.Message;
                try { bar?.Destroy(); } catch (Exception e2) { Core.Log.Warning("Half-built Products filter controls could not be removed: " + e2.Message); }
                _bar = null;
                _groups.Clear();
                _originallyActive.Clear();
            }
        }

        /// <summary>A group in the scrolling list (not the favourites strip), to find the list's content and scroll view.</summary>
        private static TypeContainer FirstListGroup()
        {
            var types = _app.ProductTypeContainers;
            if (types != null)
                for (int i = 0; i < types.Count; i++)
                    if (types[i] != null) return types[i];
            return _app.FavouritesContainer;
        }

        private static ScrollRect FindScroll(Transform from)
        {
            Transform t = from != null ? from.parent : null;
            for (int depth = 0; t != null && depth < 8; depth++, t = t.parent)
            {
                ScrollRect s = t.GetComponent<ScrollRect>();
                if (s != null) return s;
            }
            return null;
        }

        /// <summary>
        /// Every product group under the app, found by component, so groups another mod adds are included. A group's
        /// activeness is recorded the first time it is seen: vanilla never switches a group on or off
        /// (only its entries holder and "None" line, ProductTypeContainer.cs:39-43), so that state is the game's.
        /// </summary>
        private static void RefreshGroups()
        {
            if (!_groupsStale || !AppAlive) return;
            _groupsStale = false;
            _groups.Clear();
            var found = _app.GetComponentsInChildren<TypeContainer>(true);
            if (found == null) return;
            for (int i = 0; i < found.Length; i++)
            {
                TypeContainer c = found[i];
                if (c == null) continue;
                _groups.Add(c);
                if (!_originallyActive.ContainsKey(c.Pointer)) _originallyActive[c.Pointer] = c.gameObject.activeSelf;
            }
        }

        /// <summary>Removes the controls, shows every product and group as vanilla left them, and puts the order back.</summary>
        private static void Detach(string why)
        {
            if (!IsAttached) return;
            int restored = 0, moved = 0;
            try { _bar.Destroy(); }
            catch (Exception e) { Core.Log.Warning("The Products filter controls could not be destroyed cleanly: " + e.Message); }

            if (AppAlive)
            {
                try
                {
                    restored += ShowAll(_app.entries);
                    restored += ShowAll(_app.favouriteEntries);
                    _groupsStale = true;
                    RefreshGroups();
                    foreach (TypeContainer c in _groups)
                    {
                        bool orig = !_originallyActive.TryGetValue(c.Pointer, out bool o) || o;
                        if (c.gameObject.activeSelf != orig) c.gameObject.SetActive(orig);
                        if (orig) c.RefreshNoneDisplay();
                    }
                    moved = ProductOrder.Apply(_groups, SortMode.Default);
                    _bar.SettleColumn();
                    if (_content != null) LayoutRebuilder.ForceRebuildLayoutImmediate(_content);
                }
                catch (Exception e) { Core.Log.Error("The Products app could not be fully restored after the filters were removed; reopening the save restores it: " + e); }
            }

            Core.Log.Msg("Products filters removed (" + why + "): " + restored + " hidden products shown again, " + moved + " tiles put back in game order.");
            ClearRefs();
        }

        private static int ShowAll(Il2CppSystem.Collections.Generic.List<ProductEntry> list)
        {
            int n = 0;
            if (list == null) return 0;
            for (int i = 0; i < list.Count; i++)
            {
                ProductEntry e = list[i];
                if (e == null) continue;
                GameObject go = e.gameObject;
                if (!go.activeSelf) { go.SetActive(true); n++; }
            }
            return n;
        }

        /// <summary>The app is gone or replaced; its objects went with it, so there is nothing to restore.</summary>
        private static void Forget(string why)
        {
            if (IsAttached) Core.Log.Msg("Products filters let go of the old app: " + why + ". The filter itself stays.");
            try { _bar?.Destroy(); }
            catch (Exception e) { Core.Log.Warning("The old Products filter controls could not be destroyed: " + e.Message); }
            ClearRefs();
            _app = null;
            _appPtr = IntPtr.Zero;
            ProductOrder.Forget();
            Status = "waiting for the Products app";
        }

        private static void ClearRefs()
        {
            _bar = null;
            _scroll = null;
            _content = null;
            _groups.Clear();
            _originallyActive.Clear();
            _groupsStale = true;
            _seenEntries = _seenFavEntries = _seenListed = _seenFavourited = -1;
        }

        // ---- per frame -----------------------------------------------------------------------------------------

        internal static void Tick()
        {
            if (_bar == null || _tickFailed) return;
            try
            {
                if (_bar.IsGone || !AppAlive)
                {
                    Forget("the Products app is gone (scene change)");
                    return;
                }
                if (!_app.isOpen) return;

                _bar.Tick();

                var entries = _app.entries;
                var favEntries = _app.favouriteEntries;
                int e = entries != null ? entries.Count : 0;
                int fe = favEntries != null ? favEntries.Count : 0;
                if (e != _seenEntries || fe != _seenFavEntries) { _dirty = true; _groupsStale = true; }
                // A new product can be the first of its mod, which brings the Mod chip or another step in it.
                if (e != _seenEntries) { RefreshGroupKeys(); _bar.Sync(); }
                if (ProductFilterState.Listed != ListedMode.Any)
                {
                    var listed = ProductManager.ListedProducts;
                    if ((listed != null ? listed.Count : 0) != _seenListed) _dirty = true;
                }
                if (ProductFilterState.FavouritesOnly)
                {
                    var fav = ProductManager.FavouritedProducts;
                    if ((fav != null ? fav.Count : 0) != _seenFavourited) _dirty = true;
                }

                if (_dirty) Apply(_scrollTop, "change");
            }
            catch (Exception ex)
            {
                // Once, not every frame: switch the filters off and give the player the plain app back.
                _tickFailed = true;
                Core.Log.Error("Products filters failed while the app was open and are switched off; the Products app works as usual: " + ex);
                try { Enabled = false; Detach("error"); }
                catch (Exception ex2) { Core.Log.Error("Products filters could not be removed after the error: " + ex2); }
                Status = "switched off after an error: " + ex.Message;
            }
        }

        // ---- changes from the controls and the console ---------------------------------------------------------

        /// <summary>The search field's listener: every keystroke filters at once.</summary>
        internal static void SearchTyped(string text)
        {
            ProductFilterState.Search = text ?? "";
            LastWhy = "search '" + ProductFilterState.Search + "'";
            if (AppOpen && IsAttached) Apply(true, LastWhy);
            else { _dirty = true; _scrollTop = true; }
        }

        internal static void ToggleFavourites()
        {
            ProductFilterState.FavouritesOnly = !ProductFilterState.FavouritesOnly;
            Changed("favourites " + (ProductFilterState.FavouritesOnly ? "only" : "all"));
        }

        /// <summary>All types, then each drug type that has a product in the app, in the game's order, then all again.</summary>
        internal static void CycleType()
        {
            List<EDrugType> present = TypesPresent();
            EDrugType? next = null;
            if (!ProductFilterState.Type.HasValue) { if (present.Count > 0) next = present[0]; }
            else
            {
                int at = present.IndexOf(ProductFilterState.Type.Value);
                if (at >= 0 && at + 1 < present.Count) next = present[at + 1];
            }
            ProductFilterState.Type = next;
            Changed("type " + (next.HasValue ? next.Value.ToString() : "all"));
        }

        /// <summary>Every mod, then the game's own products, then each mod heading with a product in the app, then all again.</summary>
        internal static void CycleGroup()
        {
            RefreshGroupKeys();
            int at = ProductFilterState.GroupKey == null ? -1 : GroupKeys.IndexOf(ProductFilterState.GroupKey);
            ProductFilterState.GroupKey = at + 1 < GroupKeys.Count ? GroupKeys[at + 1] : null;
            RefreshGroupKeys();
            Changed("mod " + (ProductFilterState.GroupKey ?? "all"));
        }

        internal static void CycleListed()
        {
            ProductFilterState.Listed = ProductFilterState.Listed == ListedMode.Any ? ListedMode.Listed
                : ProductFilterState.Listed == ListedMode.Listed ? ListedMode.Unlisted : ListedMode.Any;
            Changed("listed: " + ProductFilterState.Listed.ToString().ToLowerInvariant());
        }

        /// <summary>Default, A-Z, and the two rank modes while a mod has registered a rank.</summary>
        internal static void CycleSort()
        {
            SortMode m = ProductFilterState.Sort;
            SortMode next = m == SortMode.Default ? SortMode.Name
                : m == SortMode.Name ? (ProductRank.Available ? SortMode.RankUp : SortMode.Default)
                : m == SortMode.RankUp ? SortMode.RankDown : SortMode.Default;
            SetSort(next);
        }

        internal static void SetSort(SortMode mode)
        {
            ProductFilterState.Sort = mode;
            Changed("sort " + ProductRank.Caption(mode));
        }

        /// <summary>An effect box was pressed: tick or untick that effect.</summary>
        internal static void ToggleEffect(string effectId)
        {
            if (string.IsNullOrEmpty(effectId)) return;
            bool ticked = ProductFilterState.EffectIds.Add(effectId);
            if (!ticked) ProductFilterState.EffectIds.Remove(effectId);
            Changed("effect " + effectId + (ticked ? " ticked" : " unticked"));
        }

        /// <summary>The filter changed: show it on the controls and apply it now if the app is open, else on open.</summary>
        internal static void Changed(string what)
        {
            LastWhy = what;
            if (!IsAttached) return;
            _bar.Sync();
            if (AppOpen) Apply(true, what);
            else { _dirty = true; _scrollTop = true; }
        }

        // ---- applying ------------------------------------------------------------------------------------------

        /// <summary>Switches every entry and group on or off for the current filter, sorts, then lays the list out once.</summary>
        internal static void Apply(bool scrollTop, string why)
        {
            if (!IsAttached || !AppAlive) return;
            var sw = Stopwatch.StartNew();

            RefreshGroups();
            bool active = ProductFilterState.IsActive;
            string[] tokens = ProductFilterState.Tokens();
            HashSet<IntPtr> listed = null, favourited = null;
            ProductGroups mods = ProductFilterState.GroupKey != null ? ProductGroups.Read() : null;
            if (active)
            {
                listed = PointerSet(ProductManager.ListedProducts);
                favourited = PointerSet(ProductManager.FavouritedProducts);
            }

            var perParent = new Dictionary<IntPtr, int>();
            int changed = 0;
            int shown = 0, total = 0, favShown = 0, favTotal = 0;
            Filter(_app.entries, active, tokens, listed, favourited, mods, perParent, ref shown, ref total, ref changed);
            Filter(_app.favouriteEntries, active, tokens, listed, favourited, mods, perParent, ref favShown, ref favTotal, ref changed);

            int groupsShown = 0;
            bool groupChanged = false;
            foreach (TypeContainer c in _groups)
            {
                if (c == null) continue;
                bool orig = !_originallyActive.TryGetValue(c.Pointer, out bool o) || o;
                bool want = orig;
                if (active && orig)
                {
                    RectTransform holder = c.Enteries;
                    want = holder != null && perParent.TryGetValue(holder.Pointer, out int n) && n > 0;
                }
                GameObject go = c.gameObject;
                if (go.activeSelf != want) { go.SetActive(want); groupChanged = true; }
                if (want) groupsShown++;
            }
            if (!active && (changed > 0 || groupChanged))
                foreach (TypeContainer c in _groups)
                    if (c != null && c.gameObject.activeSelf) c.RefreshNoneDisplay();

            int moved = ProductOrder.Apply(_groups, ProductFilterState.Sort);

            _bar.ShowNoMatch(active && shown == 0 && favShown == 0);

            LastFilterMs = sw.Elapsed.TotalMilliseconds;
            sw.Restart();
            if ((changed > 0 || groupChanged || moved > 0) && _content != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(_content);
            if (scrollTop && _scroll != null) _scroll.verticalNormalizedPosition = 1f;
            LastLayoutMs = sw.Elapsed.TotalMilliseconds;

            Shown = shown; Total = total; FavShown = favShown; FavTotal = favTotal;
            GroupsShown = groupsShown; GroupsTotal = _groups.Count;
            LastMoved = moved;
            Applies++;
            LastWhy = why;

            var le = _app.entries;
            var lf = _app.favouriteEntries;
            _seenEntries = le != null ? le.Count : 0;
            _seenFavEntries = lf != null ? lf.Count : 0;
            var pl = ProductManager.ListedProducts;
            var pf = ProductManager.FavouritedProducts;
            _seenListed = pl != null ? pl.Count : 0;
            _seenFavourited = pf != null ? pf.Count : 0;
            _dirty = false;
            _scrollTop = false;

            Core.LogDebug("Products filter applied (" + why + "): " + ResultLine());
        }

        private static void Filter(Il2CppSystem.Collections.Generic.List<ProductEntry> list, bool active, string[] tokens,
            HashSet<IntPtr> listed, HashSet<IntPtr> favourited, ProductGroups mods, Dictionary<IntPtr, int> perParent,
            ref int shown, ref int total, ref int changed)
        {
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                ProductEntry e = list[i];
                if (e == null) continue;
                total++;
                bool show = true;
                if (active)
                {
                    ProductFacts f = ProductFacts.For(e.Definition);
                    show = f != null && ProductFilterState.Matches(f, tokens, listed, favourited, mods);
                }
                GameObject go = e.gameObject;
                if (go.activeSelf != show) { go.SetActive(show); changed++; }
                if (!show) continue;
                shown++;
                if (active)
                {
                    Transform parent = e.transform.parent;
                    if (parent != null)
                    {
                        IntPtr p = parent.Pointer;
                        perParent[p] = perParent.TryGetValue(p, out int n) ? n + 1 : 1;
                    }
                }
            }
        }

        private static HashSet<IntPtr> PointerSet(Il2CppSystem.Collections.Generic.List<ProductDefinition> list)
        {
            var set = new HashSet<IntPtr>();
            if (list == null) return set;
            for (int i = 0; i < list.Count; i++)
            {
                ProductDefinition d = list[i];
                if (d != null) set.Add(d.Pointer);
            }
            return set;
        }

        /// <summary>Reads every product in the app once, so the effect list knows every effect.</summary>
        internal static int EnsureAllFacts()
        {
            if (!AppAlive) return 0;
            var entries = _app.entries;
            if (entries == null) return 0;
            for (int i = 0; i < entries.Count; i++)
            {
                ProductEntry e = entries[i];
                if (e != null) ProductFacts.For(e.Definition);
            }
            return ProductFacts.Count;
        }

        // ---- options -------------------------------------------------------------------------------------------

        /// <summary>What the Mod chip cycles through. Empty while every product is the game's; the chip is hidden then.</summary>
        internal static List<string> GroupKeys { get; private set; } = new();

        private static void RefreshGroupKeys()
        {
            var ids = new List<string>();
            if (AppAlive && _app.entries != null)
            {
                var entries = _app.entries;
                for (int i = 0; i < entries.Count; i++)
                {
                    ProductEntry e = entries[i];
                    ProductFacts f = e != null ? ProductFacts.For(e.Definition) : null;
                    if (f != null) ids.Add(f.Id);
                }
            }
            GroupKeys = ProductGroups.Read().Options(ids, ProductFilterState.GroupKey);
        }

        /// <summary>Drug types with at least one product in the app, in the enum's order.</summary>
        internal static List<EDrugType> TypesPresent()
        {
            var seen = new HashSet<EDrugType>();
            if (AppAlive && _app.entries != null)
            {
                var entries = _app.entries;
                for (int i = 0; i < entries.Count; i++)
                {
                    ProductEntry e = entries[i];
                    ProductFacts f = e != null ? ProductFacts.For(e.Definition) : null;
                    if (f != null && f.HasType) seen.Add(f.Type);
                }
            }
            var list = new List<EDrugType>(seen);
            list.Sort((a, b) => ((int)a).CompareTo((int)b));
            return list;
        }

        /// <summary>
        /// Every effect on a product in the app (ID, name), by name. Ticked effects stay in the list even when no
        /// product carries them any more; without their box the filter could hide everything and not be switched off.
        /// </summary>
        internal static List<KeyValuePair<string, string>> EffectOptions()
        {
            var sw = Stopwatch.StartNew();
            int products = EnsureAllFacts();
            var effects = new List<KeyValuePair<string, string>>(ProductFacts.EffectNames);
            foreach (string id in ProductFilterState.EffectIds)
                if (!ProductFacts.EffectNames.ContainsKey(id)) effects.Add(new KeyValuePair<string, string>(id, id));
            effects.Sort((a, b) => string.Compare(a.Value, b.Value, StringComparison.OrdinalIgnoreCase));
            Core.LogDebug("Effect list: " + effects.Count + " effects over " + products + " products, " + sw.Elapsed.TotalMilliseconds.ToString("0.0") + " ms.");
            return effects;
        }

        // ---- state ---------------------------------------------------------------------------------------------

        internal static string ResultLine()
        {
            if (!IsAttached) return "not applied: " + Status + ".";
            if (!AppOpen) return "the Products app is closed; the filter applies when it opens (" + ProductFilterState.Describe() + ").";
            return "rows shown " + Shown + " of " + Total + " products, favourites " + FavShown + " of " + FavTotal
                + ", groups " + GroupsShown + " of " + GroupsTotal + ", tiles moved " + LastMoved + ", filter " + LastFilterMs.ToString("0.00") + " ms, layout "
                + LastLayoutMs.ToString("0.00") + " ms (" + ProductFilterState.Describe() + ").";
        }

        internal static string StateText()
        {
            var sb = new StringBuilder();
            sb.Append("switch ").Append(Enabled ? "on" : "off").Append(", ").Append(Status)
              .Append(", app ").Append(AppAlive ? (_app.isOpen ? "open" : "closed") : "not found")
              .Append(", applies ").Append(Applies).Append(", last change: ").Append(LastWhy);
            sb.Append("\nfilter: ").Append(ProductFilterState.Describe()).Append(ProductFilterState.IsActive ? " (active)" : " (none)");
            sb.Append("\n").Append(ResultLine());
            sb.Append("\ncontrols: ").Append(IsAttached ? _bar.Describe() : "not built");
            sb.Append("\nproducts read: ").Append(ProductFacts.Count).Append(", effects known: ").Append(ProductFacts.EffectNames.Count)
              .Append(", rank: ").Append(ProductRank.Available ? "'" + ProductRank.Label + "' from " + ProductRank.Source : "none registered");
            if (AppAlive)
            {
                ProductEntry sel = _app.selectedEntry;
                ProductDefinition detail = _app.DetailPanel != null ? _app.DetailPanel.ActiveProduct : null;
                sb.Append("\nselected: ");
                if (sel == null) sb.Append("none");
                else
                {
                    ProductDefinition d = sel.Definition;
                    sb.Append(d != null ? d.Name + " (" + d.ID + ")" : "?").Append(sel.gameObject.activeSelf ? ", visible" : ", hidden by the filter");
                }
                sb.Append("; details pane shows ").Append(detail != null ? detail.Name + " (" + detail.ID + ")" : "nothing");
                sb.Append("\norder: ").Append(OrderLine());
            }
            return sb.ToString();
        }

        /// <summary>The first visible tiles of each shown group, in sibling order: the only evidence of a sort without a screenshot.</summary>
        private static string OrderLine()
        {
            var sb = new StringBuilder();
            foreach (TypeContainer c in _groups)
            {
                if (c == null || !c.gameObject.activeSelf || c.Enteries == null) continue;
                Transform tiles = c.Enteries;
                var names = new List<string>();
                for (int i = 0; i < tiles.childCount && names.Count < 6; i++)
                {
                    Transform t = tiles.GetChild(i);
                    if (t == null || !t.gameObject.activeSelf) continue;
                    ProductEntry e = t.GetComponent<ProductEntry>();
                    names.Add(e != null && e.Definition != null ? e.Definition.Name : t.name);
                }
                if (names.Count == 0) continue;
                if (sb.Length > 0) sb.Append(" | ");
                sb.Append(c.gameObject.name).Append(": ").Append(string.Join(", ", names));
            }
            return sb.Length > 0 ? sb.ToString() : "no visible tiles";
        }

        internal static ProductsToolbar Bar => IsAttached ? _bar : null;

#if DEBUG
        /// <summary>Selects a product the way a click on its tile does (ProductEntry.cs:112-116). Test kit only.</summary>
        internal static string DebugSelect(string id)
        {
            if (!AppAlive) return "no Products app.";
            var entries = _app.entries;
            if (entries == null) return "the app has no product list.";
            for (int i = 0; i < entries.Count; i++)
            {
                ProductEntry e = entries[i];
                if (e == null || e.Definition == null) continue;
                if (!string.Equals(e.Definition.ID, id, StringComparison.OrdinalIgnoreCase)) continue;
                e.Clicked();
                return "selected " + e.Definition.Name + " (" + e.Definition.ID + "), its tile is " + (e.gameObject.activeSelf ? "visible" : "hidden by the filter") + ".";
            }
            return null;
        }
#endif
    }
}
