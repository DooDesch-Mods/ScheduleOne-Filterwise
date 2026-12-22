using System;
using System.Collections.Generic;
using System.Diagnostics;
using DooDesch.Compat;
using Il2CppScheduleOne.Core.Items.Framework;
using Il2CppScheduleOne.ItemFramework;
using Il2CppScheduleOne.Product;
using GameRegistry = Il2CppScheduleOne.Registry;

namespace Filterwise.Catalogue
{
    /// <summary>One item the picker can tick. Lives for one open of the picker; nothing here outlives the window.</summary>
    internal sealed class CatalogueEntry
    {
        public string Id;
        public string Name;
        public string NameLower;
        public string IdLower;
        public CatalogueGroup Group;
        public ItemDefinition Def;
        private Sprite _icon;
        private bool _iconRead;

        /// <summary>Read on first bind only: a sprite per registry item at build time would be one interop call per item
        /// for rows nobody scrolls to.</summary>
        public Sprite Icon
        {
            get
            {
                if (_iconRead) return _icon;
                _iconRead = true;
                try { _icon = Def != null ? Def.Icon : null; }
                catch (Exception e) { Core.Log.Warning("Icon of '" + Id + "' could not be read; the row shows none: " + e.Message); }
                return _icon;
            }
        }
    }

    /// <summary>A heading in the picker: a mod's heading, one of the game's item categories, or "Other".</summary>
    internal sealed class CatalogueGroup
    {
        public string Key;
        public string Label;
        public string LabelLower;
        public bool FoldedByDefault;
        public readonly List<CatalogueEntry> Items = new();
    }

    /// <summary>
    /// The picker's item list, built fresh each time the picker opens and never while it is open.
    ///
    /// Which items: every registry item the game marks <c>UsableInFilters</c> (vanilla's own test,
    /// ScheduleOne.UI.Items/FilterConfigPanel.cs:275), plus every item a mod claims through the API even when the flag
    /// is off - Breed to Seed keeps its 723 strains out of the vanilla grid that way and claims only what the save
    /// knows (BreedToSeed/Catalog/StrainRegistrar.cs:377-381).
    ///
    /// Which heading: a claim puts the item under the claiming mod's heading. An unclaimed item the game itself
    /// brought sits under its <c>EItemCategory</c>. An unclaimed item a mod added sits under "Other", last and folded.
    /// "Brought by the game" means: in the registry from the start, or a mix the player made. Every runtime addition
    /// lands in <c>Registry.ItemsAddedAtRuntime</c> (ScheduleOne/Registry.cs:138-155), and the game's own mixes are
    /// the ones <c>ProductManager.createdProducts</c> holds (ScheduleOne.Product/ProductManager.cs:80, :1809).
    /// </summary>
    internal sealed class FilterCatalogue
    {
        private const string CategoryPrefix = Headings.HostSource + ":category:";

        public readonly List<CatalogueGroup> Groups = new();
        public readonly Dictionary<string, CatalogueEntry> ById = new(StringComparer.OrdinalIgnoreCase);

        public int ItemCount => ById.Count;
        public int ClaimedCount;
        public int OtherCount;
        public int UnresolvedClaims;
        public double BuildMs;

#if DEBUG
        /// <summary>Item IDs the test kit wants treated as mod-added, so "Other" can be shown without a content mod.</summary>
        internal static readonly HashSet<string> DebugTreatAsModded = new(StringComparer.OrdinalIgnoreCase);
#endif

        public static FilterCatalogue Build()
        {
            var sw = Stopwatch.StartNew();
            var cat = new FilterCatalogue();

            GameRegistry registry = GameRegistry.Instance;
            if (registry == null) throw new InvalidOperationException("the item registry does not exist yet");

            Dictionary<string, string> claims = Headings.BuildClaims();
            HashSet<string> modded = ModAddedIds(registry);

            var all = registry.GetAllItems();
            if (all == null) throw new InvalidOperationException("the item registry returned no item list");

            var groups = new Dictionary<string, CatalogueGroup>(StringComparer.Ordinal);
            var claimedSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int skipped = 0;

            for (int i = 0; i < all.Count; i++)
            {
                ItemDefinition def = all[i];
                if (def == null) continue;

                string id;
                bool usable;
                try { id = def.ID; usable = def.UsableInFilters; }
                catch (Exception e)
                {
                    skipped++;
                    Core.Log.Warning("A registry item would not give its ID or filter flag and is left out of the picker: " + e.Message);
                    continue;
                }
                if (string.IsNullOrEmpty(id) || cat.ById.ContainsKey(id)) continue;

                claims.TryGetValue(id, out string claimKey);
                if (!usable && claimKey == null) continue;

                string name;
                EItemCategory category;
                try { name = def.Name; category = def.Category; }
                catch (Exception e)
                {
                    skipped++;
                    Core.Log.Warning("Item '" + id + "' would not give its name or category and is left out of the picker: " + e.Message);
                    continue;
                }
                if (string.IsNullOrWhiteSpace(name)) name = id;

                CatalogueGroup group = null;
                if (claimKey != null && Headings.TryGet(claimKey, out Heading heading))
                {
                    group = GroupFor(groups, heading.Key, heading.Shown, heading.FoldedByDefault);
                    claimedSeen.Add(id);
                    cat.ClaimedCount++;
                }
                else if (!modded.Contains(id) && Enum.IsDefined(typeof(EItemCategory), category))
                {
                    string key = CategoryPrefix + category;
                    group = groups.TryGetValue(key, out CatalogueGroup known) ? known : GroupFor(groups, key, CategoryLabel(category), false);
                }
                else
                {
                    Headings.TryGet(Headings.OtherKey, out Heading other);
                    group = GroupFor(groups, other.Key, other.Shown, other.FoldedByDefault);
                    cat.OtherCount++;
                }

                var entry = new CatalogueEntry
                {
                    Id = id,
                    Name = name,
                    NameLower = name.ToLowerInvariant(),
                    IdLower = id.ToLowerInvariant(),
                    Group = group,
                    Def = def,
                };
                group.Items.Add(entry);
                cat.ById[id] = entry;
            }

            foreach (string itemId in claims.Keys)
                if (!claimedSeen.Contains(itemId) && !cat.ById.ContainsKey(itemId)) cat.UnresolvedClaims++;
            if (cat.UnresolvedClaims > 0)
                Core.LogDebug("Catalogue: " + cat.UnresolvedClaims + " claimed item ID(s) are not in the registry and are not listed.");
            if (skipped > 0)
                Core.Log.Warning("Catalogue: " + skipped + " registry item(s) could not be read and are not listed.");

            // Mod headings by their sort order, then the game's categories alphabetically as vanilla sorts them
            // (FilterConfigPanel.cs:538), then "Other".
            foreach (Heading h in Headings.Ordered())
            {
                if (h.Key == Headings.OtherKey) continue;
                if (groups.TryGetValue(h.Key, out CatalogueGroup g)) cat.Groups.Add(g);
            }
            var categoryGroups = new List<CatalogueGroup>();
            foreach (CatalogueGroup g in groups.Values)
                if (g.Key.StartsWith(CategoryPrefix, StringComparison.Ordinal)) categoryGroups.Add(g);
            categoryGroups.Sort((a, b) => string.Compare(a.Label, b.Label, StringComparison.CurrentCultureIgnoreCase));
            cat.Groups.AddRange(categoryGroups);
            if (groups.TryGetValue(Headings.OtherKey, out CatalogueGroup otherGroup)) cat.Groups.Add(otherGroup);

            foreach (CatalogueGroup g in cat.Groups)
                g.Items.Sort((a, b) =>
                {
                    int c = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                    return c != 0 ? c : string.CompareOrdinal(a.Id, b.Id);
                });

            cat.BuildMs = sw.Elapsed.TotalMilliseconds;
            return cat;
        }

        private static System.Reflection.MethodInfo _localizedCategory;
        private static bool _localizedCategoryRead;

        /// <summary>The category as the game's own window names it: the enum name on 0.4.7, the translated name on 0.4.8.</summary>
        private static string CategoryLabel(EItemCategory category)
        {
            if (!_localizedCategoryRead)
            {
                _localizedCategoryRead = true;
                _localizedCategory = GameCompat.FindMethod(typeof(GameRegistry), new[] { "GetLocalizedCategoryName" }, 1);
                if (_localizedCategory == null && GameCompat.Is048)
                    Core.Log.Warning("The game's translated category names were not found; the picker shows the English ones.");
            }
            if (_localizedCategory != null)
                try
                {
                    object target = _localizedCategory.IsStatic ? null : GameRegistry.Instance;
                    if (_localizedCategory.Invoke(target, new object[] { category }) is string name && !string.IsNullOrWhiteSpace(name)) return name;
                }
                catch (Exception e)
                {
                    _localizedCategory = null;
                    Core.Log.Warning("The game's translated category names could not be read; the picker shows the English ones: " + (e.InnerException ?? e).Message);
                }
            return category.ToString();
        }

        private static CatalogueGroup GroupFor(Dictionary<string, CatalogueGroup> groups, string key, string label, bool folded)
        {
            if (groups.TryGetValue(key, out CatalogueGroup g)) return g;
            g = new CatalogueGroup { Key = key, Label = label, LabelLower = (label ?? "").ToLowerInvariant(), FoldedByDefault = folded };
            groups[key] = g;
            return g;
        }

        /// <summary>
        /// IDs a mod added at runtime. A failed read leaves the set short, which moves mod items into their category
        /// instead of "Other" - the list stays usable, so it is a warning and not a reason to fall back to vanilla.
        /// </summary>
        internal static HashSet<string> ModAddedIds(GameRegistry registry)
        {
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                // 0.4.8 renamed both private lists this method reads.
                var runtime = GameCompat.Get<Il2CppSystem.Collections.Generic.List<GameRegistry.ItemRegister>>(registry,
                    "_itemsAddedAtRuntime", "ItemsAddedAtRuntime");
                if (runtime != null)
                    for (int i = 0; i < runtime.Count; i++)
                    {
                        var reg = runtime[i];
                        if (reg != null && !string.IsNullOrEmpty(reg.ID)) ids.Add(reg.ID);
                    }
            }
            catch (Exception e) { Core.Log.Warning("Could not read which items were added at runtime; mod items sit under their category this time: " + e.Message); }

            try
            {
                ProductManager pm = ProductManager.Instance;
                var mixes = pm != null
                    ? GameCompat.Get<Il2CppSystem.Collections.Generic.List<ProductDefinition>>(pm, "_createdProducts", "createdProducts")
                    : null;
                if (mixes != null)
                    for (int i = 0; i < mixes.Count; i++)
                    {
                        ProductDefinition p = mixes[i];
                        if (p != null && !string.IsNullOrEmpty(p.ID)) ids.Remove(p.ID);
                    }
            }
            catch (Exception e) { Core.Log.Warning("Could not read the player's mixes; they may sit under \"Other\" this time: " + e.Message); }

#if DEBUG
            foreach (string id in DebugTreatAsModded) ids.Add(id);
#endif
            return ids;
        }
    }
}
