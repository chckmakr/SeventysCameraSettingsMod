using System;
using System.IO;
using BepInEx;
using UnityEngine;

namespace SeventysCameraSettingsMod
{
    [Serializable]
    public class ModSettingsData
    {
        public int version = 1;

        // 0 means "not captured yet"; FlyCamera replaces it with the game's
        // actual starting FOV on first launch.
        public float fov = 0f;

        public float moveSpeed = 0.13f;
        public float rotationSpeed = 0.664f;
        public float nearClip = 0.13f;
        public float smoothing = 0.739f;
        public float rotationSmoothing = 0.739f;
        public float timeScale = 1f;

        public bool lookAt = false;
        public bool arena = false;
        public bool showModel = true;
        public bool rollLock = false;

        public bool uiVisible = true;
        public float windowX = -28f;
        public float windowY = 0f;

        public string roomCode = "";
        public string trackTarget = "Player";
    }

    /// <summary>
    /// Small JSON-backed settings store. Every UI/camera change calls
    /// MarkDirty(); the file is written once the user has stopped changing
    /// things for a moment, so dragging a slider never spams the disk.
    /// </summary>
    public static class ModConfig
    {
        public static ModSettingsData Data { get; private set; } = new ModSettingsData();
        public static event Action Saved;

        const float SaveDelay = 0.75f;
        static bool dirty;
        static float lastChange;

        public static string FilePath
        {
            get { return Path.Combine(Paths.ConfigPath, "SeventysCameraSettingsMod.json"); }
        }

        public static void Load()
        {
            try
            {
                if (!File.Exists(FilePath))
                {
                    Data = new ModSettingsData();
                    return;
                }

                string json = File.ReadAllText(FilePath);
                ModSettingsData loaded = JsonUtility.FromJson<ModSettingsData>(json);
                if (loaded == null || loaded.version != 1)
                {
                    Data = new ModSettingsData();
                    return;
                }

                Sanitize(loaded);
                Data = loaded;
            }
            catch
            {
                // A broken or unreadable config must never keep the mod from
                // starting; fall back to defaults and overwrite on next change.
                Data = new ModSettingsData();
            }
        }

        static void Sanitize(ModSettingsData data)
        {
            data.fov = (float.IsNaN(data.fov) || float.IsInfinity(data.fov) || data.fov <= 1f)
                ? 0f
                : Mathf.Clamp(data.fov, 5f, 165f);
            data.moveSpeed = ClampFinite(data.moveSpeed, 0f, 1f, 0.13f);
            data.rotationSpeed = ClampFinite(data.rotationSpeed, 0f, 1f, 0.664f);
            data.nearClip = ClampFinite(data.nearClip, 0f, 1f, 0.13f);
            data.smoothing = ClampFinite(data.smoothing, 0f, 1f, 0.739f);
            data.rotationSmoothing = ClampFinite(data.rotationSmoothing, 0f, 1f, 0.739f);
            data.timeScale = ClampFinite(data.timeScale, 0.01f, 10f, 1f);
            data.windowX = ClampFinite(data.windowX, -4000f, 4000f, -28f);
            data.windowY = ClampFinite(data.windowY, -4000f, 4000f, 0f);
            if (data.roomCode == null) data.roomCode = "";
            if (string.IsNullOrEmpty(data.trackTarget)) data.trackTarget = "Player";
        }

        static float ClampFinite(float value, float min, float max, float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return fallback;
            }
            return Mathf.Clamp(value, min, max);
        }

        public static void MarkDirty()
        {
            dirty = true;
            lastChange = Time.unscaledTime;
        }

        public static void Tick()
        {
            if (dirty && Time.unscaledTime - lastChange >= SaveDelay)
            {
                Flush();
            }
        }

        public static void Flush()
        {
            if (!dirty)
            {
                return;
            }

            try
            {
                Directory.CreateDirectory(Paths.ConfigPath);
                File.WriteAllText(FilePath, JsonUtility.ToJson(Data, true));
                dirty = false;
                Action handler = Saved;
                if (handler != null)
                {
                    handler();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Seventy's Camera] Could not save settings: " + ex.Message);
            }
        }
    }
}
