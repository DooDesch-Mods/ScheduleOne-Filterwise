using Filterwise.Bridge;
using Filterwise.Catalogue;
using MelonLoader;
#if SNITCH
using Snitch.Api;
#endif

[assembly: MelonInfo(typeof(Filterwise.Core), "Filterwise", DooDesch.ModVersion.Current, "DooDesch, fadestyle", "https://github.com/DooDesch-Mods/ScheduleOne-Filterwise")]
[assembly: MelonGame("TVGS", "Schedule I")]

namespace Filterwise
{
    /// <summary>
    /// MelonLoader entry point.
    ///
    /// Filterwise owns filtering: the item picker behind the storage filter window's Add button and the view filters
    /// in the Products phone app. Other mods register their own headings through Filterwise.Api; Filterwise has no
    /// reference to any of them.
    /// </summary>
    public sealed class Core : MelonMod
    {
        public static Core Instance { get; private set; }
        public static MelonLogger.Instance Log { get; private set; }

        /// <summary>Trace log, compiled out of Release builds.</summary>
        [System.Diagnostics.Conditional("DEBUG")]
        public static void LogDebug(string msg) { Log?.Msg(msg); }

        public override void OnInitializeMelon()
        {
            Instance = this;
            Log = LoggerInstance;

            // First thing: a mod that loads later binds at once, and one that already ran has its calls queued in
            // the shim and replays them when it binds.
            BridgeHost.Install();

            Log.Msg("Filterwise " + DooDesch.ModVersion.Current + " ready. " + Headings.Count + " heading(s) registered so far.");
        }

        public override void OnUpdate()
        {
#if DEBUG
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
#if SNITCH
            using (Profiler.Sample("Filterwise.Picker"))
#endif
            Filterwise.Picker.PickerController.Tick();
#if DEBUG
            Filterwise.Debugging.SweepTest.OwnMs = (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
#endif
#if SNITCH
            using (Profiler.Sample("Filterwise.Products"))
#endif
            Filterwise.Products.ProductsController.Tick();
#if DEBUG
            Filterwise.Debugging.TestKit.Tick();
            Filterwise.Debugging.SweepTest.Tick();
            Filterwise.Debugging.TestKit.FlushToConsole();
#endif
        }
    }
}
