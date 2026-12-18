using System.Collections.Generic;
using IsometricRPG.AI;
using IsometricRPG.Combat;
using IsometricRPG.Dialogue;
using UnityEngine;
using UnityEngine.UI;

namespace IsometricRPG.UI
{
    /// <summary>
    /// Tracks overhead health bars for Player (Alto), NPC (Larry), and all Enemies,
    /// plus '?' (Yellow/Suspicious) and '!' (Red/Alert) status icons above enemies.
    /// </summary>
    public class OverheadStatusManager : MonoBehaviour
    {
        [SerializeField] private RectTransform hudCanvasRect = null;
        [SerializeField] private Vector3 barOffset = new Vector3(0f, 1.85f, 0f);
        [SerializeField] private Vector3 iconExtraOffset = new Vector3(0f, 0.55f, 0f);

        private class OverheadEntry
        {
            public RectTransform root;
            public Image fillImage;
            public GameObject statusBadge;
            public Image statusBadgeBg;
            public Text statusBadgeText;
        }

        private readonly Dictionary<Transform, OverheadEntry> _entries = new Dictionary<Transform, OverheadEntry>();
        private readonly List<Transform> _staleKeys = new List<Transform>();
        private Camera _mainCamera;
        private Font _font;
        private PlayerCombatAndStealth _player;

        public void Initialize(RectTransform canvasRect)
        {
            hudCanvasRect = canvasRect;
        }

        private void Awake()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (_font == null)
            {
                _font = Font.CreateDynamicFontFromOSFont("Arial", 22);
            }
        }

        private void LateUpdate()
        {
            if (hudCanvasRect == null)
            {
                Canvas canvas = FindAnyObjectByType<Canvas>();
                if (canvas != null) hudCanvasRect = canvas.GetComponent<RectTransform>();
                if (hudCanvasRect == null) return;
            }

            if (_mainCamera == null)
            {
                _mainCamera = Camera.main;
                if (_mainCamera == null) return;
            }

            if (_player == null)
            {
                _player = FindAnyObjectByType<PlayerCombatAndStealth>();
            }

            // 1. Player (Alto)
            if (_player != null)
            {
                float ratio = _player.CurrentHealth / Mathf.Max(1f, _player.MaxHealth);
                UpdateEntry(
                    _player.transform,
                    _player.IsAlive,
                    ratio,
                    new Color(0.20f, 0.85f, 0.38f, 0.95f),
                    showStatus: false,
                    statusSymbol: null,
                    statusColor: Color.clear);
            }

            // 2. Larry NPC
            LarryNPC larry = LarryNPC.Instance;
            if (larry != null)
            {
                float ratio = larry.CurrentHealth / Mathf.Max(1f, larry.MaxHealth);
                UpdateEntry(
                    larry.transform,
                    larry.IsAlive,
                    ratio,
                    new Color(0.26f, 0.68f, 0.96f, 0.95f),
                    showStatus: false,
                    statusSymbol: null,
                    statusColor: Color.clear);
            }

            // 3. Enemies
            IReadOnlyList<EnemyStealthAI> enemies = EnemyStealthAI.All;
            for (int i = 0; i < enemies.Count; i++)
            {
                EnemyStealthAI enemy = enemies[i];
                if (enemy == null) continue;

                float ratio = enemy.CurrentHealth / Mathf.Max(1f, enemy.MaxHealth);
                bool showStatus = false;
                string symbol = string.Empty;
                Color badgeColor = Color.clear;

                if (enemy.IsAlive)
                {
                    if (enemy.State == EnemyMindState.Glance || enemy.State == EnemyMindState.Suspicious)
                    {
                        showStatus = true;
                        symbol = "?";
                        badgeColor = new Color(1f, 0.82f, 0.12f, 0.96f);
                    }
                    else if (enemy.State == EnemyMindState.AreaSearch || enemy.State == EnemyMindState.Alert)
                    {
                        showStatus = true;
                        symbol = "!";
                        badgeColor = new Color(0.95f, 0.16f, 0.16f, 0.96f);
                    }
                }

                UpdateEntry(
                    enemy.transform,
                    enemy.IsAlive,
                    ratio,
                    new Color(0.92f, 0.22f, 0.22f, 0.95f),
                    showStatus,
                    symbol,
                    badgeColor);
            }

            CleanupDestroyedEntries();
        }

        private void UpdateEntry(
            Transform target,
            bool visible,
            float healthRatio,
            Color barColor,
            bool showStatus,
            string statusSymbol,
            Color statusColor)
        {
            if (!_entries.TryGetValue(target, out OverheadEntry entry))
            {
                entry = CreateEntryUI(target.name, barColor);
                _entries[target] = entry;
            }

            if (!visible)
            {
                if (entry.root.gameObject.activeSelf) entry.root.gameObject.SetActive(false);
                return;
            }

            Vector3 screenPos = _mainCamera.WorldToScreenPoint(target.position + barOffset);
            if (screenPos.z <= 0f)
            {
                if (entry.root.gameObject.activeSelf) entry.root.gameObject.SetActive(false);
                return;
            }

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(hudCanvasRect, screenPos, null, out Vector2 localPoint))
            {
                if (!entry.root.gameObject.activeSelf) entry.root.gameObject.SetActive(true);
                entry.root.anchoredPosition = localPoint;

                RectTransform fillRect = entry.fillImage.rectTransform;
                fillRect.anchorMax = new Vector2(Mathf.Clamp01(healthRatio), 1f);
                entry.fillImage.color = barColor;

                if (showStatus)
                {
                    if (!entry.statusBadge.activeSelf) entry.statusBadge.SetActive(true);
                    entry.statusBadgeBg.color = statusColor;
                    entry.statusBadgeText.text = statusSymbol;
                    entry.statusBadgeText.color = statusSymbol == "?"
                        ? new Color(0.10f, 0.10f, 0.12f, 1f)
                        : Color.white;
                }
                else if (entry.statusBadge.activeSelf)
                {
                    entry.statusBadge.SetActive(false);
                }
            }
        }

        private OverheadEntry CreateEntryUI(string targetName, Color barColor)
        {
            GameObject rootGo = new GameObject($"Overhead_{targetName}");
            rootGo.transform.SetParent(hudCanvasRect, false);
            rootGo.transform.SetAsFirstSibling();

            RectTransform rootRect = rootGo.AddComponent<RectTransform>();
            rootRect.anchorMin = new Vector2(0.5f, 0.5f);
            rootRect.anchorMax = new Vector2(0.5f, 0.5f);
            rootRect.pivot = new Vector2(0.5f, 0.5f);
            rootRect.sizeDelta = new Vector2(74f, 10f);

            // Health bar background
            Image bgImg = rootGo.AddComponent<Image>();
            bgImg.color = new Color(0.08f, 0.08f, 0.10f, 0.85f);
            bgImg.raycastTarget = false;

            // Health bar fill
            GameObject fillGo = new GameObject("Fill");
            fillGo.transform.SetParent(rootGo.transform, false);
            RectTransform fillRect = fillGo.AddComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = new Vector2(1.5f, 1.5f);
            fillRect.offsetMax = new Vector2(-1.5f, -1.5f);

            Image fillImg = fillGo.AddComponent<Image>();
            fillImg.color = barColor;
            fillImg.raycastTarget = false;

            // Status icon badge (? / !) above health bar
            GameObject badgeGo = new GameObject("StatusBadge");
            badgeGo.transform.SetParent(rootGo.transform, false);
            RectTransform badgeRect = badgeGo.AddComponent<RectTransform>();
            badgeRect.anchorMin = new Vector2(0.5f, 1f);
            badgeRect.anchorMax = new Vector2(0.5f, 1f);
            badgeRect.pivot = new Vector2(0.5f, 0f);
            badgeRect.anchoredPosition = new Vector2(0f, 8f);
            badgeRect.sizeDelta = new Vector2(30f, 30f);

            Image badgeBg = badgeGo.AddComponent<Image>();
            badgeBg.raycastTarget = false;

            GameObject txtGo = new GameObject("Symbol");
            txtGo.transform.SetParent(badgeGo.transform, false);
            RectTransform txtRect = txtGo.AddComponent<RectTransform>();
            txtRect.anchorMin = Vector2.zero;
            txtRect.anchorMax = Vector2.one;
            txtRect.offsetMin = Vector2.zero;
            txtRect.offsetMax = Vector2.zero;

            Text badgeText = txtGo.AddComponent<Text>();
            badgeText.font = _font;
            badgeText.fontSize = 22;
            badgeText.fontStyle = FontStyle.Bold;
            badgeText.alignment = TextAnchor.MiddleCenter;
            badgeText.raycastTarget = false;

            badgeGo.SetActive(false);

            return new OverheadEntry
            {
                root = rootRect,
                fillImage = fillImg,
                statusBadge = badgeGo,
                statusBadgeBg = badgeBg,
                statusBadgeText = badgeText
            };
        }

        private void CleanupDestroyedEntries()
        {
            _staleKeys.Clear();
            foreach (KeyValuePair<Transform, OverheadEntry> kvp in _entries)
            {
                if (kvp.Key == null)
                {
                    _staleKeys.Add(kvp.Key);
                    if (kvp.Value.root != null) Destroy(kvp.Value.root.gameObject);
                }
            }

            for (int i = 0; i < _staleKeys.Count; i++)
            {
                _entries.Remove(_staleKeys[i]);
            }
        }
    }
}
