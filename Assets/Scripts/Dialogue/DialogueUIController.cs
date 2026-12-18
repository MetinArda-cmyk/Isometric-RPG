using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace IsometricRPG.Dialogue
{
    /// <summary>
    /// Renders an RPG dialogue box with speaker name, attitude badge, dialogue text,
    /// continue prompt, and dynamic branching choice buttons.
    /// </summary>
    public class DialogueUIController : MonoBehaviour
    {
        public static DialogueUIController Instance { get; private set; }
        public static bool IsDialogueActive => Instance != null && Instance._isOpen;

        [Header("Optional Scene Canvas")]
        [SerializeField] private RectTransform targetCanvasRect = null;

        private GameObject _panelRoot;
        private Text _speakerText;
        private Text _attitudeText;
        private Text _bodyText;
        private Button _continueButton;
        private RectTransform _choicesContainer;
        private readonly List<GameObject> _spawnedChoiceButtons = new List<GameObject>();

        private Dictionary<string, DialogueLineNode> _nodeMap = new Dictionary<string, DialogueLineNode>();
        private DialogueLineNode _currentNode;
        private bool _isOpen;
        private Func<string> _attitudeLabelProvider;
        private Action _onDialogueClosed;
        private Font _defaultFont;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            _defaultFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (_defaultFont == null)
            {
                _defaultFont = Font.CreateDynamicFontFromOSFont("Arial", 20);
            }
        }

        private void Start()
        {
            EnsureUI();
            if (_panelRoot != null)
            {
                _panelRoot.SetActive(false);
            }
        }

        private void Update()
        {
            if (!_isOpen || _currentNode == null) return;

            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (kb.escapeKey.wasPressedThisFrame && (_currentNode.choices == null || _currentNode.choices.Count == 0))
            {
                CloseDialogue();
                return;
            }

            if ((_currentNode.choices == null || _currentNode.choices.Count == 0)
                && (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame))
            {
                AdvanceCurrentNode();
            }
        }

        public void StartDialogue(
            List<DialogueLineNode> nodes,
            string startNodeId,
            Func<string> attitudeLabelProvider,
            Action onClosed = null)
        {
            if (nodes == null || nodes.Count == 0) return;

            EnsureUI();
            _nodeMap.Clear();
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i] != null && !string.IsNullOrEmpty(nodes[i].id))
                {
                    _nodeMap[nodes[i].id] = nodes[i];
                }
            }

            _attitudeLabelProvider = attitudeLabelProvider;
            _onDialogueClosed = onClosed;

            if (!_nodeMap.TryGetValue(startNodeId, out DialogueLineNode firstNode))
            {
                return;
            }

            _isOpen = true;
            _panelRoot.SetActive(true);
            ShowNode(firstNode);
        }

        public void CloseDialogue()
        {
            _isOpen = false;
            _currentNode = null;
            ClearChoiceButtons();
            if (_panelRoot != null)
            {
                _panelRoot.SetActive(false);
            }

            Action callback = _onDialogueClosed;
            _onDialogueClosed = null;
            callback?.Invoke();
        }

        private void ShowNode(DialogueLineNode node)
        {
            _currentNode = node;
            ClearChoiceButtons();

            _speakerText.text = node.speakerName;
            _attitudeText.text = _attitudeLabelProvider != null ? _attitudeLabelProvider.Invoke() : string.Empty;
            _bodyText.text = node.text;

            bool hasChoices = node.choices != null && node.choices.Count > 0;
            _continueButton.gameObject.SetActive(!hasChoices);
            _choicesContainer.gameObject.SetActive(hasChoices);

            if (hasChoices)
            {
                for (int i = 0; i < node.choices.Count; i++)
                {
                    DialogueChoiceOption option = node.choices[i];
                    CreateChoiceButton(i + 1, option);
                }
            }
        }

        private void AdvanceCurrentNode()
        {
            if (_currentNode == null)
            {
                CloseDialogue();
                return;
            }

            if (string.IsNullOrEmpty(_currentNode.nextNodeId) ||
                !_nodeMap.TryGetValue(_currentNode.nextNodeId, out DialogueLineNode nextNode))
            {
                CloseDialogue();
                return;
            }

            ShowNode(nextNode);
        }

        private void OnChoiceClicked(DialogueChoiceOption option)
        {
            option.onSelected?.Invoke();

            if (string.IsNullOrEmpty(option.nextNodeId) ||
                !_nodeMap.TryGetValue(option.nextNodeId, out DialogueLineNode nextNode))
            {
                CloseDialogue();
                return;
            }

            ShowNode(nextNode);
        }

        private void ClearChoiceButtons()
        {
            for (int i = 0; i < _spawnedChoiceButtons.Count; i++)
            {
                if (_spawnedChoiceButtons[i] != null)
                {
                    Destroy(_spawnedChoiceButtons[i]);
                }
            }
            _spawnedChoiceButtons.Clear();
        }

        private void EnsureUI()
        {
            if (_panelRoot != null) return;

            if (targetCanvasRect == null)
            {
                Canvas existingCanvas = FindAnyObjectByType<Canvas>();
                if (existingCanvas != null)
                {
                    targetCanvasRect = existingCanvas.GetComponent<RectTransform>();
                }
                else
                {
                    GameObject canvasGo = new GameObject("DialogueCanvas");
                    Canvas canvas = canvasGo.AddComponent<Canvas>();
                    canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                    CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
                    scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                    scaler.referenceResolution = new Vector2(1920f, 1080f);
                    canvasGo.AddComponent<GraphicRaycaster>();
                    targetCanvasRect = canvasGo.GetComponent<RectTransform>();
                }
            }

            // Root panel at bottom-center of screen
            _panelRoot = new GameObject("DialoguePanel");
            _panelRoot.transform.SetParent(targetCanvasRect, false);
            RectTransform panelRect = _panelRoot.AddComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0.5f, 0f);
            panelRect.anchorMax = new Vector2(0.5f, 0f);
            panelRect.pivot = new Vector2(0.5f, 0f);
            panelRect.anchoredPosition = new Vector2(0f, 36f);
            panelRect.sizeDelta = new Vector2(1060f, 350f);

            Image panelBg = _panelRoot.AddComponent<Image>();
            panelBg.color = new Color(0.06f, 0.07f, 0.10f, 0.92f);

            // Header bar (Speaker + Attitude)
            _speakerText = CreateText("SpeakerName", _panelRoot.transform, 28, FontStyle.Bold, new Color(0.98f, 0.82f, 0.38f, 1f), TextAnchor.MiddleLeft);
            RectTransform speakerRect = _speakerText.rectTransform;
            speakerRect.anchorMin = new Vector2(0f, 1f);
            speakerRect.anchorMax = new Vector2(0.55f, 1f);
            speakerRect.pivot = new Vector2(0f, 1f);
            speakerRect.anchoredPosition = new Vector2(28f, -16f);
            speakerRect.sizeDelta = new Vector2(0f, 40f);

            _attitudeText = CreateText("AttitudeLabel", _panelRoot.transform, 20, FontStyle.Italic, new Color(0.75f, 0.85f, 0.95f, 0.95f), TextAnchor.MiddleRight);
            RectTransform attRect = _attitudeText.rectTransform;
            attRect.anchorMin = new Vector2(0.55f, 1f);
            attRect.anchorMax = new Vector2(1f, 1f);
            attRect.pivot = new Vector2(1f, 1f);
            attRect.anchoredPosition = new Vector2(-28f, -18f);
            attRect.sizeDelta = new Vector2(0f, 36f);

            // Dialogue Body
            _bodyText = CreateText("DialogueBody", _panelRoot.transform, 23, FontStyle.Normal, Color.white, TextAnchor.UpperLeft);
            RectTransform bodyRect = _bodyText.rectTransform;
            bodyRect.anchorMin = new Vector2(0f, 0.48f);
            bodyRect.anchorMax = new Vector2(1f, 1f);
            bodyRect.offsetMin = new Vector2(28f, 4f);
            bodyRect.offsetMax = new Vector2(-28f, -64f);

            // Continue Button
            GameObject contGo = new GameObject("ContinueButton");
            contGo.transform.SetParent(_panelRoot.transform, false);
            RectTransform contRect = contGo.AddComponent<RectTransform>();
            contRect.anchorMin = new Vector2(1f, 0f);
            contRect.anchorMax = new Vector2(1f, 0f);
            contRect.pivot = new Vector2(1f, 0f);
            contRect.anchoredPosition = new Vector2(-28f, 22f);
            contRect.sizeDelta = new Vector2(210f, 46f);

            Image contImg = contGo.AddComponent<Image>();
            contImg.color = new Color(0.18f, 0.45f, 0.34f, 0.95f);
            _continueButton = contGo.AddComponent<Button>();
            _continueButton.targetGraphic = contImg;
            _continueButton.onClick.AddListener(AdvanceCurrentNode);

            Text contLabel = CreateText("Label", contGo.transform, 20, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            contLabel.text = "Devam [Space / E]";
            StretchFull(contLabel.rectTransform);

            // Choices Vertical Container
            GameObject choicesGo = new GameObject("ChoicesContainer");
            choicesGo.transform.SetParent(_panelRoot.transform, false);
            _choicesContainer = choicesGo.AddComponent<RectTransform>();
            _choicesContainer.anchorMin = new Vector2(0f, 0f);
            _choicesContainer.anchorMax = new Vector2(1f, 0.50f);
            _choicesContainer.offsetMin = new Vector2(28f, 14f);
            _choicesContainer.offsetMax = new Vector2(-28f, -6f);

            VerticalLayoutGroup layout = choicesGo.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 8f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;
        }

        private void CreateChoiceButton(int index, DialogueChoiceOption option)
        {
            GameObject btnGo = new GameObject($"Choice_{index}");
            btnGo.transform.SetParent(_choicesContainer, false);

            Image bg = btnGo.AddComponent<Image>();
            bg.color = new Color(0.15f, 0.18f, 0.25f, 0.96f);

            Button btn = btnGo.AddComponent<Button>();
            btn.targetGraphic = bg;
            ColorBlock colors = btn.colors;
            colors.highlightedColor = new Color(0.24f, 0.36f, 0.52f, 1f);
            colors.pressedColor = new Color(0.14f, 0.22f, 0.32f, 1f);
            btn.colors = colors;
            btn.onClick.AddListener(() => OnChoiceClicked(option));

            Text txt = CreateText("Text", btnGo.transform, 19, FontStyle.Normal, new Color(0.95f, 0.96f, 1f, 1f), TextAnchor.MiddleLeft);
            txt.text = $"  {index}. {option.label}";
            StretchFull(txt.rectTransform);

            _spawnedChoiceButtons.Add(btnGo);
        }

        private Text CreateText(string objName, Transform parent, int fontSize, FontStyle style, Color color, TextAnchor align)
        {
            GameObject go = new GameObject(objName);
            go.transform.SetParent(parent, false);
            Text txt = go.AddComponent<Text>();
            txt.font = _defaultFont;
            txt.fontSize = fontSize;
            txt.fontStyle = style;
            txt.color = color;
            txt.alignment = align;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Truncate;
            txt.raycastTarget = false;
            return txt;
        }

        private static void StretchFull(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
    }
}
