using System;
using System.Collections;
using System.IO;
using System.Reflection;
using BepInEx;
using UnityEngine;

namespace SeventysCameraSettingsMod
{
    [BepInPlugin(PluginInfo.GUID, PluginInfo.Name, PluginInfo.Version)]
    public class Plugin : BaseUnityPlugin
    {
        FlyCamera flyCamera;
        GameObject spectatorModel;
        bool initialized;
        bool loadingModel;
        Coroutine bootRoutine;
        Coroutine modelRoutine;

        void Awake()
        {
            ModConfig.Load();
            LckCameraGuard.Apply();
        }

        void OnEnable()
        {
            LckCameraGuard.Apply();
            if (bootRoutine == null)
            {
                bootRoutine = StartCoroutine(BootLoop());
            }
        }

        void OnDisable()
        {
            StopAllCoroutines();
            bootRoutine = null;
            modelRoutine = null;
            loadingModel = false;

            ModConfig.Flush();
            LckCameraGuard.Remove();
        }

        void OnDestroy()
        {
            LckCameraGuard.Remove();
        }

        void OnApplicationQuit()
        {
            ModConfig.Flush();
        }

        void Update()
        {
            ModConfig.Tick();
        }

        IEnumerator BootLoop()
        {
            while (true)
            {
                if (!initialized && CanInitialize())
                {
                    initialized = true;
                    yield return new WaitForSeconds(1f);

                    try
                    {
                        Initialize();
                    }
                    catch (Exception ex)
                    {
                        Debug.LogError("[Seventy's Camera] Initialization failed: " + ex);
                    }

                    if (flyCamera == null)
                    {
                        initialized = false;
                    }
                }
                else if (initialized && flyCamera == null)
                {
                    // The scene camera was replaced or destroyed; wait for the
                    // replacement and wire the mod up again.
                    initialized = false;
                }

                yield return new WaitForSeconds(2f);
            }
        }

        bool CanInitialize()
        {
            return GorillaTagger.Instance != null
                && GorillaTagger.Instance.offlineVRRig != null
                && Camera.main != null
                && FindShoulderCamera() != null;
        }

        void Initialize()
        {
            Camera shoulderCamera = FindShoulderCamera();
            if (shoulderCamera == null || Camera.main == null)
            {
                return;
            }

            // The shoulder camera ships disabled until the social camera is
            // equipped; the mod drives it directly, so wake it up first.
            if (!shoulderCamera.gameObject.activeSelf)
            {
                shoulderCamera.gameObject.SetActive(true);
            }
            shoulderCamera.enabled = true;

            DisableCinemachineRig(shoulderCamera);

            // Same rig setup the original mod used: tuck the shoulder camera
            // under the main camera so it inherits head motion, then let
            // FlyCamera take over.
            Transform shoulder = shoulderCamera.transform;
            if (shoulder.parent != Camera.main.transform)
            {
                shoulder.SetParent(Camera.main.transform, true);
            }

            flyCamera = shoulder.GetComponent<FlyCamera>();
            if (flyCamera == null)
            {
                flyCamera = shoulder.gameObject.AddComponent<FlyCamera>();
            }
            flyCamera.enabled = true;
            Logger.LogInfo("Camera hook attached to scene Shoulder Camera.");

            ApplySettings();

            if (spectatorModel == null && !loadingModel)
            {
                modelRoutine = StartCoroutine(LoadSpectatorModel());
            }

            try
            {
                if (CameraUI.Instance == null)
                {
                    CameraUI.Create(flyCamera);
                }
                else
                {
                    CameraUI.Instance.Bind(flyCamera);
                }
            }
            catch (Exception ex)
            {
                // A broken panel must never take the camera down with it.
                Debug.LogError("[Seventy's Camera] Settings panel failed to build: " + ex);
            }
        }

        void ApplySettings()
        {
            ModSettingsData data = ModConfig.Data;
            flyCamera.moveSpeed = data.moveSpeed;
            flyCamera.rotationSpeed = data.rotationSpeed;
            flyCamera.nearClip = data.nearClip;
            flyCamera.smoothing = data.smoothing;
            flyCamera.rotationSmoothing = data.rotationSmoothing;
            flyCamera.timeScale = data.timeScale;
            flyCamera.lookAtTarget = data.lookAt;
            flyCamera.arenaMode = data.arena;
            flyCamera.showModel = data.showModel;
            flyCamera.rollLock = data.rollLock;
        }

        Camera FindShoulderCamera()
        {
            GorillaTagger tagger = GorillaTagger.Instance;
            if (tagger != null && tagger.thirdPersonCamera != null)
            {
                Camera direct = tagger.thirdPersonCamera.GetComponentInChildren<Camera>(true);
                if (direct != null)
                {
                    return direct;
                }
            }

            Camera[] cameras = Resources.FindObjectsOfTypeAll<Camera>();
            for (int i = 0; i < cameras.Length; i++)
            {
                Camera camera = cameras[i];
                if (camera != null && camera.gameObject.name == "Shoulder Camera" && camera.gameObject.scene.IsValid())
                {
                    return camera;
                }
            }
            return null;
        }

        static void DisableCinemachineRig(Camera shoulderCamera)
        {
            if (shoulderCamera != null)
            {
                Behaviour[] behaviours = shoulderCamera.GetComponentsInChildren<Behaviour>(true);
                for (int i = 0; i < behaviours.Length; i++)
                {
                    Behaviour behaviour = behaviours[i];
                    if (behaviour != null && behaviour.GetType().FullName == "Unity.Cinemachine.CinemachineBrain")
                    {
                        behaviour.enabled = false;
                    }
                }
            }

            Transform[] transforms = Resources.FindObjectsOfTypeAll<Transform>();
            for (int i = 0; i < transforms.Length; i++)
            {
                Transform transform = transforms[i];
                if (transform != null && transform.name == "CM vcam1" && transform.gameObject.scene.IsValid())
                {
                    transform.gameObject.SetActive(false);
                }
            }
        }

        IEnumerator LoadSpectatorModel()
        {
            loadingModel = true;

            // Give the game a beat to finish wiring the player rig before the
            // bundle work happens.
            yield return new WaitForSeconds(0.5f);

            Stream stream = null;
            AssetBundle bundle = null;
            GameObject prefab = null;

            try
            {
                stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("SeventysCameraSettingsMod.Assets.scsm");
                if (stream != null)
                {
                    // The bundle is ~700 KB, so this stays on the main thread;
                    // a synchronous load keeps every failure inside a catch
                    // instead of dying inside an async request.
                    bundle = AssetBundle.LoadFromStream(stream);
                }
            }
            catch (Exception ex)
            {
                bundle = null;
                Debug.LogWarning("[Seventy's Camera] UI bundle could not be opened: " + ex.Message);
            }

            if (bundle != null)
            {
                try
                {
                    prefab = bundle.LoadAsset<GameObject>("GorilaSpectator");
                }
                catch (Exception ex)
                {
                    prefab = null;
                    Debug.LogWarning("[Seventy's Camera] Spectator model missing from bundle: " + ex.Message);
                }
            }

            if (prefab != null && flyCamera != null && spectatorModel == null)
            {
                try
                {
                    spectatorModel = Instantiate(prefab);
                }
                catch (Exception ex)
                {
                    spectatorModel = null;
                    Debug.LogWarning("[Seventy's Camera] Spectator model could not be instantiated: " + ex.Message);
                }

                if (spectatorModel != null)
                {
                    spectatorModel.name = "SCSM Spectator Model";
                    spectatorModel.transform.SetParent(flyCamera.transform, false);
                    spectatorModel.transform.localPosition = Vector3.zero;
                    spectatorModel.transform.localScale = new Vector3(0.2f, 0.2f, 0.2f);
                    flyCamera.model = spectatorModel;
                    flyCamera.showModel = ModConfig.Data.showModel;
                }
            }

            if (stream != null)
            {
                stream.Dispose();
            }

            loadingModel = false;
            modelRoutine = null;
        }
    }
}
