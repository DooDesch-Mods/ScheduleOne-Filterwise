#if DEBUG
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Filterwise.Catalogue;
using HarmonyLib;

namespace Filterwise.Debugging
{
    /// <summary>
    /// Dev-console commands for Filterwise. Console only, no hotkeys: a console command can be driven and checked by
    /// tooling, a key press cannot. Compiled into Debug builds only.
    ///
    ///   fwhelp       list the commands
    ///   fwheadings   every registered heading with its claims, asking each member provider once
    ///   fwselftest   bind the API bridge by reflection the way Filterwise.Api does, register a test heading,
    ///                check what comes back, and remove it again
    ///
    /// The console needs <c>Settings.ConsoleEnabled</c> and the host role (ScheduleOne.UI/ConsoleUI.cs:25-33); the
    /// flag is a live toggle in the settings window.
    /// </summary>
    internal static class TestKit
    {
        private const string SelfTestSource = "doodesch.fwselftest";

        internal static bool TryHandle(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return false;
            return Dispatch(raw.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries));
        }

        internal static bool TryHandle(Il2CppSystem.Collections.Generic.List<string> args)
        {
            if (args == null || args.Count == 0) return false;
            string[] parts = new string[args.Count];
            for (int i = 0; i < args.Count; i++) parts[i] = args[i];
            return Dispatch(parts);
        }

        private static int _lastFrame = -1;
        private static string _lastSig = "";

        /// <summary>True if the command was ours and is swallowed; false lets the game handle it.</summary>
        private static bool Dispatch(string[] parts)
        {
            if (parts.Length == 0) return false;
            string cmd = parts[0].ToLowerInvariant();
            if (cmd != "fwhelp" && cmd != "fwheadings" && cmd != "fwselftest") return false;

            // Both SubmitCommand overloads can fire for one submission (the string body calls the list body), so
            // the side effects run once per identical command and frame.
            string sig = string.Join(" ", parts);
            int frame = Time.frameCount;
            if (frame == _lastFrame && sig == _lastSig) return true;
            _lastFrame = frame; _lastSig = sig;

            try
            {
                switch (cmd)
                {
                    case "fwhelp": Help(); break;
                    case "fwheadings": ListHeadings(); break;
                    case "fwselftest": SelfTest(); break;
                }
            }
            catch (Exception e) { Complain("console command '" + cmd + "' failed: " + e); }
            return true;
        }

        private static void Help()
        {
            Say("Filterwise " + DooDesch.ModVersion.Current + " commands:\n"
              + "  fwhelp       this list\n"
              + "  fwheadings   registered headings and their claimed items\n"
              + "  fwselftest   register a test heading through the API bridge and check it");
        }

        private static void ListHeadings()
        {
            Dictionary<string, string> claims = Headings.BuildClaims();
            var perHeading = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string key in claims.Values)
                perHeading[key] = perHeading.TryGetValue(key, out int n) ? n + 1 : 1;

            var sb = new StringBuilder();
            sb.Append("fwheadings: ").Append(Headings.Count).Append(" registered, ")
              .Append(claims.Count).Append(" claimed item(s), ")
              .Append(Headings.ProviderCount).Append(" member provider(s).");
            foreach (Heading h in Headings.Ordered())
            {
                perHeading.TryGetValue(h.Key, out int count);
                sb.Append("\n  ").Append(h.Key).Append("  '").Append(h.Label).Append("'  sort ")
                  .Append(h.SortOrder == int.MaxValue ? "last" : h.SortOrder.ToString())
                  .Append(h.FoldedByDefault ? "  folded" : "")
                  .Append("  items ").Append(h.Key == Headings.OtherKey ? "(unclaimed)" : count.ToString());
            }
            Say(sb.ToString());
        }

        /// <summary>
        /// Runs the consumer side of the API against the live host: find the bridge by name, read the ABI, invoke
        /// the delegates. Expected: the heading exists, the fixed claim holds, the provider adds its second item,
        /// and the provider's attempt to claim the first item again loses to the fixed claim.
        /// </summary>
        private static void SelfTest()
        {
            var fails = new List<string>();

            Type bridge = Type.GetType("Filterwise.Bridge.FilterwiseBridge, Filterwise", false);
            if (bridge == null) { Complain("fwselftest FAIL: bridge type not found by name."); return; }

            object abi = bridge.GetField("AbiVersion", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
            var heading = Bound<Action<string, string, string, int>>(bridge, "RegisterHeading");
            var claim = Bound<Action<string, string, string>>(bridge, "ClaimItem");
            var members = Bound<Action<string, string, Func<string[]>>>(bridge, "RegisterMembers");
            if (heading == null) fails.Add("RegisterHeading is not bound");
            if (claim == null) fails.Add("ClaimItem is not bound");
            if (members == null) fails.Add("RegisterMembers is not bound");
            if (fails.Count > 0) { Complain("fwselftest FAIL (ABI " + abi + "): " + string.Join("; ", fails)); return; }

            Headings.DebugForget(SelfTestSource);
            heading(SelfTestSource, "demo", "Self test", 50);
            claim(SelfTestSource, "demo", "ogkush");
            members(SelfTestSource, "demo", () => new[] { "ogkush", "cocaine" });
            heading("filterwise", "spoof", "Must be rejected", 0);

            string key = SelfTestSource + ":demo";
            if (!Headings.TryGet(key, out Heading h)) fails.Add("heading " + key + " missing");
            else if (h.Label != "Self test" || h.SortOrder != 50) fails.Add("heading reads back as '" + h.Label + "' sort " + h.SortOrder);
            if (Headings.TryGet("filterwise:spoof", out _)) fails.Add("reserved source was accepted");

            Dictionary<string, string> claims = Headings.BuildClaims();
            if (!claims.TryGetValue("ogkush", out string a) || a != key) fails.Add("ogkush -> " + (a ?? "unclaimed"));
            if (!claims.TryGetValue("cocaine", out string b) || b != key) fails.Add("cocaine -> " + (b ?? "unclaimed"));

            int removed = Headings.DebugForget(SelfTestSource);
            if (fails.Count == 0) Say("fwselftest PASS: ABI " + abi + ", heading registered, fixed and live claims resolved, reserved source rejected, " + removed + " test heading removed.");
            else Complain("fwselftest FAIL: " + string.Join("; ", fails));
        }

        private static T Bound<T>(Type t, string field) where T : class
            => t.GetField(field, BindingFlags.Public | BindingFlags.Static)?.GetValue(null) as T;

        // ---- output ---------------------------------------------------------------------------------------

        private static readonly List<string> _pending = new();

        private static void Say(string message)
        {
            Core.Log.Msg(message);
            _pending.Add(message);
        }

        private static void Complain(string message)
        {
            Core.Log.Warning(message);
            _pending.Add(message);
        }

        /// <summary>
        /// Writes queued lines into the in-game console one frame after the command ran. Writing from inside
        /// <c>Console.SubmitCommand</c> re-enters the console mid-submit; a frame later it is idle.
        /// </summary>
        internal static void FlushToConsole()
        {
            if (_pending.Count == 0) return;
            string[] lines = _pending.ToArray();
            _pending.Clear();
            for (int i = 0; i < lines.Length; i++)
            {
                try { Il2CppScheduleOne.Console.Log(lines[i]); }
                catch (Exception e) { Core.Log.Warning("Could not write to the in-game console: " + e.Message); }
            }
        }
    }

    // Both overloads are patched: the console UI and scripted submitters do not agree on which one they take.
    [HarmonyPatch(typeof(Il2CppScheduleOne.Console), nameof(Il2CppScheduleOne.Console.SubmitCommand), new Type[] { typeof(string) })]
    internal static class Fw_Console_SubmitCommand_String_Patch
    {
        private static bool Prefix(string args)
        {
            try { return !TestKit.TryHandle(args); }
            catch (Exception e) { Core.Log.Error("Console patch (string) failed: " + e); return true; }
        }
    }

    [HarmonyPatch(typeof(Il2CppScheduleOne.Console), nameof(Il2CppScheduleOne.Console.SubmitCommand), new Type[] { typeof(Il2CppSystem.Collections.Generic.List<string>) })]
    internal static class Fw_Console_SubmitCommand_List_Patch
    {
        private static bool Prefix(Il2CppSystem.Collections.Generic.List<string> args)
        {
            try { return !TestKit.TryHandle(args); }
            catch (Exception e) { Core.Log.Error("Console patch (list) failed: " + e); return true; }
        }
    }
}
#endif
