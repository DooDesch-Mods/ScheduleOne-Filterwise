using System;

namespace Filterwise.Bridge
{
    /// <summary>
    /// The one stable contract between the Filterwise host and the modder shim (Filterwise.Api). The shim finds this
    /// type by its full name through reflection and binds these BCL delegates, so the two assemblies share no
    /// custom type and stay version-independent.
    ///
    /// Never rename this type, its namespace or these fields without bumping <see cref="AbiVersion"/>; only add
    /// fields. A newer shim against an older host finds the new field null and degrades to a no-op.
    /// Filled by <see cref="BridgeHost"/>.
    /// </summary>
    public static class FilterwiseBridge
    {
        public const int AbiVersion = 1;

        // source, id, label, sortOrder
        public static Action<string, string, string, int> RegisterHeading;

        // source, headingId, itemId
        public static Action<string, string, string> ClaimItem;

        // source, headingId, provider
        //
        // A callback rather than a list: the members of a heading can depend on the save (a mod that lists only
        // what the player has discovered), so the host asks every time it rebuilds its catalogue, which happens
        // when a filter window opens.
        public static Action<string, string, Func<string[]>> RegisterMembers;
    }
}
