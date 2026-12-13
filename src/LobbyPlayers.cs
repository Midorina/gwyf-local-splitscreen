using UnityEngine;

namespace GwyfSplitScreen
{
    /// <summary>
    /// LobbySettings.players normally mirrors the Steam lobby. Local guests aren't in it
    /// (and guest windows have no Steam lobby at all), so add every spawned player profile.
    /// </summary>
    internal static class LobbyPlayers
    {
        static LobbySettings _settings;
        static readonly Color[] SlotColors =
        {
            new Color(0.25f, 0.45f, 1f),   // P1 blue
            new Color(1f, 0.3f, 0.3f),     // P2 red
            new Color(0.3f, 0.85f, 0.35f), // P3 green
            new Color(1f, 0.85f, 0.2f),    // P4 yellow
        };

        static LobbySettings Settings => _settings != null ? _settings : (_settings = Resources.Load<LobbySettings>("LobbySettings"));

        public static void EnsureAll()
        {
            if (Settings == null) return;
            foreach (PlayerProfile p in Object.FindObjectsByType<PlayerProfile>(FindObjectsSortMode.None))
                if (p != null && p.hasSynced) Ensure(p);
        }

        public static void Ensure(PlayerProfile p)
        {
            LobbySettings s = Settings;
            if (s == null || p == null || p.steamId == 0) return;
            if (s.GetPlayerBySteamId(p.steamId) != null) return;
            Color c = CoopConfig.IsFakeId(p.steamId)
                ? SlotColors[CoopConfig.SlotOfFakeId(p.steamId) % SlotColors.Length]
                : SlotColors[0];
            s.players.Add(new PlayerInfo(p.playerName, p.steamId, c));
            s.currentPlayerCount = s.players.Count;
            s.NotifyChanged();
        }
    }
}
