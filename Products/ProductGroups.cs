using System;
using System.Collections.Generic;
using DooDesch.Localization;
using Filterwise.Catalogue;
using GameRegistry = Il2CppScheduleOne.Registry;

namespace Filterwise.Products
{
    /// <summary>
    /// Which mod a product comes from, for the Mod chip of the Products app: the heading that claims it, "Other" for a
    /// product a mod added without claiming it, or the game itself. The same claims the item picker groups by, read
    /// again for each snapshot because a heading's members can depend on the save.
    /// </summary>
    internal sealed class ProductGroups
    {
        internal const string VanillaKey = Headings.HostSource + ":vanilla";

        private readonly Dictionary<string, string> _claims;
        private readonly HashSet<string> _modded;

        private ProductGroups(Dictionary<string, string> claims, HashSet<string> modded)
        {
            _claims = claims;
            _modded = modded;
        }

        internal static ProductGroups Read()
        {
            GameRegistry registry = GameRegistry.Instance;
            HashSet<string> modded;
            if (registry != null) modded = FilterCatalogue.ModAddedIds(registry);
            else
            {
                modded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                Core.Log.Warning("Products mod filter: the item registry does not exist, so products no heading claims count as the game's.");
            }
            return new ProductGroups(Headings.BuildClaims(), modded);
        }

        internal string KeyOf(string productId)
        {
            if (_claims.TryGetValue(productId, out string key)) return key;
            return _modded.Contains(productId) ? Headings.OtherKey : VanillaKey;
        }

        internal static string Label(string key)
        {
            if (key == VanillaKey) return L10n.T("Vanilla");
            return Headings.TryGet(key, out Heading h) ? h.Shown : key;
        }

        /// <summary>
        /// The keys the chip cycles through: the game first, then the headings in their order, "Other" last, each only
        /// with a product in the app. Empty when every product is the game's, because there is nothing to tell apart.
        /// The active key is always included, or a filter carried into another save could not be switched off.
        /// </summary>
        internal List<string> Options(IEnumerable<string> productIds, string active)
        {
            var present = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in productIds) present.Add(KeyOf(id));
            if (active != null) present.Add(active);

            var keys = new List<string>();
            foreach (Heading h in Headings.Ordered())
                if (present.Contains(h.Key)) keys.Add(h.Key);
            if (keys.Count == 0 && active == null) return keys;
            if (present.Contains(VanillaKey)) keys.Insert(0, VanillaKey);
            return keys;
        }
    }
}
