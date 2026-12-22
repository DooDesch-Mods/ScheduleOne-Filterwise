using System;
using System.Collections.Generic;
using Filterwise.Catalogue;
using Il2CppTMPro;
using UnityEngine.UI;

namespace Filterwise.Picker
{
    /// <summary>
    /// The picker's movement: the window folds open from the edge it shares with the filter window and folds shut
    /// again, and an item that goes onto the filter hops once. The times are those of Clipwise's picker.
    ///
    /// Nothing waits for a movement. The game closes its search container at once, as always; what folds shut is a
    /// lifeless copy of the window with the list on it, which takes no clicks.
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
        private readonly int _listIndex;
        private readonly TMP_InputField _search;

        private float _openedAt = -1f;
        private float _closedAt = -1f;
        private Vector2 _rest;
        private float _width;
        private readonly RectTransform _sheet;
        private readonly Transform _sheetHome;
        private readonly TMP_Text _sheetText;
        private readonly GameObject _sheetHint;

        private readonly Dictionary<string, float> _pops = new(StringComparer.Ordinal);

        /// <param name="list">The picker's own list, inside the window.</param>
        /// <param name="gameList">The game's list beside it, which the copy does not need.</param>
        internal PickerMotion(RectTransform box, RectTransform list, Transform gameList, TMP_InputField search)
        {
            _box = box;
            _list = list;
            _listHome = list.parent;
            _listIndex = list.GetSiblingIndex();
            _search = search;

            // Copied while inactive, so none of the copied scripts wakes up before it is removed.
            bool active = box.gameObject.activeSelf;
            if (active) box.gameObject.SetActive(false);
            GameObject copy;
            try { copy = UnityEngine.Object.Instantiate(box.gameObject, box.parent); }
            finally { if (active) box.gameObject.SetActive(true); }
            copy.name = "Filterwise.Sheet";
            try
            {
                _sheet = copy.GetComponent<RectTransform>();
                _sheetHome = Same(_listHome);
                _sheetText = Same(search.textComponent != null ? search.textComponent.transform : null)?.GetComponent<TMP_Text>();
                _sheetHint = Same(search.placeholder != null ? search.placeholder.transform : null)?.gameObject;

                Transform listCopy = Same(list), gameCopy = Same(gameList);
                UnityEngine.Object.DestroyImmediate(listCopy.gameObject);
                UnityEngine.Object.DestroyImmediate(gameCopy.gameObject);
                foreach (MonoBehaviour script in copy.GetComponentsInChildren<MonoBehaviour>(true))
                    if (script != null && script.TryCast<Graphic>() == null && script.TryCast<Mask>() == null && script.TryCast<RectMask2D>() == null)
                        UnityEngine.Object.DestroyImmediate(script);
                CanvasGroup group = copy.GetComponent<CanvasGroup>();
                if (group == null) group = copy.AddComponent<CanvasGroup>();
                // Only the clicks: a group that is not interactable would tint every button as disabled.
                group.blocksRaycasts = false;
            }
            catch
            {
                UnityEngine.Object.Destroy(copy);
                throw;
            }
        }

        /// <summary>The counterpart in the copy of something inside the window.</summary>
        private Transform Same(Transform inBox)
        {
            if (inBox == null) return null;
            var way = new List<int>();
            for (Transform t = inBox; t.Pointer != _box.Pointer; t = t.parent)
            {
                if (t.parent == null) throw new InvalidOperationException("'" + inBox.name + "' is not inside the filter window's search");
                way.Add(t.GetSiblingIndex());
            }
            Transform at = _sheet;
            for (int i = way.Count - 1; i >= 0; i--) at = at.GetChild(way[i]);
            return at;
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

            _sheet.sizeDelta = _box.sizeDelta;
            _sheet.anchoredPosition = _rest;
            _sheet.localScale = Vector3.one;
            _sheet.gameObject.SetActive(true);
            _sheet.SetAsLastSibling();
            string typed = _search.text;
            if (_sheetText != null) _sheetText.text = typed;
            if (_sheetHint != null) _sheetHint.SetActive(string.IsNullOrEmpty(typed));
            _list.SetParent(_sheetHome, false);
            _list.SetAsLastSibling();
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
