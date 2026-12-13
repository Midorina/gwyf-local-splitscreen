using System;
using System.Globalization;
using UnityEngine;

namespace GwyfSplitScreen
{
    public enum CoopRole { Off, Host, Guest }

    /// <summary>
    /// Everything comes from the command line (set by the launcher script), with
    /// GWYF_COOP_* environment variables as a fallback. No flags = mod does nothing.
    /// </summary>
    public static class CoopConfig
    {
        public static CoopRole Role = CoopRole.Off;
        public static int Slot;              // 0 = player 1 (host)
        public static int Players = 1;       // total local players, for the window layout
        public static string Layout = "auto"; // auto | rows | columns | grid | none
        public static string Pad = "none";   // gamepad index, "any" or "none"
        public static bool KeyboardMouse;    // accept keyboard + mouse
        public static string PadType = "auto"; // auto | xinput | all
        public static ushort Port = 7777;    // KCP game port; status port = Port + 1
        public static string HostAddress = "127.0.0.1";
        public static string Name;
        public static bool Mute;
        public static bool AutoStart;
        public static float PadSens;         // controller look speed (deg/s at full stick); 0 = use in-game setting        // test aid: host starts a game as soon as the menu is up
        public static RectInt? Screen;       // x,y,w,h override for the area to tile

        // Fake identities for guests: individual/public SteamID with an account
        // number (0xFFFFFFF0 + slot) that does not belong to any real account.
        public const ulong FakeSteamIdBase = 76561197960265728UL + 0xFFFFFFF0UL;

        public static bool Active => Role != CoopRole.Off;
        public static bool IsGuest => Role == CoopRole.Guest;
        public static bool IsHost => Role == CoopRole.Host;
        public static ulong GuestSteamId => FakeSteamIdBase + (ulong)Slot;
        public static ushort StatusPort => (ushort)(Port + 1);

        public static bool IsFakeId(ulong id) => id >= FakeSteamIdBase && id < FakeSteamIdBase + 8;
        public static int SlotOfFakeId(ulong id) => (int)(id - FakeSteamIdBase);

        public static void Load()
        {
            string role = Get("role");
            if (string.Equals(role, "host", StringComparison.OrdinalIgnoreCase)) Role = CoopRole.Host;
            else if (string.Equals(role, "guest", StringComparison.OrdinalIgnoreCase)) Role = CoopRole.Guest;
            else { Role = CoopRole.Off; return; }

            Slot = GetInt("slot", IsHost ? 0 : 1);
            if (IsHost) Slot = 0;
            Players = Mathf.Clamp(GetInt("players", Math.Max(2, Slot + 1)), 1, 4);
            Layout = (Get("layout") ?? "auto").ToLowerInvariant();
            Pad = (Get("pad") ?? (IsHost ? "none" : (Slot - 1).ToString(CultureInfo.InvariantCulture))).ToLowerInvariant();
            KeyboardMouse = GetBool("kbm", IsHost);
            PadType = (Get("padtype") ?? "auto").ToLowerInvariant();
            Port = (ushort)GetInt("port", 7777);
            HostAddress = Get("hostaddr") ?? "127.0.0.1";
            Name = Get("name") ?? ("Player " + (Slot + 1));
            Mute = GetBool("mute", false);
            AutoStart = GetBool("autostart", false);
            PadSens = float.TryParse(Get("padsens"), NumberStyles.Float, CultureInfo.InvariantCulture, out float ps) ? ps : 0f;

            string scr = Get("screen");
            if (!string.IsNullOrEmpty(scr))
            {
                string[] p = scr.Split(',');
                if (p.Length == 4 && int.TryParse(p[0], out int x) && int.TryParse(p[1], out int y)
                    && int.TryParse(p[2], out int w) && int.TryParse(p[3], out int h))
                    Screen = new RectInt(x, y, w, h);
            }
        }

        public static string Describe() =>
            $"role={Role} slot={Slot} players={Players} layout={Layout} pad={Pad} kbm={KeyboardMouse} " +
            $"padtype={PadType} padsens={PadSens} port={Port} host={HostAddress} name={Name} mute={Mute} screen={Screen}";

        static string Get(string key)
        {
            string flag = "--gwyf-" + key + "=";
            foreach (string a in Environment.GetCommandLineArgs())
                if (a.StartsWith(flag, StringComparison.OrdinalIgnoreCase))
                    return a.Substring(flag.Length).Trim('"');
            string env = Environment.GetEnvironmentVariable("GWYF_COOP_" + key.ToUpperInvariant());
            return string.IsNullOrEmpty(env) ? null : env;
        }

        static int GetInt(string key, int fallback) =>
            int.TryParse(Get(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : fallback;

        static bool GetBool(string key, bool fallback)
        {
            string v = Get(key);
            if (v == null) return fallback;
            return v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase) || v.Equals("yes", StringComparison.OrdinalIgnoreCase);
        }
    }
}
