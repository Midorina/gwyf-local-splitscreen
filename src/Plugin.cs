using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace GwyfSplitScreen
{
    [BepInPlugin("midorina.gwyf.localsplitscreen", "Local Split Screen", "1.0.0")]
    public class Plugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;
        internal static Harmony Harmony;

        void Awake()
        {
            Log = Logger;
            CoopConfig.Load();
            if (!CoopConfig.Active)
            {
                Log.LogInfo("No --gwyf-role flag: split screen disabled, game runs unmodified.");
                return;
            }
            Log.LogInfo("Split screen co-op: " + CoopConfig.Describe());

            Harmony = new Harmony("midorina.gwyf.localsplitscreen");
            Patches.Apply(Harmony);

            var go = new GameObject("LocalSplitScreen");
            go.hideFlags = HideFlags.HideAndDontSave;
            DontDestroyOnLoad(go);
            go.AddComponent<CoopRunner>();
            go.AddComponent<DeviceFilter>();
            go.AddComponent<WindowLayout>();
        }
    }
}
