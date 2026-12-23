using System;
using System.Reflection;
using Il2CppScheduleOne.UI.Tooltips;

namespace Filterwise.Picker
{
    /// <summary>
    /// The hover name of a tile. 0.4.7 shows the field <c>text</c>. 0.4.8 keeps that field but shows the property
    /// <c>Text</c> (ScheduleOne.UI.Tooltips/Tooltip.cs), so writing <c>text</c> there raises no error and shows nothing.
    /// The accessors are bound once, because names are written for every tile while the list scrolls.
    /// </summary>
    internal static class TileTip
    {
        private static bool _read;
        private static Action<Tooltip, string> _set;
        private static Func<Tooltip, string> _get;

        internal static void Set(Tooltip tip, string name)
        {
            Bind();
            if (_set != null) _set(tip, name);
            else tip.text = name;
        }

        /// <summary>The name as the game reads it when the mouse is over the tile.</summary>
        internal static string Get(Tooltip tip)
        {
            Bind();
            return _get != null ? _get(tip) : tip.text;
        }

        private static void Bind()
        {
            if (_read) return;
            _read = true;
            try
            {
                PropertyInfo shown = typeof(Tooltip).GetProperty("Text", BindingFlags.Instance | BindingFlags.Public);
                if (shown == null) { Core.LogDebug("Hover names use the 0.4.7 tooltip field."); return; }
                var get = (Func<Tooltip, string>)shown.GetMethod.CreateDelegate(typeof(Func<Tooltip, string>));
                _set = (Action<Tooltip, string>)shown.SetMethod.CreateDelegate(typeof(Action<Tooltip, string>));
                _get = get;
            }
            catch (Exception e)
            {
                _set = null;
                _get = null;
                Core.Log.Warning("The game's tooltip text could not be reached; item names may be missing on hover: " + e.Message);
            }
        }
    }
}
