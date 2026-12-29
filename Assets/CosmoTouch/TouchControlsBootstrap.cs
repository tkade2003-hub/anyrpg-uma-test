using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CosmoReels {

    /// <summary>
    /// Builds the touch control overlay at runtime and keeps it alive across
    /// scene loads. The overlay is plain Unity UI built in code, so every
    /// game composed from the template inherits it with no prefab authoring.
    /// It shows only in gameplay scenes: it hides itself in the main menu
    /// scene and in the initialization scene, where the template's own UI
    /// owns the screen. Desktop input is untouched; the controls write into
    /// TouchInputState, which TouchInputBridge adds to the template's own
    /// input fields after the physical devices are polled.
    /// </summary>
    public class TouchControlsBootstrap : MonoBehaviour {

        private Canvas canvas;
        private GameObject rootPanel;
        private float checkTimer = 0f;
        private bool touchSeen = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize() {
            GameObject existing = GameObject.Find("CosmoTouchControls");
            if (existing != null) {
                return;
            }
            GameObject go = new GameObject("CosmoTouchControls");
            DontDestroyOnLoad(go);
            go.AddComponent<TouchControlsBootstrap>();
        }

        private void Awake() {
            BuildUI();
            EnsureEventSystem();
            UpdateVisibility();
        }

        private void OnEnable() {
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDisable() {
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode) {
            EnsureEventSystem();
            UpdateVisibility();
        }

        private void Update() {
            checkTimer += Time.unscaledDeltaTime;
            if (checkTimer >= 0.3f) {
                checkTimer = 0f;
                UpdateVisibility();
            }
        }

        private void UpdateVisibility() {
            if (rootPanel == null) {
                return;
            }
            if (Input.touchCount > 0) {
                touchSeen = true;
            }
            // Desktop keeps the template's own mouse and keyboard path
            // untouched: the overlay, including its invisible camera drag
            // surface, only exists where touch input is available.
            if (!Input.touchSupported && !touchSeen) {
                if (rootPanel.activeSelf) {
                    rootPanel.SetActive(false);
                }
                return;
            }
            Scene activeScene = SceneManager.GetActiveScene();
            string sceneName = activeScene.name;
            // Gameplay scenes are the zone scenes. The template's boot scene
            // (FeaturesDemoGame) and any main menu scene keep their own UI.
            // AnyRPG's PlayerController is a plain class, not a component, so
            // scene identity is the reliable signal here.
            bool inGameplay = !(sceneName.Contains("MainMenu") || sceneName.Contains("Cutscene") || sceneName == "FeaturesDemoGame");
            if (rootPanel.activeSelf != inGameplay) {
                rootPanel.SetActive(inGameplay);
            }
        }

        private void EnsureEventSystem() {
            if (Object.FindObjectOfType<EventSystem>() == null) {
                GameObject eventSystem = new GameObject("CosmoTouchEventSystem");
                eventSystem.AddComponent<EventSystem>();
                eventSystem.AddComponent<StandaloneInputModule>();
            }
        }

        private void BuildUI() {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();

            rootPanel = new GameObject("TouchPanel");
            rootPanel.transform.SetParent(transform, false);
            RectTransform panelRect = rootPanel.AddComponent<RectTransform>();
            panelRect.anchorMin = Vector2.zero;
            panelRect.anchorMax = Vector2.one;
            panelRect.offsetMin = Vector2.zero;
            panelRect.offsetMax = Vector2.zero;

            BuildDragArea();
            BuildJoystick();
            BuildButton("AttackButton", TouchButtonAction.Attack, "ATK", new Vector2(1f, 0f), new Vector2(-110f, 120f), new Vector2(150f, 150f), new Color(0.85f, 0.25f, 0.2f, 0.55f));
            BuildButton("JumpButton", TouchButtonAction.Jump, "JUMP", new Vector2(1f, 0f), new Vector2(-265f, 95f), new Vector2(110f, 110f), new Color(0.25f, 0.5f, 0.9f, 0.55f));
            BuildButton("InteractButton", TouchButtonAction.Interact, "USE", new Vector2(1f, 0f), new Vector2(-185f, 245f), new Vector2(100f, 100f), new Color(0.3f, 0.75f, 0.35f, 0.55f));
        }

        private void BuildDragArea() {
            GameObject area = new GameObject("CameraDragArea");
            area.transform.SetParent(rootPanel.transform, false);
            RectTransform rect = area.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.4f, 0.15f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            Image image = area.AddComponent<Image>();
            image.color = new Color(0f, 0f, 0f, 0f);
            image.raycastTarget = true;
            area.AddComponent<TouchDragArea>();
        }

        private void BuildJoystick() {
            GameObject baseGo = new GameObject("JoystickBase");
            baseGo.transform.SetParent(rootPanel.transform, false);
            RectTransform baseRect = baseGo.AddComponent<RectTransform>();
            baseRect.anchorMin = new Vector2(0f, 0f);
            baseRect.anchorMax = new Vector2(0f, 0f);
            baseRect.pivot = new Vector2(0.5f, 0.5f);
            baseRect.anchoredPosition = new Vector2(150f, 140f);
            baseRect.sizeDelta = new Vector2(220f, 220f);
            Image baseImage = baseGo.AddComponent<Image>();
            baseImage.color = new Color(1f, 1f, 1f, 0.18f);
            baseImage.sprite = GetCircleSprite();
            baseImage.raycastTarget = true;

            GameObject knobGo = new GameObject("JoystickKnob");
            knobGo.transform.SetParent(baseGo.transform, false);
            RectTransform knobRect = knobGo.AddComponent<RectTransform>();
            knobRect.anchorMin = new Vector2(0.5f, 0.5f);
            knobRect.anchorMax = new Vector2(0.5f, 0.5f);
            knobRect.pivot = new Vector2(0.5f, 0.5f);
            knobRect.anchoredPosition = Vector2.zero;
            knobRect.sizeDelta = new Vector2(100f, 100f);
            Image knobImage = knobGo.AddComponent<Image>();
            knobImage.color = new Color(1f, 1f, 1f, 0.45f);
            knobImage.sprite = GetCircleSprite();
            knobImage.raycastTarget = false;

            VirtualJoystick joystick = baseGo.AddComponent<VirtualJoystick>();
            joystick.knob = knobRect;
            joystick.radius = 80f;
        }

        private void BuildButton(string name, TouchButtonAction action, string label, Vector2 anchor, Vector2 position, Vector2 size, Color color) {
            GameObject buttonGo = new GameObject(name);
            buttonGo.transform.SetParent(rootPanel.transform, false);
            RectTransform rect = buttonGo.AddComponent<RectTransform>();
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            Image image = buttonGo.AddComponent<Image>();
            image.color = color;
            image.sprite = GetCircleSprite();
            image.raycastTarget = true;

            GameObject labelGo = new GameObject("Label");
            labelGo.transform.SetParent(buttonGo.transform, false);
            RectTransform labelRect = labelGo.AddComponent<RectTransform>();
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;
            Text text = labelGo.AddComponent<Text>();
            text.text = label;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.fontSize = 26;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.raycastTarget = false;

            TouchHoldButton button = buttonGo.AddComponent<TouchHoldButton>();
            button.action = action;
            button.label = text;
        }

        private static Sprite circleSprite;

        private static Sprite GetCircleSprite() {
            if (circleSprite != null) {
                return circleSprite;
            }
            int size = 128;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Vector2 center = new Vector2(size / 2f, size / 2f);
            float radius = size / 2f - 2f;
            for (int y = 0; y < size; y++) {
                for (int x = 0; x < size; x++) {
                    float distance = Vector2.Distance(new Vector2(x, y), center);
                    float alpha = Mathf.Clamp01(radius - distance + 1f);
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            texture.Apply();
            circleSprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
            return circleSprite;
        }
    }
}
