using System;
using System.Collections.Generic;
using Filterwise.Catalogue;
using UnityEngine.UI;

namespace Filterwise.Picker
{
    /// <summary>
    /// The picker's movement: the window folds open from the edge it shares with the filter window and folds shut
    /// again, and an item that goes onto the filter hops once. The times are those of Clipwise's picker.
    ///
    /// Nothing waits for a movement. The game closes its search container at once, as always; what folds shut is a
    /// sheet of paper with the list on it, which takes no clicks.
    /// </summary>
    internal sealed class PickerMotion
    {
        /// <summary>1 is real speed. The dev console slows it down for screenshots.</summary>
        internal static float Pace = 1f;

        private static float OpenTime => 0.3f * Pace;
        private static float CloseTime => 0.18f * Pace;
        private static float PopTime => 0.17f * Pace;

        private readonly RectTransform _box;
        private readonly RectTransform _list;
        private readonly Transform _listHome;
        private readonly Vector2 _listMin, _listMax;
        private readonly int _listIndex;

        private float _openedAt = -1f;
        private float _closedAt = -1f;
        private Vector2 _rest;
        private float _width;
        private RectTransform _sheet;

        private readonly Dictionary<string, float> _pops = new(StringComparer.Ordinal);

        internal PickerMotion(RectTransform box, RectTransform list)
        {
            _box = box;
            _list = list;
            _listHome = list.parent;
            _listIndex = list.GetSiblingIndex();
            _listMin = list.offsetMin;
            _listMax = list.offsetMax;
        }

        /// <summary>True while the sheet folds shut; the list belongs to it until then.</summary>
        internal bool Closing => _closedAt >= 0f;

        // ---- fold ----------------------------------------------------------------------------------------------

        /// <summary>Starts folding the placed window open.</summary>
        internal void Open()
        {
            _rest = _box.anchoredPosition;
            _width = _box.rect.width;
            _openedAt = Time.unscaledTime;
            Fold(_box, 0f);
        }

        /// <summary>Folds a sheet with the list on it shut. Call while the window still has its open size.</summary>
        internal void Close()
        {
            float from = _openedAt < 0f ? 1f : _box.localScale.x;
            StopOpen();
            if (!_box.parent.gameObject.activeInHierarchy) return;

            if (_sheet == null) _sheet = NewSheet();
            _sheet.anchorMin = _box.anchorMin;
            _sheet.anchorMax = _box.anchorMax;
            _sheet.pivot = _box.pivot;
            _sheet.sizeDelta = _box.sizeDelta;
            _sheet.anchoredPosition = _rest;
            _sheet.localScale = Vector3.one;
            _sheet.gameObject.SetActive(true);
            _sheet.SetAsLastSibling();
            _list.SetParent(_sheet, true);
            // Folding from where the window is: closing during the opening fold continues from there.
            _closedAt = Time.unscaledTime - CloseTime * Mathf.Pow(1f - from, 1f / 3f);
            Step();
        }

        /// <summary>Per frame, also after the picker closed, until the sheet is shut.</summary>
        internal void Step()
        {
            if (_openedAt >= 0f)
            {
                float k = (Time.unscaledTime - _openedAt) / OpenTime;
                if (k >= 1f) StopOpen();
                else Fold(_box, 1f - Mathf.Pow(1f - k, 3f));
            }
            if (_closedAt >= 0f)
            {
                float k = (Time.unscaledTime - _closedAt) / CloseTime;
                if (k >= 1f || _sheet == null || !_sheet.gameObject.activeInHierarchy) FinishClose();
                else Fold(_sheet, 1f - Mathf.Pow(k, 3f));
            }
        }

        /// <summary>Puts the list back into the window. Safe to call at any time.</summary>
        internal void FinishClose()
        {
            if (_closedAt < 0f) return;
            _closedAt = -1f;
            if (_sheet != null) _sheet.localScale = Vector3.one;
            if (_list == null || _listHome == null) { Core.LogDebug("The picker's list went away while it folded shut."); return; }
            _list.gameObject.SetActive(false);
            _list.SetParent(_listHome, false);
            _list.SetSiblingIndex(_listIndex);
            _list.localScale = Vector3.one;
            _list.offsetMin = _listMin;
            _list.offsetMax = _listMax;
            if (_sheet != null) _sheet.gameObject.SetActive(false);
        }

        private void StopOpen()
        {
            if (_openedAt < 0f) return;
            _openedAt = -1f;
            _box.localScale = Vector3.one;
            _box.anchoredPosition = _rest;
        }

        /// <summary>Scales the sheet's width and keeps the edge beside the filter window where it is.</summary>
        private void Fold(RectTransform sheet, float width)
        {
            width = Mathf.Max(width, 0.02f);
            float side = _rest.x < 0f ? 1f : -1f;
            sheet.localScale = new Vector3(width, 1f, 1f);
            sheet.anchoredPosition = new Vector2(_rest.x + side * (1f - width) * _width * 0.5f, _rest.y);
        }

        /// <summary>An empty copy of the window's paper that lets every click through.</summary>
        private RectTransform NewSheet()
        {
            var go = new GameObject("Filterwise.Sheet");
            go.transform.SetParent(_box.parent, false);
            go.layer = _box.gameObject.layer;
            RectTransform rt = go.AddComponent<RectTransform>();
            CanvasGroup group = go.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;

            Image paper = _box.GetComponent<Image>();
            if (paper != null)
            {
                Image copy = go.AddComponent<Image>();
                copy.sprite = paper.sprite;
                copy.type = paper.type;
                copy.pixelsPerUnitMultiplier = paper.pixelsPerUnitMultiplier;
                copy.color = paper.color;
                copy.material = paper.material;
            }
            else Core.Log.Warning("The filter window's search has no background of its own; the picker folds shut without paper.");
            return rt;
        }

        // ---- ticks ---------------------------------------------------------------------------------------------

        /// <summary>The item hops once, wherever it is drawn.</summary>
        internal void Pop(CatalogueEntry entry) => _pops[entry.Id] = Time.unscaledTime;

        internal bool Popping => _pops.Count > 0;

        /// <summary>0 at the start of an item's hop, 1 at its end and for an item that does not move.</summary>
        internal float PopOf(CatalogueEntry entry) =>
            entry != null && _pops.TryGetValue(entry.Id, out float at) ? Mathf.Clamp01((Time.unscaledTime - at) / PopTime) : 1f;

        /// <summary>Forgets the hops that are over; call after they were drawn at their end.</summary>
        internal void DropFinishedPops()
        {
            var over = new List<string>();
            foreach (KeyValuePair<string, float> p in _pops) if (Time.unscaledTime - p.Value >= PopTime) over.Add(p.Key);
            foreach (string id in over) _pops.Remove(id);
        }
    }
}
