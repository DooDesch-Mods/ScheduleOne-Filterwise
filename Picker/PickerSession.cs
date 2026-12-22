using System;
using System.Collections.Generic;
using Filterwise.Catalogue;

namespace Filterwise.Picker
{
    internal enum RowKind { Header, Tiles }

    /// <summary>One line of the list: a heading, or up to <see cref="PickerSession.Columns"/> items beside each other.</summary>
    internal struct PickerRow
    {
        public RowKind Kind;
        public CatalogueGroup Group;
        /// <summary>The group's items that match the search. A tile row shows <see cref="Count"/> of them from <see cref="First"/>.</summary>
        public List<CatalogueEntry> Shown;
        public int First;
        public int Count;
        /// <summary>Header only: how many of <see cref="Shown"/> are ticked.</summary>
        public int Ticked;
        /// <summary>Distance of the row's top from the top of the list.</summary>
        public float Top;
    }

    /// <summary>
    /// What one open of the picker shows and has ticked. No Unity objects: the window binds its pooled rows to
    /// <see cref="Rows"/>, and every change is written with <see cref="BuildResult"/>.
    /// </summary>
    internal sealed class PickerSession
    {
        public const int Columns = 8;
        public const float HeaderH = 26f;
        public const float TileRowH = 40f;
        // Shorter queries would match a heading by accident and bring in all of its items.
        private const int HeadingQueryMin = 3;

        public readonly FilterCatalogue Catalogue;
        public readonly List<PickerRow> Rows = new();
        public float Height { get; private set; }
        public string Query { get; private set; } = "";
        public int MatchCount { get; private set; }
        /// <summary>The item Enter ticks: the first match of the search, null while browsing or without a match.</summary>
        public CatalogueEntry FirstMatch { get; private set; }

        private readonly HashSet<string> _ticked = new(StringComparer.OrdinalIgnoreCase);
        // Folding while browsing, and a separate set while a search runs: a search opens every heading with a match,
        // and clearing the search brings back the folding the player had.
        private readonly HashSet<string> _folded = new(StringComparer.Ordinal);
        private readonly HashSet<string> _searchFolded = new(StringComparer.Ordinal);

        public PickerSession(FilterCatalogue catalogue, IList<string> currentIds)
        {
            Catalogue = catalogue;
            foreach (string id in currentIds)
                if (!string.IsNullOrEmpty(id)) _ticked.Add(id);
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

        /// <summary>Ticks every shown item of a heading, or unticks them when all are ticked already. During a search
        /// that is the matches only. Returns true when they are ticked now.</summary>
        public bool ToggleAll(PickerRow header)
        {
            bool on = header.Ticked < header.Shown.Count;
            foreach (CatalogueEntry e in header.Shown)
                if (on) _ticked.Add(e.Id); else _ticked.Remove(e.Id);
            Rebuild();
            return on;
        }

        /// <summary>Takes over the filter's list when something else changed it: the window's own remove buttons, a
        /// paste, another player. True when the ticks differ from before.</summary>
        public bool Adopt(IList<string> ids)
        {
            var now = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string id in ids) if (!string.IsNullOrEmpty(id)) now.Add(id);
            if (now.SetEquals(_ticked)) return false;
            _ticked.Clear();
            foreach (string id in now) _ticked.Add(id);
            Rebuild();
            return true;
        }

        /// <summary>
        /// Lays headings and tiles out as rows. Browsing shows every heading, with its items unless folded. Searching
        /// keeps the items whose name or ID contains the query, or every item of a heading whose label starts with it; prefix
        /// matches come first, the rest stay in name order.
        /// </summary>
        private void Rebuild()
        {
            Rows.Clear();
            MatchCount = 0;
            FirstMatch = null;
            float y = 0f;
            string q = Query.Trim().ToLowerInvariant();
            bool searching = q.Length > 0;
            CatalogueEntry firstPrefix = null, firstAny = null;

            foreach (CatalogueGroup g in Catalogue.Groups)
            {
                List<CatalogueEntry> shown = g.Items;
                if (searching)
                {
                    var prefix = new List<CatalogueEntry>();
                    var rest = new List<CatalogueEntry>();
                    bool headingHit = q.Length >= HeadingQueryMin && g.LabelLower.StartsWith(q, StringComparison.Ordinal);
                    foreach (CatalogueEntry e in g.Items)
                    {
                        if (e.NameLower.StartsWith(q, StringComparison.Ordinal) || e.IdLower.StartsWith(q, StringComparison.Ordinal)) prefix.Add(e);
                        else if (headingHit || e.NameLower.Contains(q) || e.IdLower.Contains(q)) rest.Add(e);
                    }
                    if (firstPrefix == null && prefix.Count > 0) firstPrefix = prefix[0];
                    if (firstAny == null && rest.Count > 0) firstAny = rest[0];
                    prefix.AddRange(rest);
                    shown = prefix;
                }
                if (shown.Count == 0) continue;

                int ticked = 0;
                foreach (CatalogueEntry e in shown) if (_ticked.Contains(e.Id)) ticked++;

                Rows.Add(new PickerRow { Kind = RowKind.Header, Group = g, Shown = shown, Ticked = ticked, Top = y });
                y += HeaderH;
                MatchCount += shown.Count;
                if (IsFolded(g)) continue;
                for (int i = 0; i < shown.Count; i += Columns)
                {
                    Rows.Add(new PickerRow { Kind = RowKind.Tiles, Group = g, Shown = shown, First = i, Count = Math.Min(Columns, shown.Count - i), Top = y });
                    y += TileRowH;
                }
            }

            FirstMatch = firstPrefix ?? firstAny;
            Height = y;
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
