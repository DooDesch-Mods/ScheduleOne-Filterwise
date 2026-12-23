using System;
using System.Collections.Generic;
using DooDesch.Localization;
using Il2CppScheduleOne.DevUtilities;
using Il2CppTMPro;
using UnityEngine.UI;
using PMApp = Il2CppScheduleOne.UI.Phone.ProductManagerApp.ProductManagerApp;
using TypeContainer = Il2CppScheduleOne.UI.Phone.ProductManagerApp.ProductTypeContainer;

namespace Filterwise.Products
{
    /// <summary>
    /// The filter controls of the Products app (DESIGN.md section 3): a search field across the full width under the
    /// red top bar, a row of chips under it (Favourites, drug type, Mod, Listed, Sort, Effect), the effect tick list under
    /// the chips, and a "No products match." line at the top of the product list.
    ///
    /// Everything sits in the app's own column (<c>App.appContainer</c>: Background, Header, Content in a vertical
    /// layout). Background is outside the layout, so sibling index 2 lands between the title bar and the list, and the
    /// list gives up the height on its own; nothing is positioned by hand.
    ///
    /// The search field is a clone of the phone's only search field,
    /// <c>AppsCanvas/Messages/Container/CounterofferInterface/Selection/Container/SearchInput</c>. The clone keeps its
    /// <c>InputFieldAttachment</c> (raises <c>GameInput.IsTyping</c>, so WASD types instead of walking) and its
    /// <c>UISelectable_OSK</c> (the on-screen keyboard on a controller), which a built field would not have.
    /// </summary>
    internal sealed class ProductsToolbar
    {
        private const string DonorPath = "Messages/Container/CounterofferInterface/Selection/Container/SearchInput";
        private const float RowGap = 6f * ProductChip.Scale;
        private const int TopPad = (int)(4f * ProductChip.Scale);
        private const int BottomPad = (int)(6f * ProductChip.Scale);

        private PMApp _app;
        private Transform _column;
        private PhoneField _field;
        private GameObject _row;
        private GameObject _noMatch;
        private PhoneLabel _donor;
        private ProductChip _fav, _type, _mod, _listed, _sort, _effect;
        private ProductsEffectList _effects;
        private Il2CppScheduleOne.GameInput.ExitDelegate _exit;

        internal bool IsGone => _row == null;
        internal bool HasSearchField => _field != null;
        internal bool EffectListOpen => _effects != null && _effects.IsOpen;

        /// <summary>Builds the controls into <paramref name="app"/>. Throws when the chips cannot be built; the caller cleans up.</summary>
        internal static ProductsToolbar Build(PMApp app, Transform content)
        {
            var t = new ProductsToolbar { _app = app };
            try { t.BuildUi(content); }
            catch
            {
                t.Destroy();
                throw;
            }
            return t;
        }

        private void BuildUi(Transform content)
        {
            RectTransform container = _app.appContainer;
            if (container == null) throw new InvalidOperationException("the app has no appContainer column");
            _column = container.transform;

            // Taken before anything of ours exists, so the font donor is always a label of the game's.
            _donor = LabelDonor(_app);
            if (_donor == null) throw new InvalidOperationException("no label in the app to copy the font from");

            _field = BuildField();

            _row = BuildRow();
            _fav = Chip("fav", () => { CloseEffects(); ProductsController.ToggleFavourites(); });
            _type = Chip("type", () => { CloseEffects(); ProductsController.CycleType(); });
            _mod = Chip("mod", () => { CloseEffects(); ProductsController.CycleGroup(); });
            _listed = Chip("listed", () => { CloseEffects(); ProductsController.CycleListed(); });
            _sort = Chip("sort", () => { CloseEffects(); ProductsController.CycleSort(); });
            // Last: its list opens directly under the row, next to it.
            _effect = Chip("effect", ToggleEffects);

            _effects = new ProductsEffectList(ProductsController.ToggleEffect, () => Paint())
            {
                HandBackTo = _effect.Selectable,
            };
            ArmCancel();

            _noMatch = BuildNoMatch(content);
            Sync();
        }

        private ProductChip Chip(string word, Action onClick)
        {
            ProductChip chip = ProductChip.Build(_row.transform, word, _donor, onClick);
            if (chip == null) throw new InvalidOperationException("the chip '" + word + "' could not be built");
            return chip;
        }

        /// <summary>
        /// The game's "None" line, by its word or (translated game) by its place in a group, otherwise any label inside
        /// a product group. Only cloned, never read: cloning carries the app's own font across.
        /// </summary>
        private static PhoneLabel LabelDonor(PMApp app)
        {
            var objects = new List<GameObject>();
            foreach (Text t in app.GetComponentsInChildren<Text>(true)) if (t != null) objects.Add(t.gameObject);
            foreach (TMP_Text t in app.GetComponentsInChildren<TMP_Text>(true)) if (t != null) objects.Add(t.gameObject);

            // Matched from the groups down: the app is switched off while it is built, and GetComponentInParent skips
            // whatever sits under something switched off.
            var groups = app.GetComponentsInChildren<TypeContainer>(true);
            PhoneLabel none = null, fallback = null;
            foreach (GameObject go in objects)
            {
                PhoneLabel one = PhoneLabel.On(go);
                if (one == null || one.Text == null) continue;
                if (go.name.StartsWith("Filterwise", StringComparison.Ordinal)) continue;
                if (one.Text.Trim().Equals("None", StringComparison.OrdinalIgnoreCase)) return one;
                foreach (TypeContainer group in groups)
                {
                    if (group == null || !go.transform.IsChildOf(group.transform)) continue;
                    if (none == null && group._noneDisplay != null && go.transform.IsChildOf(group._noneDisplay)) none = one;
                    if (fallback == null) fallback = one;
                }
            }
            return none ?? fallback;
        }

        // ---- search field --------------------------------------------------------------------------------------

        private PhoneField BuildField()
        {
            Transform canvas = AppsCanvas();
            // Transform.Find walks inactive children; the Messages screen is inactive until the phone shows it.
            Transform donor = canvas != null ? canvas.Find(DonorPath) : null;
            if (donor == null)
            {
                Core.Log.Warning("Products filters: the phone's own search field was not found (" + (canvas == null ? "no AppsCanvas" : DonorPath)
                    + "); the chips are built without a search field. fwprod search still filters.");
                return null;
            }

            GameObject clone = UnityEngine.Object.Instantiate(donor.gameObject, _column);
            clone.name = "Filterwise_ProductSearch";
            clone.transform.SetSiblingIndex(2);
            clone.SetActive(true);

            PhoneField field = PhoneField.On(clone);
            if (field == null)
            {
                UnityEngine.Object.Destroy(clone);
                Core.Log.Warning("Products filters: the cloned search field has no text field in it; the chips are built without a search field.");
                return null;
            }

            // A UIPanel learns its screen only from the screen's own list, walked once in UIScreen.Awake
            // (ScheduleOne/UIScreen.cs:103-108). Without this the clone has no ParentScreen: a warning on every hover
            // and no controller navigation.
            try
            {
                var panel = clone.GetComponent<Il2CppScheduleOne.UIContentPanel>();
                if (panel != null && _app._screen != null) _app._screen.AddPanel(panel);
                else Core.LogDebug("Products search field not registered with the app screen (panel " + (panel != null) + ", screen " + (_app._screen != null) + ").");
            }
            catch (Exception e) { Core.Log.Warning("Products search field could not be registered with the app screen; hover may log warnings: " + e.Message); }

            // The donor's runtime listener is not cloned, a persistent one from the inspector would be.
            field.SetQuietly(ProductFilterState.Search ?? "");
            field.OnTyped(s =>
            {
                try { ProductsController.SearchTyped(s); }
                catch (Exception e) { Core.Log.Error("Products search failed: " + e); }
            });
            return field;
        }

        /// <summary>Types into the field, so the console goes the listener path a keystroke goes. False without a field.</summary>
        internal bool Type(string text)
        {
            if (_field == null) return false;
            _field.Text = text ?? "";
            return true;
        }

        // ---- chip row ------------------------------------------------------------------------------------------

        private GameObject BuildRow()
        {
            var go = new GameObject("Filterwise_ProductChips");
            go.AddComponent<RectTransform>();
            RectTransform rect = go.GetComponent<RectTransform>();
            if (rect == null) { UnityEngine.Object.Destroy(go); throw new InvalidOperationException("the chip row got no RectTransform"); }
            rect.SetParent(_column, false);
            go.transform.SetSiblingIndex(_field != null ? _field.Go.transform.GetSiblingIndex() + 1 : 2);

            var layout = go.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = RowGap;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            RectOffset padding = layout.padding;
            if (padding != null)
            {
                padding.left = 0;
                padding.right = 0;
                padding.top = TopPad;
                padding.bottom = BottomPad;
            }

            var size = go.AddComponent<LayoutElement>();
            size.minHeight = size.preferredHeight = ProductChip.Height + TopPad + BottomPad;
            size.flexibleHeight = 0f;
            return go;
        }

        /// <summary>Gives every chip the word for its state. Widths follow the words.</summary>
        private void Paint()
        {
            _fav?.Set(L10n.T("Favourites"), ProductFilterState.FavouritesOnly);
            _type?.Set(ProductFilterState.Type.HasValue ? TypeName(ProductFilterState.Type.Value) : L10n.T("All types"), ProductFilterState.Type.HasValue);
            string mod = ProductFilterState.GroupKey;
            _mod?.Set(mod != null ? ProductGroups.Label(mod) : L10n.T("Mod: all"), mod != null);
            _mod?.Show(ProductsController.GroupKeys.Count > 0);
            _listed?.Set(ProductFilterState.Listed == ListedMode.Listed ? L10n.T("Listed") : ProductFilterState.Listed == ListedMode.Unlisted ? L10n.T("Unlisted") : L10n.T("Listed: all"),
                ProductFilterState.Listed != ListedMode.Any);
            _sort?.Set(L10n.T("Sort: {0}", ProductRank.Caption(ProductFilterState.Sort)), ProductFilterState.Sort != SortMode.Default);
            int ticked = ProductFilterState.EffectIds.Count;
            _effect?.Set(ticked > 0 ? L10n.T("Effect ({0})", ticked) : L10n.T("Effect"), ticked > 0 || EffectListOpen);
        }

        private static string TypeName(Il2CppScheduleOne.Product.EDrugType type)
        {
            switch (type)
            {
                case Il2CppScheduleOne.Product.EDrugType.Marijuana: return L10n.T("Marijuana");
                case Il2CppScheduleOne.Product.EDrugType.Methamphetamine: return L10n.T("Methamphetamine");
                case Il2CppScheduleOne.Product.EDrugType.Cocaine: return L10n.T("Cocaine");
                case Il2CppScheduleOne.Product.EDrugType.Shrooms: return L10n.T("Shrooms");
                default: return type.ToString();
            }
        }

        /// <summary>Shows the filter state on the field, the chips and the tick list, after a change from anywhere.</summary>
        internal void Sync()
        {
            if (_field != null && _field.Text != (ProductFilterState.Search ?? "")) _field.SetQuietly(ProductFilterState.Search ?? "");
            Paint();
            _effects?.Paint();
        }

        /// <summary>Presses a chip through its own click listener. False when there is no such chip.</summary>
        internal bool PressChip(string word)
        {
            ProductChip chip = word == "fav" ? _fav : word == "type" ? _type : word == "mod" ? _mod : word == "listed" ? _listed
                : word == "sort" ? _sort : word == "effect" ? _effect : null;
            return chip != null && chip.Click();
        }

        // ---- effect list ---------------------------------------------------------------------------------------

        private void ToggleEffects()
        {
            if (EffectListOpen) CloseEffects();
            else OpenEffects();
        }

        internal bool OpenEffects()
        {
            if (_effects == null) return false;
            if (_effects.IsOpen) return true;
            bool ok = _effects.Open(_row, _donor, ProductsController.EffectOptions());
            if (!ok) Core.Log.Warning("Products effect list could not be built; nothing was opened.");
            Paint();
            return ok;
        }

        internal void CloseEffects()
        {
            if (_effects == null || !_effects.IsOpen) return;
            _effects.Close();
            Paint();
        }

        /// <summary>Presses the box of an effect by ID or name, opening the list first. Returns the effect ID, or null.</summary>
        internal string PressEffect(string typed)
        {
            if (!OpenEffects()) return null;
            return _effects.Press(typed);
        }

        /// <summary>
        /// Closes the tick list on the game's primary cancel (Escape, B on a controller). Priority 2, one above the phone
        /// app's own listener (ScheduleOne.UI/App.cs:83); the game asks the listeners from the back and stops at the first
        /// that uses the press (ScheduleOne/GameInput.cs:290-301), so the list closes and the app stays open.
        /// </summary>
        private void ArmCancel()
        {
            try
            {
                _exit = (Il2CppScheduleOne.GameInput.ExitDelegate)(Action<Il2CppScheduleOne.ExitAction>)(action =>
                {
                    try
                    {
                        if (action == null || action.Used || action.Type != Il2CppScheduleOne.ExitType.Primary) return;
                        if (!EffectListOpen) return;
                        CloseEffects();
                        action.Use();
                        Core.LogDebug("Products effect list closed by cancel.");
                    }
                    catch (Exception e) { Core.Log.Warning("Cancel could not close the Products effect list: " + e.Message); }
                });
                Il2CppScheduleOne.GameInput.RegisterExitListener(_exit, 2);
            }
            catch (Exception e)
            {
                _exit = null;
                Core.Log.Warning("The Products effect list will not close on Escape / B: " + e.Message);
            }
        }

        /// <summary>Per frame while the app is open.</summary>
        internal void Tick()
        {
            _effects?.Watch();
        }

        // ---- no-match line -------------------------------------------------------------------------------------

        /// <summary>A clone of the game's "None" line at the top of the product list. Optional: logged and skipped if it fails.</summary>
        private GameObject BuildNoMatch(Transform content)
        {
            if (content == null) { Core.Log.Warning("Products filters: no product list found for the 'No products match.' line; an empty result shows an empty list."); return null; }
            try
            {
                GameObject clone = UnityEngine.Object.Instantiate(_donor.Go, content);
                clone.name = "Filterwise_NoMatch";
                clone.transform.SetSiblingIndex(1);
                for (int i = clone.transform.childCount - 1; i >= 0; i--)
                    UnityEngine.Object.Destroy(clone.transform.GetChild(i).gameObject);
                PhoneLabel.DropTranslation(clone);
                PhoneLabel text = PhoneLabel.On(clone);
                if (text != null) text.Text = L10n.T("No products match.");
                LayoutElement element = clone.GetComponent<LayoutElement>();
                if (element == null) element = clone.AddComponent<LayoutElement>();
                element.minHeight = 30f;
                element.preferredHeight = 30f;
                element.flexibleHeight = 0f;
                clone.SetActive(false);
                return clone;
            }
            catch (Exception e)
            {
                Core.Log.Warning("Products filters: the 'No products match.' line could not be built; an empty result shows an empty list: " + e.Message);
                return null;
            }
        }

        internal void ShowNoMatch(bool show)
        {
            if (_noMatch != null && _noMatch.activeSelf != show) _noMatch.SetActive(show);
        }

        // ---- teardown and state --------------------------------------------------------------------------------

        internal void Destroy()
        {
            if (_exit != null)
            {
                try { Il2CppScheduleOne.GameInput.DeregisterExitListener(_exit); }
                catch (Exception e) { Core.Log.Warning("The Products cancel listener could not be removed: " + e.Message); }
                _exit = null;
            }
            _effects?.Destroy();
            _effects = null;
            // Switched off first: Destroy waits for the end of the frame, and a layout pass before that would still
            // make room for them.
            if (_field != null) Gone(_field.Go);
            Gone(_row);
            Gone(_noMatch);
            _field = null;
            _row = null;
            _noMatch = null;
            _fav = _type = _mod = _listed = _sort = _effect = null;
        }

        private static void Gone(GameObject go)
        {
            if (go == null) return;
            go.SetActive(false);
            UnityEngine.Object.Destroy(go);
        }

        /// <summary>Lays the app column out again after a control appeared or went.</summary>
        internal void SettleColumn()
        {
            try
            {
                RectTransform rect = _column != null ? _column.GetComponent<RectTransform>() : null;
                if (rect != null) LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
            }
            catch (Exception e) { Core.LogDebug("Products column layout rebuild skipped: " + e.Message); }
        }

        internal string Describe()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("search field ").Append(_field != null ? (_field.IsTmp ? "present (TMP) at sibling " : "present at sibling ") + _field.Go.transform.GetSiblingIndex() : "MISSING");
            if (_row != null)
            {
                RectTransform rect = _row.GetComponent<RectTransform>();
                sb.Append("; chip row at sibling ").Append(_row.transform.GetSiblingIndex());
                if (rect != null) sb.Append(" ").Append(Mathf.Round(rect.rect.width)).Append("x").Append(Mathf.Round(rect.rect.height));
                sb.Append(":");
                foreach (ProductChip c in new[] { _fav, _type, _mod, _listed, _sort, _effect })
                    if (c != null) sb.Append(" [").Append(c.Caption).Append(!c.Root.activeSelf ? " hidden " : c.IsOn ? " ON " : " off ").Append(Mathf.Round(c.Width)).Append("px]");
            }
            sb.Append("; ").Append(_effects != null ? _effects.Describe() : "no effect list");
            sb.Append("; no-match line ").Append(_noMatch == null ? "not built" : _noMatch.activeSelf ? "showing" : "hidden");
            return sb.ToString();
        }

        /// <summary>The phone's apps canvas, or null before the player exists.</summary>
        private static Transform AppsCanvas()
        {
            try
            {
                var canvas = PlayerSingleton<Il2CppScheduleOne.UI.Phone.AppsCanvas>.Instance;
                return canvas != null ? canvas.transform : null;
            }
            catch (Exception e)
            {
                Core.Log.Warning("Products filters: the phone's apps canvas could not be read: " + e.Message);
                return null;
            }
        }
    }
}
