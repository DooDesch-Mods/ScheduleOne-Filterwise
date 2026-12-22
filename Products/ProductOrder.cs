using System;
using System.Collections.Generic;
using DooDesch.Localization;
using Il2CppScheduleOne.Product;
using TypeContainer = Il2CppScheduleOne.UI.Phone.ProductManagerApp.ProductTypeContainer;

namespace Filterwise.Products
{
    /// <summary>
    /// A rank another mod gives its products, registered through the API (<c>Filters.ProductRank</c>). It adds the
    /// two sort modes "&lt;label&gt; up" and "&lt;label&gt; down"; without one the sort knows default and A-Z only.
    /// Filterwise does not know what the number means.
    /// </summary>
    internal static class ProductRank
    {
        internal static string Source;
        internal static string Label;
        internal static Func<string, int> RankOf;
        private static bool _failed;

        internal static bool Available => RankOf != null && !_failed;

        internal static void Register(string source, string label, Func<string, int> rankOf)
        {
            if (rankOf == null || string.IsNullOrEmpty(label))
            {
                Core.Log.Warning("Product rank from '" + source + "' ignored: it needs a label and a callback.");
                return;
            }
            if (RankOf != null) Core.Log.Warning("Product rank '" + Label + "' from '" + Source + "' replaced by '" + label + "' from '" + source + "'.");
            Source = source;
            Label = label;
            RankOf = rankOf;
            _failed = false;
            Core.Log.Msg("Product rank registered by '" + source + "': sort by " + label + " up and down.");
        }

        /// <summary>The rank of one product, or -1 for none. A throwing callback is logged once and switched off.</summary>
        internal static int Of(string productId)
        {
            if (!Available || string.IsNullOrEmpty(productId)) return -1;
            try { return RankOf(productId); }
            catch (Exception e)
            {
                _failed = true;
                Core.Log.Error("The product rank of '" + Source + "' threw and is switched off; the sort falls back to default order: " + e);
                return -1;
            }
        }

        /// <summary>The chip and console wording of a sort mode.</summary>
        internal static string Caption(SortMode m)
        {
            switch (m)
            {
                case SortMode.Name: return L10n.T("A-Z");
                case SortMode.RankUp: return L10n.T("{0} up", Label ?? L10n.T("Rank"));
                case SortMode.RankDown: return L10n.T("{0} down", Label ?? L10n.T("Rank"));
                default: return L10n.T("default");
            }
        }
    }

    /// <summary>
    /// The order the tiles sit in inside each group of the Products app.
    ///
    /// Sorting is <c>SetSiblingIndex</c>, which overwrites the order it replaces, so the order the game built (which is
    /// discovery order) is written down per group and reconciled on every pass: tiles that are gone are dropped, new
    /// ones are appended in the order they arrived. Vanilla appends a new tile as the last child whatever the order on
    /// screen (ScheduleOne.UI.Phone.ProductManagerApp/ProductManagerApp.cs:83-89) and never reorders these children,
    /// so each pass after a new entry puts it in place again.
    ///
    /// Keyed by instance ID, not by Transform: an IL2CPP wrapper is a fresh managed object on every lookup.
    /// </summary>
    internal static class ProductOrder
    {
        /// <summary>Enteries instance ID -> tile instance IDs in the order the game made them.</summary>
        private static readonly Dictionary<int, List<int>> _made = new();

        /// <summary>True once a pass has moved a tile, until a default pass has put everything back.</summary>
        internal static bool Touched { get; private set; }

        internal static void Forget()
        {
            _made.Clear();
            Touched = false;
        }

        /// <summary>Puts every group's tiles in the order <paramref name="mode"/> asks for. Returns tiles moved.</summary>
        internal static int Apply(List<TypeContainer> groups, SortMode mode)
        {
            if ((mode == SortMode.RankUp || mode == SortMode.RankDown) && !ProductRank.Available) mode = SortMode.Default;
            if (mode == SortMode.Default && !Touched) return 0;

            int moved = 0;
            foreach (TypeContainer group in groups)
            {
                if (group == null) continue;
                RectTransform tiles = group.Enteries;
                if (tiles == null) continue;
                moved += One(tiles, mode);
            }
            Touched = mode != SortMode.Default;
            return moved;
        }

        private static int One(Transform tiles, SortMode mode)
        {
            var present = new List<Tile>();
            for (int i = 0; i < tiles.childCount; i++)
            {
                Transform child = tiles.GetChild(i);
                if (child == null) continue;
                ProductEntry entry = child.GetComponent<ProductEntry>();
                present.Add(new Tile(child, entry != null ? entry.Definition : null, mode));
            }
            if (present.Count == 0) return 0;

            List<Tile> order = Remembered(tiles, present);
            if (mode != SortMode.Default) order.Sort((a, b) => Compare(a, b, mode));

            // Only what actually moves: SetSiblingIndex dirties the layout even when it changes nothing.
            int moved = 0;
            for (int i = 0; i < order.Count; i++)
                if (order[i].At.GetSiblingIndex() != i) { order[i].At.SetSiblingIndex(i); moved++; }
            return moved;
        }

        private static List<Tile> Remembered(Transform tiles, List<Tile> present)
        {
            int key = tiles.GetInstanceID();
            if (!_made.TryGetValue(key, out List<int> known)) known = new List<int>();

            var byId = new Dictionary<int, Tile>();
            foreach (Tile t in present) byId[t.Id] = t;

            var order = new List<Tile>();
            var ids = new HashSet<int>();
            foreach (int id in known)
                if (byId.TryGetValue(id, out Tile t) && ids.Add(id)) order.Add(t);
            foreach (Tile t in present)
                if (ids.Add(t.Id)) order.Add(t);

            var written = new List<int>(order.Count);
            for (int i = 0; i < order.Count; i++)
            {
                order[i].Made = i;
                written.Add(order[i].Id);
            }
            _made[key] = written;
            return order;
        }

        /// <summary>Every branch ends at the order the game made, so equal tiles never swap between passes.</summary>
        private static int Compare(Tile a, Tile b, SortMode mode)
        {
            if (mode == SortMode.Name)
            {
                int byName = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                return byName != 0 ? byName : a.Made - b.Made;
            }
            // Products without a rank go last, in the order the game made them.
            bool ar = a.Rank >= 0, br = b.Rank >= 0;
            if (ar != br) return ar ? -1 : 1;
            if (!ar) return a.Made - b.Made;
            int byRank = mode == SortMode.RankDown ? b.Rank - a.Rank : a.Rank - b.Rank;
            if (byRank != 0) return byRank;
            int tie = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            return tie != 0 ? tie : a.Made - b.Made;
        }

        private sealed class Tile
        {
            internal readonly Transform At;
            internal readonly int Id;
            internal readonly string Name;
            internal readonly int Rank;
            internal int Made;

            internal Tile(Transform at, ProductDefinition def, SortMode mode)
            {
                At = at;
                Id = at.GetInstanceID();
                Name = (def != null ? def.Name : at.name) ?? "";
                Rank = def != null && (mode == SortMode.RankUp || mode == SortMode.RankDown) ? ProductRank.Of(def.ID) : -1;
            }
        }
    }
}
