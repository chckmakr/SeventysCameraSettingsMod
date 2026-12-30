using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace SeventysCameraSettingsMod
{
    /// <summary>
    /// The current Gorilla Tag build ships Liv's LCK tablet with a
    /// MonitorOutputController component. Its Update copies the active LCK
    /// camera's position, rotation and field of view onto the game's Shoulder
    /// Camera every frame, its camera-state callback toggles the camera's
    /// CinemachineBrain and culling mask, and its OnDisable dereferences a
    /// shoulder camera it may never have found. This mod owns the Shoulder
    /// Camera, so every entry point of that controller is skipped while the
    /// plugin is enabled. Patching by name keeps the plugin loading even if a
    /// future game build renames or removes the component.
    /// </summary>
    internal static class LckCameraGuard
    {
        const string HarmonyId = PluginInfo.GUID + ".lckguard";

        static readonly string[] MethodsToSkip =
        {
            "Awake",
            "OnEnable",
            "Update",
            "OnDisable",
            "FindShoulderCamera",
            "TakeOverShoulderCamera",
            "RestoreShoulderCamera",
            "CameraStateChanged",
            "OnCameraModeChanged"
        };

        static Harmony harmony;
        static bool patched;
        static bool warnedMissing;

        public static void Apply()
        {
            if (patched)
            {
                return;
            }

            try
            {
                Type controllerType = typeof(GorillaTagger).Assembly.GetType("MonitorOutputController", false);
                if (controllerType == null)
                {
                    if (!warnedMissing)
                    {
                        warnedMissing = true;
                        Debug.LogWarning("[Seventy's Camera] MonitorOutputController not found in this game build; LCK guard skipped.");
                    }
                    return;
                }

                if (harmony == null)
                {
                    harmony = new Harmony(HarmonyId);
                }

                MethodInfo prefix = typeof(LckCameraGuard).GetMethod(nameof(SkipOriginal), BindingFlags.Static | BindingFlags.NonPublic);
                if (prefix == null)
                {
                    return;
                }

                HarmonyMethod prefixInfo = new HarmonyMethod(prefix);
                MethodInfo[] methods = controllerType.GetMethods(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);

                int applied = 0;
                for (int i = 0; i < MethodsToSkip.Length; i++)
                {
                    MethodInfo target = FindMethod(methods, MethodsToSkip[i]);
                    if (target == null)
                    {
                        continue;
                    }

                    harmony.Patch(target, prefix: prefixInfo);
                    applied++;
                }

                patched = true;
                Debug.Log("[Seventy's Camera] LCK camera guard active (" + applied + " patches).");
            }
            catch (Exception ex)
            {
                if (harmony != null)
                {
                    try
                    {
                        harmony.UnpatchSelf();
                    }
                    catch
                    {
                        // Best-effort rollback; the warning below carries the cause.
                    }
                }
                patched = false;
                Debug.LogWarning("[Seventy's Camera] LCK camera guard could not be installed: " + ex);
            }
        }

        public static void Remove()
        {
            if (!patched || harmony == null)
            {
                return;
            }

            try
            {
                harmony.UnpatchSelf();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Seventy's Camera] LCK camera guard cleanup failed: " + ex.Message);
            }
            patched = false;
        }

        static MethodInfo FindMethod(MethodInfo[] methods, string name)
        {
            for (int i = 0; i < methods.Length; i++)
            {
                if (methods[i].Name == name)
                {
                    return methods[i];
                }
            }
            return null;
        }

        static bool SkipOriginal()
        {
            return false;
        }
    }
}
