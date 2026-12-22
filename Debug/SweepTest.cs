#if DEBUG
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Filterwise.Picker;
using Il2CppScheduleOne.DevUtilities;
using Il2CppScheduleOne.UI.Tooltips;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Filterwise.Debugging
{
    /// <summary>
    /// Measures a fast mouse sweep over the picker without a mouse: first the open picker at rest, then a pointer that
    /// reaches another item on every frame, row by row, scrolling through the whole list. Every item gets what a real
    /// pointer causes: the picker's hover, the button's highlight and the game's tooltip.
    /// </summary>
    internal static class SweepTest
    {
        private static readonly List<double> RestFrame = new(), SweepFrame = new(), RestOwn = new(), SweepOwn = new(), Tips = new();
        private static float _seconds, _phaseEnds;
        private static int _phase, _column, _step, _items;
        private static Button _lit;
        private static PointerEventData _pointer;
        private static Action<string> _say;

        /// <summary>What the picker's own per-frame work took, set by the core.</summary>
        internal static double OwnMs;

        internal static bool Running => _phase != 0;

        internal static void Start(float seconds, Action<string> say)
        {
            foreach (List<double> l in new[] { RestFrame, SweepFrame, RestOwn, SweepOwn, Tips }) l.Clear();
            _seconds = seconds;
            _say = say;
            _phase = 1;
            _column = _step = _items = 0;
            _phaseEnds = Time.unscaledTime + seconds;
            _pointer = new PointerEventData(EventSystem.current);
        }

        internal static void Tick()
        {
            if (_phase == 0) return;
            PickerWindow w = PickerController.Window;
            if (w == null) { Stop("fwui sweep FAIL: the picker closed during the measurement."); return; }

            (_phase == 1 ? RestFrame : SweepFrame).Add(Time.unscaledDeltaTime * 1000.0);
            (_phase == 1 ? RestOwn : SweepOwn).Add(OwnMs);

            if (Time.unscaledTime >= _phaseEnds)
            {
                if (_phase == 2) { Report(); return; }
                _phase = 2;
                _phaseEnds = Time.unscaledTime + _seconds;
            }
            if (_phase == 2) Move(w);
        }

        private static void Move(PickerWindow w)
        {
            // Down one screen row per pass, then the list moves on: the way a hand sweeps through a long list.
            if (!w.DebugSweepPoint(_column, _step, out Vector2 at)) { _step = 0; w.DebugScrollBy(120f); }
            if (++_column >= PickerSession.Columns) { _column = 0; _step++; }
            w.DebugPointer = at;

            Button tile = w.DebugTileAt(at, out Tooltip tip);
            if (_lit != null && _lit != tile) _lit.OnPointerExit(_pointer);
            _lit = tile;
            if (tile == null) return;
            _items++;
            tile.OnPointerEnter(_pointer);
            if (!Singleton<TooltipManager>.InstanceExists) return;
            var sw = Stopwatch.StartNew();
            Singleton<TooltipManager>.Instance.ShowTooltip(tip.text, tip.labelPosition, tip.isWorldspace);
            Tips.Add(sw.Elapsed.TotalMilliseconds);
        }

        private static void Report() => Stop("fwui sweep: " + _items + " items in " + _seconds + " s.\n"
            + "  frame at rest " + Text(RestFrame) + "\n  frame sweeping " + Text(SweepFrame)
            + "\n  picker at rest " + Text(RestOwn) + "\n  picker sweeping " + Text(SweepOwn)
            + "\n  the game's tooltip " + Text(Tips));

        private static void Stop(string message)
        {
            if (_lit != null) _lit.OnPointerExit(_pointer);
            _lit = null;
            _phase = 0;
            if (PickerController.Window != null) PickerController.Window.DebugPointer = null;
            _say(message);
        }

        private static string Text(List<double> ms)
        {
            if (ms.Count == 0) return "no samples";
            ms.Sort();
            return "median " + ms[ms.Count / 2].ToString("0.00") + " p95 " + ms[(int)(ms.Count * 0.95)].ToString("0.00")
                + " p99 " + ms[(int)(ms.Count * 0.99)].ToString("0.00") + " max " + ms[ms.Count - 1].ToString("0.00") + " ms (" + ms.Count + ")";
        }
    }
}
#endif
