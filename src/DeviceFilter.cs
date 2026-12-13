using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.InputSystem.XInput;

namespace GwyfSplitScreen
{
    /// <summary>
    /// Every window sees every controller. Disable all devices this window doesn't own,
    /// so the game's own input code (actions, UI, Gamepad.current, ...) only sees ours.
    /// Also keep reading input while the window is not focused.
    /// </summary>
    internal class DeviceFilter : MonoBehaviour
    {
        public static string Summary = "";
        public static Gamepad Mine;   // this window's controller (null = none / any)
        bool _dirty = true;
        string _lastLog;
        float _nextCheck;

        void Start()
        {
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.onDeviceChange += (d, c) => _dirty = true;
        }

        void Update()
        {
            if (InputSystem.settings.backgroundBehavior != InputSettings.BackgroundBehavior.IgnoreFocus)
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            if (_dirty || Time.unscaledTime >= _nextCheck)
            {
                _dirty = false;
                _nextCheck = Time.unscaledTime + 3f;
                Apply();
            }
        }

        public static List<Gamepad> OrderedPads()
        {
            List<Gamepad> all = InputSystem.devices.OfType<Gamepad>().OrderBy(g => g.deviceId).ToList();
            string type = CoopConfig.PadType;
            bool anyXInput = all.Any(g => g is XInputController);
            if (type == "xinput" || (type == "auto" && anyXInput))
                return all.Where(g => g is XInputController).ToList();
            return all;
        }

        /// <summary>
        /// "dualsense" / "ps" / "playstation", "xbox" / "xinput", or any text found in the
        /// controller's name. Add ":N" for the Nth match, e.g. "xbox:1" for a second Xbox pad.
        /// </summary>
        static Gamepad FindByType(string spec)
        {
            int nth = 0;
            int colon = spec.LastIndexOf(':');
            if (colon > 0 && int.TryParse(spec.Substring(colon + 1), out int n)) { nth = n; spec = spec.Substring(0, colon); }
            spec = spec.Trim().ToLowerInvariant();
            var all = InputSystem.devices.OfType<Gamepad>().OrderBy(g => g.deviceId);
            IEnumerable<Gamepad> matches;
            switch (spec)
            {
                case "dualsense": case "dualshock": case "ps": case "ps4": case "ps5": case "playstation":
                    matches = all.Where(g => g is DualShockGamepad); break;
                case "xbox": case "xinput":
                    matches = all.Where(g => g is XInputController); break;
                default:
                    matches = all.Where(g => (g.displayName ?? "").ToLowerInvariant().Contains(spec)
                                          || (g.layout ?? "").ToLowerInvariant().Contains(spec)
                                          || (g.description.product ?? "").ToLowerInvariant().Contains(spec)
                                          || (g.description.serial ?? "").ToLowerInvariant().Contains(spec)); break;
            }
            return matches.Skip(nth).FirstOrDefault();
        }

        /// <summary>True if this window's controller was used this frame (sticks, triggers or buttons).</summary>
        public static bool PadActiveThisFrame()
        {
            Gamepad g = Mine;
            if (g == null || !g.enabled) return false;
            if (g.leftStick.ReadValue().magnitude > 0.25f || g.rightStick.ReadValue().magnitude > 0.25f) return true;
            if (g.leftTrigger.ReadValue() > 0.3f || g.rightTrigger.ReadValue() > 0.3f) return true;
            foreach (var c in g.allControls)
                if (c is UnityEngine.InputSystem.Controls.ButtonControl b && b.wasPressedThisFrame) return true;
            return false;
        }

        void Apply()
        {
            List<Gamepad> pads = OrderedPads();
            string padCfg = CoopConfig.Pad;
            bool anyPad = padCfg == "any" || padCfg == "all";
            Gamepad mine = null;
            if (!anyPad && padCfg != "none")
            {
                if (int.TryParse(padCfg, out int idx)) { if (idx >= 0 && idx < pads.Count) mine = pads[idx]; }
                else mine = FindByType(padCfg);
            }

            var sb = new StringBuilder();
            sb.Append(CoopConfig.KeyboardMouse ? "Keyboard+mouse" : "No keyboard/mouse");
            sb.Append(anyPad ? ", any controller" : mine != null ? $", controller \"{padCfg}\": {mine.displayName}" : padCfg == "none" ? "" : $", controller \"{padCfg}\" NOT FOUND");

            var log = new StringBuilder();
            foreach (InputDevice d in InputSystem.devices.ToList())
            {
                bool allow;
                if (d is Gamepad g) allow = anyPad ? pads.Contains(g) : g == mine;
                else if (d is Keyboard || d is Mouse || d is Pointer) allow = CoopConfig.KeyboardMouse;
                else if (d is Joystick) allow = anyPad;
                else allow = true;

                if (allow && !d.enabled) InputSystem.EnableDevice(d);
                else if (!allow && d.enabled) InputSystem.DisableDevice(d);
                log.Append($"\n  [{(allow ? "x" : " ")}] #{d.deviceId} {d.layout} \"{d.displayName}\" {d.description.interfaceName} serial={d.description.serial}");
            }
            Mine = mine;
            mine?.MakeCurrent();

            string s = sb.ToString();
            string full = s + log;
            if (full != _lastLog)
            {
                _lastLog = full;
                Summary = s;
                Plugin.Log.LogInfo("Input: " + s + "\nDevices:" + log + "\nOrdered pads: " +
                                   string.Join(", ", pads.Select((p, i) => $"{i}={p.displayName}#{p.deviceId}")));
            }
        }
    }
}
