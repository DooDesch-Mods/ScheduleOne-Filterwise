using System;
using Il2CppTMPro;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Filterwise.Products
{
    /// <summary>
    /// A line of text in the phone. The phone draws with <see cref="Text"/> on 0.4.7 and with TextMeshPro on 0.4.8;
    /// this hides which one it is, so the chips are cloned from whatever the running game uses.
    /// </summary>
    internal sealed class PhoneLabel
    {
        private readonly Text _legacy;
        private readonly TMP_Text _tmp;

        private PhoneLabel(Text legacy, TMP_Text tmp)
        {
            _legacy = legacy;
            _tmp = tmp;
        }

        /// <summary>The label on <paramref name="go"/>, or null when it has neither kind.</summary>
        internal static PhoneLabel On(GameObject go)
        {
            if (go == null) return null;
            Text legacy = go.GetComponent<Text>();
            if (legacy != null) return new PhoneLabel(legacy, null);
            TMP_Text tmp = go.GetComponent<TMP_Text>();
            return tmp != null ? new PhoneLabel(null, tmp) : null;
        }

        internal bool IsGone => _legacy == null && _tmp == null;
        internal bool IsTmp => _tmp != null;
        internal GameObject Go => _legacy != null ? _legacy.gameObject : _tmp != null ? _tmp.gameObject : null;

        internal string Text
        {
            get => _legacy != null ? _legacy.text : _tmp != null ? _tmp.text : null;
            set
            {
                if (_legacy != null) _legacy.text = value;
                else if (_tmp != null) _tmp.text = value;
            }
        }

        internal Color Color
        {
            set
            {
                if (_legacy != null) _legacy.color = value;
                else if (_tmp != null) _tmp.color = value;
            }
        }

        /// <summary>Width of the current text on one line, 0 while it cannot be measured.</summary>
        internal float PreferredWidth => _legacy != null ? _legacy.preferredWidth
            : _tmp != null ? _tmp.GetPreferredValues(_tmp.text ?? "").x : 0f;

        /// <summary>One plain line: fixed size, no wrapping, no shrinking, not in the way of a click.</summary>
        internal void Style(int fontSize, Color ink, bool centred)
        {
            if (_legacy != null)
            {
                _legacy.fontSize = fontSize;
                _legacy.fontStyle = FontStyle.Normal;
                _legacy.color = ink;
                _legacy.alignment = centred ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
                _legacy.resizeTextForBestFit = false;
                _legacy.horizontalOverflow = HorizontalWrapMode.Overflow;
                _legacy.verticalOverflow = VerticalWrapMode.Overflow;
                _legacy.raycastTarget = false;
            }
            else if (_tmp != null)
            {
                _tmp.enableAutoSizing = false;
                _tmp.fontSize = fontSize;
                _tmp.fontStyle = FontStyles.Normal;
                _tmp.color = ink;
                _tmp.alignment = centred ? TextAlignmentOptions.Center : TextAlignmentOptions.Left;
                _tmp.enableWordWrapping = false;
                _tmp.overflowMode = TextOverflowModes.Overflow;
                _tmp.margin = Vector4.zero;
                _tmp.raycastTarget = false;
            }
        }

        /// <summary>
        /// Takes the game's translation component off a cloned label. On 0.4.8 it writes the donor's own words back when
        /// the label is switched on or the language changes.
        /// </summary>
        internal static void DropTranslation(GameObject clone)
        {
            foreach (MonoBehaviour part in clone.GetComponents<MonoBehaviour>())
            {
                if (part == null) continue;
                if (part.GetIl2CppType().Name.IndexOf("Localize", StringComparison.Ordinal) < 0) continue;
                UnityEngine.Object.DestroyImmediate(part);
            }
        }
    }

    /// <summary>The phone's text field: an <see cref="InputField"/> on 0.4.7, a <see cref="TMP_InputField"/> on 0.4.8.</summary>
    internal sealed class PhoneField
    {
        private readonly InputField _legacy;
        private readonly TMP_InputField _tmp;

        private PhoneField(InputField legacy, TMP_InputField tmp)
        {
            _legacy = legacy;
            _tmp = tmp;
        }

        /// <summary>The field on <paramref name="go"/>, or null when it has neither kind.</summary>
        internal static PhoneField On(GameObject go)
        {
            if (go == null) return null;
            InputField legacy = go.GetComponent<InputField>();
            if (legacy != null) return new PhoneField(legacy, null);
            TMP_InputField tmp = go.GetComponent<TMP_InputField>();
            return tmp != null ? new PhoneField(null, tmp) : null;
        }

        internal bool IsTmp => _tmp != null;
        internal GameObject Go => _legacy != null ? _legacy.gameObject : _tmp != null ? _tmp.gameObject : null;

        /// <summary>Setting it raises the change listener, the way typing does.</summary>
        internal string Text
        {
            get => _legacy != null ? _legacy.text : _tmp != null ? _tmp.text : "";
            set
            {
                if (_legacy != null) _legacy.text = value;
                else if (_tmp != null) _tmp.text = value;
            }
        }

        internal void SetQuietly(string text)
        {
            if (_legacy != null) _legacy.SetTextWithoutNotify(text);
            else if (_tmp != null) _tmp.SetTextWithoutNotify(text);
        }

        /// <summary>Makes <paramref name="typed"/> the only runtime listener for changes.</summary>
        internal void OnTyped(Action<string> typed)
        {
            if (_legacy != null)
            {
                _legacy.onValueChanged.RemoveAllListeners();
                _legacy.onValueChanged.AddListener((UnityAction<string>)typed);
            }
            else if (_tmp != null)
            {
                _tmp.onValueChanged.RemoveAllListeners();
                _tmp.onValueChanged.AddListener((UnityAction<string>)typed);
            }
        }
    }
}
