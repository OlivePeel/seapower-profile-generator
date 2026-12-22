using System;
using AnchorChain;
using HarmonyLib;
using UnityEngine;

namespace SeaPowerProfileGenerator
{
    [ACPlugin("io.github.seapower.profilegenerator", "Profile Generator", "1.1.0")]
    public class ProfileGeneratorPlugin : IAnchorChainMod
    {
        public const string HarmonyId = "io.github.seapower.profilegenerator";

        public void TriggerEntryPoint()
        {
            try
            {
                var harmony = new Harmony(HarmonyId);
                harmony.PatchAll();

                var go = new GameObject("ProfileGenerator_Overlay");
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.hideFlags = HideFlags.HideAndDontSave;
                go.AddComponent<ProfileGeneratorOverlay>();

                Debug.Log("[ProfileGenerator] Loaded successfully! Press Ctrl+Shift+P in-game to open the Profile Generator window, or use 'save_profile <ini_name>' in console.");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[ProfileGenerator] Failed to initialize: {ex}");
            }
        }
    }
}
