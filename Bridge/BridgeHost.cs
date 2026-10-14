using System;
using Filterwise.Catalogue;

namespace Filterwise.Bridge
{
    /// <summary>
    /// Fills <see cref="FilterwiseBridge"/> once and translates the flat BCL-only contract into calls on
    /// <see cref="Headings"/>. Every entry point catches its own exceptions: a malformed registration from one mod
    /// must not take down that mod or Filterwise.
    /// </summary>
    internal static class BridgeHost
    {
        private static bool _installed;

        public static void Install()
        {
            if (_installed) return;
            _installed = true;

            FilterwiseBridge.RegisterHeading = (source, id, label, sortOrder) =>
            {
                try { Headings.RegisterHeading(source, id, label, sortOrder); }
                catch (Exception e) { Core.Log.Error("RegisterHeading(" + source + ":" + id + ") failed: " + e); }
            };

            FilterwiseBridge.ClaimItem = (source, headingId, itemId) =>
            {
                try { Headings.ClaimItem(source, headingId, itemId); }
                catch (Exception e) { Core.Log.Error("ClaimItem(" + source + ":" + headingId + ", " + itemId + ") failed: " + e); }
            };

            FilterwiseBridge.RegisterMembers = (source, headingId, provider) =>
            {
                try { Headings.RegisterMembers(source, headingId, provider); }
                catch (Exception e) { Core.Log.Error("RegisterMembers(" + source + ":" + headingId + ") failed: " + e); }
            };

            FilterwiseBridge.RegisterProductRank = (source, label, rankOf) =>
            {
                try { Products.ProductRank.Register(source, label, rankOf); }
                catch (Exception e) { Core.Log.Error("RegisterProductRank(" + source + ", " + label + ") failed: " + e); }
            };

            FilterwiseBridge.ProductFiltersOn = () => Products.ProductsController.Enabled;

            Core.Log.Msg("API bridge installed (ABI " + FilterwiseBridge.AbiVersion + ").");
        }
    }
}
