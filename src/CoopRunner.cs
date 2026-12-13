using System.Collections;
using System.Threading;
using Dissonance;
using Extensions;
using Mirror;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GwyfSplitScreen
{
    /// <summary>Per-instance driver: host status port, guest auto-join, guest mic/audio handling.</summary>
    internal class CoopRunner : MonoBehaviour
    {
        const string MainMenuScene = "MainMenuScene";

        volatile bool _hostUp;
        float _nextJoinAllowed;
        bool _joining;
        float _nextHousekeeping;
        GUIStyle _style;
        bool _autoStarted;
        float _menuSince;

        void Start()
        {
            Application.runInBackground = true;
            SceneManager.sceneLoaded += OnSceneLoaded;
            if (CoopConfig.IsGuest)
            {
                var t = new Thread(PollHostLoop) { IsBackground = true, Name = "GwyfHostPoll" };
                t.Start();
            }
        }

        void PollHostLoop()
        {
            while (true)
            {
                _hostUp = CoopNet.QueryHostHosting();
                Thread.Sleep(1000);
            }
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == MainMenuScene)
            {
                _menuSince = Time.unscaledTime;
                _joining = false;
                // After leaving a game, give the host a moment so we don't instantly rejoin a closing server.
                _nextJoinAllowed = Time.unscaledTime + 4f;
            }
            _nextHousekeeping = 0f;
        }

        void Update()
        {
            Application.runInBackground = true;

            if (CoopConfig.IsHost) CoopNet.HostTick();

            if (CoopConfig.IsHost && CoopConfig.AutoStart && !_autoStarted && SceneManager.GetActiveScene().name == MainMenuScene
                && Time.unscaledTime >= _menuSince + 8f && MonoSingleton<LobbyManager>.Instance != null)
            {
                _autoStarted = true;
                Plugin.Log.LogInfo("AutoStart: host starting game.");
                MonoSingleton<LobbyManager>.Instance.StartGame();
            }

            if (CoopConfig.IsGuest && !_joining && _hostUp && Time.unscaledTime >= _nextJoinAllowed
                && SceneManager.GetActiveScene().name == MainMenuScene
                && !NetworkClient.active && !NetworkServer.active && NetworkManager.singleton != null)
            {
                StartCoroutine(JoinHost());
            }

            if (Time.unscaledTime >= _nextHousekeeping)
            {
                _nextHousekeeping = Time.unscaledTime + 2f;
                Housekeeping();
            }
        }

        IEnumerator JoinHost()
        {
            _joining = true;
            Plugin.Log.LogInfo("Guest: host is running a game, joining.");
            var gameSettings = Resources.Load<GameSettings>("GameSettings");
            if (gameSettings != null) gameSettings.gameHasStarted = true;
            if (MonoSingleton<SceneTransitioner>.Instance != null)
                MonoSingleton<SceneTransitioner>.Instance.SetLoadingScreen(true, 0.5f);
            yield return new WaitForSecondsRealtime(1f);
            if (!NetworkClient.active)
                NetworkManager.singleton.StartClient(); // transport/address swapped in the StartClient prefix
            // If the connection fails we land back in the main menu, which re-arms joining.
            yield return new WaitForSecondsRealtime(20f);
            if (!NetworkClient.active)
            {
                _joining = false;
                _nextJoinAllowed = Time.unscaledTime + 3f;
                if (MonoSingleton<SceneTransitioner>.Instance != null)
                    MonoSingleton<SceneTransitioner>.Instance.SetLoadingScreen(false, 0.3f);
            }
        }

        void Housekeeping()
        {
            if (CoopConfig.IsGuest)
            {
                // Everyone shares one room and one mic: only player 1's window does voice.
                foreach (DissonanceComms comms in FindObjectsByType<DissonanceComms>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (!comms.IsMuted) comms.IsMuted = true;
                    if (!comms.IsDeafened) comms.IsDeafened = true;
                }
            }

            if (CoopConfig.Mute)
            {
                AudioListener.volume = 0f;
                try
                {
                    if (FMODUnity.RuntimeManager.IsInitialized)
                        FMODUnity.RuntimeManager.GetBus("bus:/").setVolume(0f);
                }
                catch { /* banks not loaded yet; retried next tick */ }
            }

            LobbyPlayers.EnsureAll();
            ApplyPadSensitivity();
        }

        static SliderSettingItem _padSens;
        static bool _padSensLogged;
        static void ApplyPadSensitivity()
        {
            if (CoopConfig.PadSens <= 0f) return;
            if (_padSens == null)
                foreach (SliderSettingItem s in Resources.FindObjectsOfTypeAll<SliderSettingItem>())
                    if (s != null && s.key == "controllerSensitivity") { _padSens = s; break; }
            if (_padSens == null) return;
            float v = Mathf.Clamp(CoopConfig.PadSens, _padSens.min, _padSens.max);
            if (!_padSensLogged)
            {
                _padSensLogged = true;
                Plugin.Log.LogInfo($"Controller sensitivity: game {_padSens.value} (range {_padSens.min}-{_padSens.max}) -> {v}");
            }
            if (!Mathf.Approximately(_padSens.value, v)) _padSens.value = v;
        }

        void OnGUI()
        {
            if (SceneManager.GetActiveScene().name != MainMenuScene) return;
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.box) { fontSize = Mathf.Max(14, Screen.height / 40), alignment = TextAnchor.MiddleCenter, wordWrap = true };
                _style.normal.textColor = Color.white;
            }
            string text = CoopConfig.IsHost
                ? $"Split screen: you are Player 1 (host). Start a game and the other windows join automatically.\n{DeviceFilter.Summary}"
                : (_joining ? $"{CoopConfig.Name}: joining Player 1..." : $"{CoopConfig.Name}: waiting for Player 1 to start a game.\n{DeviceFilter.Summary}");
            float w = Screen.width * 0.6f, h = _style.fontSize * 4.5f;
            GUI.Box(new Rect((Screen.width - w) / 2f, Screen.height - h - 10f, w, h), text, _style);
        }
    }
}
