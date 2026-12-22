using System;
using System.Collections.Generic;
using System.Text;
using Il2CppScheduleOne.Effects;
using Il2CppScheduleOne.Product;

namespace Filterwise.Products
{
    internal enum ListedMode { Any, Listed, Unlisted }

    /// <summary>The order of the tiles inside each group. Rank modes exist only while a mod has registered a rank.</summary>
    internal enum SortMode { Default, Name, RankUp, RankDown }

    /// <summary>
    /// The Products app's view filters. Static on purpose: they hold for the whole game session, across loading
    /// another save, and are empty after a restart. Nothing here is saved, and nothing is written to MelonPreferences.
    /// </summary>
    internal static class ProductFilterState
    {
        internal static string Search = "";
        /// <summary>Drug type of the group a product is drawn in (its first drug type); null shows every type.</summary>
        internal static EDrugType? Type;
        internal static ListedMode Listed = ListedMode.Any;
        internal static bool FavouritesOnly;
        /// <summary>Heading key of the mod whose products are shown (<see cref="ProductGroups"/>); null shows every mod.</summary>
        internal static string GroupKey;
        /// <summary>
        /// Effect IDs a product must ALL carry. AND rather than OR, the rule the effect list on the clipboard and the
        /// other Products filters use, so two ticks narrow the list instead of widening it.
        /// </summary>
        internal static readonly HashSet<string> EffectIds = new(StringComparer.OrdinalIgnoreCase);
        internal static SortMode Sort = SortMode.Default;

        private static string _tokenSource;
        private static string[] _tokens = Array.Empty<string>();

        /// <summary>The search split at whitespace, lower case. Every token has to match somewhere in a product.</summary>
        internal static string[] Tokens()
        {
            string s = Search ?? "";
            if (s == _tokenSource) return _tokens;
            _tokenSource = s;
            _tokens = s.ToLowerInvariant().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            return _tokens;
        }

        /// <summary>True when something hides tiles. The sort only reorders and does not count.</summary>
        internal static bool IsActive => Tokens().Length > 0 || Type.HasValue || Listed != ListedMode.Any || FavouritesOnly || GroupKey != null || EffectIds.Count > 0;

        /// <summary>Clears every filter. The sort is an order, not a filter, and stays.</summary>
        internal static void Clear()
        {
            Search = "";
            Type = null;
            Listed = ListedMode.Any;
            FavouritesOnly = false;
            GroupKey = null;
            EffectIds.Clear();
        }

        internal static string Describe()
        {
            var sb = new StringBuilder();
            sb.Append("search '").Append(Search ?? "").Append("', type ").Append(Type.HasValue ? Type.Value.ToString() : "all")
              .Append(", listed ").Append(Listed.ToString().ToLowerInvariant())
              .Append(", favourites ").Append(FavouritesOnly ? "only" : "all")
              .Append(", mod ").Append(GroupKey ?? "all")
              .Append(", effects ");
            if (EffectIds.Count == 0) sb.Append("all");
            else
            {
                var ids = new List<string>(EffectIds);
                ids.Sort(StringComparer.OrdinalIgnoreCase);
                sb.Append(string.Join("+", ids));
            }
            sb.Append(", sort ").Append(SortWord(Sort));
            return sb.ToString();
        }

        /// <summary>The console word of a sort mode: default, az, up, down.</summary>
        internal static string SortWord(SortMode m) => m == SortMode.Name ? "az" : m == SortMode.RankUp ? "up" : m == SortMode.RankDown ? "down" : "default";

        /// <summary>Whether a product passes every filter. <paramref name="listed"/> and <paramref name="favourites"/> hold
        /// definition pointers; <paramref name="groups"/> is needed only while <see cref="GroupKey"/> is set.</summary>
        internal static bool Matches(ProductFacts f, string[] tokens, HashSet<IntPtr> listed, HashSet<IntPtr> favourites, ProductGroups groups)
        {
            if (GroupKey != null && (groups == null || groups.KeyOf(f.Id) != GroupKey)) return false;
            if (Type.HasValue && (!f.HasType || f.Type != Type.Value)) return false;
            if (Listed == ListedMode.Listed && !listed.Contains(f.Def)) return false;
            if (Listed == ListedMode.Unlisted && listed.Contains(f.Def)) return false;
            if (FavouritesOnly && !favourites.Contains(f.Def)) return false;
            if (EffectIds.Count > 0)
            {
                foreach (string wanted in EffectIds)
                {
                    bool has = false;
                    for (int i = 0; i < f.EffectIds.Length; i++)
                        if (string.Equals(f.EffectIds[i], wanted, StringComparison.OrdinalIgnoreCase)) { has = true; break; }
                    if (!has) return false;
                }
            }
            for (int i = 0; i < tokens.Length; i++)
                if (f.Haystack.IndexOf(tokens[i], StringComparison.Ordinal) < 0) return false;
            return true;
        }
    }

    /// <summary>
    /// What the filters read from one product, read once from the game objects and kept as plain strings. A product's
    /// name, ID, drug types and effects do not change after it is created (ScheduleOne.Product/ProductDefinition.cs:74-88).
    /// Keyed by the definition's native pointer and dropped when a new Products app starts (another save).
    /// </summary>
    internal sealed class ProductFacts
    {
        public IntPtr Def;
        public string Id;
        public string Name;
        public bool HasType;
        public EDrugType Type;
        public string[] EffectIds;
        /// <summary>Name, ID, drug type, its street word and effect names, lower case, one per line.</summary>
        public string Haystack;

        private static readonly Dictionary<IntPtr, ProductFacts> _cache = new();

        /// <summary>Every effect seen on a product so far: ID to display name.</summary>
        internal static readonly Dictionary<string, string> EffectNames = new(StringComparer.OrdinalIgnoreCase);

        internal static int Count => _cache.Count;

        internal static void Clear()
        {
            _cache.Clear();
            EffectNames.Clear();
        }

        /// <summary>
        /// The street words vanilla's own product search accepts beside the type names
        /// (ScheduleOne.UI.Phone/CounterOfferProductSelector.cs:128-143). "meth" and "shroom" are already
        /// inside the type names.
        /// </summary>
        private static string Slang(EDrugType t) => t == EDrugType.Marijuana ? "weed" : t == EDrugType.Cocaine ? "coke" : null;

        internal static ProductFacts For(ProductDefinition def)
        {
            if (def == null) return null;
            IntPtr ptr = def.Pointer;
            if (_cache.TryGetValue(ptr, out ProductFacts known)) return known;

            var f = new ProductFacts { Def = ptr, Id = def.ID ?? "", Name = def.Name ?? "" };

            var types = def.DrugTypes;
            if (types != null && types.Count > 0 && types[0] != null)
            {
                f.HasType = true;
                f.Type = types[0].DrugType;
            }

            var ids = new List<string>();
            var names = new List<string>();
            var props = def.Properties;
            if (props != null)
            {
                for (int i = 0; i < props.Count; i++)
                {
                    Effect e = props[i];
                    if (e == null) continue;
                    string id = e.ID;
                    string name = e.Name;
                    // Both are inspector fields and either can be empty; the one that is set names the effect.
                    if (string.IsNullOrEmpty(id)) id = name;
                    if (string.IsNullOrEmpty(id)) continue;
                    string label = string.IsNullOrEmpty(name) ? id : name;
                    ids.Add(id);
                    names.Add(label);
                    if (!EffectNames.ContainsKey(id)) EffectNames[id] = label;
                }
            }
            f.EffectIds = ids.ToArray();

            var sb = new StringBuilder();
            sb.Append(f.Name).Append('\n').Append(f.Id).Append('\n');
            if (f.HasType)
            {
                sb.Append(f.Type.ToString()).Append('\n');
                string slang = Slang(f.Type);
                if (slang != null) sb.Append(slang).Append('\n');
            }
            foreach (string n in names) sb.Append(n).Append('\n');
            f.Haystack = sb.ToString().ToLowerInvariant();

            _cache[ptr] = f;
            return f;
        }
    }
}
