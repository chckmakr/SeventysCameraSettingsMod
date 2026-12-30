using System;
using GorillaNetworking;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace SeventysCameraSettingsMod
{
    /// <summary>
    /// Runtime-built settings panel. No asset bundles, no TMP, no UI frameworks;
    /// just UGUI objects created in code so it keeps working across game and
    /// Unity updates.
    /// </summary>
    public class CameraUI : MonoBehaviour
    {
        static readonly string[] TabNames = { "CAMERA", "CAST", "INFO", "ROOM", "HELP" };
        static DefaultInputActions uiActions;

        const float WindowWidth = 480f;
        const float WindowHeight = 760f;

        public static CameraUI Instance { get; private set; }

        public static bool IsTyping
        {
            get
            {
                if (EventSystem.current == null)
                {
                    return false;
                }

                GameObject selected = EventSystem.current.currentSelectedGameObject;
                if (selected == null)
                {
                    return false;
                }

                InputField field = selected.GetComponent<InputField>();
                return field != null && field.isFocused;
            }
        }

        public static bool IsPointerOverUI
        {
            get
            {
                if (EventSystem.current == null)
                {
                    return false;
                }
                return EventSystem.current.IsPointerOverGameObject();
            }
        }

        public static bool Visible
        {
            get { return Instance != null && Instance.visible; }
        }

        FlyCamera cameraController;
        Canvas canvas;
        CanvasScaler scaler;
        RectTransform canvasRect;
        RectTransform window;
        GameObject[] pages;
        TabItem[] tabItems;
        EventSystem eventSystem;
        GameObject ownedEventSystemObject;
        bool ownsEventSystem;
        float eventCheckTimer;
        bool visible = true;

        Slider moveSlider;
        Slider rotationSlider;
        Slider nearClipSlider;
        Slider smoothingSlider;
        Slider rotationSmoothingSlider;
        Slider timeScaleSlider;
        Text moveValue;
        Text rotationValue;
        Text nearClipValue;
        Text smoothingValue;
        Text rotationSmoothingValue;
        Text timeScaleValue;

        PillToggle lookAtToggle;
        PillToggle arenaToggle;
        PillToggle modelToggle;
        PillToggle rollLockToggle;

        Text saveLabel;
        float saveFlashUntil;

        Text[] infoValues;
        Text freecamChip;
        Text firstPersonChip;
        Text infoRoomNote;
        Text infoWaypointNote;

        InputField roomInput;
        InputField trackInput;
        Text roomStatus;
        Text trackStatus;
        Text roomStateFreecam;
        Text roomStateTarget;

        float infoTimer;

        const int CastRowCount = 12;
        PlayerRow[] castRows;
        Text castCount;
        Text castStatus;
        int selectedCast = -1;
        float castTimer;
        bool castPageOpen;

        // ------------------------------------------------------------------
        // Lifecycle
        // ------------------------------------------------------------------

        public static CameraUI Create(FlyCamera fly)
        {
            if (Instance != null)
            {
                Instance.Bind(fly);
                return Instance;
            }

            GameObject root = new GameObject("Seventy's Camera UI");
            DontDestroyOnLoad(root);
            CameraUI ui = root.AddComponent<CameraUI>();
            ui.cameraController = fly;
            ui.Build();
            Instance = ui;
            ui.Bind(fly);
            ui.SetVisible(ModConfig.Data.uiVisible);
            return ui;
        }

        public void Bind(FlyCamera fly)
        {
            cameraController = fly;
            SyncFromConfig();
        }

        void OnDestroy()
        {
            ModConfig.Saved -= OnSettingsSaved;
            if (Instance == this)
            {
                Instance = null;
            }
        }

        void OnSettingsSaved()
        {
            saveFlashUntil = Time.unscaledTime + 1.6f;
        }

        void Update()
        {
            if (!IsTyping && Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame)
            {
                SetVisible(!visible);
            }

            if (visible)
            {
                // The panel needs a usable pointer. The game's own menus also
                // run on the same desktop cursor, so this only runs while the
                // window is open and never re-locks the cursor on hide.
                Cursor.visible = true;
                if (Cursor.lockState == CursorLockMode.Locked)
                {
                    Cursor.lockState = CursorLockMode.None;
                }

                if (ownsEventSystem && EventSystem.current == null)
                {
                    EventSystem.current = eventSystem;
                }

                eventCheckTimer -= Time.unscaledDeltaTime;
                if (ownsEventSystem && eventCheckTimer <= 0f)
                {
                    eventCheckTimer = 2f;
                    AdoptGameEventSystem();
                }

                infoTimer -= Time.unscaledDeltaTime;
                if (infoTimer <= 0f)
                {
                    infoTimer = 0.1f;
                    RefreshInfo();
                }

                if (castPageOpen)
                {
                    castTimer -= Time.unscaledDeltaTime;
                    if (castTimer <= 0f)
                    {
                        castTimer = 0.4f;
                        RefreshCast();
                    }
                }
            }

            if (saveLabel != null)
            {
                bool flashing = Time.unscaledTime < saveFlashUntil;
                saveLabel.text = flashing ? "SAVED" : "AUTO-SAVE ON";
                saveLabel.color = flashing ? UiTheme.Good : UiTheme.Muted;
            }
        }

        public void SetVisible(bool value)
        {
            visible = value;
            if (window != null)
            {
                window.gameObject.SetActive(value);
            }

            if (value)
            {
                infoTimer = 0f;
                castTimer = 0f;
            }

            if (ModConfig.Data.uiVisible != value)
            {
                ModConfig.Data.uiVisible = value;
                ModConfig.MarkDirty();
            }
        }

        // ------------------------------------------------------------------
        // Build
        // ------------------------------------------------------------------

        void Build()
        {
            BuildCanvas();
            BuildEventSystem();

            window = UiFactory.Rect("Window", canvasRect);
            window.anchorMin = new Vector2(1f, 0.5f);
            window.anchorMax = new Vector2(1f, 0.5f);
            window.pivot = new Vector2(1f, 0.5f);
            window.sizeDelta = new Vector2(WindowWidth, WindowHeight);
            window.anchoredPosition = new Vector2(ModConfig.Data.windowX, ModConfig.Data.windowY);

            Image windowBackground = UiFactory.AddImage(window, UiTheme.Window, true, true);
            UiFactory.AddOutline(window, new Color(0f, 0f, 0f, 0.55f), 1.5f);

            BuildHeader();
            BuildTabs();
            BuildPages();
            BuildFooter();

            ModConfig.Saved += OnSettingsSaved;
            SelectTab(0);
        }

        void BuildCanvas()
        {
            GameObject canvasObject = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);

            canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;

            scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            scaler.referencePixelsPerUnit = 100f;

            canvasRect = canvasObject.GetComponent<RectTransform>();
        }

        void BuildEventSystem()
        {
            // Prefer whatever EventSystem the game already runs so the mod's
            // canvas shares its input module instead of stealing focus from
            // the game's own menus. Only build one when the scene has none.
            EventSystem existing = EventSystem.current;
            if (existing == null)
            {
                existing = FindObjectOfType<EventSystem>();
            }

            if (existing != null)
            {
                eventSystem = existing;
                ownsEventSystem = false;
                return;
            }

            GameObject eventObject = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            eventObject.transform.SetParent(transform, false);
            eventSystem = eventObject.GetComponent<EventSystem>();
            ownedEventSystemObject = eventObject;
            ownsEventSystem = true;

            InputSystemUIInputModule module = eventObject.GetComponent<InputSystemUIInputModule>();
            uiActions = new DefaultInputActions();
            uiActions.UI.Enable();

            module.point = InputActionReference.Create(uiActions.UI.Point);
            module.leftClick = InputActionReference.Create(uiActions.UI.Click);
            module.middleClick = InputActionReference.Create(uiActions.UI.MiddleClick);
            module.rightClick = InputActionReference.Create(uiActions.UI.RightClick);
            module.scrollWheel = InputActionReference.Create(uiActions.UI.ScrollWheel);
            module.move = InputActionReference.Create(uiActions.UI.Navigate);
            module.submit = InputActionReference.Create(uiActions.UI.Submit);
            module.cancel = InputActionReference.Create(uiActions.UI.Cancel);
            module.trackedDevicePosition = InputActionReference.Create(uiActions.UI.TrackedDevicePosition);
            module.trackedDeviceOrientation = InputActionReference.Create(uiActions.UI.TrackedDeviceOrientation);
        }

        /// <summary>
        /// If the game brings its own EventSystem up after the panel was built,
        /// hand input back to it so the game's menus keep working. Our canvas
        /// is still raycast by whatever EventSystem is current.
        /// </summary>
        void AdoptGameEventSystem()
        {
            EventSystem[] all = Resources.FindObjectsOfTypeAll<EventSystem>();
            for (int i = 0; i < all.Length; i++)
            {
                EventSystem candidate = all[i];
                if (candidate == null || candidate == eventSystem || !candidate.gameObject.scene.IsValid())
                {
                    continue;
                }

                if (!candidate.gameObject.activeInHierarchy)
                {
                    continue;
                }

                if (EventSystem.current == null || EventSystem.current == eventSystem)
                {
                    EventSystem.current = candidate;
                }

                eventSystem = candidate;
                ownsEventSystem = false;
                if (ownedEventSystemObject != null)
                {
                    // Leaving a second EventSystem running would double-process
                    // pointer input for the game and this panel.
                    ownedEventSystemObject.SetActive(false);
                    ownedEventSystemObject = null;
                }
                return;
            }
        }

        void BuildHeader()
        {
            RectTransform header = UiFactory.Rect("Header", window);
            UiFactory.TopRect(header, 0f, 0f, 0f, 62f);
            UiFactory.AddImage(header, Color.clear, false, true);

            WindowDrag drag = header.gameObject.AddComponent<WindowDrag>();
            drag.Window = window;
            drag.CanvasRect = canvasRect;
            drag.Canvas = canvas;

            RectTransform accent = UiFactory.Rect("Accent", header);
            UiFactory.TopLeft(accent, 20f, 17f, 4f, 28f);
            UiFactory.AddImage(accent, UiTheme.Accent, true, false);

            RectTransform titleRect = UiFactory.Rect("Title", header);
            UiFactory.TopLeft(titleRect, 34f, 11f, 300f, 24f);
            UiFactory.AddText(titleRect, "SEVENTY'S CAMERA", 18, UiTheme.Text, TextAnchor.MiddleLeft, false, FontStyle.Bold);

            RectTransform subtitleRect = UiFactory.Rect("Subtitle", header);
            UiFactory.TopLeft(subtitleRect, 34f, 33f, 300f, 16f);
            UiFactory.AddText(subtitleRect, "SPECTATOR SETTINGS", 9, UiTheme.Muted, TextAnchor.MiddleLeft);

            RectTransform versionRect = UiFactory.Rect("Version", header);
            UiFactory.TopRight(versionRect, 20f, 12f, 120f, 16f);
            UiFactory.AddText(versionRect, "v" + PluginInfo.Version, 9, UiTheme.Muted, TextAnchor.MiddleRight, true, FontStyle.Normal);

            RectTransform hintRect = UiFactory.Rect("HideHint", header);
            UiFactory.TopRight(hintRect, 20f, 30f, 150f, 16f);
            UiFactory.AddText(hintRect, "TAB TO HIDE", 9, UiTheme.Accent, TextAnchor.MiddleRight, false, FontStyle.Bold);

            RectTransform divider = UiFactory.Rect("HeaderLine", header);
            UiFactory.TopRect(divider, 0f, 61f, 0f, 1f);
            UiFactory.AddImage(divider, UiTheme.Border, false, false);
        }

        void BuildTabs()
        {
            RectTransform bar = UiFactory.Rect("Tabs", window);
            UiFactory.TopRect(bar, 14f, 62f, 14f, 48f);

            pages = new GameObject[TabNames.Length];
            tabItems = new TabItem[TabNames.Length];

            float gap = 4f;
            float totalWidth = WindowWidth - 28f;
            float tabWidth = (totalWidth - gap * (TabNames.Length - 1)) / TabNames.Length;

            for (int i = 0; i < TabNames.Length; i++)
            {
                RectTransform tab = UiFactory.Rect("Tab " + TabNames[i], bar);
                tab.anchorMin = new Vector2(0f, 0.5f);
                tab.anchorMax = new Vector2(0f, 0.5f);
                tab.pivot = new Vector2(0f, 0.5f);
                tab.sizeDelta = new Vector2(tabWidth, 34f);
                tab.anchoredPosition = new Vector2(i * (tabWidth + gap), 0f);

                Image background = UiFactory.AddImage(tab, Color.clear, true, true);
                RectTransform labelRect = UiFactory.Rect("Label", tab);
                UiFactory.Stretch(labelRect, 4f, 0f, 4f, 0f);
                Text label = UiFactory.AddText(labelRect, TabNames[i], 10, UiTheme.Muted, TextAnchor.MiddleCenter, false, FontStyle.Bold);

                TabItem item = tab.gameObject.AddComponent<TabItem>();
                item.Init(this, i, background, label);
                tabItems[i] = item;
            }
        }

        void BuildPages()
        {
            RectTransform content = UiFactory.Rect("Content", window);
            UiFactory.Stretch(content, 0f, 110f, 0f, 30f);

            for (int i = 0; i < pages.Length; i++)
            {
                RectTransform page = UiFactory.Rect("Page " + TabNames[i], content);
                UiFactory.Stretch(page);
                pages[i] = page.gameObject;
            }

            BuildSettingsPage(pages[0].GetComponent<RectTransform>());
            BuildCastPage(pages[1].GetComponent<RectTransform>());
            BuildInfoPage(pages[2].GetComponent<RectTransform>());
            BuildRoomPage(pages[3].GetComponent<RectTransform>());
            BuildHelpPage(pages[4].GetComponent<RectTransform>());
        }

        void BuildFooter()
        {
            RectTransform footer = UiFactory.Rect("Footer", window);
            UiFactory.Stretch(footer, 0f, 0f, 0f, 0f);
            footer.anchorMin = new Vector2(0f, 0f);
            footer.anchorMax = new Vector2(1f, 0f);
            footer.pivot = new Vector2(0.5f, 0f);
            footer.sizeDelta = new Vector2(0f, 30f);
            footer.anchoredPosition = Vector2.zero;

            RectTransform line = UiFactory.Rect("FooterLine", footer);
            line.anchorMin = new Vector2(0f, 1f);
            line.anchorMax = new Vector2(1f, 1f);
            line.pivot = new Vector2(0.5f, 1f);
            line.offsetMin = new Vector2(0f, 0f);
            line.offsetMax = new Vector2(0f, 1f);
            UiFactory.AddImage(line, UiTheme.Border, false, false);

            RectTransform brand = UiFactory.Rect("Brand", footer);
            UiFactory.TopLeft(brand, 22f, 7f, 300f, 16f);
            UiFactory.AddText(brand, "SEVENTY'S CAMERA SETTINGS", 8, UiTheme.Muted, TextAnchor.MiddleLeft, true, FontStyle.Normal);

            RectTransform saveRect = UiFactory.Rect("SaveState", footer);
            UiFactory.TopRight(saveRect, 22f, 7f, 160f, 16f);
            saveLabel = UiFactory.AddText(saveRect, "AUTO-SAVE ON", 9, UiTheme.Muted, TextAnchor.MiddleRight, false, FontStyle.Bold);
        }

        // ------------------------------------------------------------------
        // Tabs
        // ------------------------------------------------------------------

        public void SelectTab(int index)
        {
            if (pages == null || tabItems == null)
            {
                return;
            }
            if (index < 0 || index >= pages.Length)
            {
                return;
            }

            for (int i = 0; i < pages.Length; i++)
            {
                bool selected = i == index;
                if (pages[i] != null)
                {
                    pages[i].SetActive(selected);
                }
                if (tabItems[i] != null)
                {
                    tabItems[i].SetSelected(selected);
                }
            }

            // The cast list is the only page that polls the room, so it only
            // refreshes while it is actually on screen.
            castPageOpen = index == 1;
            if (castPageOpen)
            {
                castTimer = 0f;
            }
        }

        // ------------------------------------------------------------------
        // Camera tab
        // ------------------------------------------------------------------

        void BuildSettingsPage(RectTransform page)
        {
            float y = 4f;
            AddCaption(page, "MOVEMENT & LENS", y);
            y += 26f;

            moveSlider = AddSlider(page, y, "MOVE SPEED", out moveValue);
            moveSlider.onValueChanged.AddListener(OnMoveSpeedChanged);
            y += 52f;

            rotationSlider = AddSlider(page, y, "ROTATION SPEED", out rotationValue);
            rotationSlider.onValueChanged.AddListener(OnRotationSpeedChanged);
            y += 52f;

            nearClipSlider = AddSlider(page, y, "NEAR CLIP", out nearClipValue);
            nearClipSlider.onValueChanged.AddListener(OnNearClipChanged);
            y += 52f;

            smoothingSlider = AddSlider(page, y, "CAMERA SMOOTHING", out smoothingValue);
            smoothingSlider.onValueChanged.AddListener(OnSmoothingChanged);
            y += 58f;

            rotationSmoothingSlider = AddSlider(page, y, "ROTATION SMOOTHING", out rotationSmoothingValue);
            rotationSmoothingSlider.onValueChanged.AddListener(OnRotationSmoothingChanged);
            y += 58f;

            timeScaleSlider = AddSlider(page, y, "TIME SCALE", out timeScaleValue);
            timeScaleSlider.onValueChanged.AddListener(OnTimeScaleChanged);
            y += 58f;

            AddCaption(page, "BEHAVIOR", y);
            y += 26f;

            lookAtToggle = AddToggle(page, y, "LOOK AT TARGET", "Aim the camera at the tracked object.");
            lookAtToggle.Changed += OnLookAtChanged;
            y += 46f;

            arenaToggle = AddToggle(page, y, "ARENA AUTO-CAM", "Hop between waypoints around the tracked player.");
            arenaToggle.Changed += OnArenaChanged;
            y += 46f;

            modelToggle = AddToggle(page, y, "SHOW SPECTATOR MODEL", "Render the gorilla body at the camera.");
            modelToggle.Changed += OnModelChanged;
            y += 46f;

            rollLockToggle = AddToggle(page, y, "ROLL LOCK", "Keep the horizon level while spectating.");
            rollLockToggle.Changed += OnRollLockChanged;
            y += 48f;

            RectTransform resetRotationRect = UiFactory.Rect("ResetRotation", page);
            UiFactory.TopLeft(resetRotationRect, 22f, y, 212f, 34f);
            Button resetRotation = UiFactory.AddButton(resetRotationRect, "RESET ROTATION", UiTheme.Surface, UiTheme.SurfaceHover, UiTheme.AccentDim, UiTheme.Text);
            resetRotation.onClick.AddListener(OnResetRotation);

            RectTransform resetFovRect = UiFactory.Rect("ResetFov", page);
            UiFactory.TopLeft(resetFovRect, 246f, y, 212f, 34f);
            Button resetFov = UiFactory.AddButton(resetFovRect, "RESET FOV", UiTheme.Surface, UiTheme.SurfaceHover, UiTheme.AccentDim, UiTheme.Text);
            resetFov.onClick.AddListener(OnResetFov);
        }

        void OnMoveSpeedChanged(float value)
        {
            ModConfig.Data.moveSpeed = value;
            if (cameraController != null)
            {
                cameraController.moveSpeed = value;
            }
            if (moveValue != null)
            {
                moveValue.text = Percent(value);
            }
            ModConfig.MarkDirty();
        }

        void OnRotationSpeedChanged(float value)
        {
            ModConfig.Data.rotationSpeed = value;
            if (cameraController != null)
            {
                cameraController.rotationSpeed = value;
            }
            if (rotationValue != null)
            {
                rotationValue.text = Percent(value);
            }
            ModConfig.MarkDirty();
        }

        void OnNearClipChanged(float value)
        {
            ModConfig.Data.nearClip = value;
            if (cameraController != null)
            {
                cameraController.nearClip = value;
            }
            if (nearClipValue != null)
            {
                nearClipValue.text = (value * 0.5f).ToString("0.00");
            }
            ModConfig.MarkDirty();
        }

        void OnSmoothingChanged(float value)
        {
            ModConfig.Data.smoothing = value;
            if (cameraController != null)
            {
                cameraController.smoothing = value;
            }
            if (smoothingValue != null)
            {
                smoothingValue.text = Percent(value);
            }
            ModConfig.MarkDirty();
        }

        void OnRotationSmoothingChanged(float value)
        {
            ModConfig.Data.rotationSmoothing = value;
            if (cameraController != null)
            {
                cameraController.rotationSmoothing = value;
            }
            if (rotationSmoothingValue != null)
            {
                rotationSmoothingValue.text = Percent(value);
            }
            ModConfig.MarkDirty();
        }

        void OnTimeScaleChanged(float value)
        {
            ModConfig.Data.timeScale = value;
            if (cameraController != null)
            {
                cameraController.timeScale = value;
            }
            if (timeScaleValue != null)
            {
                timeScaleValue.text = value.ToString("F2");
            }
            ModConfig.MarkDirty();
        }

        void OnLookAtChanged(bool value)
        {
            ModConfig.Data.lookAt = value;
            if (cameraController != null)
            {
                cameraController.lookAtTarget = value;
            }
            ModConfig.MarkDirty();
        }

        void OnArenaChanged(bool value)
        {
            ModConfig.Data.arena = value;
            if (cameraController != null)
            {
                cameraController.arenaMode = value;
            }
            ModConfig.MarkDirty();
        }

        void OnModelChanged(bool value)
        {
            ModConfig.Data.showModel = value;
            if (cameraController != null)
            {
                cameraController.showModel = value;
            }
            ModConfig.MarkDirty();
        }

        void OnRollLockChanged(bool value)
        {
            ModConfig.Data.rollLock = value;
            if (cameraController != null)
            {
                cameraController.rollLock = value;
            }
            ModConfig.MarkDirty();
        }

        void OnResetRotation()
        {
            if (cameraController != null)
            {
                cameraController.ResetRotation();
            }
        }

        void OnResetFov()
        {
            if (cameraController != null)
            {
                cameraController.ResetFov();
            }
        }

        // ------------------------------------------------------------------
        // Cast tab
        // ------------------------------------------------------------------

        void BuildCastPage(RectTransform page)
        {
            AddCaption(page, "PLAYERS IN ROOM", 4f);

            RectTransform countRect = UiFactory.Rect("CastCount", page);
            UiFactory.TopRight(countRect, 22f, 2f, 160f, 20f);
            castCount = UiFactory.AddText(countRect, "0 PLAYERS", 9, UiTheme.Muted, TextAnchor.MiddleRight, false, FontStyle.Bold);

            castRows = new PlayerRow[CastRowCount];
            float rowY = 30f;
            for (int i = 0; i < CastRowCount; i++)
            {
                RectTransform row = UiFactory.Rect("Player " + i, page);
                UiFactory.TopRect(row, 22f, rowY, 22f, 34f);

                Image background = UiFactory.AddImage(row, UiTheme.Surface, true, true);

                RectTransform nameRect = UiFactory.Rect("Name", row);
                UiFactory.Stretch(nameRect, 14f, 0f, 118f, 0f);
                Text nameText = UiFactory.AddText(nameRect, "—", 10, UiTheme.Text, TextAnchor.MiddleLeft, false, FontStyle.Bold);

                RectTransform chipRect = UiFactory.Rect("Chip", row);
                UiFactory.TopRight(chipRect, 14f, 0f, 110f, 34f);
                Text chipText = UiFactory.AddText(chipRect, "", 8, UiTheme.Muted, TextAnchor.MiddleRight, true, FontStyle.Normal);

                PlayerRow playerRow = row.gameObject.AddComponent<PlayerRow>();
                playerRow.Init(this, background, nameText, chipText);
                playerRow.gameObject.SetActive(false);
                castRows[i] = playerRow;

                rowY += 38f;
            }

            float buttonY = rowY + 4f;
            RectTransform bodyRect = UiFactory.Rect("CastBody", page);
            UiFactory.TopLeft(bodyRect, 22f, buttonY, 140f, 34f);
            Button bodyButton = UiFactory.AddButton(bodyRect, "CAST BODY", 10, UiTheme.Accent, new Color(0.45f, 0.92f, 1f), UiTheme.AccentDim, UiTheme.Hex("#071016"));
            bodyButton.onClick.AddListener(OnCastBody);

            RectTransform headRect = UiFactory.Rect("CastHead", page);
            UiFactory.TopLeft(headRect, 170f, buttonY, 140f, 34f);
            Button headButton = UiFactory.AddButton(headRect, "CAST HEAD", 10, UiTheme.Surface, UiTheme.SurfaceHover, UiTheme.AccentDim, UiTheme.Text);
            headButton.onClick.AddListener(OnCastHead);

            RectTransform releaseRect = UiFactory.Rect("CastRelease", page);
            UiFactory.TopLeft(releaseRect, 318f, buttonY, 140f, 34f);
            Button releaseButton = UiFactory.AddButton(releaseRect, "RELEASE", 10, UiTheme.Surface, UiTheme.SurfaceHover, UiTheme.AccentDim, UiTheme.Text);
            releaseButton.onClick.AddListener(OnReleaseCast);

            RectTransform statusRect = UiFactory.Rect("CastStatus", page);
            UiFactory.TopRect(statusRect, 22f, buttonY + 42f, 22f, 48f);
            castStatus = UiFactory.AddWrappedText(statusRect, "Pick a player, then cast. Clicking a row also points Look At and Arena Auto-Cam at them.", 9, UiTheme.Muted, TextAnchor.UpperLeft, false);
        }

        void RefreshCast()
        {
            if (cameraController == null || castRows == null)
            {
                return;
            }

            System.Collections.Generic.List<VRRig> rigs = cameraController.SpectatableRigs;
            int count = rigs != null ? rigs.Count : 0;

            if (selectedCast >= count)
            {
                selectedCast = -1;
            }

            if (castCount != null)
            {
                castCount.text = count + (count == 1 ? " PLAYER" : " PLAYERS");
                castCount.color = count > 0 ? UiTheme.Text : UiTheme.Muted;
            }

            for (int i = 0; i < castRows.Length; i++)
            {
                PlayerRow row = castRows[i];
                bool used = i < count;
                if (row.gameObject.activeSelf != used)
                {
                    row.gameObject.SetActive(used);
                }
                if (!used)
                {
                    continue;
                }

                VRRig rig = rigs[i];
                row.Index = i;
                row.SetLabel(PlayerLabel(rig, i));
                row.SetSelected(i == selectedCast);

                if (cameraController.IsCasting && cameraController.CastTarget == rig)
                {
                    row.SetChip(cameraController.CastedMode == CastMode.Head ? "HEAD" : "BODY", UiTheme.Accent);
                }
                else
                {
                    row.SetChip(i == selectedCast ? "SELECTED" : "VIEW", UiTheme.Muted);
                }
            }
        }

        static string PlayerLabel(VRRig rig, int index)
        {
            if (rig == null)
            {
                return "—";
            }

            string name = rig.playerNameVisible;
            if (string.IsNullOrEmpty(name))
            {
                name = "PLAYER " + (index + 1);
            }
            return name;
        }

        public void SelectCastRow(int index)
        {
            selectedCast = index;

            if (cameraController != null)
            {
                System.Collections.Generic.List<VRRig> rigs = cameraController.SpectatableRigs;
                if (index >= 0 && index < rigs.Count && rigs[index] != null)
                {
                    // Pointing the tracked target at the pick makes Look At and
                    // Arena Auto-Cam follow them without a second click.
                    cameraController.SetTrackTarget(rigs[index].transform);
                    SetCastStatus("Selected " + PlayerLabel(rigs[index], index) + ".", UiTheme.Text);
                }
            }

            if (castRows != null)
            {
                for (int i = 0; i < castRows.Length; i++)
                {
                    castRows[i].SetSelected(i == selectedCast);
                }
            }
        }

        void OnCastBody()
        {
            CastSelected(CastMode.Body);
        }

        void OnCastHead()
        {
            CastSelected(CastMode.Head);
        }

        void CastSelected(CastMode mode)
        {
            if (cameraController == null)
            {
                return;
            }

            if (selectedCast < 0)
            {
                SetCastStatus("Pick a player from the list first.", UiTheme.Danger);
                return;
            }

            System.Collections.Generic.List<VRRig> rigs = cameraController.SpectatableRigs;
            if (selectedCast >= rigs.Count)
            {
                SetCastStatus("That player left the room.", UiTheme.Danger);
                selectedCast = -1;
                return;
            }

            string label = PlayerLabel(rigs[selectedCast], selectedCast);
            if (!cameraController.CastByIndex(selectedCast, mode))
            {
                SetCastStatus("Could not cast to " + label + ".", UiTheme.Danger);
                return;
            }

            SetCastStatus((mode == CastMode.Head ? "Head cast · " : "Body cast · ") + label, UiTheme.Good);
        }

        void OnReleaseCast()
        {
            if (cameraController != null)
            {
                cameraController.ReleaseCast();
            }
            SetCastStatus("Released. Camera is back on the shoulder rig.", UiTheme.Muted);
        }

        void SetCastStatus(string text, Color color)
        {
            if (castStatus == null)
            {
                return;
            }
            castStatus.text = text;
            castStatus.color = color;
        }

        // ------------------------------------------------------------------
        // Info tab
        // ------------------------------------------------------------------

        void BuildInfoPage(RectTransform page)
        {
            RectTransform freecamChipRect = UiFactory.Rect("FreecamChip", page);
            UiFactory.TopLeft(freecamChipRect, 22f, 8f, 138f, 24f);
            UiFactory.AddImage(freecamChipRect, UiTheme.Surface, true, false);
            RectTransform freecamTextRect = UiFactory.Rect("Label", freecamChipRect);
            UiFactory.Stretch(freecamTextRect, 8f, 0f, 8f, 0f);
            freecamChip = UiFactory.AddText(freecamTextRect, "FREE CAM  OFF", 9, UiTheme.Muted, TextAnchor.MiddleCenter, false, FontStyle.Bold);

            RectTransform fpsChipRect = UiFactory.Rect("FirstPersonChip", page);
            UiFactory.TopLeft(fpsChipRect, 168f, 8f, 138f, 24f);
            UiFactory.AddImage(fpsChipRect, UiTheme.Surface, true, false);
            RectTransform fpsTextRect = UiFactory.Rect("Label", fpsChipRect);
            UiFactory.Stretch(fpsTextRect, 8f, 0f, 8f, 0f);
            firstPersonChip = UiFactory.AddText(fpsTextRect, "FIRST PERSON  OFF", 9, UiTheme.Muted, TextAnchor.MiddleCenter, false, FontStyle.Bold);

            RectTransform liveRect = UiFactory.Rect("Live", page);
            UiFactory.TopRight(liveRect, 22f, 8f, 120f, 24f);
            UiFactory.AddText(liveRect, "LIVE · 10 HZ", 8, UiTheme.Muted, TextAnchor.MiddleRight, true, FontStyle.Normal);

            RectTransform card = UiFactory.Rect("Readout", page);
            UiFactory.TopRect(card, 22f, 44f, 22f, 248f);
            UiFactory.AddImage(card, UiTheme.Surface, true, false);
            UiFactory.AddOutline(card, new Color(0f, 0f, 0f, 0.35f), 1f);

            string[] labels = { "POSITION X", "POSITION Y", "POSITION Z", "PITCH", "YAW", "ROLL", "FIELD OF VIEW", "WAYPOINTS" };
            infoValues = new Text[labels.Length];
            float rowY = 12f;
            for (int i = 0; i < labels.Length; i++)
            {
                RectTransform labelRect = UiFactory.Rect("Label " + i, card);
                UiFactory.TopLeft(labelRect, 16f, rowY, 180f, 26f);
                UiFactory.AddText(labelRect, labels[i], 9, UiTheme.Muted, TextAnchor.MiddleLeft);

                RectTransform valueRect = UiFactory.Rect("Value " + i, card);
                UiFactory.TopRight(valueRect, 16f, rowY, 250f, 26f);
                infoValues[i] = UiFactory.AddText(valueRect, "—", 11, UiTheme.Text, TextAnchor.MiddleRight, true, FontStyle.Normal);

                if (i < labels.Length - 1)
                {
                    RectTransform rowLine = UiFactory.Rect("Line " + i, card);
                    UiFactory.TopRect(rowLine, 16f, rowY + 27f, 16f, 1f);
                    UiFactory.AddImage(rowLine, new Color(1f, 1f, 1f, 0.04f), false, false);
                }
                rowY += 29f;
            }

            RectTransform note = UiFactory.Rect("RoomNote", page);
            UiFactory.TopRect(note, 22f, 304f, 22f, 20f);
            infoRoomNote = UiFactory.AddText(note, "Private room · free cam available", 10, UiTheme.Muted, TextAnchor.MiddleLeft);

            RectTransform waypointNote = UiFactory.Rect("WaypointNote", page);
            UiFactory.TopRect(waypointNote, 22f, 330f, 22f, 34f);
            infoWaypointNote = UiFactory.AddWrappedText(waypointNote, "Place waypoints with P while in free cam, then turn on Arena Auto-Cam to cycle between them.", 9, UiTheme.Muted, TextAnchor.UpperLeft, false);
        }

        void RefreshInfo()
        {
            if (cameraController == null || infoValues == null)
            {
                return;
            }

            Vector3 position = cameraController.transform.position;
            Vector3 euler = cameraController.transform.eulerAngles;
            float roll = Mathf.DeltaAngle(0f, euler.z);

            infoValues[0].text = position.x.ToString("0.00");
            infoValues[1].text = position.y.ToString("0.00");
            infoValues[2].text = position.z.ToString("0.00");
            infoValues[3].text = Mathf.DeltaAngle(0f, euler.x).ToString("0.0") + "°";
            infoValues[4].text = Mathf.DeltaAngle(0f, euler.y).ToString("0.0") + "°";
            infoValues[5].text = roll.ToString("0.0") + "°";
            infoValues[6].text = cameraController.FieldOfView.ToString("0.0");
            infoValues[7].text = cameraController.points.Count.ToString();

            bool freecam = cameraController.Freecam;
            bool firstPerson = cameraController.FirstPerson;
            freecamChip.text = freecam ? "FREE CAM  ON" : "FREE CAM  OFF";
            freecamChip.color = freecam ? UiTheme.Accent : UiTheme.Muted;
            firstPersonChip.text = firstPerson ? "FIRST PERSON  ON" : "FIRST PERSON  OFF";
            firstPersonChip.color = firstPerson ? UiTheme.Accent : UiTheme.Muted;

            if (infoRoomNote != null)
            {
                infoRoomNote.text = cameraController.FreecamAllowed
                    ? "Private room · free cam available"
                    : "Public room · free cam locked by the game";
                infoRoomNote.color = cameraController.FreecamAllowed ? UiTheme.Muted : UiTheme.Danger;
            }

            if (infoWaypointNote != null)
            {
                infoWaypointNote.text = cameraController.WaypointMode
                    ? "Waypoint route running · " + cameraController.points.Count + " points"
                    : "Place waypoints with P while in free cam, then turn on Arena Auto-Cam to cycle between them.";
            }

            if (roomStateFreecam != null)
            {
                roomStateFreecam.text = cameraController.FreecamAllowed ? "Available" : "Locked (public room)";
                roomStateFreecam.color = cameraController.FreecamAllowed ? UiTheme.Text : UiTheme.Danger;
            }

            if (roomStateTarget != null)
            {
                Transform target = cameraController.trackTarget;
                roomStateTarget.text = target != null ? target.name : "Camera";
            }
        }

        // ------------------------------------------------------------------
        // Room tab
        // ------------------------------------------------------------------

        void BuildRoomPage(RectTransform page)
        {
            AddCaption(page, "JOIN PRIVATE ROOM", 8f);

            RectTransform inputRect = UiFactory.Rect("RoomCode", page);
            UiFactory.TopRect(inputRect, 22f, 34f, 132f, 38f);
            roomInput = AddInputField(inputRect, "ROOM CODE", 32);
            roomInput.text = ModConfig.Data.roomCode;
            roomInput.onValueChanged.AddListener(OnRoomCodeChanged);
            roomInput.onEndEdit.AddListener(OnRoomCodeEnded);

            RectTransform joinRect = UiFactory.Rect("Join", page);
            UiFactory.TopRect(joinRect, 366f, 34f, 22f, 38f);
            Button join = UiFactory.AddButton(joinRect, "JOIN", 10, UiTheme.Accent, new Color(0.45f, 0.92f, 1f), UiTheme.AccentDim, UiTheme.Hex("#071016"));
            join.onClick.AddListener(OnJoinRoom);

            RectTransform roomHelp = UiFactory.Rect("RoomHelp", page);
            UiFactory.TopRect(roomHelp, 22f, 78f, 22f, 16f);
            UiFactory.AddText(roomHelp, "Solo-joins a code and leaves your current room.", 9, UiTheme.Muted, TextAnchor.MiddleLeft);

            RectTransform roomStatusRect = UiFactory.Rect("RoomStatus", page);
            UiFactory.TopRect(roomStatusRect, 22f, 98f, 22f, 18f);
            roomStatus = UiFactory.AddText(roomStatusRect, "", 10, UiTheme.Muted, TextAnchor.MiddleLeft);

            AddDivider(page, 128f);
            AddCaption(page, "TRACK TARGET", 140f);

            RectTransform trackRect = UiFactory.Rect("TrackName", page);
            UiFactory.TopRect(trackRect, 22f, 166f, 132f, 38f);
            trackInput = AddInputField(trackRect, "SCENE OBJECT", 64);
            trackInput.text = ModConfig.Data.trackTarget;
            trackInput.onValueChanged.AddListener(OnTrackChanged);

            RectTransform trackButtonRect = UiFactory.Rect("Track", page);
            UiFactory.TopRect(trackButtonRect, 366f, 166f, 22f, 38f);
            Button trackButton = UiFactory.AddButton(trackButtonRect, "TRACK", 10, UiTheme.Surface, UiTheme.SurfaceHover, UiTheme.AccentDim, UiTheme.Text);
            trackButton.onClick.AddListener(OnTrackTarget);

            RectTransform trackHelp = UiFactory.Rect("TrackHelp", page);
            UiFactory.TopRect(trackHelp, 22f, 210f, 22f, 16f);
            UiFactory.AddText(trackHelp, "Arena auto-cam and Look At follow this transform.", 9, UiTheme.Muted, TextAnchor.MiddleLeft);

            RectTransform trackStatusRect = UiFactory.Rect("TrackStatus", page);
            UiFactory.TopRect(trackStatusRect, 22f, 230f, 22f, 18f);
            trackStatus = UiFactory.AddText(trackStatusRect, "", 10, UiTheme.Muted, TextAnchor.MiddleLeft);

            RectTransform card = UiFactory.Rect("RoomState", page);
            UiFactory.TopRect(card, 22f, 266f, 22f, 132f);
            UiFactory.AddImage(card, UiTheme.Surface, true, false);
            UiFactory.AddOutline(card, new Color(0f, 0f, 0f, 0.35f), 1f);

            RectTransform row1Label = UiFactory.Rect("FreecamLabel", card);
            UiFactory.TopLeft(row1Label, 16f, 14f, 180f, 24f);
            UiFactory.AddText(row1Label, "FREE CAM", 9, UiTheme.Muted, TextAnchor.MiddleLeft);
            RectTransform row1Value = UiFactory.Rect("FreecamValue", card);
            UiFactory.TopRight(row1Value, 16f, 14f, 220f, 24f);
            roomStateFreecam = UiFactory.AddText(row1Value, "—", 10, UiTheme.Text, TextAnchor.MiddleRight, true, FontStyle.Normal);

            RectTransform row2Label = UiFactory.Rect("TargetLabel", card);
            UiFactory.TopLeft(row2Label, 16f, 46f, 180f, 24f);
            UiFactory.AddText(row2Label, "ARENA TARGET", 9, UiTheme.Muted, TextAnchor.MiddleLeft);
            RectTransform row2Value = UiFactory.Rect("TargetValue", card);
            UiFactory.TopRight(row2Value, 16f, 46f, 220f, 24f);
            roomStateTarget = UiFactory.AddText(row2Value, "Camera", 10, UiTheme.Text, TextAnchor.MiddleRight, true, FontStyle.Normal);

            RectTransform row3Label = UiFactory.Rect("WaypointLabel", card);
            UiFactory.TopLeft(row3Label, 16f, 78f, 180f, 24f);
            UiFactory.AddText(row3Label, "WAYPOINTS", 9, UiTheme.Muted, TextAnchor.MiddleLeft);
            RectTransform row3Value = UiFactory.Rect("WaypointValue", card);
            UiFactory.TopRight(row3Value, 16f, 78f, 220f, 24f);
            UiFactory.AddText(row3Value, "P to place · O to run · I to clear", 9, UiTheme.Muted, TextAnchor.MiddleRight, true, FontStyle.Normal);
        }

        void OnRoomCodeChanged(string value)
        {
            ModConfig.Data.roomCode = value;
            ModConfig.MarkDirty();
        }

        void OnRoomCodeEnded(string value)
        {
            string upper = (value ?? "").Trim().ToUpperInvariant();
            if (roomInput != null)
            {
                roomInput.SetTextWithoutNotify(upper);
            }
            ModConfig.Data.roomCode = upper;
            ModConfig.MarkDirty();
        }

        void OnJoinRoom()
        {
            if (roomInput == null)
            {
                return;
            }

            string code = roomInput.text.Trim().ToUpperInvariant();
            if (code.Length == 0)
            {
                SetRoomStatus("Enter a room code first.", UiTheme.Danger);
                return;
            }

            PhotonNetworkController controller = PhotonNetworkController.Instance;
            if (controller == null)
            {
                SetRoomStatus("Photon controller is not ready yet.", UiTheme.Danger);
                return;
            }

            try
            {
                controller.AttemptToJoinSpecificRoom(code, JoinType.Solo);
                SetRoomStatus("Joining " + code + "…", UiTheme.Accent);
            }
            catch (Exception ex)
            {
                SetRoomStatus("Join failed: " + ex.Message, UiTheme.Danger);
            }
        }

        void OnTrackChanged(string value)
        {
            ModConfig.Data.trackTarget = value;
            ModConfig.MarkDirty();
        }

        void OnTrackTarget()
        {
            if (trackInput == null)
            {
                return;
            }

            string name = trackInput.text.Trim();
            if (name.Length == 0)
            {
                SetTrackStatus("Enter a scene object name.", UiTheme.Danger);
                return;
            }

            GameObject target = GameObject.Find(name);
            if (target == null)
            {
                SetTrackStatus("No active object named \"" + name + "\".", UiTheme.Danger);
                return;
            }

            if (cameraController != null)
            {
                cameraController.SetTrackTarget(target.transform);
            }
            SetTrackStatus("Tracking " + name + ".", UiTheme.Good);
        }

        void SetRoomStatus(string text, Color color)
        {
            if (roomStatus == null)
            {
                return;
            }
            roomStatus.text = text;
            roomStatus.color = color;
        }

        void SetTrackStatus(string text, Color color)
        {
            if (trackStatus == null)
            {
                return;
            }
            trackStatus.text = text;
            trackStatus.color = color;
        }

        // ------------------------------------------------------------------
        // Help tab
        // ------------------------------------------------------------------

        void BuildHelpPage(RectTransform page)
        {
            string[,] binds = new string[,]
            {
                { "TAB", "Show / hide this panel" },
                { "F1", "Toggle free camera (private rooms)" },
                { "ENTER", "Toggle first-person view" },
                { "0", "Jump straight into first-person view" },
                { "MOUSE WHEEL", "Adjust field of view" },
                { "W A S D", "Move the camera" },
                { "SPACE / CTRL", "Move up / down" },
                { "ARROW KEYS", "Rotate the camera" },
                { "1 – 9", "Cast to player, body view" },
                { "SHIFT + 1 – 9", "Cast to player, head view" },
                { "CTRL + 1 – 9", "Point Arena / Look At at player" },
                { "P", "Place waypoint (free camera)" },
                { "O", "Run waypoint route" },
                { "I (hold)", "Delete waypoints" },
                { "Z", "Reset camera rotation" }
            };

            float y = 2f;
            for (int i = 0; i < binds.GetLength(0); i++)
            {
                RectTransform keyRect = UiFactory.Rect("Key " + i, page);
                UiFactory.TopLeft(keyRect, 22f, y, 138f, 22f);
                UiFactory.AddImage(keyRect, UiTheme.Surface, true, false);
                RectTransform keyTextRect = UiFactory.Rect("Label", keyRect);
                UiFactory.Stretch(keyTextRect, 6f, 0f, 6f, 0f);
                UiFactory.AddText(keyTextRect, binds[i, 0], 8, UiTheme.Accent, TextAnchor.MiddleCenter, true, FontStyle.Normal);

                RectTransform descRect = UiFactory.Rect("Desc " + i, page);
                UiFactory.TopLeft(descRect, 170f, y, 290f, 22f);
                UiFactory.AddText(descRect, binds[i, 1], 10, UiTheme.Text, TextAnchor.MiddleLeft);

                y += 28f;
            }

            RectTransform note = UiFactory.Rect("HelpNote", page);
            UiFactory.TopRect(note, 22f, y + 8f, 22f, 56f);
            UiFactory.AddWrappedText(note, "The CAST tab lists everyone in the room. Click a row, then CAST BODY or CAST HEAD. Roll Lock keeps the horizon level while you spectate. Settings save automatically to BepInEx/config/SeventysCameraSettingsMod.json.", 9, UiTheme.Muted, TextAnchor.UpperLeft, false);
        }

        // ------------------------------------------------------------------
        // Widget builders
        // ------------------------------------------------------------------

        static void AddCaption(RectTransform page, string label, float y)
        {
            RectTransform accent = UiFactory.Rect("CaptionAccent " + label, page);
            UiFactory.TopLeft(accent, 22f, y + 3f, 3f, 12f);
            UiFactory.AddImage(accent, UiTheme.Accent, true, false);

            RectTransform textRect = UiFactory.Rect("Caption " + label, page);
            UiFactory.TopLeft(textRect, 32f, y - 2f, 400f, 20f);
            UiFactory.AddText(textRect, label, 9, UiTheme.Muted, TextAnchor.MiddleLeft, false, FontStyle.Bold);
        }

        static void AddDivider(RectTransform page, float y)
        {
            RectTransform line = UiFactory.Rect("Divider", page);
            UiFactory.TopRect(line, 22f, y, 22f, 1f);
            UiFactory.AddImage(line, UiTheme.Border, false, false);
        }

        Slider AddSlider(RectTransform page, float y, string label, out Text valueText)
        {
            RectTransform row = UiFactory.Rect("Slider " + label, page);
            UiFactory.TopRect(row, 22f, y, 22f, 50f);

            RectTransform labelRect = UiFactory.Rect("Label", row);
            UiFactory.TopLeft(labelRect, 0f, 0f, 320f, 18f);
            UiFactory.AddText(labelRect, label, 10, UiTheme.Text, TextAnchor.MiddleLeft, false, FontStyle.Bold);

            RectTransform valueRect = UiFactory.Rect("Value", row);
            UiFactory.TopRight(valueRect, 0f, 0f, 180f, 18f);
            valueText = UiFactory.AddText(valueRect, "", 10, UiTheme.Accent, TextAnchor.MiddleRight, true, FontStyle.Normal);

            RectTransform sliderRoot = UiFactory.Rect("Widget", row);
            UiFactory.TopRect(sliderRoot, 0f, 22f, 0f, 24f);
            UiFactory.AddImage(sliderRoot, Color.clear, false, true);

            RectTransform track = UiFactory.Rect("Track", sliderRoot);
            track.anchorMin = new Vector2(0f, 0.5f);
            track.anchorMax = new Vector2(1f, 0.5f);
            track.pivot = new Vector2(0.5f, 0.5f);
            track.offsetMin = new Vector2(8f, -3f);
            track.offsetMax = new Vector2(-8f, 3f);
            UiFactory.AddImage(track, UiTheme.Border, true, false);

            RectTransform fillArea = UiFactory.Rect("Fill Area", sliderRoot);
            fillArea.anchorMin = new Vector2(0f, 0.5f);
            fillArea.anchorMax = new Vector2(1f, 0.5f);
            fillArea.pivot = new Vector2(0.5f, 0.5f);
            fillArea.offsetMin = new Vector2(8f, -3f);
            fillArea.offsetMax = new Vector2(-8f, 3f);

            RectTransform fill = UiFactory.Rect("Fill", fillArea);
            UiFactory.Stretch(fill);
            Image fillImage = UiFactory.AddImage(fill, UiTheme.Accent, true, false);

            RectTransform handleArea = UiFactory.Rect("Handle Slide Area", sliderRoot);
            handleArea.anchorMin = new Vector2(0f, 0f);
            handleArea.anchorMax = new Vector2(1f, 1f);
            handleArea.pivot = new Vector2(0.5f, 0.5f);
            handleArea.offsetMin = new Vector2(8f, 0f);
            handleArea.offsetMax = new Vector2(-8f, 0f);

            RectTransform handle = UiFactory.Rect("Handle", handleArea);
            handle.anchorMin = new Vector2(0f, 0.5f);
            handle.anchorMax = new Vector2(0f, 0.5f);
            handle.pivot = new Vector2(0.5f, 0.5f);
            handle.sizeDelta = new Vector2(16f, 16f);
            Image handleImage = UiFactory.AddImage(handle, UiTheme.Text, false, false);
            handleImage.sprite = UiTheme.CircleSprite;
            handleImage.type = Image.Type.Simple;

            Slider slider = sliderRoot.gameObject.AddComponent<Slider>();
            slider.transition = Selectable.Transition.None;
            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.targetGraphic = handleImage;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.wholeNumbers = false;
            slider.navigation = new Navigation { mode = Navigation.Mode.None };

            return slider;
        }

        PillToggle AddToggle(RectTransform page, float y, string label, string description)
        {
            RectTransform row = UiFactory.Rect("Toggle " + label, page);
            UiFactory.TopRect(row, 22f, y, 22f, 42f);
            UiFactory.AddImage(row, Color.clear, false, true);
            PillToggle toggle = row.gameObject.AddComponent<PillToggle>();

            RectTransform labelRect = UiFactory.Rect("Label", row);
            UiFactory.TopLeft(labelRect, 0f, 0f, 300f, 20f);
            UiFactory.AddText(labelRect, label, 10, UiTheme.Text, TextAnchor.MiddleLeft, false, FontStyle.Bold);

            RectTransform descRect = UiFactory.Rect("Desc", row);
            UiFactory.TopLeft(descRect, 0f, 19f, 320f, 18f);
            UiFactory.AddText(descRect, description, 8, UiTheme.Muted, TextAnchor.MiddleLeft);

            RectTransform stateRect = UiFactory.Rect("State", row);
            UiFactory.TopRight(stateRect, 54f, 10f, 34f, 22f);
            Text stateText = UiFactory.AddText(stateRect, "OFF", 9, UiTheme.Muted, TextAnchor.MiddleRight, true, FontStyle.Bold);

            RectTransform trackRect = UiFactory.Rect("Switch", row);
            UiFactory.TopRight(trackRect, 0f, 10f, 44f, 22f);
            Image trackImage = UiFactory.AddImage(trackRect, UiTheme.SurfaceHover, true, false);

            RectTransform knobRect = UiFactory.Rect("Knob", trackRect);
            knobRect.anchorMin = new Vector2(0f, 0.5f);
            knobRect.anchorMax = new Vector2(0f, 0.5f);
            knobRect.pivot = new Vector2(0.5f, 0.5f);
            knobRect.sizeDelta = new Vector2(16f, 16f);
            knobRect.anchoredPosition = new Vector2(11f, 0f);
            Image knobImage = UiFactory.AddImage(knobRect, UiTheme.Text, false, false);
            knobImage.sprite = UiTheme.CircleSprite;
            knobImage.type = Image.Type.Simple;

            toggle.Init(knobRect, trackImage, stateText, UiTheme.Accent, UiTheme.SurfaceHover, 11f, 33f);
            toggle.SetValueSilent(false);

            return toggle;
        }

        InputField AddInputField(RectTransform rect, string placeholder, int characterLimit)
        {
            Image background = UiFactory.AddImage(rect, UiTheme.Surface, true, true);

            RectTransform textRect = UiFactory.Rect("Text", rect);
            UiFactory.Stretch(textRect, 12f, 0f, 12f, 0f);
            Text text = UiFactory.AddText(textRect, "", 11, UiTheme.Text, TextAnchor.MiddleLeft, true, FontStyle.Normal);

            RectTransform placeholderRect = UiFactory.Rect("Placeholder", rect);
            UiFactory.Stretch(placeholderRect, 12f, 0f, 12f, 0f);
            Text placeholderText = UiFactory.AddText(placeholderRect, placeholder, 10, UiTheme.Muted, TextAnchor.MiddleLeft, true, FontStyle.Normal);
            placeholderText.fontStyle = FontStyle.Italic;

            InputField field = rect.gameObject.AddComponent<InputField>();
            field.targetGraphic = background;
            field.transition = Selectable.Transition.None;
            field.textComponent = text;
            field.placeholder = placeholderText;
            field.characterLimit = characterLimit;
            field.lineType = InputField.LineType.SingleLine;
            field.characterValidation = InputField.CharacterValidation.None;
            field.customCaretColor = true;
            field.caretColor = UiTheme.Accent;
            field.selectionColor = UiTheme.AccentDim;
            field.navigation = new Navigation { mode = Navigation.Mode.None };
            return field;
        }

        // ------------------------------------------------------------------
        // Sync
        // ------------------------------------------------------------------

        void SyncFromConfig()
        {
            ModSettingsData data = ModConfig.Data;

            if (window != null)
            {
                float x = data.windowX;
                float y = data.windowY;
                if (canvasRect != null && canvasRect.rect.width > 1f && canvasRect.rect.height > 1f)
                {
                    float winW = window.rect.width;
                    float winH = window.rect.height * 0.5f;
                    float canvasW = canvasRect.rect.width;
                    float canvasH = canvasRect.rect.height;
                    x = Mathf.Clamp(x, -(canvasW - winW - 12f), -12f);
                    y = Mathf.Clamp(y, -(canvasH * 0.5f - winH - 12f), canvasH * 0.5f - winH - 12f);
                }
                window.anchoredPosition = new Vector2(x, y);
            }

            if (cameraController != null)
            {
                cameraController.moveSpeed = data.moveSpeed;
                cameraController.rotationSpeed = data.rotationSpeed;
                cameraController.nearClip = data.nearClip;
                cameraController.smoothing = data.smoothing;
                cameraController.rotationSmoothing = data.rotationSmoothing;
                cameraController.timeScale = data.timeScale;
                cameraController.lookAtTarget = data.lookAt;
                cameraController.arenaMode = data.arena;
                cameraController.showModel = data.showModel;
                cameraController.rollLock = data.rollLock;
            }

            if (moveSlider != null)
            {
                moveSlider.SetValueWithoutNotify(data.moveSpeed);
                rotationSlider.SetValueWithoutNotify(data.rotationSpeed);
                nearClipSlider.SetValueWithoutNotify(data.nearClip);
                smoothingSlider.SetValueWithoutNotify(data.smoothing);
                rotationSmoothingSlider.SetValueWithoutNotify(data.rotationSmoothing);
                timeScaleSlider.SetValueWithoutNotify(data.timeScale);
                moveValue.text = Percent(data.moveSpeed);
                rotationValue.text = Percent(data.rotationSpeed);
                nearClipValue.text = (data.nearClip * 0.5f).ToString("0.00");
                smoothingValue.text = Percent(data.smoothing);
                timeScaleValue.text = data.timeScale.ToString("F2");
                rotationSmoothingValue.text = Percent(data.rotationSmoothing);
            }

            if (lookAtToggle != null)
            {
                lookAtToggle.SetValueSilent(data.lookAt);
                arenaToggle.SetValueSilent(data.arena);
                modelToggle.SetValueSilent(data.showModel);
                rollLockToggle.SetValueSilent(data.rollLock);
            }

            if (roomInput != null)
            {
                roomInput.SetTextWithoutNotify(data.roomCode);
                trackInput.SetTextWithoutNotify(data.trackTarget);
            }
        }

        static string Percent(float value)
        {
            return Mathf.RoundToInt(value * 100f) + "%";
        }
    }
}
