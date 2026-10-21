// Copyright (c) 2026 DooDesch. DooDesch API License (see LICENSE.md): you may copy this file unchanged.
using System;
using System.Collections.Generic;
using System.Reflection;

namespace Filterwise.Api
{
    /// <summary>
    /// Filterwise's modder API. Reference Filterwise.Api.dll, or drop this single file into your mod.
    ///
    /// Filterwise replaces the item picker behind the storage filter window's Add button and adds filters to the
    /// Products phone app. Both lists are grouped under headings. Register a heading for your mod and claim your
    /// items, and they sit together under your name instead of in "Other".
    ///
    /// Every call is a no-op while Filterwise is not installed and binds on its own once it is, so this can ship
    /// with no hard dependency. Order does not matter: calls made before Filterwise loads are queued and replayed
    /// when it binds.
    ///
    /// <code>
    ///   using Filterwise.Api;
    ///   Filters.Heading("mymod", "strains", "My Strains", sortOrder: 100)
    ///          .Item("mymod_haze_seed")
    ///          .Members(() => MyRegister.KnownSeedIds());   // asked each time a filter window opens
    /// </code>
    ///
    /// Identifiers: <c>source</c> is the reverse-DNS id of the registering mod (<c>"author.mymod"</c>), <c>id</c>
    /// names the heading within it. Neither may contain ':'. The source <c>filterwise</c> is reserved for the host.
    /// The first claim on an item wins; a later conflicting claim is ignored and logged by Filterwise.
    ///
    /// All calls must be made from the Unity main thread.
    /// </summary>
    public static class Filters
    {
        private static bool _bound;
        private static int _probeAttempts;
        private static int _abi;
        private static readonly List<Action> _pending = new List<Action>();

        private static Action<string, string, string, int> _registerHeading;
        private static Action<string, string, string> _claimItem;
        private static Action<string, string, Func<string[]>> _registerMembers;
        // Optional: an older host has neither, and the calls below stay no-ops against it.
        private static Action<string, string, Func<string, int>> _registerProductRank;
        private static Func<bool> _productFiltersOn;

        /// <summary>
        /// Where this shim reports a failure of its own, such as a queued call that threw on replay. Point it at
        /// your logger; by default it writes to the standard output, which MelonLoader shows in its console.
        /// Rejected registrations are reported by Filterwise itself, in its own log.
        /// </summary>
        public static Action<string> Log = message => Console.WriteLine("[Filterwise.Api] " + message);

        /// <summary>True once the Filterwise host is installed and bound. Rarely needed: every call is a safe no-op
        /// without it.</summary>
        public static bool Available { get { EnsureBound(); return _bound; } }

        /// <summary>The host's ABI version: 0 while Filterwise is absent, 1 for this contract.</summary>
        public static int AbiVersion { get { EnsureBound(); return _abi; } }

        /// <summary>
        /// Declare a heading, one group in Filterwise's lists. <paramref name="sortOrder"/> orders the headings
        /// (lower first). Registering the same heading again updates its label and order. Returns a builder for
        /// the items under it.
        /// </summary>
        public static HeadingRef Heading(string source, string id, string label, int sortOrder = 0)
        {
            var heading = new HeadingRef(source, id);
            if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(id)) return heading;
            string src = source, hid = id, lbl = label;
            Call(() => _registerHeading?.Invoke(src, hid, lbl, sortOrder));
            return heading;
        }

        /// <summary>Put one item under a heading. <paramref name="itemId"/> is the game's <c>ItemDefinition.ID</c>.
        /// Register the heading first.</summary>
        public static void Claim(string source, string headingId, string itemId)
        {
            if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(headingId) || string.IsNullOrEmpty(itemId)) return;
            string src = source, hid = headingId, item = itemId;
            Call(() => _claimItem?.Invoke(src, hid, item));
        }

        /// <summary>
        /// Name the items of a heading with a callback instead of a fixed list. Filterwise asks it every time it
        /// rebuilds its list, which happens when a filter window opens, so the answer can depend on the current
        /// save. Return item IDs; null or an empty array means none right now. One provider per heading; a second
        /// call replaces the first. Register the heading first.
        /// </summary>
        public static void Members(string source, string headingId, Func<string[]> provider)
        {
            if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(headingId) || provider == null) return;
            string src = source, hid = headingId;
            Func<string[]> p = provider;
            Call(() => _registerMembers?.Invoke(src, hid, p));
        }

        /// <summary>
        /// Give products a rank for the sort chip of the Products app. Adds the modes "<paramref name="label"/> up"
        /// and "<paramref name="label"/> down". <paramref name="rankOf"/> gets a product ID (<c>ProductDefinition.ID</c>)
        /// and returns a rank of 0 or more, or -1 for a product without one; unranked products sort last. One rank at
        /// a time; a second call replaces the first.
        /// </summary>
        public static void ProductRank(string source, string label, Func<string, int> rankOf)
        {
            if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(label) || rankOf == null) return;
            string src = source, lbl = label;
            Func<string, int> r = rankOf;
            Call(() => _registerProductRank?.Invoke(src, lbl, r));
        }

        /// <summary>
        /// True while Filterwise draws the filters of the Products app. A mod with its own Products filter bar hides
        /// it then, so the player sees one bar. False while Filterwise is absent or its Products filters are off.
        /// </summary>
        public static bool ProductFiltersOn
        {
            get
            {
                EnsureBound();
                if (_productFiltersOn == null) return false;
                try { return _productFiltersOn(); }
                catch (Exception e) { Report("ProductFiltersOn could not be read: " + e.Message); return false; }
            }
        }

        /// <summary>Handle to a declared heading, so source and id are stated once.</summary>
        public sealed class HeadingRef
        {
            /// <summary>The registering mod's reverse-DNS id.</summary>
            public string Source { get; }
            /// <summary>The heading's id within <see cref="Source"/>.</summary>
            public string Id { get; }
            /// <summary>The canonical <c>"source:id"</c> key.</summary>
            public string Key { get; }

            internal HeadingRef(string source, string id)
            {
                Source = source ?? "";
                Id = id ?? "";
                Key = Source + ":" + Id;
            }

            /// <summary>Put one item under this heading. See <see cref="Filters.Claim"/>.</summary>
            public HeadingRef Item(string itemId)
            {
                Filters.Claim(Source, Id, itemId);
                return this;
            }

            /// <summary>Name this heading's items with a callback. See <see cref="Filters.Members"/>.</summary>
            public HeadingRef Members(Func<string[]> provider)
            {
                Filters.Members(Source, Id, provider);
                return this;
            }
        }

        // ----- binding: runs until the host is found, then latches -----

        private static void Call(Action call)
        {
            EnsureBound();
            if (_bound) call();
            else _pending.Add(call);
        }

        private static void EnsureBound()
        {
            if (_bound) return;
            try
            {
                Type t = FindBridge((_probeAttempts++ % 30) == 0);
                if (t == null) return;   // host not loaded (yet): calls stay queued, the next call probes again

                object abi = t.GetField("AbiVersion", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
                if (!(abi is int v) || v < 1) { Report("Filterwise found, but its bridge has no usable ABI version (" + abi + ")."); return; }

                _registerHeading = Get<Action<string, string, string, int>>(t, "RegisterHeading");
                _claimItem = Get<Action<string, string, string>>(t, "ClaimItem");
                _registerMembers = Get<Action<string, string, Func<string[]>>>(t, "RegisterMembers");
                // The host fills the table in its init. Found but empty means it has not run yet: try again later.
                if (_registerHeading == null || _claimItem == null || _registerMembers == null) return;
                _registerProductRank = Get<Action<string, string, Func<string, int>>>(t, "RegisterProductRank");
                _productFiltersOn = Get<Func<bool>>(t, "ProductFiltersOn");

                _abi = v;
                _bound = true;

                Action[] queued = _pending.ToArray();
                _pending.Clear();
                for (int i = 0; i < queued.Length; i++)
                {
                    try { queued[i](); }
                    catch (Exception e) { Report("A queued call failed on replay: " + e.Message); }
                }
            }
            catch (Exception e) { Report("Binding to Filterwise failed, will retry on the next call: " + e.Message); }
        }

        private static T Get<T>(Type t, string field) where T : class
        {
            // Works because Func<> and Action<> are shared BCL types in both assemblies.
            return t.GetField(field, BindingFlags.Public | BindingFlags.Static)?.GetValue(null) as T;
        }

        private static Type FindBridge(bool scan)
        {
            Type t = Type.GetType("Filterwise.Bridge.FilterwiseBridge, Filterwise", false);
            if (t != null || !scan) return t;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    t = asm.GetType("Filterwise.Bridge.FilterwiseBridge", false);
                    if (t != null) return t;
                }
                catch (Exception e) { Report("Skipped assembly " + asm.GetName().Name + " while looking for Filterwise: " + e.Message); }
            }
            return null;
        }

        private static void Report(string message)
        {
            try { Log?.Invoke(message); }
            catch (Exception e) { Console.WriteLine("[Filterwise.Api] " + message + " (log hook threw: " + e.Message + ")"); }
        }
    }
}
