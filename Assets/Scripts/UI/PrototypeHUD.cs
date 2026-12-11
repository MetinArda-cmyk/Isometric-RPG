using IsometricRPG.AI;
using IsometricRPG.Combat;
using UnityEngine;
using UnityEngine.UI;

namespace IsometricRPG.UI
{
    public class PrototypeHUD : MonoBehaviour
    {
        [Header("Scene UI References")]
        [SerializeField] private PlayerCombatAndStealth playerCombat = null;
        [SerializeField] private RectTransform hudCanvasRect = null;
        [SerializeField] private RectTransform stealthPromptBadge = null;
        [SerializeField] private Text stealthPromptText = null;

        [Header("World Placement")]
        [SerializeField] private Vector3 headOffset = new Vector3(0f, 2.15f, 0f);
        [SerializeField] private string stealthKeyLabel = "[E]";

        private Camera _mainCamera;

        private void Start()
        {
            _mainCamera = Camera.main;
            if (playerCombat == null)
            {
                playerCombat = FindAnyObjectByType<PlayerCombatAndStealth>();
            }
            if (stealthPromptText != null)
            {
                stealthPromptText.text = stealthKeyLabel;
            }
            if (stealthPromptBadge != null)
            {
                stealthPromptBadge.gameObject.SetActive(false);
            }
        }

        private void LateUpdate()
        {
            if (stealthPromptBadge == null || hudCanvasRect == null)
            {
                return;
            }

            if (playerCombat == null)
            {
                playerCombat = FindAnyObjectByType<PlayerCombatAndStealth>();
                if (playerCombat == null)
                {
                    stealthPromptBadge.gameObject.SetActive(false);
                    return;
                }
            }

            EnemyStealthAI target = playerCombat.AvailableStealthTarget;
            if (target == null || !target.IsAlive)
            {
                if (stealthPromptBadge.gameObject.activeSelf)
                {
                    stealthPromptBadge.gameObject.SetActive(false);
                }
                return;
            }

            if (_mainCamera == null)
            {
                _mainCamera = Camera.main;
                if (_mainCamera == null) return;
            }

            Vector3 screenPos = _mainCamera.WorldToScreenPoint(target.transform.position + headOffset);
            if (screenPos.z <= 0f)
            {
                stealthPromptBadge.gameObject.SetActive(false);
                return;
            }

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    hudCanvasRect,
                    screenPos,
                    null,
                    out Vector2 localPoint))
            {
                stealthPromptBadge.anchoredPosition = localPoint;
                if (stealthPromptText != null && stealthPromptText.text != stealthKeyLabel)
                {
                    stealthPromptText.text = stealthKeyLabel;
                }
                if (!stealthPromptBadge.gameObject.activeSelf)
                {
                    stealthPromptBadge.gameObject.SetActive(true);
                }
            }
        }
    }
}
