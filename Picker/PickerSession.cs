using System;
using System.Collections.Generic;
using Filterwise.Catalogue;

namespace Filterwise.Picker
{
    internal enum RowKind { Header, Item }

    /// <summary>One line of the flattened list: a heading or an item under it.</summary>
    internal struct PickerRow
    {
        public RowKind Kind;
        public CatalogueGroup Group;
        public CatalogueEntry Entry;
        /// <summary>Header only: items of this heading that match the search, and how many of them are ticked.</summary>
        public int Shown;
        public int Ticked;
    }

    /// <summary>
    /// What the player has ticked, searched and folded in one open of the picker. No Unity objects: the window binds
    /// its pooled rows to <see cref="Rows"/>, and Apply asks <see cref="BuildResult"/> for the complete set.
    /// </summary>
    internal sealed class PickerSession
    {
        public readonly FilterCatalogue Catalogue;
        public readonly List<PickerRow> Rows = new();
        public string Query { get; private set; } = "";
        public int MatchCount { get; private set; }

        private readonly HashSet<string> _ticked = new(StringComparer.OrdinalIgnoreCase);
        // Folding while browsing, and a separate set while a search runs: a search opens every heading with a match,
        // and clearing the search brings back the folding the player had.
        private readonly HashSet<string> _folded = new(StringComparer.Ordinal);
        private readonly HashSet<string> _searchFolded = new(StringComparer.Ordinal);

        public PickerSession(FilterCatalogue catalogue, IList<string> currentIds)
        {
            Catalogue = catalogue;
            for (int i = 0; i < currentIds.Count; i++)
                if (!string.IsNullOrEmpty(currentIds[i])) _ticked.Add(currentIds[i]);
            foreach (CatalogueGroup g in catalogue.Groups)
                if (g.FoldedByDefault) _folded.Add(g.Key);
            Rebuild();
        }

        public bool Searching => Query.Trim().Length > 0;

        /// <summary>Ticked items the list shows. Filter entries the catalogue does not know are kept, not counted.</summary>
        public int TickedCount
        {
            get
            {
                int n = 0;
                foreach (string id in _ticked) if (Catalogue.ById.ContainsKey(id)) n++;
                return n;
            }
        }

        public bool IsTicked(CatalogueEntry e) => e != null && _ticked.Contains(e.Id);

        public bool IsFolded(CatalogueGroup g) => Searching ? _searchFolded.Contains(g.Key) : _folded.Contains(g.Key);

        /// <summary>True when the query changed and the rows were rebuilt.</summary>
        public bool SetQuery(string query)
        {
            query ??= "";
            if (query == Query) return false;
            Query = query;
            _searchFolded.Clear();
            Rebuild();
            return true;
        }

        public void ToggleFold(CatalogueGroup g)
        {
            if (g == null) return;
            HashSet<string> set = Searching ? _searchFolded : _folded;
            if (!set.Remove(g.Key)) set.Add(g.Key);
            Rebuild();
        }

        public void Toggle(CatalogueEntry e)
        {
            if (e == null) return;
            if (!_ticked.Remove(e.Id)) _ticked.Add(e.Id);
            Rebuild();
        }

        public void SetTicked(CatalogueEntry e, bool on)
        {
            if (e == null) return;
            if (on) _ticked.Add(e.Id); else _ticked.Remove(e.Id);
            Rebuild();
        }

        /// <summary>
        /// Flattens headings and items. Browsing shows every heading with its items unless folded. Searching keeps the
        /// items whose name or ID contains the query, or every item of a heading whose label does; prefix matches come
        /// first, the rest stay in name order.
        /// </summary>
        public void Rebuild()
        {
            Rows.Clear();
            MatchCount = 0;
            string q = Query.Trim().ToLowerInvariant();
            bool searching = q.Length > 0;
            var prefix = new List<CatalogueEntry>();
            var rest = new List<CatalogueEntry>();

            foreach (CatalogueGroup g in Catalogue.Groups)
            {
                List<CatalogueEntry> shown;
                if (!searching) shown = g.Items;
                else
                {
                    prefix.Clear(); rest.Clear();
                    bool headingHit = g.LabelLower.Contains(q);
                    foreach (CatalogueEntry e in g.Items)
                    {
                        if (e.NameLower.StartsWith(q, StringComparison.Ordinal) || e.IdLower.StartsWith(q, StringComparison.Ordinal)) prefix.Add(e);
                        else if (headingHit || e.NameLower.Contains(q) || e.IdLower.Contains(q)) rest.Add(e);
                    }
                    shown = new List<CatalogueEntry>(prefix.Count + rest.Count);
                    shown.AddRange(prefix);
                    shown.AddRange(rest);
                }
                if (shown.Count == 0) continue;

                int ticked = 0;
                foreach (CatalogueEntry e in shown) if (_ticked.Contains(e.Id)) ticked++;

                Rows.Add(new PickerRow { Kind = RowKind.Header, Group = g, Shown = shown.Count, Ticked = ticked });
                MatchCount += shown.Count;
                if (IsFolded(g)) continue;
                foreach (CatalogueEntry e in shown)
                    Rows.Add(new PickerRow { Kind = RowKind.Item, Group = g, Entry = e });
            }
        }

        /// <summary>
        /// The complete item list for the filter. Entries already on the filter keep their order: kept if still
        /// ticked, and always kept if the catalogue does not list them (an item of a mod that is not loaded, or one no
        /// heading claims this time), because the player had no way to untick them. Newly ticked items follow in list
        /// order.
        /// </summary>
        public List<string> BuildResult(IList<string> current, out int added, out int removed, out int keptHidden)
        {
            added = removed = keptHidden = 0;
            var result = new List<string>();
            var inResult = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < current.Count; i++)
            {
                string id = current[i];
                if (string.IsNullOrEmpty(id) || inResult.Contains(id)) continue;
                if (!Catalogue.ById.ContainsKey(id)) { keptHidden++; result.Add(id); inResult.Add(id); }
                else if (_ticked.Contains(id)) { result.Add(id); inResult.Add(id); }
                else removed++;
            }

            foreach (CatalogueGroup g in Catalogue.Groups)
                foreach (CatalogueEntry e in g.Items)
                    if (_ticked.Contains(e.Id) && inResult.Add(e.Id)) { result.Add(e.Id); added++; }

            return result;
        }
    }
}
