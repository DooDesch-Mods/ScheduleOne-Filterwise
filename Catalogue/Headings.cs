using System;
using System.Collections.Generic;
using DooDesch.Localization;

namespace Filterwise.Catalogue
{
    /// <summary>One heading in a filter list: a named group a mod registered, or the host's own "Other".</summary>
    internal sealed class Heading
    {
        /// <summary>Canonical <c>"source:id"</c>.</summary>
        public string Key;
        public string Source;
        public string Id;
        public string Label;
        /// <summary>What the player reads. A mod translates its own label; "Other" is this mod's.</summary>
        public string Shown => Key == Headings.OtherKey ? L10n.T("Other") : Label;
        public int SortOrder;
        /// <summary>True for "Other": the list shows it folded shut until the player opens it.</summary>
        public bool FoldedByDefault;
    }

    /// <summary>
    /// The headings other mods register through the API, and which items each one claims.
    ///
    /// Two ways to claim: a fixed item ID (<see cref="ClaimItem"/>), or a provider asked every time
    /// <see cref="BuildClaims"/> runs (<see cref="RegisterMembers"/>), so a mod can list only what the current save
    /// knows. <see cref="BuildClaims"/> runs when a filter window builds its catalogue, never per frame.
    ///
    /// Items that no heading claims belong to the window's own grouping; a modded item with no place there goes
    /// under <see cref="OtherKey"/>, which always sorts last and starts folded shut.
    ///
    /// Main thread only, like the rest of the API.
    /// </summary>
    internal static class Headings
    {
        /// <summary>Reserved for the host. A mod registering under this source is rejected.</summary>
        public const string HostSource = "filterwise";
        public const string OtherKey = HostSource + ":other";

        private static readonly Dictionary<string, Heading> _byKey = new(StringComparer.Ordinal);
        // itemId -> heading key, fixed claims in registration order
        private static readonly Dictionary<string, string> _fixedClaims = new(StringComparer.Ordinal);
        // heading key -> provider of its current members
        private static readonly Dictionary<string, Func<string[]>> _providers = new(StringComparer.Ordinal);
        // "itemId|winner|loser" already reported, so a rebuild per window open does not repeat the warning
        private static readonly HashSet<string> _reportedConflicts = new(StringComparer.Ordinal);

        private static readonly Heading Other = new()
        {
            Key = OtherKey,
            Source = HostSource,
            Id = "other",
            Label = "Other",
            SortOrder = int.MaxValue,
            FoldedByDefault = true,
        };

        public static int Count => _byKey.Count;
        public static int FixedClaimCount => _fixedClaims.Count;
        public static int ProviderCount => _providers.Count;

        public static void RegisterHeading(string source, string id, string label, int sortOrder)
        {
            if (!ValidKeyPart(source, "source", "RegisterHeading")) return;
            if (!ValidKeyPart(id, "id", "RegisterHeading")) return;
            if (string.Equals(source, HostSource, StringComparison.OrdinalIgnoreCase))
            {
                Core.Log.Warning("RegisterHeading rejected: the source '" + HostSource + "' is reserved for Filterwise itself.");
                return;
            }

            string key = source + ":" + id;
            if (string.IsNullOrWhiteSpace(label))
            {
                Core.Log.Warning("RegisterHeading(" + key + "): no label given, the heading shows its id instead.");
                label = id;
            }

            if (_byKey.TryGetValue(key, out Heading existing))
            {
                existing.Label = label;
                existing.SortOrder = sortOrder;
                Core.Log.Msg("Heading '" + key + "' registered again: label '" + label + "', sort order " + sortOrder + ".");
                return;
            }

            _byKey[key] = new Heading { Key = key, Source = source, Id = id, Label = label, SortOrder = sortOrder };
            Core.Log.Msg("Heading '" + key + "' registered: label '" + label + "', sort order " + sortOrder + ".");
        }

        public static void ClaimItem(string source, string headingId, string itemId)
        {
            if (!ValidKeyPart(source, "source", "ClaimItem")) return;
            if (!ValidKeyPart(headingId, "headingId", "ClaimItem")) return;
            if (string.IsNullOrWhiteSpace(itemId))
            {
                Core.Log.Warning("ClaimItem(" + source + ":" + headingId + ") rejected: empty item id.");
                return;
            }

            string key = source + ":" + headingId;
            if (!_byKey.ContainsKey(key))
            {
                Core.Log.Warning("ClaimItem(" + key + ", " + itemId + ") rejected: register the heading first.");
                return;
            }

            if (_fixedClaims.TryGetValue(itemId, out string owner))
            {
                if (owner != key)
                    Core.Log.Warning("ClaimItem(" + key + ", " + itemId + ") ignored: '" + owner + "' claimed it first.");
                return;
            }

            _fixedClaims[itemId] = key;
            Core.LogDebug("Item '" + itemId + "' claimed by '" + key + "'.");
        }

        public static void RegisterMembers(string source, string headingId, Func<string[]> provider)
        {
            if (!ValidKeyPart(source, "source", "RegisterMembers")) return;
            if (!ValidKeyPart(headingId, "headingId", "RegisterMembers")) return;

            string key = source + ":" + headingId;
            if (provider == null)
            {
                Core.Log.Warning("RegisterMembers(" + key + ") rejected: no provider.");
                return;
            }
            if (!_byKey.ContainsKey(key))
            {
                Core.Log.Warning("RegisterMembers(" + key + ") rejected: register the heading first.");
                return;
            }

            bool replaced = _providers.ContainsKey(key);
            _providers[key] = provider;
            Core.Log.Msg("Heading '" + key + "' " + (replaced ? "replaced its" : "registered a") + " member provider.");
        }

        public static bool TryGet(string key, out Heading heading)
        {
            if (key == OtherKey) { heading = Other; return true; }
            return _byKey.TryGetValue(key, out heading);
        }

        /// <summary>Every registered heading by sort order, then key, with "Other" last.</summary>
        public static List<Heading> Ordered()
        {
            var list = new List<Heading>(_byKey.Values);
            list.Sort((a, b) => a.SortOrder != b.SortOrder ? a.SortOrder.CompareTo(b.SortOrder) : string.CompareOrdinal(a.Key, b.Key));
            list.Add(Other);
            return list;
        }

        /// <summary>
        /// Which heading each claimed item belongs to right now: fixed claims first, then every provider in heading
        /// order. The first claim on an item wins and a conflicting one is reported once. A provider that throws
        /// is logged and skipped; the other headings still build.
        /// </summary>
        public static Dictionary<string, string> BuildClaims()
        {
            var claims = new Dictionary<string, string>(_fixedClaims, StringComparer.Ordinal);

            foreach (Heading h in Ordered())
            {
                if (!_providers.TryGetValue(h.Key, out Func<string[]> provider)) continue;

                string[] members;
                try { members = provider(); }
                catch (Exception e)
                {
                    Core.Log.Error("Member provider of heading '" + h.Key + "' threw; the heading lists only its fixed items this time: " + e);
                    continue;
                }
                if (members == null) continue;

                foreach (string itemId in members)
                {
                    if (string.IsNullOrWhiteSpace(itemId)) continue;
                    if (claims.TryGetValue(itemId, out string owner))
                    {
                        if (owner != h.Key && _reportedConflicts.Add(itemId + "|" + owner + "|" + h.Key))
                            Core.Log.Warning("Item '" + itemId + "' is claimed by '" + owner + "' and '" + h.Key + "'; it stays under '" + owner + "'.");
                        continue;
                    }
                    claims[itemId] = h.Key;
                }
            }

            return claims;
        }

        private static bool ValidKeyPart(string value, string name, string call)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                Core.Log.Warning(call + " rejected: empty " + name + ".");
                return false;
            }
            if (value.IndexOf(':') >= 0)
            {
                Core.Log.Warning(call + " rejected: " + name + " '" + value + "' contains ':', which separates source and id.");
                return false;
            }
            return true;
        }

#if DEBUG
        /// <summary>Drops every registration made by <paramref name="source"/>. Test kit only.</summary>
        internal static int DebugForget(string source)
        {
            string prefix = source + ":";
            int removed = 0;
            foreach (string key in new List<string>(_byKey.Keys))
            {
                if (!key.StartsWith(prefix, StringComparison.Ordinal)) continue;
                _byKey.Remove(key);
                _providers.Remove(key);
                removed++;
            }
            foreach (var pair in new List<KeyValuePair<string, string>>(_fixedClaims))
                if (pair.Value.StartsWith(prefix, StringComparison.Ordinal)) _fixedClaims.Remove(pair.Key);
            return removed;
        }
#endif
    }
}
