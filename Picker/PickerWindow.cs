using System;
using System.Collections.Generic;
using DooDesch.Localization;
using DooDesch.UI;
using Filterwise.Catalogue;
using Il2CppScheduleOne.UI.Items;
using Il2CppScheduleOne.UI.Tooltips;
using Il2CppTMPro;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Filterwise.Picker
{
    /// <summary>
    /// The picker's uGUI, built into the game's own search window beside "Configure Filter": the window, its search
    /// field, font and scrollbar are the game's, only larger; the game's icon grid is swapped for one with headings.
    ///
    /// The list never holds one GameObject per item. Headings and tile rows come from two pools sized to what fits on
    /// screen and are rebound to <see cref="PickerSession.Rows"/> when the scroll position or the rows change, so 140
    /// items and 900 cost the same.
    ///
    /// Built once per filter window and kept. <see cref="Close"/> puts the game's window back to its own size and
    /// grid, because the gamepad and the fallback use it as the game made it.
    /// </summary>
    internal sealed class PickerWindow
    {
        private const float Width = 332f;
        private const float Height = 440f;
        private const float LeftPad = 4f;
        private const float TileW = 40f;
        private const float IconSize = 32f;

        private static readonly Color Ink = new Color32(0x29, 0x29, 0x29, 0xFF);
        private static readonly Color Muted = new Color32(0x6E, 0x6E, 0x6E, 0xFF);
        private static readonly Color Hover = new Color32(0xC8, 0xC8, 0xC8, 0xFF);
        private static readonly Color Pressed = new Color32(0xB4, 0xB4, 0xB4, 0xFF);
        private static readonly Color Green = new Color32(0x2B, 0x9A, 0x47, 0xFF);
        private static readonly Color GreenFill = new Color32(0xC3, 0xE6, 0xC6, 0xFF);
        // The colour of the game's own selection frame.
        private static readonly Color Blue = new Color32(0x00, 0xB6, 0xFF, 0xFF);

        private readonly FilterConfigPanel _panel;
        private readonly Action<CatalogueEntry> _onItem;
        private readonly Action<int> _onFold;
        private readonly Action<int> _onAll;

        private RectTransform _box;
        private TMP_InputField _search;
        private GameObject _gameList;
        private GameObject _list;
        private RectTransform _viewport;
        private RectTransform _content;
        private ScrollRect _scroll;
        private TextMeshProUGUI _empty;
        private TMP_FontAsset _bold, _semi;
        private Vector2 _tooltipOffset;
        private PickerMotion _motion;

        private readonly List<HeaderView> _headers = new();
        private readonly List<TileRowView> _tileRows = new();

        private PickerSession _session;
        private bool _dirty;
        private int _boundFirst = -1, _boundLast = -1;

        // The game's own size and field behaviour, put back on close.
        private Vector2 _gameSize, _gamePos;
        private bool _gameSelectAll;
        private bool _resized;

        private int _caretToEndIn;
        private int _showAddIn;

        private CatalogueEntry _hovered;
        private Vector3 _mouseAt;

        private sealed class HeaderView
        {
            public GameObject Go;
            public RectTransform Rt;
            public RectTransform Chevron;
            public TextMeshProUGUI Label;
            public TextMeshProUGUI Count;
            public Image AllTick;
            public RectTransform AllLabel;
            public Button All;
            public Button Fold;
            public int Row = -1;
        }

        private sealed class TileRowView
        {
            public GameObject Go;
            public RectTransform Rt;
            public readonly Tile[] Tiles = new Tile[PickerSession.Columns];
            public bool Bound;
            public float Top;
        }

        private sealed class Tile
        {
            public GameObject Go;
            public Button Btn;
            public GameObject On;
            public GameObject Over;
            public GameObject First;
            public Image Icon;
            public RectTransform Badge;
            public Tooltip Tip;
            public CatalogueEntry Entry;
        }

        private PickerWindow(FilterConfigPanel panel, Action<CatalogueEntry> onItem, Action<int> onFold, Action<int> onAll)
        {
            _panel = panel;
            _onItem = onItem;
            _onFold = onFold;
            _onAll = onAll;
        }

        public bool IsGone => _list == null || _box == null || _search == null;
        public int PoolSize => _headers.Count + _tileRows.Count;
        public bool BelongsTo(FilterConfigPanel panel) => !IsGone && _panel != null && panel != null && _panel.Pointer == panel.Pointer;

        /// <summary>Builds the list hidden. Throws on a failed step; the caller then opens the game's own window.</summary>
        public static PickerWindow Build(FilterConfigPanel panel, Action<CatalogueEntry> onItem, Action<int> onFold, Action<int> onAll, Action onEnter)
        {
            var w = new PickerWindow(panel, onItem, onFold, onAll);
            try { w.BuildUi(onEnter); }
            catch
            {
                if (w._list != null) UnityEngine.Object.Destroy(w._list);
                throw;
            }
            return w;
        }

        private void BuildUi(Action onEnter)
        {
            _box = _panel.SearchContainer ?? throw new InvalidOperationException("the filter window has no search container");
            _search = _panel.SearchInput ?? throw new InvalidOperationException("the filter window has no search field");
            if (_panel.CategoryContainer == null) throw new InvalidOperationException("the filter window has no item grid");
            // Walked by hand: GetComponentInParent<T>(bool) throws a VerificationException in the interop assembly.
            ScrollRect gameScroll = null;
            for (Transform up = _panel.CategoryContainer; up != null && gameScroll == null; up = up.parent) gameScroll = up.GetComponent<ScrollRect>();
            if (gameScroll == null) throw new InvalidOperationException("the filter window's item grid has no scroll view");
            _gameList = gameScroll.gameObject;

            var categoryText = _panel.CategoryPrefab != null ? _panel.CategoryPrefab.transform.Find("Text")?.GetComponent<TextMeshProUGUI>() : null;
            if (categoryText == null) throw new InvalidOperationException("the filter window's category label was not found");
            _bold = categoryText.font;
            _semi = _panel.ListLabel != null && _panel.ListLabel.font != null ? _panel.ListLabel.font : _bold;
            Tooltip gameTip = _panel.SearchItemPrefab != null ? _panel.SearchItemPrefab.GetComponent<Tooltip>() : null;
            _tooltipOffset = gameTip != null ? gameTip.labelOffset : Vector2.zero;

            // A copy of the game's scroll view brings its mask, scrollbar and look; its content is replaced.
            _list = UnityEngine.Object.Instantiate(_gameList, _gameList.transform.parent);
            _list.name = "Filterwise.List";
            _list.SetActive(false);
            _list.transform.SetSiblingIndex(_gameList.transform.GetSiblingIndex() + 1);
            _scroll = _list.GetComponent<ScrollRect>();
            _content = _scroll.content;
            _viewport = _scroll.viewport;
            if (_content == null || _viewport == null) throw new InvalidOperationException("the copied scroll view has no content or viewport");

            for (int i = _content.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(_content.GetChild(i).gameObject);
            // They would resize the content, which is sized from the rows here.
            foreach (LayoutGroup g in _content.GetComponents<LayoutGroup>()) UnityEngine.Object.DestroyImmediate(g);
            foreach (ContentSizeFitter f in _content.GetComponents<ContentSizeFitter>()) UnityEngine.Object.DestroyImmediate(f);
            _content.anchorMin = new Vector2(0f, 1f);
            _content.anchorMax = new Vector2(1f, 1f);
            _content.pivot = new Vector2(0.5f, 1f);
            _content.anchoredPosition = Vector2.zero;
            _content.sizeDelta = Vector2.zero;

            _empty = NewText(_viewport, "empty", _semi, 12f, Muted, TextAlignmentOptions.Center);
            HudPrimitives.Stretch(_empty.rectTransform, 8f, 0f, 8f, 0f);
            _empty.gameObject.SetActive(false);

            PickerSounds.Prepare();
            _motion = new PickerMotion(_box, _list.GetComponent<RectTransform>(), _gameList.transform, _search);

            _search.onSubmit.AddListener((UnityAction<string>)new Action<string>(_ => onEnter()));
        }

        // ---- open and close ------------------------------------------------------------------------------------

        /// <summary>Takes over the game's search window, which must be active already.</summary>
        public void Open(PickerSession session)
        {
            _motion.FinishClose();
            _session = session;
            _gameSize = _box.sizeDelta;
            _gamePos = _box.anchoredPosition;
            _gameSelectAll = _search.onFocusSelectAll;
            _resized = true;

            Place();
            _gameList.SetActive(false);
            _list.SetActive(true);
            _empty.text = L10n.T("No items found");
            SmoothScroll.Attach(_scroll);
            RowsChanged(true);
            Focus(false);
            ShowNewestSoon();
            // The item under the pointer at that moment was not chosen by moving there.
            _mouseAt = Input.mousePosition;
            _hovered = null;
            _motion.Open();
            PickerSounds.Play(PickerSounds.Page);
        }

        public void Close()
        {
            _session = null;
            _caretToEndIn = 0;
            _showAddIn = 0;
            _hovered = null;
            SmoothScroll.Clear();
            foreach (TileRowView r in _tileRows) foreach (Tile t in r.Tiles) t.Entry = null;
            bool folds = _resized && !IsGone;
            if (folds)
            {
                PickerSounds.Play(PickerSounds.Page);
                _motion.Close();
            }
            if (_list != null && !_motion.Closing) _list.SetActive(false);
            if (_gameList != null) _gameList.SetActive(true);
            if (!_resized) return;
            _resized = false;
            if (_box != null)
            {
                _box.sizeDelta = _gameSize;
                _box.anchoredPosition = _gamePos;
            }
            if (_search != null) _search.onFocusSelectAll = _gameSelectAll;
        }

        /// <summary>
        /// Beside the filter window with the top edges level. On the left when the right side has no room, and moved
        /// up or down as far as the screen needs.
        /// </summary>
        private void Place()
        {
            const float margin = 12f;
            Canvas canvas = _panel.GetComponentInParent<Canvas>();
            float scale = canvas != null && canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;
            Rect panel = _panel.Rect.rect;
            float height = Mathf.Min(Height, Screen.height / scale - 2f * margin);
            _box.sizeDelta = new Vector2(Width, height);

            // Anchored to the middle of the filter window's right edge, pivot in the centre.
            float top = panel.height * 0.5f;
            Vector2 pos = new Vector2(Width * 0.5f, top - height * 0.5f);
            _box.anchoredPosition = pos;

            var corners = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3>(4);
            _box.GetWorldCorners(corners);
            float right = corners[2].x, upper = corners[2].y, lower = corners[0].y;
            if (right > Screen.width - margin * scale) pos.x = -panel.width - Width * 0.5f;
            if (lower < margin * scale) pos.y += (margin * scale - lower) / scale;
            else if (upper > Screen.height - margin * scale) pos.y -= (upper - Screen.height + margin * scale) / scale;
            _box.anchoredPosition = pos;
        }

        // ---- search field --------------------------------------------------------------------------------------

        public string SearchText
        {
            get => _search != null ? _search.text : "";
            set { if (_search != null) _search.text = value ?? ""; }
        }

        public bool SearchFocused => _search != null && _search.isFocused;

        /// <summary>Gives the search field the keyboard: with its text selected, so typing starts a new search, or with
        /// the caret at the end, so typing continues the one that is there.</summary>
        public void Focus(bool selectAll)
        {
            if (_search == null) return;
            _search.onFocusSelectAll = selectAll;
            _search.ActivateInputField();
            // The field takes the focus in its next LateUpdate and places the caret itself.
            _caretToEndIn = selectAll ? 0 : 2;
        }

        public bool Contains(Vector2 screenPoint) =>
            _box != null && RectTransformUtility.RectangleContainsScreenPoint(_box, screenPoint, null);

        /// <summary>
        /// The filter window rebuilds its own list on every change and keeps the old scroll offset, which pushes the
        /// entries out of view. It is scrolled just far enough to show the newest entry and Add, once the old entries
        /// are destroyed and the layout has run.
        /// </summary>
        public void ShowNewestSoon() => _showAddIn = 3;

        private void ShowNewestInFilter()
        {
            ScrollRect list = _panel.ListScrollRect;
            Transform add = _panel.ListContainer != null ? _panel.ListContainer.Find("Add") : null;
            RectTransform last = add != null ? add.GetComponent<RectTransform>() : null;
            if (list == null || list.content == null || list.viewport == null || last == null)
            {
                Core.LogDebug("The filter window's list has no Add row to scroll to; left as it is.");
                return;
            }
            float bottom = last.rect.height * last.pivot.y - last.anchoredPosition.y + 5f;
            float y = Mathf.Max(0f, bottom - list.viewport.rect.height);
            list.velocity = Vector2.zero;
            list.verticalNormalizedPosition = 1f;
            Vector2 top = list.content.anchoredPosition;
            list.content.anchoredPosition = new Vector2(top.x, top.y + y);
        }

        // ---- list ----------------------------------------------------------------------------------------------

        /// <summary>The rows changed (search, fold, tick): resize the content and rebind.</summary>
        public void RowsChanged(bool scrollToTop)
        {
            _content.sizeDelta = new Vector2(0f, _session.Height);
            float max = Mathf.Max(0f, _session.Height - _viewport.rect.height);
            float y = scrollToTop ? 0f : Mathf.Clamp(_content.anchoredPosition.y, 0f, max);
            _content.anchoredPosition = new Vector2(0f, y);
            _empty.gameObject.SetActive(_session.Rows.Count == 0);
            _dirty = true;
            Bind();
        }

        public void ScrollToRow(int index)
        {
            if (_session.Rows.Count == 0) return;
            float max = Mathf.Max(0f, _session.Height - _viewport.rect.height);
            float top = _session.Rows[Mathf.Clamp(index, 0, _session.Rows.Count - 1)].Top;
            _content.anchoredPosition = new Vector2(0f, Mathf.Clamp(top, 0f, max));
            Bind();
        }

        /// <summary>Indices of the rows on screen right now; last is below first when there are none.</summary>
        public void VisibleRange(out int first, out int last)
        {
            float top = _content.anchoredPosition.y;
            float bottom = top + _viewport.rect.height;
            List<PickerRow> rows = _session.Rows;
            first = 0;
            while (first < rows.Count - 1 && rows[first + 1].Top <= top) first++;
            last = first;
            while (last < rows.Count - 1 && rows[last + 1].Top < bottom) last++;
            if (rows.Count == 0) last = -1;
        }

        /// <summary>Per frame while open: the search query, the wheel, and the rebind when the list moved.</summary>
        public void Tick()
        {
            if (_session.SetQuery(SearchText)) RowsChanged(true);
            if (_caretToEndIn > 0 && --_caretToEndIn == 0 && _search.isFocused) _search.MoveTextEnd(false);
            if (_showAddIn > 0 && --_showAddIn == 0) ShowNewestInFilter();
            SmoothScroll.Tick();
            Bind();
            _motion.Step();
            DrawPops();
            Hovering();
        }

        /// <summary>Per frame while the picker is closed: the sheet folding shut.</summary>
        public void TickClosed()
        {
            if (_motion.Closing) _motion.Step();
        }

        /// <summary>An item that was just ticked hops once, and its green tick grows in.</summary>
        public void Pop(CatalogueEntry entry) => _motion.Pop(entry);

        private void DrawPops()
        {
            if (!_motion.Popping) return;
            foreach (TileRowView r in _tileRows)
                foreach (Tile t in r.Tiles)
                {
                    float k = _motion.PopOf(t.Entry);
                    float near = 1f - Mathf.Pow(1f - k, 3f);
                    t.Icon.rectTransform.localScale = Vector3.one * (k < 1f ? 1f + 0.12f * Mathf.Sin(Mathf.PI * k) : 1f);
                    t.Badge.localScale = Vector3.one * (0.55f + 0.45f * near);
                }
            _motion.DropFinishedPops();
        }

        /// <summary>
        /// Ticks when the pointer moves onto another item. Read from the pointer position: an event handler on the tile
        /// would take the mouse wheel away from the list.
        /// </summary>
        private void Hovering()
        {
            Vector3 mouse = Input.mousePosition;
#if DEBUG
            if (DebugPointer.HasValue) mouse = DebugPointer.Value;
#endif
            if (mouse == _mouseAt) return;
            _mouseAt = mouse;
            CatalogueEntry at = EntryAt(mouse);
            if (at == _hovered) return;
            _hovered = at;
            if (at != null) PickerSounds.Play(PickerSounds.Tick);
        }

        private CatalogueEntry EntryAt(Vector2 screenPoint) => TileAt(screenPoint)?.Entry;

        /// <summary>One conversion into the list's own space, then plain arithmetic: it runs on every mouse move.</summary>
        private Tile TileAt(Vector2 screenPoint)
        {
            if (!RectTransformUtility.RectangleContainsScreenPoint(_viewport, screenPoint, null)) return null;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_content, screenPoint, null, out Vector2 local)) return null;
            float x = local.x - _content.rect.xMin - LeftPad;
            int column = Mathf.FloorToInt(x / TileW);
            if (column < 0 || column >= PickerSession.Columns) return null;
            float y = -local.y;
            foreach (TileRowView r in _tileRows)
                if (r.Bound && y >= r.Top && y < r.Top + PickerSession.TileRowH)
                    return r.Tiles[column].Entry != null ? r.Tiles[column] : null;
            return null;
        }

        private void Bind()
        {
            VisibleRange(out int first, out int last);
            if (!_dirty && first == _boundFirst && last == _boundLast) return;
            _dirty = false;
            _boundFirst = first;
            _boundLast = last;

            int h = 0, t = 0;
            for (int i = first; i <= last; i++)
            {
                PickerRow row = _session.Rows[i];
                if (row.Kind == RowKind.Header)
                {
                    if (h == _headers.Count) _headers.Add(NewHeader(h));
                    BindHeader(_headers[h++], row, i);
                }
                else
                {
                    if (t == _tileRows.Count) _tileRows.Add(NewTileRow(t));
                    BindTiles(_tileRows[t++], row);
                }
            }
            for (; h < _headers.Count; h++) SetActive(_headers[h].Go, false);
            for (; t < _tileRows.Count; t++)
            {
                _tileRows[t].Bound = false;
                SetActive(_tileRows[t].Go, false);
            }
        }

        private void BindHeader(HeaderView v, PickerRow row, int index)
        {
            SetActive(v.Go, true);
            v.Row = index;
            v.Rt.anchoredPosition = new Vector2(0f, -row.Top);
            v.Chevron.localEulerAngles = new Vector3(0f, 0f, _session.IsFolded(row.Group) ? 90f : 0f);
            v.Label.text = row.Group.Label;
            v.Count.text = row.Ticked > 0 ? row.Ticked + " / " + row.Shown.Count : row.Shown.Count.ToString();
            v.Count.color = row.Ticked > 0 ? Green : Muted;
            bool all = row.Ticked == row.Shown.Count;
            SetActive(v.AllTick.gameObject, all);
            HudPrimitives.Stretch(v.AllLabel, 4f, 0f, all ? 16f : 4f, 0f);
        }

        private void BindTiles(TileRowView v, PickerRow row)
        {
            SetActive(v.Go, true);
            v.Rt.anchoredPosition = new Vector2(LeftPad, -row.Top);
            v.Bound = true;
            v.Top = row.Top;
            for (int c = 0; c < v.Tiles.Length; c++)
            {
                Tile tile = v.Tiles[c];
                bool used = c < row.Count;
                SetActive(tile.Go, used);
                tile.Entry = used ? row.Shown[row.First + c] : null;
                if (!used) continue;
                Sprite icon = tile.Entry.Icon;
                tile.Icon.sprite = icon;
                tile.Icon.enabled = icon != null;
                TileTip.Set(tile.Tip, tile.Entry.Name);
                bool ticked = _session.IsTicked(tile.Entry);
                SetActive(tile.On, ticked);
                SetActive(tile.Over, ticked);
                SetActive(tile.First, tile.Entry == _session.FirstMatch);
            }
        }

        private static void SetActive(GameObject go, bool on)
        {
            if (go.activeSelf != on) go.SetActive(on);
        }

#if DEBUG
        /// <summary>The tile button showing an item right now, or null when it is not on screen.</summary>
        internal Button TileOf(CatalogueEntry entry)
        {
            foreach (TileRowView r in _tileRows)
                if (r.Go.activeSelf)
                    foreach (Tile t in r.Tiles)
                        if (t.Entry == entry && t.Go.activeSelf) return t.Btn;
            return null;
        }

        /// <summary>A heading's fold or "All" button, or null when the heading is not on screen.</summary>
        internal Button HeaderButton(string groupKey, bool all)
        {
            foreach (HeaderView h in _headers)
                if (h.Go.activeSelf && h.Row >= 0 && h.Row < _session.Rows.Count && _session.Rows[h.Row].Group.Key == groupKey)
                    return all ? h.All : h.Fold;
            return null;
        }

        internal TMP_InputField Search => _search;

        /// <summary>Stands in for the mouse during a sweep measurement.</summary>
        internal Vector2? DebugPointer;

        /// <summary>The screen point over a column, a number of tile heights below the top of the list; false below its end.</summary>
        internal bool DebugSweepPoint(int column, int step, out Vector2 at)
        {
            Rect view = _viewport.rect;
            float down = PickerSession.TileRowH * (step + 0.5f);
            bool inside = down < view.height;
            if (!inside) down = PickerSession.TileRowH * 0.5f;
            Vector3 world = _viewport.TransformPoint(new Vector3(view.xMin + LeftPad + TileW * (column + 0.5f), view.yMax - down, 0f));
            at = new Vector2(world.x, world.y);
            return inside;
        }

        internal void DebugScrollBy(float by)
        {
            float max = Mathf.Max(0f, _session.Height - _viewport.rect.height);
            float y = _content.anchoredPosition.y;
            _content.anchoredPosition = new Vector2(0f, y >= max ? 0f : Mathf.Min(max, y + by));
        }

        /// <summary>The names the game would show on hover for the first tiles in view.</summary>
        internal string DebugHoverNames()
        {
            var sb = new System.Text.StringBuilder();
            int found = 0;
            for (int step = 0; step < 5 && found < 4; step++)
                for (int i = 0; i < 4 && found < 4; i++)
                {
                    DebugSweepPoint(i, step, out Vector2 at);
                    Tile t = TileAt(at);
                    if (t != null) sb.Append(found++ > 0 ? ", " : "").Append('\'').Append(TileTip.Get(t.Tip)).Append('\'');
                }
            return found > 0 ? sb.ToString() : "no tile in view";
        }

        internal Button DebugTileAt(Vector2 at, out Tooltip tip)
        {
            Tile t = TileAt(at);
            tip = t?.Tip;
            return t?.Btn;
        }

        internal string PlaceText() => _box.rect.width + "x" + _box.rect.height + " at " + _box.anchoredPosition + (_box.anchoredPosition.x < 0f ? " (left)" : " (right)");
#endif

        // ---- construction helpers ----------------------------------------------------------------------------

        private HeaderView NewHeader(int number)
        {
            var v = new HeaderView();
            v.Rt = NewRect("heading" + number, _content);
            v.Go = v.Rt.gameObject;
            v.Rt.anchorMin = new Vector2(0f, 1f);
            v.Rt.anchorMax = new Vector2(1f, 1f);
            v.Rt.pivot = new Vector2(0.5f, 1f);
            v.Rt.sizeDelta = new Vector2(0f, PickerSession.HeaderH);

            v.Fold = NewButton(v.Rt, "fold", () => _onFold(v.Row));
            HudPrimitives.Stretch(v.Fold.GetComponent<RectTransform>(), 0f, 1f, 62f, 1f);
            Transform fold = v.Fold.transform;

            Image chevron = NewImage(fold, "chevron", PickerShapes.Chevron, Ink);
            v.Chevron = chevron.rectTransform;
            Centre(v.Chevron, 0f, 13f, 14f);

            v.Label = NewText(fold, "label", _bold, 12f, Ink, TextAlignmentOptions.Left);
            HudPrimitives.Stretch(v.Label.rectTransform, 24f, 0f, 62f, 0f);
            v.Count = NewText(fold, "count", _semi, 11f, Muted, TextAlignmentOptions.Right);
            RectTransform count = v.Count.rectTransform;
            count.anchorMin = new Vector2(1f, 0f);
            count.anchorMax = new Vector2(1f, 1f);
            count.pivot = new Vector2(1f, 0.5f);
            count.anchoredPosition = new Vector2(-8f, 0f);
            count.sizeDelta = new Vector2(54f, 0f);

            v.All = NewButton(v.Rt, "all", () => _onAll(v.Row));
            RectTransform all = v.All.GetComponent<RectTransform>();
            all.anchorMin = new Vector2(1f, 0f);
            all.anchorMax = new Vector2(1f, 1f);
            all.pivot = new Vector2(1f, 0.5f);
            all.anchoredPosition = new Vector2(-6f, 0f);
            all.sizeDelta = new Vector2(54f, -4f);
            Image edge = NewImage(all, "edge", Theme.FrameSprite(), Muted);
            edge.type = Image.Type.Sliced;
            edge.pixelsPerUnitMultiplier = 2f;
            HudPrimitives.Stretch(edge.rectTransform, 0f, 0f, 0f, 0f);
            TextMeshProUGUI allText = NewText(all, "label", _semi, 11f, Ink, TextAlignmentOptions.Center);
            allText.text = L10n.T("All");
            allText.enableAutoSizing = true;
            allText.fontSizeMin = 8f;
            allText.fontSizeMax = 11f;
            v.AllLabel = allText.rectTransform;
            v.AllTick = NewImage(all, "tick", PickerShapes.Check, Green);
            Centre(v.AllTick.rectTransform, 1f, -10f, 11f);
            return v;
        }

        private TileRowView NewTileRow(int number)
        {
            var v = new TileRowView();
            v.Rt = NewRect("tiles" + number, _content);
            v.Go = v.Rt.gameObject;
            v.Rt.anchorMin = v.Rt.anchorMax = v.Rt.pivot = new Vector2(0f, 1f);
            v.Rt.sizeDelta = new Vector2(TileW * PickerSession.Columns, PickerSession.TileRowH);
            for (int i = 0; i < v.Tiles.Length; i++) v.Tiles[i] = NewTile(v.Rt, i);
            return v;
        }

        private Tile NewTile(Transform parent, int column)
        {
            var t = new Tile();
            t.Btn = NewButton(parent, "tile" + column, () => { if (t.Entry != null) _onItem(t.Entry); });
            t.Go = t.Btn.gameObject;
            RectTransform rt = t.Go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(column * TileW + 1f, -1f);
            rt.sizeDelta = new Vector2(TileW - 2f, PickerSession.TileRowH - 2f);

            Image on = NewImage(rt, "ticked", Theme.RoundedSprite(), GreenFill);
            on.type = Image.Type.Sliced;
            on.pixelsPerUnitMultiplier = 2f;
            HudPrimitives.Stretch(on.rectTransform, 0f, 0f, 0f, 0f);
            t.On = on.gameObject;

            t.Icon = NewImage(rt, "icon", null, Color.white);
            t.Icon.preserveAspect = true;
            RectTransform icon = t.Icon.rectTransform;
            icon.anchorMin = icon.anchorMax = icon.pivot = new Vector2(0.5f, 0.5f);
            icon.sizeDelta = new Vector2(IconSize, IconSize);

            // Drawn over the icon, switched together with the fill under it.
            var over = NewRect("tick", rt);
            HudPrimitives.Stretch(over, 0f, 0f, 0f, 0f);
            Image edge = NewImage(over, "edge", Theme.FrameSprite(), Green);
            edge.type = Image.Type.Sliced;
            edge.pixelsPerUnitMultiplier = 1.5f;
            HudPrimitives.Stretch(edge.rectTransform, 0f, 0f, 0f, 0f);
            Image badge = NewImage(over, "badge", Theme.RoundedSprite(), Green);
            badge.type = Image.Type.Sliced;
            badge.pixelsPerUnitMultiplier = 2f;
            badge.rectTransform.anchorMin = badge.rectTransform.anchorMax = badge.rectTransform.pivot = new Vector2(1f, 0f);
            badge.rectTransform.anchoredPosition = Vector2.zero;
            badge.rectTransform.sizeDelta = new Vector2(14f, 14f);
            t.Badge = badge.rectTransform;
            Image check = NewImage(badge.rectTransform, "check", PickerShapes.Check, Color.white);
            HudPrimitives.Stretch(check.rectTransform, 2f, 2f, 2f, 2f);
            over.gameObject.SetActive(false);
            on.gameObject.SetActive(false);
            t.Over = over.gameObject;

            Image first = NewImage(rt, "first match", Theme.FrameSprite(), Blue);
            first.type = Image.Type.Sliced;
            HudPrimitives.Stretch(first.rectTransform, -1f, -1f, -1f, -1f);
            t.First = first.gameObject;
            t.First.SetActive(false);

            t.Tip = t.Go.AddComponent<Tooltip>();
            t.Tip.labelOffset = _tooltipOffset;
            TileTip.Set(t.Tip, "");
            return t;
        }

        private static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.layer = parent.gameObject.layer;
            return go.AddComponent<RectTransform>();
        }

        private static Image NewImage(Transform parent, string name, Sprite sprite, Color color)
        {
            var img = NewRect(name, parent).gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>Invisible until hovered, like the game's own item buttons.</summary>
        private static Button NewButton(Transform parent, string name, Action onClick)
        {
            Image img = NewImage(parent, name, Theme.RoundedSprite(), Color.white);
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = 2f;
            img.raycastTarget = true;
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            ColorBlock colors = btn.colors;
            colors.normalColor = new Color(1f, 1f, 1f, 0f);
            colors.selectedColor = colors.normalColor;
            colors.highlightedColor = Hover;
            colors.pressedColor = Pressed;
            colors.fadeDuration = 0.06f;
            btn.colors = colors;
            Navigation nav = btn.navigation;
            nav.mode = Navigation.Mode.None;
            btn.navigation = nav;
            btn.onClick.AddListener((UnityAction)onClick);
            return btn;
        }

        private static TextMeshProUGUI NewText(Transform parent, string name, TMP_FontAsset font, float size, Color color, TextAlignmentOptions align)
        {
            var t = NewRect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
            t.font = font;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.richText = false;
            t.raycastTarget = false;
            return t;
        }

        /// <summary>A square, vertically centred, its middle <paramref name="x"/> from the parent's left (0) or right (1) edge.</summary>
        private static void Centre(RectTransform rt, float edge, float x, float size)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(edge, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(x, 0f);
            rt.sizeDelta = new Vector2(size, size);
        }
    }
}
