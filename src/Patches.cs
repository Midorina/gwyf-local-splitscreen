using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using Mirror;
using Steamworks;
using UnityEngine;

namespace GwyfSplitScreen
{
    internal static class Patches
    {
        public static void Apply(Harmony h)
        {
            // Every instance: transport swap (KCP next to / instead of Steam) and window settings.
            Prefix(h, typeof(NetworkManager), "StartHost", nameof(StartHost_Prefix));
            Prefix(h, typeof(NetworkManager), "StartServer", nameof(StartHost_Prefix));
            Prefix(h, typeof(NetworkManager), "StartClient", nameof(StartClient_Prefix), Type.EmptyTypes);
            Postfix(h, typeof(SettingsApplier), "Awake", nameof(SettingsApplier_Awake_Postfix));
            Postfix(h, typeof(PlayerProfile), "OnSync", nameof(PlayerProfile_OnSync_Postfix));
            Postfix(h, typeof(LobbySettings), "UpdatePlayers", nameof(LobbySettings_UpdatePlayers_Postfix));
            if (Environment.GetEnvironmentVariable("GWYF_COOP_DEBUG") == "1")
                Prefix(h, typeof(Debug), "LogException", nameof(LogException_Prefix), new[] { typeof(Exception), typeof(UnityEngine.Object) });

            // Keep controller mode while this window's controller is in use, so camera turning
            // uses the controller formula instead of the (much slower) mouse one.
            Postfix(h, typeof(InputModeManager), "CheckInputDevice", nameof(InputMode_Postfix));

            // The "Feeling lucky?" coin-flip splash needs an answer (and "yes" can quit the game).
            // Guests have no keyboard/mouse to answer it, so in split screen it is skipped everywhere.
            Postfix(h, typeof(OfflineSplashCoinFlip), "Awake", nameof(Splash_Awake_Postfix));

            if (!CoopConfig.IsGuest) return;

            // Guest identity: a fake, never-real SteamID and its own display name.
            Prefix(h, typeof(SteamUser), "GetSteamID", nameof(GetSteamID_Prefix));
            Prefix(h, typeof(SteamFriends), "GetPersonaName", nameof(GetPersonaName_Prefix));

            // Guests never create or join Steam lobbies; they go straight to the menu.
            Prefix(h, typeof(GoOnlineClient), "CreateLobby", nameof(GoOnlineClient_CreateLobby_Prefix));
            Skip(h, typeof(LobbyManager), "CreateNewLobby");
            Skip(h, typeof(LobbyManager), "OnJoinRequest");
            Skip(h, typeof(LobbyManager), "OnRichPresenceJoinRequested");
            Skip(h, typeof(LobbyManager), "StartGame");
            Skip(h, typeof(LobbyManager), "DevStart");

            // Don't touch the shared Steam/Discord account from guest windows.
            foreach (string m in new[] { "UpdateGroupPresence", "Update", "OnSceneLoaded", "SetLoseScenePresence",
                         "SetWinScenePresence", "SetMainMenuPresence", "SetInHomePresence", "SetInGamePresence",
                         "UpdatePlayerCount", "SetConnectString", "ClearRichPresence" })
                Skip(h, typeof(SteamRichPresenceManager), m);
            foreach (string m in new[] { "ConnectDiscord", "InitializeDiscord", "Update", "OnSceneLoaded", "RefreshPresence",
                         "UpdatePresenceForCurrentScene", "SetMainMenuPresence", "SetInHomePresence",
                         "SetInGamePresence", "UpdatePlayerCount" })
                Skip(h, typeof(DiscordRichPresenceManager), m);
            Skip(h, typeof(SteamAchievement_SteamworksNET), "UnlockAchievement");
            Skip(h, typeof(SteamAchievement_SteamworksNET), "ClearAchievement");
        }

        // ---------- helpers ----------

        static void Prefix(Harmony h, Type t, string method, string patch, Type[] args = null)
        {
            Patch(h, t, method, args, new HarmonyMethod(typeof(Patches), patch), null);
        }

        static void Postfix(Harmony h, Type t, string method, string patch)
        {
            Patch(h, t, method, null, null, new HarmonyMethod(typeof(Patches), patch));
        }

        static void Skip(Harmony h, Type t, string method)
        {
            Patch(h, t, method, null, new HarmonyMethod(typeof(Patches), nameof(SkipOriginal)), null);
        }

        static void Patch(Harmony h, Type t, string method, Type[] args, HarmonyMethod prefix, HarmonyMethod postfix)
        {
            try
            {
                MethodInfo target = args == null ? AccessTools.Method(t, method) : AccessTools.Method(t, method, args);
                if (target == null) { Plugin.Log.LogWarning($"Patch target not found: {t.Name}.{method}"); return; }
                h.Patch(target, prefix, postfix);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Failed to patch {t.Name}.{method}: {e}");
            }
        }

        static bool SkipOriginal() => false;

        static void LogException_Prefix(Exception exception, UnityEngine.Object context)
        {
            string ctx = context == null ? (ReferenceEquals(context, null) ? "null" : "destroyed " + context.GetType().FullName) : context.GetType().FullName + " on " + context.name;
            Plugin.Log.LogWarning($"[debug] exception, context={ctx}: {exception}");
        }

        // ---------- every instance ----------

        static void StartHost_Prefix(NetworkManager __instance)
        {
            CoopNet.UseHostTransport(__instance);
        }

        static void StartClient_Prefix(NetworkManager __instance)
        {
            if (CoopConfig.IsGuest) CoopNet.UseGuestTransport(__instance);
        }

        // Keep the game's saved window mode / resolution from fighting the tiled layout.
        static void SettingsApplier_Awake_Postfix(SettingsApplier __instance)
        {
            if (CoopConfig.Layout == "none") return;
            AccessTools.Field(typeof(SettingsApplier), "_skipWindowModeAndResolution")?.SetValue(__instance, true);
        }

        // Make sure every player (including local guests, which are not in the Steam lobby)
        // has an entry in LobbySettings.players so names and colours resolve everywhere.
        static void PlayerProfile_OnSync_Postfix(PlayerProfile __instance, bool oldValue, bool newValue)
        {
            if (newValue) LobbyPlayers.Ensure(__instance);
        }

        static void LobbySettings_UpdatePlayers_Postfix()
        {
            LobbyPlayers.EnsureAll();
        }

        static MethodInfo _setInputMode;
        static void InputMode_Postfix(InputModeManager __instance)
        {
            if (DeviceFilter.Mine == null) return;
            bool wantController = !CoopConfig.KeyboardMouse || DeviceFilter.PadActiveThisFrame();
            if (!wantController || __instance.CurrentInputMode == InputMode.Controller) return;
            if (_setInputMode == null) _setInputMode = AccessTools.Method(typeof(InputModeManager), "SetInputMode");
            _setInputMode?.Invoke(__instance, new object[] { InputMode.Controller });
        }

        static void Splash_Awake_Postfix(OfflineSplashCoinFlip __instance)
        {
            __instance.StartCoroutine(SkipSplash(__instance));
        }

        static IEnumerator SkipSplash(OfflineSplashCoinFlip splash)
        {
            yield return new WaitForSecondsRealtime(1f);
            Plugin.Log.LogInfo("Skipping coin-flip splash.");
            AccessTools.Method(typeof(OfflineSplashCoinFlip), "LoadNextScene")?.Invoke(splash, null);
        }

        // ---------- guest only ----------

        static bool GetSteamID_Prefix(ref CSteamID __result)
        {
            __result = new CSteamID(CoopConfig.GuestSteamId);
            return false;
        }

        static bool GetPersonaName_Prefix(ref string __result)
        {
            __result = CoopConfig.Name;
            return false;
        }

        static bool GoOnlineClient_CreateLobby_Prefix(GoOnlineClient __instance)
        {
            Plugin.Log.LogInfo("Guest: skipping Steam lobby creation, loading main menu.");
            MethodInfo m = AccessTools.Method(typeof(GoOnlineClient), "LoadMainMenuSceneRoutine");
            __instance.StartCoroutine((IEnumerator)m.Invoke(__instance, null));
            return false;
        }
    }
}
