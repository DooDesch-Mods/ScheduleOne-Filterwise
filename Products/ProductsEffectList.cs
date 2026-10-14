using System;
using System.Collections.Generic;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Filterwise.Products
{
    /// <summary>
    /// The tick list behind the Effect chip: one box per effect found on a product in the app, and a product passes
    /// only when it carries every ticked effect (<see cref="ProductFilterState.EffectIds"/>).
    ///
    /// It opens in the app's own column directly under the chip row and pushes the grid down instead of covering it.
    /// A click outside cannot close it: seeing that click needs a raycast target over the grid, and that target would
    /// swallow the clicks that open and star products. It closes when the pointer leaves it, when another chip or the
    /// Effect chip is pressed, on the game's cancel (Escape, B), and on a controller when the highlight leaves it.
    ///
    /// Columns instead of a scroll view: a scroll view needs the mouse wheel, columns need nothing.
    /// </summary>
    internal sealed class ProductsEffectList
    {
        private const float RowHeight = 22f * ProductChip.Scale;
        private const float BoxSize = 13f * ProductChip.Scale;
        private const float Gap = 6f * ProductChip.Scale;
        private const int Pad = (int)(4f * ProductChip.Scale);
        private const int NameFont = (int)(12f * ProductChip.Scale);
        private const int MarkFont = (int)(10f * ProductChip.Scale);
        /// <summary>The narrowest column; it decides how many columns fit. "Thought-Provoking" fits.</summary>
        private const float MinCell = 240f;
        private const int MaxRows = 5;

        // The clipboard's .drop and .tick colours (Clipwise/Assets/clipwise/app.css:128-174).
        private static readonly Color Ground = ProductChip.Rgb(0xe9eaec);
        private static readonly Color Edge = ProductChip.Rgb(0xa9adb4);
        private static readonly Color Ink = ProductChip.Rgb(0x4a4f57);
        private static readonly Color BoxGround = ProductChip.Rgb(0xf7f8f9);
        private static readonly Color BoxRing = ProductChip.Rgb(0x8b9098);
        private static readonly Color BoxInk = ProductChip.Rgb(0x23262b);
        private static readonly Color TickedGround = ProductChip.Rgb(0x3a3d42);
        private static readonly Color TickedInk = ProductChip.Rgb(0xf2f3f4);
        /// <summary>A letter, because a glyph outside Latin-1 draws as an empty square in this font.</summary>
        private const string Mark = "x";

        private sealed class Row
        {
            internal string Key;
            internal string Label;
            internal Image Box;
            internal Text Tick;
            internal Button Button;
        }

        private readonly List<Row> _rows = new();
        private readonly Action<string> _toggled;
        private readonly Action _closedByItself;
        private GameObject _panel;
        private Transform _grid;
        private string _built = "";
        private bool _open;
        /// <summary>Set once the controller highlight has been inside; until then a highlight outside means nothing.</summary>
        private bool _highlightWasInside;

        /// <summary>Where the controller highlight goes when the list closes with it inside: the Effect chip.</summary>
        internal Selectable HandBackTo;

        internal bool IsOpen => _open;
        internal GameObject Panel => _panel;
        internal int RowCount => _rows.Count;

        /// <param name="toggled">An effect box was pressed, with its effect ID.</param>
        /// <param name="closedByItself">The list closed without a chip press (pointer left, cancel, highlight left).</param>
        internal ProductsEffectList(Action<string> toggled, Action closedByItself)
        {
            _toggled = toggled;
            _closedByItself = closedByItself;
        }

        // ---- opening -------------------------------------------------------------------------------------------

        /// <summary>Opens the list under <paramref name="chipRow"/>, built for <paramref name="effects"/> (ID, name, sorted).</summary>
        internal bool Open(GameObject chipRow, Text donor, List<KeyValuePair<string, string>> effects)
        {
            if (_open) return true;
            if (!Build(chipRow, donor, effects)) return false;
            _open = true;
            _highlightWasInside = false;
            _panel.SetActive(true);
            Settle(chipRow);
            TakeHighlight();
            Core.LogDebug("Products effect list opened with " + _rows.Count + " effects.");
            return true;
        }

        /// <summary>Takes the list down; a highlight inside it goes back to <see cref="HandBackTo"/>.</summary>
        internal void Close()
        {
            if (!_open) return;
            GiveHighlightBack(HandBackTo);
            _open = false;
            _highlightWasInside = false;
            if (_panel != null)
            {
                _panel.SetActive(false);
                Settle(_panel);
            }
        }

        internal void Destroy()
        {
            _open = false;
            _rows.Clear();
            if (_panel != null)
            {
                _panel.SetActive(false);
                UnityEngine.Object.Destroy(_panel);
            }
            _panel = null;
            _grid = null;
            _built = "";
        }

        /// <summary>Paints every box for the current ticks. Called after a change from the console or Clear.</summary>
        internal void Paint()
        {
            foreach (Row row in _rows)
            {
                bool on = ProductFilterState.EffectIds.Contains(row.Key);
                if (row.Box != null) row.Box.color = on ? TickedGround : BoxGround;
                if (row.Tick != null)
                {
                    row.Tick.text = on ? Mark : "";
                    row.Tick.color = on ? TickedInk : BoxInk;
                }
            }
        }

        // ---- building ------------------------------------------------------------------------------------------

        private bool Build(GameObject chipRow, Text donor, List<KeyValuePair<string, string>> effects)
        {
            if (chipRow == null) { Core.Log.Warning("The effect list has no chip row to open under."); return false; }
            if (donor == null) { Core.Log.Warning("The effect list has no label to copy the font from."); return false; }
            Transform bar = chipRow.transform.parent;
            if (bar == null) { Core.Log.Warning("The chip row has no parent; the effect list has nowhere to go."); return false; }

            var signature = new System.Text.StringBuilder();
            foreach (var kv in effects) signature.Append(kv.Key).Append('|');
            if (_panel != null && signature.ToString() == _built) { Paint(); return true; }
            _built = signature.ToString();

            if (_panel == null && !Shell(bar)) return false;
            _panel.transform.SetSiblingIndex(chipRow.transform.GetSiblingIndex() + 1);

            ClearBoxes();

            // The chip row has been through a layout pass, so its width is the column's; the panel has not.
            RectTransform rowRect = chipRow.GetComponent<RectTransform>();
            float width = rowRect != null ? rowRect.rect.width : 0f;
            if (width < MinCell) width = 1200f;

            int count = Mathf.Max(1, effects.Count);
            int columns = Mathf.Max(1, Mathf.CeilToInt(count / (float)MaxRows));
            columns = Mathf.Clamp(columns, 1, Mathf.Max(1, Mathf.FloorToInt((width - Pad * 2) / MinCell)));
            int rows = Mathf.Max(1, Mathf.CeilToInt(count / (float)columns));
            float cell = (width - Pad * 2) / columns;

            GridLayoutGroup layout = _grid.GetComponent<GridLayoutGroup>();
            if (layout != null)
            {
                layout.cellSize = new Vector2(cell, RowHeight);
                layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                layout.constraintCount = columns;
            }
            LayoutElement size = _panel.GetComponent<LayoutElement>();
            if (size != null)
            {
                size.minHeight = size.preferredHeight = rows * RowHeight + Pad * 2;
                size.flexibleHeight = 0f;
            }

            foreach (var kv in effects)
            {
                var row = new Row { Key = kv.Key, Label = kv.Value };
                if (BoxFor(row, donor)) _rows.Add(row);
            }
            Paint();
            return true;
        }

        /// <summary>The bordered panel, with the boxes in a grid child (a grid lays out every child, the outline too).</summary>
        private bool Shell(Transform bar)
        {
            var go = new GameObject("Filterwise_EffectList");
            go.AddComponent<RectTransform>();
            RectTransform rect = go.GetComponent<RectTransform>();
            if (rect == null) { UnityEngine.Object.Destroy(go); return false; }
            rect.SetParent(bar, false);

            var ground = go.AddComponent<Image>();
            ground.sprite = ProductChip.Box;
            ground.type = Image.Type.Sliced;
            ground.color = Ground;
            // A raycast target so the panel can notice the pointer leaving. The boxes sit above it and take the clicks.
            ground.raycastTarget = true;
            LeaveCloses(go);

            go.AddComponent<LayoutElement>();
            Image ring = ProductChip.Ring(rect, ProductChip.BoxEdge);
            if (ring != null) ring.color = Edge;

            var grid = new GameObject("Boxes");
            grid.AddComponent<RectTransform>();
            RectTransform gridRect = grid.GetComponent<RectTransform>();
            if (gridRect == null) { UnityEngine.Object.Destroy(go); return false; }
            gridRect.SetParent(rect, false);
            ProductChip.Stretch(gridRect);

            var layout = grid.AddComponent<GridLayoutGroup>();
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.spacing = Vector2.zero;
            RectOffset padding = layout.padding;
            if (padding != null)
            {
                padding.left = padding.right = Pad;
                padding.top = padding.bottom = Pad;
            }

            _panel = go;
            _grid = grid.transform;
            go.SetActive(false);
            return true;
        }

        /// <summary>
        /// Closes the list when the pointer leaves it. EventTrigger takes a plain delegate; a MonoBehaviour of the mod
        /// would need its type registered with IL2CPP. Moving across the boxes does not fire it: they are children.
        /// </summary>
        private void LeaveCloses(GameObject panel)
        {
            try
            {
                var trigger = panel.AddComponent<EventTrigger>();
                var entry = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
                entry.callback = new EventTrigger.TriggerEvent();
                entry.callback.AddListener((UnityAction<BaseEventData>)(_ =>
                {
                    try
                    {
                        if (!_open) return;
                        Close();
                        _closedByItself?.Invoke();
                        Core.LogDebug("Products effect list closed: the pointer left it.");
                    }
                    catch (Exception e) { Core.Log.Warning("Closing the effect list on pointer exit failed: " + e.Message); }
                }));
                trigger.triggers.Add(entry);
            }
            catch (Exception e) { Core.Log.Warning("The effect list will not close when the pointer leaves it: " + e.Message); }
        }

        private bool BoxFor(Row row, Text donor)
        {
            var go = new GameObject("Filterwise_Tick_" + row.Key);
            go.AddComponent<RectTransform>();
            RectTransform rect = go.GetComponent<RectTransform>();
            if (rect == null) { UnityEngine.Object.Destroy(go); return false; }
            rect.SetParent(_grid, false);

            // Invisible and still hit: alpha does not decide whether a Graphic takes a raycast. Everything above it
            // switches its own target off, because the EventSystem stops at the first handler.
            var hit = go.AddComponent<Image>();
            hit.color = new Color(1f, 1f, 1f, 0f);
            hit.raycastTarget = true;

            var button = go.AddComponent<Button>();
            button.targetGraphic = hit;
            button.transition = Selectable.Transition.None;
            string key = row.Key;
            button.onClick.AddListener((UnityAction)(() =>
            {
                try
                {
                    _toggled?.Invoke(key);
                    Paint();
                }
                catch (Exception e) { Core.Log.Error("The effect box '" + key + "' failed: " + e); }
            }));

            var square = new GameObject("Box");
            square.AddComponent<RectTransform>();
            RectTransform squareRect = square.GetComponent<RectTransform>();
            if (squareRect == null) { UnityEngine.Object.Destroy(go); return false; }
            squareRect.SetParent(rect, false);
            squareRect.anchorMin = squareRect.anchorMax = new Vector2(0f, 0.5f);
            squareRect.pivot = new Vector2(0f, 0.5f);
            squareRect.sizeDelta = new Vector2(BoxSize, BoxSize);
            squareRect.anchoredPosition = new Vector2(Pad, 0f);

            var fill = square.AddComponent<Image>();
            fill.sprite = ProductChip.Box;
            fill.type = Image.Type.Sliced;
            fill.color = BoxGround;
            fill.raycastTarget = false;

            Image ring = ProductChip.Ring(squareRect, ProductChip.BoxEdge);
            if (ring != null) ring.color = BoxRing;

            Text mark = ProductChip.CloneLabel(squareRect, donor, MarkFont, BoxInk, TextAnchor.MiddleCenter);

            Text name = ProductChip.CloneLabel(rect, donor, NameFont, Ink, TextAnchor.MiddleLeft);
            if (name != null)
            {
                name.gameObject.name = "Name";
                name.text = row.Label;
                RectTransform nameRect = name.GetComponent<RectTransform>();
                if (nameRect != null)
                {
                    nameRect.offsetMin = new Vector2(Pad + BoxSize + Gap, 0f);
                    nameRect.offsetMax = new Vector2(-Pad, 0f);
                }
            }

            row.Box = fill;
            row.Tick = mark;
            row.Button = button;
            return true;
        }

        /// <summary>Unparents the old boxes first: Destroy waits for the end of the frame and the grid would lay them out.</summary>
        private void ClearBoxes()
        {
            _rows.Clear();
            if (_grid == null) return;
            for (int i = _grid.childCount - 1; i >= 0; i--)
            {
                Transform child = _grid.GetChild(i);
                if (child == null) continue;
                child.SetParent(null, false);
                UnityEngine.Object.Destroy(child.gameObject);
            }
        }

        private static void Settle(GameObject inColumn)
        {
            try
            {
                Transform column = inColumn != null ? inColumn.transform.parent : null;
                RectTransform rect = column != null ? column.GetComponent<RectTransform>() : null;
                if (rect != null) LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
            }
            catch (Exception e) { Core.LogDebug("Effect list layout rebuild skipped: " + e.Message); }
        }

        // ---- controller ----------------------------------------------------------------------------------------

        /// <summary>On a controller the first box takes the highlight. Under a mouse the game keeps nothing highlighted.</summary>
        private void TakeHighlight()
        {
            try
            {
                if (!Il2CppScheduleOne.GameInput.GetCurrentInputDeviceIsGamepad()) return;
                EventSystem events = EventSystem.current;
                if (events == null) { Core.Log.Warning("No EventSystem; the effect list cannot take the controller highlight."); return; }
                Row first = _rows.Count > 0 ? _rows[0] : null;
                if (first == null || first.Button == null) { Core.Log.Warning("The effect list has no box to highlight."); return; }
                events.SetSelectedGameObject(first.Button.gameObject);
                _highlightWasInside = true;
            }
            catch (Exception e) { Core.Log.Warning("The effect list could not take the controller highlight: " + e.Message); }
        }

        /// <summary>A highlight left on a box that is switched off is dropped, and a stick then has nowhere to go.</summary>
        private void GiveHighlightBack(Selectable to)
        {
            try
            {
                EventSystem events = EventSystem.current;
                if (events == null) return;
                GameObject held = events.currentSelectedGameObject;
                if (held == null || !Inside(held)) return;
                if (to == null) { events.SetSelectedGameObject(null); Core.LogDebug("Effect list closed with the highlight inside and no chip to hand it to; cleared."); return; }
                events.SetSelectedGameObject(to.gameObject);
            }
            catch (Exception e) { Core.Log.Warning("The controller highlight could not be handed back from the effect list: " + e.Message); }
        }

        /// <summary>Per frame while open: closes the list once the controller highlight has been inside and left.</summary>
        internal void Watch()
        {
            if (!_open) return;
            try
            {
                EventSystem events = EventSystem.current;
                if (events == null) return;
                GameObject held = events.currentSelectedGameObject;
                if (held == null) return;
                if (Inside(held)) { _highlightWasInside = true; return; }
                if (!_highlightWasInside) return;
                Close();
                _closedByItself?.Invoke();
                Core.LogDebug("Products effect list closed: the highlight moved to " + held.name + ".");
            }
            catch (Exception e) { Core.Log.Warning("The effect list could not follow the controller highlight: " + e.Message); }
        }

        private bool Inside(GameObject candidate)
        {
            if (_panel == null || candidate == null) return false;
            return candidate == _panel || candidate.transform.IsChildOf(_panel.transform);
        }

        // ---- console -------------------------------------------------------------------------------------------

        /// <summary>Presses the box of an effect (ID or name, exact first, then part of the name). Null if none matches.</summary>
        internal string Press(string typed)
        {
            string t = (typed ?? "").Trim();
            if (t.Length == 0) return null;
            Row hit = null;
            foreach (Row r in _rows)
                if (string.Equals(r.Key, t, StringComparison.OrdinalIgnoreCase) || string.Equals(r.Label, t, StringComparison.OrdinalIgnoreCase)) { hit = r; break; }
            if (hit == null)
                foreach (Row r in _rows)
                    if (r.Label != null && r.Label.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0) { hit = r; break; }
            if (hit == null || hit.Button == null) return null;
            hit.Button.onClick.Invoke();
            return hit.Key;
        }

        internal string Describe()
        {
            if (_panel == null) return "effect list not built";
            RectTransform rect = _panel.GetComponent<RectTransform>();
            GridLayoutGroup grid = _grid != null ? _grid.GetComponent<GridLayoutGroup>() : null;
            var sb = new System.Text.StringBuilder();
            sb.Append("effect list ").Append(_open ? "open" : "closed");
            if (rect != null) sb.Append(" ").Append(Mathf.Round(rect.rect.width)).Append("x").Append(Mathf.Round(rect.rect.height));
            sb.Append(", ").Append(_rows.Count).Append(" boxes");
            if (grid != null) sb.Append(" in ").Append(grid.constraintCount).Append(" columns");
            sb.Append(", sibling ").Append(_panel.transform.GetSiblingIndex());
            int ticked = 0;
            foreach (Row r in _rows) if (ProductFilterState.EffectIds.Contains(r.Key)) ticked++;
            sb.Append(", ").Append(ticked).Append(" ticked boxes");
            return sb.ToString();
        }
    }
}
