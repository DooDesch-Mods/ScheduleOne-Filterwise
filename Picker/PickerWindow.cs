using System;
using System.Collections.Generic;
using DooDesch.UI;
using Filterwise.Catalogue;
using Il2CppScheduleOne.Tools;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Filterwise.Picker
{
    /// <summary>
    /// The picker's uGUI: a modal card on its own overlay canvas with a search field, a virtualized list and
    /// Cancel / Apply.
    ///
    /// The list never holds one GameObject per item. A pool sized to the viewport (about 17 rows) is rebound to
    /// <see cref="PickerSession.Rows"/> whenever the scroll position or the rows change, so 140 items and 900 cost
    /// the same. Sprites are read only for rows on screen.
    ///
    /// Its own ScreenSpaceOverlay canvas rather than a child of the filter window: the card does not inherit the
    /// window's position or scale, and the full-screen scrim keeps every click off the window underneath.
    /// </summary>
    internal sealed class PickerWindow
    {
        public const float RowH = 32f;
        private const float CardW = 600f;
        private const float CardH = 640f;
        private const float Pad = 16f;
        private const float TopH = 96f;     // title + search
        private const float FootH = 60f;

        private readonly PickerSession _session;
        private readonly Action<int> _onRowClicked;

        private GameObject _root;
        private RectTransform _viewport;
        private RectTransform _content;
        private ScrollRect _scroll;
        private InputField _search;
        private Text _footer;
        private Text _empty;
        private readonly List<RowView> _pool = new();
        private readonly List<int> _bound = new();
        private int _boundFirst = -1;
        private bool _dirty = true;
        private string _lastQuery = "";

        public int PoolSize => _pool.Count;
        public int BoundFirst => _boundFirst;
        public bool IsGone => _root == null;
        public GameObject Root => _root;

        private sealed class RowView
        {
            public GameObject Go;
            public RectTransform Rt;
            public Image Bg;
            public Button Btn;
            public Image CheckFrame;
            public Image CheckFill;
            public Image Icon;
            public Text Name;
            public Text Id;
            public Text Chevron;
            public Text HeadLabel;
            public Text HeadCount;
            public int Style = -1;
            public int BoundIndex = -1;
        }

        private PickerWindow(PickerSession session, Action<int> onRowClicked)
        {
            _session = session;
            _onRowClicked = onRowClicked;
        }

        /// <summary>Builds the window hidden. Throws on a failed step; the caller then opens the game's own window.</summary>
        public static PickerWindow Build(string title, PickerSession session, Action<int> onRowClicked, Action onApply, Action onCancel)
        {
            var w = new PickerWindow(session, onRowClicked);
            try { w.BuildUi(title, onApply, onCancel); }
            catch
            {
                w.Destroy();
                throw;
            }
            return w;
        }

        private void BuildUi(string title, Action onApply, Action onCancel)
        {
            _root = new GameObject("Filterwise.Picker");
            _root.SetActive(false);
            _root.AddComponent<RectTransform>();
            var canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30000;
            var scaler = _root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            _root.AddComponent<GraphicRaycaster>();

            // Scrim: takes every click outside the card, so the picker is modal.
            var scrim = NewRect("scrim", _root.transform);
            HudPrimitives.Stretch(scrim, 0, 0, 0, 0);
            var scrimImg = scrim.gameObject.AddComponent<Image>();
            scrimImg.color = new Color(0f, 0f, 0f, 0.45f);

            var card = NewRect("card", _root.transform);
            HudPrimitives.Place(card, 0.5f, 0.5f, 0f, 0f, CardW, CardH);
            var cardImg = card.gameObject.AddComponent<Image>();
            cardImg.sprite = Theme.RoundedSprite();
            cardImg.type = Image.Type.Sliced;
            cardImg.color = Theme.BgElevated;
            HudPrimitives.Outline(card.gameObject, Theme.HairlineStrong);

            var titleText = NewText(card, "title", Theme.H3, Theme.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold);
            titleText.text = title;
            Top(titleText.rectTransform, Pad, 14f, Pad, 24f);

            _search = Components.TextInput(card, "", null, "Search");
            Top(_search.GetComponent<RectTransform>(), Pad, 50f, Pad, 34f);
            // Vanilla's own marker for "a text field has the keyboard": GameInput.IsTyping keeps game keys off while
            // the player types (ScheduleOne.Tools/InputFieldAttachment.cs:12-41 handles a legacy InputField too).
            _search.gameObject.AddComponent<InputFieldAttachment>();

            // List
            _viewport = NewRect("viewport", card);
            HudPrimitives.Stretch(_viewport, Pad, TopH, Pad + 10f, FootH);
            var vpImg = _viewport.gameObject.AddComponent<Image>();
            vpImg.sprite = Theme.RoundedSprite();
            vpImg.type = Image.Type.Sliced;
            vpImg.color = Theme.SurfaceInput;
            // RectMask2D, not Mask: a Mask on a near-transparent graphic clips everything under it.
            _viewport.gameObject.AddComponent<RectMask2D>();

            _content = NewRect("content", _viewport);
            _content.anchorMin = new Vector2(0f, 1f);
            _content.anchorMax = new Vector2(1f, 1f);
            _content.pivot = new Vector2(0.5f, 1f);
            _content.anchoredPosition = Vector2.zero;
            _content.sizeDelta = new Vector2(0f, 0f);

            _scroll = _viewport.gameObject.AddComponent<ScrollRect>();
            _scroll.viewport = _viewport;
            _scroll.content = _content;
            _scroll.horizontal = false;
            _scroll.vertical = true;
            _scroll.inertia = true;
            _scroll.decelerationRate = 0.12f;

            var bar = NewRect("scrollbar", card);
            bar.anchorMin = new Vector2(1f, 0f);
            bar.anchorMax = new Vector2(1f, 1f);
            bar.pivot = new Vector2(1f, 0.5f);
            bar.offsetMin = new Vector2(-Pad - 6f, FootH);
            bar.offsetMax = new Vector2(-Pad, -TopH);
            var barImg = bar.gameObject.AddComponent<Image>();
            barImg.sprite = Theme.RoundedSprite();
            barImg.type = Image.Type.Sliced;
            barImg.color = Theme.Hairline;
            var handle = NewRect("handle", bar);
            HudPrimitives.Stretch(handle, 0, 0, 0, 0);
            var handleImg = handle.gameObject.AddComponent<Image>();
            handleImg.sprite = Theme.RoundedSprite();
            handleImg.type = Image.Type.Sliced;
            handleImg.color = Theme.Lighten(Theme.Button, 0.08f);
            var scrollbar = bar.gameObject.AddComponent<Scrollbar>();
            scrollbar.handleRect = handle;
            scrollbar.targetGraphic = handleImg;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            _scroll.verticalScrollbar = scrollbar;
            _scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            SmoothScroll.Attach(_scroll);

            _empty = NewText(_viewport, "empty", Theme.Body, Theme.TextMuted, TextAnchor.MiddleCenter);
            _empty.text = "No items found.";
            HudPrimitives.Stretch(_empty.rectTransform, 0, 0, 0, 0);
            _empty.gameObject.SetActive(false);

            // Row pool: what the viewport shows, plus two for partly visible rows at either edge.
            int poolSize = Mathf.CeilToInt((CardH - TopH - FootH) / RowH) + 2;
            for (int i = 0; i < poolSize; i++) _pool.Add(NewRow(i));
            for (int i = 0; i < poolSize; i++) _bound.Add(-1);

            // Footer
            _footer = NewText(card, "selected", Theme.Body, Theme.TextMuted, TextAnchor.MiddleLeft);
            Bottom(_footer.rectTransform, Pad, 14f, 260f, 32f);

            var apply = NewButton(card, "apply", "Apply", Theme.Accent, Theme.TextPrimary);
            Corner(apply, -Pad, 14f, 104f, 32f);
            apply.onClick.AddListener((UnityAction)(() => onApply()));
            var cancel = NewButton(card, "cancel", "Cancel", Theme.Button, Theme.TextPrimary);
            Corner(cancel, -Pad - 104f - 8f, 14f, 104f, 32f);
            cancel.onClick.AddListener((UnityAction)(() => onCancel()));
        }

        /// <summary>Shows the window and gives the search field the keyboard.</summary>
        public void Show()
        {
            _root.SetActive(true);
            RowsChanged(true);
            try
            {
                EventSystem es = EventSystem.current;
                if (es != null) es.SetSelectedGameObject(_search.gameObject);
                _search.ActivateInputField();
            }
            catch (Exception e) { Core.Log.Warning("The picker's search field could not take the keyboard; click it to type: " + e.Message); }
        }

        public void Destroy()
        {
            SmoothScroll.Clear();
            if (_root != null) UnityEngine.Object.Destroy(_root);
            _root = null;
            _pool.Clear();
            _bound.Clear();
        }

        /// <summary>Text the search field holds; setting it runs the search like typing does.</summary>
        public string SearchText
        {
            get => _search != null ? _search.text : "";
            set { if (_search != null) _search.text = value ?? ""; }
        }

        /// <summary>The rows changed (search, fold, tick): resize the content and rebind.</summary>
        public void RowsChanged(bool scrollToTop)
        {
            _content.sizeDelta = new Vector2(0f, _session.Rows.Count * RowH);
            if (scrollToTop) _content.anchoredPosition = Vector2.zero;
            _empty.gameObject.SetActive(_session.Rows.Count == 0);
            _dirty = true;
            Bind();
        }

        public void ScrollToRow(int index)
        {
            float max = Mathf.Max(0f, _session.Rows.Count * RowH - _viewport.rect.height);
            _content.anchoredPosition = new Vector2(0f, Mathf.Clamp(index * RowH, 0f, max));
            _dirty = true;
            Bind();
        }

        /// <summary>Row index a pooled row is bound to, or -1.</summary>
        public int BoundIndexOf(int poolIndex) => poolIndex >= 0 && poolIndex < _bound.Count ? _bound[poolIndex] : -1;

        /// <summary>Indices of the rows on screen right now.</summary>
        public void VisibleRange(out int first, out int last)
        {
            first = Mathf.Max(0, (int)(_content.anchoredPosition.y / RowH));
            last = Mathf.Min(_session.Rows.Count - 1, (int)((_content.anchoredPosition.y + _viewport.rect.height) / RowH));
        }

        /// <summary>Per frame while open: the search query, the wheel, and the rebind when the list moved.</summary>
        public void Tick()
        {
            string q = _search != null ? _search.text : "";
            if (q != _lastQuery)
            {
                _lastQuery = q;
                if (_session.SetQuery(q)) RowsChanged(true);
            }
            SmoothScroll.Tick();
            Bind();
        }

        private void Bind()
        {
            int first = Mathf.Max(0, (int)(_content.anchoredPosition.y / RowH));
            if (!_dirty && first == _boundFirst) return;
            _dirty = false;
            _boundFirst = first;

            for (int p = 0; p < _pool.Count; p++)
            {
                RowView v = _pool[p];
                int idx = first + p;
                if (idx >= _session.Rows.Count)
                {
                    if (v.Go.activeSelf) v.Go.SetActive(false);
                    _bound[p] = -1;
                    v.BoundIndex = -1;
                    continue;
                }
                if (!v.Go.activeSelf) v.Go.SetActive(true);
                _bound[p] = idx;
                v.BoundIndex = idx;
                v.Rt.anchoredPosition = new Vector2(0f, -idx * RowH);
                BindRow(v, _session.Rows[idx]);
            }

            _footer.text = _session.TickedCount + " selected";
        }

        private void BindRow(RowView v, PickerRow row)
        {
            bool header = row.Kind == RowKind.Header;
            v.CheckFrame.gameObject.SetActive(!header);
            v.Icon.gameObject.SetActive(!header);
            v.Name.gameObject.SetActive(!header);
            v.Id.gameObject.SetActive(!header);
            v.Chevron.gameObject.SetActive(header);
            v.HeadLabel.gameObject.SetActive(header);
            v.HeadCount.gameObject.SetActive(header);

            int style;
            if (header)
            {
                style = 0;
                v.Chevron.text = _session.IsFolded(row.Group) ? "►" : "▼";
                v.HeadLabel.text = row.Group.Label;
                v.HeadCount.text = row.Ticked > 0 ? row.Ticked + " / " + row.Shown : row.Shown.ToString();
            }
            else
            {
                bool on = _session.IsTicked(row.Entry);
                style = on ? 2 : 1;
                v.CheckFill.gameObject.SetActive(on);
                v.CheckFrame.color = on ? Theme.AccentBorder : Theme.TextMuted;
                Sprite icon = row.Entry.Icon;
                v.Icon.sprite = icon;
                v.Icon.enabled = icon != null;
                v.Name.text = row.Entry.Name;
                v.Id.text = row.Entry.Id;
            }

            if (style != v.Style)
            {
                v.Style = style;
                v.Bg.color = style == 0 ? Theme.BgPanel : style == 2 ? Theme.AccentSubtle : Theme.SurfaceInput;
                Interactions.ApplyStates(v.Btn);
            }
        }

        // ---- construction helpers ----------------------------------------------------------------------------

        private RowView NewRow(int poolIndex)
        {
            var v = new RowView();
            v.Rt = NewRect("row" + poolIndex, _content);
            v.Go = v.Rt.gameObject;
            v.Rt.anchorMin = new Vector2(0f, 1f);
            v.Rt.anchorMax = new Vector2(1f, 1f);
            v.Rt.pivot = new Vector2(0.5f, 1f);
            v.Rt.sizeDelta = new Vector2(0f, RowH);
            v.Bg = v.Go.AddComponent<Image>();
            v.Bg.color = Theme.SurfaceInput;
            v.Btn = v.Go.AddComponent<Button>();
            v.Btn.targetGraphic = v.Bg;
            int p = poolIndex;
            v.Btn.onClick.AddListener((UnityAction)(() => _onRowClicked(p)));

            v.CheckFrame = NewImage(v.Rt, "check", Theme.FrameSprite(), Theme.TextMuted);
            v.CheckFrame.type = Image.Type.Sliced;
            v.CheckFrame.pixelsPerUnitMultiplier = 2f;
            Left(v.CheckFrame.rectTransform, 10f, 16f, 16f);
            v.CheckFill = NewImage(v.CheckFrame.rectTransform, "fill", Theme.RoundedSprite(), Theme.Accent);
            v.CheckFill.type = Image.Type.Sliced;
            HudPrimitives.Stretch(v.CheckFill.rectTransform, 3f, 3f, 3f, 3f);

            v.Icon = NewImage(v.Rt, "icon", null, Color.white);
            v.Icon.preserveAspect = true;
            Left(v.Icon.rectTransform, 34f, 24f, 24f);

            v.Name = NewText(v.Rt, "name", Theme.Body, Theme.TextPrimary, TextAnchor.MiddleLeft);
            Span(v.Name.rectTransform, 66f, 158f);
            v.Id = NewText(v.Rt, "id", Theme.Caption, Theme.TextMuted, TextAnchor.MiddleRight);
            Right(v.Id.rectTransform, 10f, 146f);

            v.Chevron = NewText(v.Rt, "chevron", Theme.Caption, Theme.TextMuted, TextAnchor.MiddleCenter);
            Left(v.Chevron.rectTransform, 10f, 16f, 20f);
            v.HeadLabel = NewText(v.Rt, "heading", Theme.Label, Theme.TextPrimary, TextAnchor.MiddleLeft, FontStyle.Bold);
            Span(v.HeadLabel.rectTransform, 34f, 96f);
            v.HeadCount = NewText(v.Rt, "count", Theme.Caption, Theme.TextMuted, TextAnchor.MiddleRight);
            Right(v.HeadCount.rectTransform, 10f, 80f);

            v.Go.SetActive(false);
            return v;
        }

        private static Font _font;
        private static bool _fontMissing;

        /// <summary>
        /// Unity's built-in UI font. Newer Unity versions name it LegacyRuntime.ttf and reject Arial.ttf, older ones
        /// know only Arial.ttf; a Text without a font draws nothing.
        /// </summary>
        private static Font ArialFont()
        {
            if (_font != null || _fontMissing) return _font;
            foreach (string name in new[] { "LegacyRuntime.ttf", "Arial.ttf" })
            {
                try { _font = Resources.GetBuiltinResource<Font>(name); }
                catch (Exception e) { Core.LogDebug("Built-in font '" + name + "' is not available: " + e.Message); }
                if (_font != null) return _font;
            }
            _fontMissing = true;
            Core.Log.Error("No built-in UI font was found; the picker's text will not show.");
            return null;
        }

        private static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.AddComponent<RectTransform>();
        }

        private static Text NewText(Transform parent, string name, int size, Color color, TextAnchor anchor, FontStyle style = FontStyle.Normal)
        {
            var rt = NewRect(name, parent);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = ArialFont();
            t.fontSize = size;
            t.fontStyle = style;
            t.color = color;
            t.alignment = anchor;
            t.supportRichText = false;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            return t;
        }

        private static Image NewImage(Transform parent, string name, Sprite sprite, Color color)
        {
            var rt = NewRect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static Button NewButton(Transform parent, string name, string label, Color fill, Color text)
        {
            var rt = NewRect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = Theme.RoundedSprite();
            img.type = Image.Type.Sliced;
            img.color = fill;
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            var t = NewText(rt, "label", Theme.Label, text, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.text = label;
            HudPrimitives.Stretch(t.rectTransform, 0, 0, 0, 0);
            Interactions.ApplyStates(btn);
            return btn;
        }

        /// <summary>Full width minus insets, <paramref name="h"/> tall, <paramref name="top"/> below the parent's top.</summary>
        private static void Top(RectTransform rt, float left, float top, float right, float h)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(left, -top - h);
            rt.offsetMax = new Vector2(-right, -top);
        }

        private static void Bottom(RectTransform rt, float left, float bottom, float w, float h)
        {
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(0f, 0f);
            rt.pivot = new Vector2(0f, 0f);
            rt.anchoredPosition = new Vector2(left, bottom);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static void Corner(Button b, float right, float bottom, float w, float h)
        {
            var rt = b.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(right, bottom);
            rt.sizeDelta = new Vector2(w, h);
        }

        /// <summary>Fixed size, vertically centred, <paramref name="x"/> from the row's left edge.</summary>
        private static void Left(RectTransform rt, float x, float w, float h)
        {
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(x, 0f);
            rt.sizeDelta = new Vector2(w, h);
        }

        /// <summary>Fixed width, row height, <paramref name="right"/> from the row's right edge.</summary>
        private static void Right(RectTransform rt, float right, float w)
        {
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = new Vector2(-right, 0f);
            rt.sizeDelta = new Vector2(w, 0f);
        }

        /// <summary>From <paramref name="left"/> to <paramref name="right"/> of the row's edges, one line tall.</summary>
        private static void Span(RectTransform rt, float left, float right)
        {
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, -10f);
            rt.offsetMax = new Vector2(-right, 10f);
        }
    }
}
