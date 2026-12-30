using System.Collections.Generic;
using GorillaNetworking;
using Photon.Pun;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace SeventysCameraSettingsMod
{
    /// <summary>Where the camera parks when it casts to a player.</summary>
    public enum CastMode
    {
        Body,
        Head
    }

    /// <summary>
    /// Camera controller for the game's spectator "Shoulder Camera".
    /// The movement, FOV, rotation, waypoint, spectate and arena logic below is
    /// carried over from the original mod unchanged; this version only removes
    /// the old UI plumbing, reads its values from fields instead of scene
    /// sliders, and adds an optional horizon roll lock.
    /// </summary>
    public class FlyCamera : MonoBehaviour
    {
        // Normalized 0..1 values, same ranges as the original UI sliders.
        public float moveSpeed = 0.13f;
        public float rotationSpeed = 0.664f;
        public float nearClip = 0.13f;
        public float smoothing = 0.739f;
        public float rotationSmoothing = 0.739f;

        /// <summary>Position smoothing, old code: raw slider value divided by 10.</summary>
        float NormalSmoothingFactor => smoothing * 0.1f;

        /// <summary>Rotation smoothing, same mapping as normal smoothing had in
        /// the previous build: slider 0..1 maps onto 0.02..0.2.</summary>
        float RotationSmoothingFactor
        {
            get { return Mathf.Lerp(0.02f, 0.2f, Mathf.Clamp01(rotationSmoothing)); }
        }

        public bool lookAtTarget;
        public bool arenaMode;
        public bool showModel = true;
        public bool rollLock;
        public float timeScale = 1f;

        public GameObject model;
        public Transform trackTarget;

        public bool Freecam { get { return freecam; } }
        public bool FirstPerson { get { return firstPerson; } }
        public bool FreecamAllowed { get { return allowedToFreecam; } }
        public float FieldOfView { get { return fov; } }

        const float MoveSpeedScale = 5f;
        const float RotationSpeedScale = 150f;
        static readonly Vector3 ShoulderLocalOffset = new Vector3(0.2412f, 0.4459f, -1.6936f);

        float mainSpeed = 10.0f;
        float shiftAdd = 20f;
        float maxShift = 100f;
        float totalRun = 1.0f;

        Vector2 rotation = Vector2.zero;
        Camera shoulderCamera;
        float fov;
        float defaultFov;
        bool freecam;
        bool firstPerson;
        public bool allowedToMove = true;
        bool allowedToFreecam = true;
        VRRig rig;
        Transform playerToTrackArenaMode;
        Camera mainCamera;

        // Casting state. `casting` survives the target being destroyed so
        // ValidateCast can release the parent instead of leaving the camera
        // floating in the scene attached to a dead transform.
        VRRig castRig;
        CastMode castMode;
        bool casting;
        float lastRigScan;
        readonly List<VRRig> rigBuffer = new List<VRRig>(12);

        bool isInWayPointMode;
        int currentWaypointIndex;

        public List<Transform> points = new List<Transform>();

        float arenaCameraSwitchCoolDown = 5f;
        float arenaCameraSwitchNextSwitch;

        void Start()
        {
            shoulderCamera = GetComponent<Camera>();
            mainCamera = Camera.main;

            // Capture the game's own lens before applying anything saved, so
            // "Reset FOV" always returns to the stock view rather than the
            // last value this mod wrote.
            defaultFov = Mathf.Clamp(shoulderCamera != null ? shoulderCamera.fieldOfView : 90f, 5f, 165f);

            float savedFov = ModConfig.Data.fov;
            if (savedFov > 1f)
            {
                fov = Mathf.Clamp(savedFov, 5f, 165f);
            }
            else
            {
                fov = defaultFov;
                ModConfig.Data.fov = fov;
                ModConfig.MarkDirty();
            }

            if (shoulderCamera != null)
            {
                shoulderCamera.fieldOfView = fov;
            }

            if (GorillaTagger.Instance != null)
            {
                rig = GorillaTagger.Instance.offlineVRRig;
            }
        }

        // ------------------------------------------------------------------
        // Rotation / perspective helpers
        // ------------------------------------------------------------------

        public void ResetRotation()
        {
            rotation = Vector2.zero;
            LeanTween.rotateLocal(gameObject, Vector3.zero, 0.3f);
        }

        public void ResetFov()
        {
            fov = defaultFov;
            ModConfig.Data.fov = fov;
            ModConfig.MarkDirty();
        }

        public void SetFov(float value)
        {
            fov = Mathf.Clamp(value, 5f, 165f);
            ModConfig.Data.fov = fov;
            ModConfig.MarkDirty();
        }

        public void SetTrackTarget(Transform target)
        {
            playerToTrackArenaMode = target;
            trackTarget = target;
        }

        public void SetWaypointMode(bool enabled)
        {
            if (!enabled || points.Count == 0)
            {
                isInWayPointMode = false;
                return;
            }
            currentWaypointIndex = 0;
            isInWayPointMode = true;
        }

        public bool WaypointMode
        {
            get { return isInWayPointMode; }
            set { SetWaypointMode(value); }
        }

        // ------------------------------------------------------------------
        // Spectating
        // ------------------------------------------------------------------

        /// <summary>
        /// Every remote rig currently in the room, in hierarchy order, with the
        /// local rig and dead entries filtered out. The list is reused every
        /// call, so read it and let it go; do not hold onto it across frames.
        /// </summary>
        public List<VRRig> SpectatableRigs
        {
            get
            {
                rigBuffer.Clear();

                VRRig local = GorillaTagger.Instance != null ? GorillaTagger.Instance.offlineVRRig : null;

                if (GorillaParent.instance != null)
                {
                    VRRig[] found = GorillaParent.instance.GetComponentsInChildren<VRRig>();
                    for (int i = 0; i < found.Length; i++)
                    {
                        AddSpectatable(found[i], local);
                    }
                }

                // If the parent hierarchy ever changes shape, fall back to a
                // scene-wide scan so the list keeps working. Gated because it
                // is O(all objects) and the hotkey path hits this property.
                if (rigBuffer.Count == 0 && Time.unscaledTime - lastRigScan > 1f)
                {
                    lastRigScan = Time.unscaledTime;
                    VRRig[] loose = Object.FindObjectsOfType<VRRig>();
                    for (int i = 0; i < loose.Length; i++)
                    {
                        AddSpectatable(loose[i], local);
                    }
                }

                return rigBuffer;
            }
        }

        void AddSpectatable(VRRig candidate, VRRig local)
        {
            if (candidate == null || candidate == local || candidate.isOfflineVRRig)
            {
                return;
            }
            if (!candidate.gameObject.activeInHierarchy || !candidate.gameObject.scene.IsValid())
            {
                return;
            }
            if (candidate.head == null || candidate.head.rigTarget == null)
            {
                return;
            }
            if (rigBuffer.Contains(candidate))
            {
                return;
            }
            rigBuffer.Add(candidate);
        }

        public bool IsCasting { get { return casting; } }
        public VRRig CastTarget { get { return castRig; } }
        public CastMode CastedMode { get { return castMode; } }

        /// <summary>
        /// Attaches the camera to <paramref name="target"/> and flies it to the
        /// matching offset. Any other camera state that owns the parent is
        /// dropped first, otherwise the first-person branch re-parents to the
        /// local rig every frame and the cast silently undoes itself.
        /// </summary>
        public bool CastRig(VRRig target, CastMode mode)
        {
            if (target == null || !target.gameObject.activeInHierarchy)
            {
                return false;
            }

            Transform anchor = target.transform;
            Vector3 offset = new Vector3(-0.263f, 2.1212f, -2.4989f);

            if (mode == CastMode.Head)
            {
                if (target.head == null || target.head.rigTarget == null)
                {
                    return false;
                }
                anchor = target.head.rigTarget;
                offset = new Vector3(0f, 0.12f, 0f);
            }

            firstPerson = false;
            freecam = false;
            isInWayPointMode = false;
            allowedToMove = true;

            castRig = target;
            castMode = mode;
            casting = true;

            // worldPositionStays: the camera keeps its spot, then travels to
            // the player instead of teleporting into their lap.
            transform.SetParent(anchor, true);
            transform.localEulerAngles = Vector3.zero;

            // A second cast inside the travel window would otherwise leave two
            // position tweens fighting over the transform.
            LeanTween.cancel(gameObject);
            LeanTween.moveLocal(gameObject, offset, 0.45f).setEaseOutCubic();

            playerToTrackArenaMode = target.transform;
            trackTarget = target.transform;
            return true;
        }

        /// <summary>Casts by position in <see cref="SpectatableRigs"/>.</summary>
        public bool CastByIndex(int zeroBasedIndex, CastMode mode)
        {
            List<VRRig> rigs = SpectatableRigs;
            if (zeroBasedIndex < 0 || zeroBasedIndex >= rigs.Count)
            {
                return false;
            }
            return CastRig(rigs[zeroBasedIndex], mode);
        }

        public void ReleaseCast()
        {
            casting = false;
            castRig = null;

            if (firstPerson || freecam)
            {
                return;
            }

            AttachToMainCamera();
        }

        void AttachToMainCamera()
        {
            if (mainCamera == null)
            {
                mainCamera = Camera.main;
            }

            if (mainCamera == null)
            {
                transform.SetParent(null, true);
                return;
            }

            transform.SetParent(mainCamera.transform, false);
            transform.localPosition = ShoulderLocalOffset;
            transform.localEulerAngles = Vector3.zero;
        }

        void ValidateCast()
        {
            if (!casting)
            {
                return;
            }

            if (castRig == null || !castRig.gameObject.activeInHierarchy)
            {
                ReleaseCast();
            }
        }

        void LatchOnToPlayer(int playerToWatch)
        {
            if (arenaMode)
            {
                return;
            }

            CastByIndex(playerToWatch, CastMode.Body);
        }

        void LatchOnToPlayerHead(int playerToWatch)
        {
            if (arenaMode)
            {
                return;
            }

            CastByIndex(playerToWatch, CastMode.Head);
        }

        void PlayerToTrackArenaMode(int playerToTrack)
        {
            List<VRRig> rigs = SpectatableRigs;
            if (playerToTrack < 0 || playerToTrack >= rigs.Count)
            {
                return;
            }

            VRRig rig = rigs[playerToTrack];
            if (rig == null || rig.head == null || rig.head.rigTarget == null)
            {
                return;
            }

            playerToTrackArenaMode = rig.head.rigTarget;
            trackTarget = rig.head.rigTarget;
        }

        // ------------------------------------------------------------------
        // Update
        // ------------------------------------------------------------------

        void Update()
        {
            bool typing = CameraUI.IsTyping;

            if (mainCamera == null)
            {
                mainCamera = Camera.main;
            }

            if (shoulderCamera != null)
            {
                shoulderCamera.nearClipPlane = Mathf.Clamp(nearClip / 2f, 0.01f, 3f);
            }

            if (rig == null && GorillaTagger.Instance != null)
            {
                rig = GorillaTagger.Instance.offlineVRRig;
            }

            if (!typing)
            {
                HandleHotkeys();
            }

            UpdateFov(typing);
            UpdateWaypoints(typing);
            ValidateCast();

            if (model != null && model.activeSelf != showModel)
            {
                model.SetActive(showModel);
            }

            if (arenaMode && allowedToFreecam)
            {
                ArenaUpdate();
            }

            if (GorillaNetworking.PhotonNetworkController.Instance != null)
            {
                GorillaNetworking.PhotonNetworkController.Instance.disableAFKKick = true;
            }
        }

        void HandleHotkeys()
        {
            if (firstPerson)
            {
                if (mainCamera == null)
                {
                    mainCamera = Camera.main;
                }

                if (rig == null && GorillaTagger.Instance != null)
                {
                    rig = GorillaTagger.Instance.offlineVRRig;
                }

                if (rig != null && rig.playerOffsetTransform != null && transform.parent != rig.playerOffsetTransform)
                {
                    transform.SetParent(rig.playerOffsetTransform);
                }

                if (mainCamera != null)
                {
                    transform.position = mainCamera.transform.position;
                    transform.rotation = Quaternion.Lerp(transform.rotation, mainCamera.transform.rotation, smoothing * 1.6f);
                }
            }
            else
            {
                allowedToMove = true;
            }

            if (Keyboard.current == null)
            {
                return;
            }

            // 1-9 cast to that player, SHIFT casts to the head, CTRL retargets
            // the arena camera. Indices are zero-based here: the original
            // passed the literal key number into the rig array, so key 1
            // landed on the second player and the first one was unreachable.
            for (int i = 0; i < 9; i++)
            {
                KeyControl digit = DigitKey(i + 1);
                if (digit == null || !digit.wasPressedThisFrame)
                {
                    continue;
                }

                if (Keyboard.current.leftCtrlKey.isPressed)
                {
                    PlayerToTrackArenaMode(i);
                }
                else if (Keyboard.current.shiftKey.isPressed)
                {
                    LatchOnToPlayerHead(i);
                }
                else
                {
                    LatchOnToPlayer(i);
                }
            }

            if (Keyboard.current.digit0Key.wasPressedThisFrame && !Keyboard.current.shiftKey.isPressed && !Keyboard.current.leftCtrlKey.isPressed)
            {
                ReleaseCast();
                transform.SetParent(null);
                firstPerson = true;
            }

            if (playerToTrackArenaMode == null && mainCamera != null)
            {
                playerToTrackArenaMode = mainCamera.transform;
            }

            if (lookAtTarget && !firstPerson && playerToTrackArenaMode != null)
            {
                Vector3 lookDirection = playerToTrackArenaMode.transform.position - transform.position;
                lookDirection.Normalize();
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(lookDirection), smoothing);
            }

            if (Keyboard.current.enterKey.wasPressedThisFrame)
            {
                firstPerson = !firstPerson;
                if (firstPerson)
                {
                    // First person owns the parent, so a cast has to let go.
                    ReleaseCast();
                }
                else
                {
                    AttachToMainCamera();
                }
            }

            if (Keyboard.current.zKey.isPressed)
            {
                rotation = Vector2.zero;
                LeanTween.rotateLocal(gameObject, Vector3.zero, 0.3f);
            }

            if (Keyboard.current.pKey.wasPressedThisFrame)
            {
                NewPoint();
            }

            if (Keyboard.current.iKey.isPressed)
            {
                DeletePoints();
            }

            if (Keyboard.current.oKey.wasPressedThisFrame)
            {
                SetWaypointMode(!isInWayPointMode);
            }

            UpdateMovement();
            UpdateKeyRotation();
            UpdateFreecamToggle();
        }

        void UpdateFov(bool typing)
        {
            if (!typing && !CameraUI.IsPointerOverUI && Mouse.current != null)
            {
                Vector2 scroll = Mouse.current.scroll.ReadValue();
                if (scroll.y < 0f)
                {
                    fov += 5f;
                    fov = Mathf.Clamp(fov, 5f, 165f);
                    ModConfig.Data.fov = fov;
                    ModConfig.MarkDirty();
                }
                else if (scroll.y > 0f)
                {
                    fov -= 5f;
                    fov = Mathf.Clamp(fov, 5f, 165f);
                    ModConfig.Data.fov = fov;
                    ModConfig.MarkDirty();
                }
            }

            if (shoulderCamera != null)
            {
                shoulderCamera.fieldOfView = Mathf.Lerp(shoulderCamera.fieldOfView, fov, 0.08f);
            }
        }

        void UpdateMovement()
        {
            if (!allowedToMove || firstPerson)
            {
                return;
            }

            Vector3 p = GetBaseInput();
            if (p.sqrMagnitude <= 0f)
            {
                return;
            }

            if (Keyboard.current.leftShiftKey.isPressed)
            {
                totalRun += Time.deltaTime;
                p = p * totalRun * shiftAdd;
                p.x = Mathf.Clamp(p.x, -maxShift, maxShift);
                p.y = Mathf.Clamp(p.y, -maxShift, maxShift);
                p.z = Mathf.Clamp(p.z, -maxShift, maxShift);
            }
            else
            {
                totalRun = Mathf.Clamp(totalRun * 0.5f, 1f, 1000f);
                p = p * mainSpeed;
            }

            p = p * Time.deltaTime;
            transform.Translate(p);
        }

        void UpdateKeyRotation()
        {
            if (Keyboard.current == null)
            {
                return;
            }

            float speed = rotationSpeed * RotationSpeedScale * timeScale;

            if (Keyboard.current.leftArrowKey.isPressed)
            {
                rotation.y -= speed * Time.deltaTime;
                transform.localEulerAngles = rotation;
            }
            if (Keyboard.current.rightArrowKey.isPressed)
            {
                rotation.y += speed * Time.deltaTime;
                transform.localEulerAngles = rotation;
            }
            if (Keyboard.current.upArrowKey.isPressed)
            {
                rotation.x -= speed * Time.deltaTime;
                transform.localEulerAngles = rotation;
            }
            if (Keyboard.current.downArrowKey.isPressed)
            {
                rotation.x += speed * Time.deltaTime;
                transform.localEulerAngles = rotation;
            }
        }

        void UpdateFreecamToggle()
        {
            if (PhotonNetwork.CurrentRoom != null)
            {
                allowedToFreecam = !PhotonNetwork.CurrentRoom.IsVisible;
            }

            if (allowedToFreecam)
            {
                if (Keyboard.current.f1Key.wasPressedThisFrame)
                {
                    freecam = !freecam;
                    ApplyFreecamState();
                }
            }
            else if (transform.parent == null && !firstPerson)
            {
                AttachToMainCamera();
            }
        }

        void ApplyFreecamState()
        {
            if (!freecam)
            {
                AttachToMainCamera();
            }
            else
            {
                transform.SetParent(null, true);
                Vector3 euler = transform.localEulerAngles;
                transform.localEulerAngles = new Vector3(euler.x, euler.y, 0f);
            }
        }

        void UpdateWaypoints(bool typing)
        {
            if (typing || !isInWayPointMode)
            {
                return;
            }

            if (points.Count == 0)
            {
                isInWayPointMode = false;
                return;
            }

            currentWaypointIndex = Mathf.Clamp(currentWaypointIndex, 0, points.Count - 1);
            Transform point = points[currentWaypointIndex];
            if (point == null)
            {
                points.RemoveAt(currentWaypointIndex);
                return;
            }

            if (Vector3.Distance(transform.position, point.position) < 1f)
            {
                currentWaypointIndex = (currentWaypointIndex + 1) % points.Count;
            }
            else
            {
                transform.position = Vector3.MoveTowards(transform.position, point.position, 0.2f);
                transform.rotation = Quaternion.Slerp(transform.rotation, point.rotation, Time.deltaTime);
            }
        }

        void NewPoint()
        {
            if (!freecam)
            {
                return;
            }

            GameObject point = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            point.name = "SCSM Waypoint " + (points.Count + 1);
            point.transform.position = transform.position;
            point.transform.rotation = transform.rotation;
            SphereCollider collider = point.GetComponent<SphereCollider>();
            if (collider != null)
            {
                collider.enabled = false;
            }
            point.AddComponent<Point>();
            points.Add(point.transform);
            currentWaypointIndex = 0;
        }

        void DeletePoints()
        {
            for (int i = points.Count - 1; i >= 0; i--)
            {
                if (points[i] != null)
                {
                    Destroy(points[i].gameObject);
                }
            }
            points.Clear();
            isInWayPointMode = false;
            currentWaypointIndex = 0;
        }

        void ArenaUpdate()
        {
            if (points.Count == 0)
            {
                return;
            }

            if (playerToTrackArenaMode == null && mainCamera != null)
            {
                playerToTrackArenaMode = mainCamera.transform;
            }
            if (playerToTrackArenaMode == null)
            {
                return;
            }

            float distanceToClosestEnemy = Mathf.Infinity;
            Point closestEnemy = null;
            for (int i = 0; i < points.Count; i++)
            {
                Transform pointTransform = points[i];
                if (pointTransform == null)
                {
                    continue;
                }

                Point point = pointTransform.GetComponent<Point>();
                if (point == null)
                {
                    continue;
                }

                float distanceToEnemy = (pointTransform.position - playerToTrackArenaMode.position).sqrMagnitude;
                if (distanceToEnemy < distanceToClosestEnemy)
                {
                    distanceToClosestEnemy = distanceToEnemy;
                    closestEnemy = point;
                }
            }

            if (closestEnemy != null && transform.position != closestEnemy.transform.position && Time.time > arenaCameraSwitchNextSwitch)
            {
                transform.position = closestEnemy.transform.position;
                arenaCameraSwitchNextSwitch = Time.time + arenaCameraSwitchCoolDown;
            }
        }

        // ------------------------------------------------------------------
        // Movement input
        // ------------------------------------------------------------------

        static KeyControl DigitKey(int number)
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return null;
            }

            switch (number)
            {
                case 1: return keyboard.digit1Key;
                case 2: return keyboard.digit2Key;
                case 3: return keyboard.digit3Key;
                case 4: return keyboard.digit4Key;
                case 5: return keyboard.digit5Key;
                case 6: return keyboard.digit6Key;
                case 7: return keyboard.digit7Key;
                case 8: return keyboard.digit8Key;
                case 9: return keyboard.digit9Key;
                default: return null;
            }
        }

        Vector3 GetBaseInput()
        {
            Vector3 velocity = new Vector3();
            if (Keyboard.current == null)
            {
                return velocity;
            }

            float speed = moveSpeed * MoveSpeedScale * timeScale;
            if (Keyboard.current.wKey.isPressed) velocity += new Vector3(0, 0, speed);
            if (Keyboard.current.sKey.isPressed) velocity += new Vector3(0, 0, -speed);
            if (Keyboard.current.aKey.isPressed) velocity += new Vector3(-speed, 0, 0);
            if (Keyboard.current.dKey.isPressed) velocity += new Vector3(speed, 0, 0);
            if (Keyboard.current.leftCtrlKey.isPressed) velocity += new Vector3(0, -0.5f * speed, 0);
            if (Keyboard.current.spaceKey.isPressed) velocity += new Vector3(0, 0.5f * speed, 0);
            return velocity;
        }

        // ------------------------------------------------------------------
        // Roll lock
        // ------------------------------------------------------------------

        void LateUpdate()
        {
            if (!rollLock)
            {
                return;
            }

            // Keeps pitch and yaw from the parent (head, rig or free fly), but
            // cancels inherited roll so the horizon stays level in every view,
            // first person included. Applied after the camera's own Update so
            // it never fights the movement, look-at or first-person lerps.
            Vector3 euler = transform.eulerAngles;
            transform.rotation = Quaternion.Euler(euler.x, euler.y, 0f);
        }

        void OnDestroy()
        {
            // Waypoints are scene objects created by this camera; do not leave
            // orphans behind if the camera rig is torn down and rebuilt.
            for (int i = points.Count - 1; i >= 0; i--)
            {
                if (points[i] != null)
                {
                    Destroy(points[i].gameObject);
                }
            }
            points.Clear();
        }
    }

    public class Point : MonoBehaviour
    {
    }
}
