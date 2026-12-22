#if SNITCH
using Filterwise.Picker;
using Snitch.Api;

namespace Filterwise.Profiling
{
    /// <summary>
    /// The mod's panel in the Snitch profiler. The host finds SnitchProbe.Register() by name. Debug builds only: a
    /// Release DLL contains no Snitch types.
    /// </summary>
    internal static class SnitchProbe
    {
        public static void Register()
        {
            Panel p = Profiler.RegisterPanel("Filterwise", "Filterwise (item filters)");
            p.Text(() => "picker " + (PickerController.IsOpen ? "open" : "closed") + ", last open " + PickerController.LastOpenMs.ToString("0.0") + " ms");
            p.Counter("Rows", () => PickerController.Session != null ? PickerController.Session.Rows.Count : 0, "");
            p.Counter("Pooled rows", () => PickerController.Window != null ? PickerController.Window.PoolSize : 0, "");
            p.Counter("Hover ticks", () => PickerSounds.Ticks, "");
            p.Toggle("Picker", () => PickerController.Enabled, v => PickerController.Enabled = v);
            p.Log();
        }
    }
}
#endif
