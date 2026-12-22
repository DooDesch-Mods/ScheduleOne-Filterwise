using System;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Filterwise.Products
{
    /// <summary>
    /// One filter chip on the Products app: a pill with a word in it and an action. The word is the state ("Listed",
    /// "Unlisted", "Sort: A-Z"), the dark fill says the chip is filtering.
    ///
    /// The look is the clipboard's <c>.chip</c> rule (Clipwise/Assets/clipwise/app.css:99-122) on the app's ruler: the
    /// app column is about 1200 units wide, so every CSS pixel is multiplied by <see cref="Scale"/>. Breed to Seed's
    /// chips on the same screen use the same numbers, so both read as one control set.
    ///
    /// The label is a clone of a label the app already shows, which carries the app's font across. No hover tint:
    /// <see cref="Selectable.Transition.None"/>, so the on/off colours are the only state.
    /// </summary>
    internal sealed class ProductChip
    {
        internal const float Scale = 1.7f;
        internal const float Height = 24f * Scale;
        private const float SidePadding = 10f * Scale;
        private const int FontSize = (int)(12f * Scale);

        private static readonly Color Edge = Rgb(0x3a3d42);
        private static readonly Color Ground = Rgb(0xe9eaec);
        private static readonly Color Ink = Rgb(0x4a4f57);
        private static readonly Color ActiveGround = Rgb(0x3a3d42);
        private static readonly Color ActiveInk = Rgb(0xf2f3f4);

        private readonly Image _fill;
        private readonly Image _ring;
        private readonly Text _label;
        private readonly Button _button;
        private readonly LayoutElement _size;

        /// <summary>The console's name for this chip: fav, type, mod, listed, sort, effect.</summary>
        internal string Word { get; }
        internal GameObject Root { get; }
        internal Selectable Selectable => _button;
        internal string Caption => _label != null ? _label.text : "";
        internal float Width => _size != null ? _size.preferredWidth : 0f;
        internal bool IsOn { get; private set; }

        private ProductChip(string word, GameObject root, Image fill, Image ring, Text label, Button button, LayoutElement size)
        {
            Word = word;
            Root = root;
            _fill = fill;
            _ring = ring;
            _label = label;
            _button = button;
            _size = size;
        }

        /// <summary>Runs the chip's own click listener, so a console test goes the path a click goes.</summary>
        internal bool Click()
        {
            if (_button == null || Root == null) return false;
            _button.onClick.Invoke();
            return true;
        }

        internal void Show(bool visible)
        {
            if (Root != null && Root.activeSelf != visible) Root.SetActive(visible);
        }

        internal void Set(string caption, bool on)
        {
            if (_label == null) return;
            IsOn = on;
            _label.text = caption ?? "";
            _label.color = on ? ActiveInk : Ink;
            if (_fill != null) _fill.color = on ? ActiveGround : Ground;
            if (_ring != null) _ring.color = Edge;
            if (_size != null) _size.preferredWidth = _size.minWidth = Measure(_label);
        }

        /// <summary>
        /// The pill width for its word. <c>preferredWidth</c> can read 0 on a label cloned this frame; seven units per
        /// character stands in then, so the word is never cut.
        /// </summary>
        private static float Measure(Text label)
        {
            float w = 0f;
            try { w = label.preferredWidth; }
            catch (Exception e) { Core.LogDebug("Chip label could not be measured, estimating: " + e.Message); }
            if (w <= 1f) w = (label.text != null ? label.text.Length : 0) * 7f * Scale;
            return Mathf.Ceil(w) + SidePadding * 2f;
        }

        /// <summary>A chip in <paramref name="row"/>. <paramref name="donor"/> is any label in the app; only its font travels.</summary>
        internal static ProductChip Build(Transform row, string word, Text donor, Action onClick)
        {
            if (row == null || donor == null) return null;

            var root = new GameObject("Filterwise_Chip_" + word);
            root.AddComponent<RectTransform>();
            RectTransform rect = root.GetComponent<RectTransform>();
            if (rect == null)
            {
                UnityEngine.Object.Destroy(root);
                Core.Log.Warning("The Products chip '" + word + "' got no RectTransform and was left out.");
                return null;
            }
            rect.SetParent(row, false);

            var fill = root.AddComponent<Image>();
            fill.sprite = Pill;
            fill.type = Image.Type.Sliced;
            fill.color = Ground;
            fill.raycastTarget = true;

            var button = root.AddComponent<Button>();
            button.targetGraphic = fill;
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener((UnityAction)(() =>
            {
                try { onClick(); }
                catch (Exception e) { Core.Log.Error("The Products chip '" + word + "' failed: " + e); }
            }));

            var size = root.AddComponent<LayoutElement>();
            size.minHeight = size.preferredHeight = Height;
            size.flexibleWidth = 0f;
            size.flexibleHeight = 0f;

            Image ring = Ring(rect, Outline);
            Text label = CloneLabel(rect, donor, FontSize, Ink, TextAnchor.MiddleCenter);

            var chip = new ProductChip(word, root, fill, ring, label, button, size);
            chip.Set(word, false);
            return chip;
        }

        /// <summary>A 1px outline stretched over <paramref name="parent"/>. Not a raycast target, so the press reaches the button.</summary>
        internal static Image Ring(RectTransform parent, Sprite sprite)
        {
            var go = new GameObject("Edge");
            go.AddComponent<RectTransform>();
            RectTransform rect = go.GetComponent<RectTransform>();
            if (rect == null) { UnityEngine.Object.Destroy(go); return null; }
            rect.SetParent(parent, false);
            Stretch(rect);
            var image = go.AddComponent<Image>();
            image.sprite = sprite;
            image.type = Image.Type.Sliced;
            image.color = Edge;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>
        /// A bare line of text in the app's font, cloned from a label the app already shows. Children and layout
        /// components of the donor are removed, so a heading's arrow and star do not come along and no LayoutElement
        /// fights the size the new parent gives.
        /// </summary>
        internal static Text CloneLabel(Transform parent, Text donor, int fontSize, Color ink, TextAnchor anchor)
        {
            if (parent == null || donor == null) return null;

            GameObject clone = UnityEngine.Object.Instantiate(donor.gameObject, parent);
            clone.name = "Label";
            clone.SetActive(true);

            for (int i = clone.transform.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(clone.transform.GetChild(i).gameObject);

            Kill(clone.GetComponent<LayoutElement>());
            Kill(clone.GetComponent<ContentSizeFitter>());
            Kill(clone.GetComponent<HorizontalLayoutGroup>());
            Kill(clone.GetComponent<VerticalLayoutGroup>());

            RectTransform rect = clone.GetComponent<RectTransform>();
            if (rect != null) Stretch(rect);

            var text = clone.GetComponent<Text>();
            if (text == null) return null;
            text.text = "";
            text.fontSize = fontSize;
            text.fontStyle = FontStyle.Normal;
            text.color = ink;
            text.alignment = anchor;
            // A chip is measured from its word, so the word is never shrunk or wrapped.
            text.resizeTextForBestFit = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private static void Kill(Component c)
        {
            if (c != null) UnityEngine.Object.Destroy(c);
        }

        internal static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.localScale = Vector3.one;
            rect.localRotation = Quaternion.identity;
        }

        // ---- shapes --------------------------------------------------------------------------------------------
        //
        // A rounded box as an alpha mask, nine-sliced with a border the size of the corner: the caps keep their size at
        // any width, and at the chip's own height they meet, which makes a pill. Whole texture pixels, so the slice
        // border does not fall between two rows and blur the edge.

        private const int ShapeSize = 42;
        private const float PillRadius = 20f;
        /// <summary>The tick boxes are rounded squares; a pill border would be wider than the box and draw a circle.</summary>
        private const float BoxRadius = 5f;

        private static Sprite _pill, _outline, _box, _boxEdge;

        internal static Sprite Pill => _pill != null ? _pill : (_pill = Draw(false, PillRadius));
        internal static Sprite Outline => _outline != null ? _outline : (_outline = Draw(true, PillRadius));
        internal static Sprite Box => _box != null ? _box : (_box = Draw(false, BoxRadius));
        internal static Sprite BoxEdge => _boxEdge != null ? _boxEdge : (_boxEdge = Draw(true, BoxRadius));

        private static Sprite Draw(bool ringOnly, float radius)
        {
            try
            {
                var tex = new Texture2D(ShapeSize, ShapeSize, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave,
                };
                for (int y = 0; y < ShapeSize; y++)
                {
                    for (int x = 0; x < ShapeSize; x++)
                    {
                        float d = Distance(x + 0.5f, y + 0.5f, radius);
                        float a = Mathf.Clamp01(0.5f - d);
                        if (ringOnly) a -= Mathf.Clamp01(0.5f - (d + 1f));
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(a)));
                    }
                }
                tex.Apply(false, false);

                Sprite sprite = Sprite.Create(tex, new Rect(0f, 0f, ShapeSize, ShapeSize), new Vector2(0.5f, 0.5f), 100f, 0,
                    SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
                sprite.hideFlags = HideFlags.HideAndDontSave;
                UnityEngine.Object.DontDestroyOnLoad(sprite);
                return sprite;
            }
            catch (Exception e)
            {
                Core.Log.Warning("The Products chip shape could not be drawn; chips draw as plain boxes: " + e.Message);
                return null;
            }
        }

        /// <summary>Signed distance to a rounded box: negative inside, zero on the edge.</summary>
        private static float Distance(float px, float py, float radius)
        {
            const float Half = ShapeSize * 0.5f;
            float inner = Half - radius;
            float dx = Mathf.Abs(px - Half) - inner;
            float dy = Mathf.Abs(py - Half) - inner;
            float outside = Mathf.Sqrt(Mathf.Max(dx, 0f) * Mathf.Max(dx, 0f) + Mathf.Max(dy, 0f) * Mathf.Max(dy, 0f));
            float inside = Mathf.Min(Mathf.Max(dx, dy), 0f);
            return outside + inside - radius;
        }

        internal static Color Rgb(int hex) =>
            new Color(((hex >> 16) & 0xFF) / 255f, ((hex >> 8) & 0xFF) / 255f, (hex & 0xFF) / 255f, 1f);
    }
}
