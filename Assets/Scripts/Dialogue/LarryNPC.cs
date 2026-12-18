using System.Collections.Generic;
using IsometricRPG.AI;
using IsometricRPG.Combat;
using UnityEngine;
using UnityEngine.InputSystem;

namespace IsometricRPG.Dialogue
{
    /// <summary>
    /// Interactive NPC (Larry) placed near the enemy camp outskirts.
    /// All dialogue lines, choices, and attitude labels are editable directly in the Unity Inspector.
    /// </summary>
    public class LarryNPC : MonoBehaviour
    {
        public static LarryNPC Instance { get; private set; }

        [Header("NPC Temel Ayarlar")]
        [SerializeField] private string npcDisplayName = "Larry";
        [SerializeField] private string playerDisplayName = "Alto";
        [SerializeField] private float maxHealth = 100f;
        [SerializeField] private float interactRange = 3.2f;
        [SerializeField] private Transform playerTarget = null;
        [SerializeField] private Renderer bodyRenderer = null;

        [Header("1) Giriş Diyaloğu (Karar Öncesi)")]
        [TextArea(2, 4)]
        [SerializeField] private string introLine1_Larry =
            "Hey... sessiz ol! Beni bu düşman kampının dışına bağlayıp bıraktılar. Sen onların devriyelerinden biri değilsin, değil mi?";
        [TextArea(2, 4)]
        [SerializeField] private string introLine2_Alto =
            "Adım Alto. Bu düşman kampına sızmaya çalışıyorum. Sen kimsin ve burada ne işin var?";
        [TextArea(2, 4)]
        [SerializeField] private string introLine3_LarryPrompt =
            "Ben Larry. Günlerdir muhafızların nöbet aralıklarını ve kampın açıklarını izledim. İplerimi çözersen sana borçlu kalmam... Ne yapacaksın Alto?";

        [Header("2) Ana Karar Seçenekleri (4 Seçim Butonu)")]
        [SerializeField] private string choice1_DirectRescueButton =
            "Larry'i doğrudan kurtar. (Bilgi sormadan serbest bırak)";
        [SerializeField] private string choice2_InfoThenRescueButton =
            "Önce bilgi edin ve Larry'den faydalan, ardından kurtar.";
        [SerializeField] private string choice3_BetrayButton =
            "Diyaloğa gir, bilgi al ama kurtarma vaadini tutma. (İhanet / Öldür)";
        [SerializeField] private string choice4_IgnoreButton =
            "Görmezden gel ve umursama.";

        [Header("3) Seçim 1 Sonucu: Doğrudan Kurtarma (Müttefik)")]
        [TextArea(2, 4)]
        [SerializeField] private string choice1_ResultText =
            "Hiçbir şey talep etmeden iplerimi çözdün... Bunu asla unutmayacağım Alto! Sana borçlu kalmak istemem; kampa sızmanda yanında olup sana yardım edeceğim.";

        [Header("4) Seçim 2 Akışı: Bilgi Al -> Kurtar (Bağ Kopar)")]
        [TextArea(2, 4)]
        [SerializeField] private string choice2_AltoAskIntel =
            "Önce bana kampın nöbet düzenini ve zayıf noktalarını anlat. İplerini ondan sonra çözerim.";
        [TextArea(2, 4)]
        [SerializeField] private string choice2_LarryGivesIntel =
            "Pekâlâ... Kuzey meydanındaki nöbetçi çan kulesinin etrafında geniş tur atıyor; Doğu pazarında ise tezgâhların arkasından gizlice geçebilirsin. Koşarsan ayak sesini duyarlar, unutma.";
        [TextArea(2, 4)]
        [SerializeField] private string choice2_AltoConfirm =
            "Bilgiler için sağ ol Larry. Şimdi iplerini çözüyorum.";
        [SerializeField] private string choice2_ReleaseButton =
            "Larry'i serbest bırak.";
        [TextArea(2, 4)]
        [SerializeField] private string choice2_ResultSevered =
            "İplerimi çözdün ama beni sadece bilgi için kullandığın açık Alto. Tutsaklıktan kurtuldum, şimdi kendi yoluma gidiyorum. Bundan sonra aramızda hiçbir bağ yok.";

        [Header("5) Seçim 3 Akışı: İhanet veya Öldürme")]
        [TextArea(2, 4)]
        [SerializeField] private string choice3_AltoFalsePromise =
            "Bana kamp hakkında bildiğin her şeyi anlat Larry. Seni buradan çıkaracağıma söz veriyorum.";
        [TextArea(2, 4)]
        [SerializeField] private string choice3_LarryTrustsAndGivesIntel =
            "Tamam, güveniyorum... Muhafızlardan biri ölürse diğerleri cesedi görünce alarm verip etrafı daire şeklinde arıyor. Taş atıp dikkatlerini dağıtabilirsin. Hadi şimdi sözünü tut ve beni çöz Alto!";
        [SerializeField] private string choice3A_LeaveAliveButton =
            "Sözünü tutma, Larry'i tutsak bırakıp ayrıl. (İhanet - Hayatta bırak)";
        [SerializeField] private string choice3B_KillButton =
            "Larry'i sustur ve öldür. (İhanet - NPC Ölümü)";
        [TextArea(2, 4)]
        [SerializeField] private string choice3A_ResultBetrayedAlive =
            "Beni kullandın ve burada ölüme terk ettin! Bu ihaneti unutmayacağım Alto... Buradan kurtulduğum gün, en kritik görevinde karşına çıkıp her şeyi mahvedeceğim!";
        [TextArea(2, 4)]
        [SerializeField] private string choice3B_ResultKilled =
            "Demek en başından beri... niyetin buydu... Alto...";

        [Header("6) Karar Sonrası Tekrar Konuşma Cümleleri")]
        [TextArea(2, 3)]
        [SerializeField] private string postDecision_AllyText =
            "Sana borçluyum Alto. Kampa sızarken arkandayım; tehlike çıkarsa yanında savaşırım.";
        [TextArea(2, 3)]
        [SerializeField] private string postDecision_SeveredText =
            "Benden alacağını aldın Alto. Artık seninle hiçbir bağım yok, yoluma çıkma.";
        [TextArea(2, 3)]
        [SerializeField] private string postDecision_HostileText =
            "Hâlâ karşıma geçmeye yüzün var mı Alto? En kritik anında bu ihanetin bedelini ödeyeceksin!";

        [Header("7) Tavır Etiketleri (Diyalog Sağ Üst)")]
        [SerializeField] private string label_Neutral = "Tavır: Tutsak / Temkinli";
        [SerializeField] private string label_Ally = "Tavır: Minnettar Müttefik";
        [SerializeField] private string label_Severed = "Tavır: Mesafeli (Bağ Koptu)";
        [SerializeField] private string label_Hostile = "Tavır: Öfkeli / Düşman (İhanet)";
        [SerializeField] private string label_Dead = "Durum: Ölü";

        [Header("Görsel Tavır Renkleri")]
        [SerializeField] private Color neutralColor = new Color(0.28f, 0.56f, 0.88f, 1f);
        [SerializeField] private Color allyColor = new Color(0.22f, 0.82f, 0.45f, 1f);
        [SerializeField] private Color severedColor = new Color(0.55f, 0.57f, 0.62f, 1f);
        [SerializeField] private Color hostileColor = new Color(0.88f, 0.24f, 0.20f, 1f);

        private LarryAttitude _attitude = LarryAttitude.CaptiveNeutral;
        private LarryChoiceOutcome _outcome = LarryChoiceOutcome.None;
        private float _currentHealth;
        private bool _decisionFinalized;
        private Material _runtimeMaterial;

        public string DisplayName => npcDisplayName;
        public LarryAttitude Attitude => _attitude;
        public LarryChoiceOutcome Outcome => _outcome;
        public float CurrentHealth => _currentHealth;
        public float MaxHealth => maxHealth;
        public bool IsAlive => _attitude != LarryAttitude.Dead && _currentHealth > 0f;

        public bool IsPlayerInRange
        {
            get
            {
                if (!IsAlive || playerTarget == null) return false;
                Vector3 diff = playerTarget.position - transform.position;
                diff.y = 0f;
                return diff.sqrMagnitude <= interactRange * interactRange;
            }
        }

        private void Awake()
        {
            Instance = this;
            _currentHealth = maxHealth;
            if (bodyRenderer == null)
            {
                bodyRenderer = GetComponent<Renderer>();
            }

            if (GetComponent<LarryCompanionAI>() == null)
            {
                gameObject.AddComponent<LarryCompanionAI>();
            }
        }

        public void TakeDamage(float damage)
        {
            if (!IsAlive) return;

            _currentHealth = Mathf.Max(0f, _currentHealth - damage);
            CharacterAnimationDriver animDriver = GetComponent<CharacterAnimationDriver>();

            if (_currentHealth <= 0f)
            {
                _attitude = LarryAttitude.Dead;
                Collider col = GetComponent<Collider>();
                if (col != null) col.enabled = false;

                if (animDriver != null)
                {
                    animDriver.SetDead(true);
                }

                if (animDriver == null || !animDriver.HasSpriteAnimator)
                {
                    transform.position = new Vector3(transform.position.x, 0.45f, transform.position.z);
                    transform.rotation = Quaternion.Euler(90f, transform.eulerAngles.y, 0f);
                }

                Debug.Log("[Combat] Larry defeated!");
            }
            else if (animDriver != null)
            {
                animDriver.TriggerHit();
            }
        }

        private void Start()
        {
            if (playerTarget == null)
            {
                GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
                if (playerObj != null) playerTarget = playerObj.transform;
            }

            ApplyAttitudeVisual();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_runtimeMaterial != null) Destroy(_runtimeMaterial);
        }

        private void Update()
        {
            if (!IsAlive || DialogueUIController.IsDialogueActive) return;

            if (playerTarget == null)
            {
                GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
                if (playerObj != null) playerTarget = playerObj.transform;
                if (playerTarget == null) return;
            }

            if (!IsPlayerInRange) return;

            Keyboard kb = Keyboard.current;
            if (kb != null && kb.eKey.wasPressedThisFrame)
            {
                PlayerCombatAndStealth combat = playerTarget.GetComponent<PlayerCombatAndStealth>();
                if (combat != null && combat.AvailableStealthTarget != null)
                {
                    return;
                }

                StartConversation();
            }
        }

        public void StartConversation()
        {
            DialogueUIController ui = DialogueUIController.Instance;
            if (ui == null)
            {
                ui = FindAnyObjectByType<DialogueUIController>();
                if (ui == null)
                {
                    GameObject go = new GameObject("DialogueManager");
                    ui = go.AddComponent<DialogueUIController>();
                }
            }

            ClickToMoveController moveCtrl = playerTarget != null ? playerTarget.GetComponent<ClickToMoveController>() : null;
            if (moveCtrl != null) moveCtrl.StopMovement();

            FaceEachOther();

            List<DialogueLineNode> nodes = _decisionFinalized ? BuildPostDecisionDialogue() : BuildMainDialogue();
            ui.StartDialogue(nodes, "start", GetAttitudeDisplayLabel);
        }

        private List<DialogueLineNode> BuildMainDialogue()
        {
            List<DialogueLineNode> nodes = new List<DialogueLineNode>();

            nodes.Add(new DialogueLineNode("start", npcDisplayName, introLine1_Larry, "alto_intro"));
            nodes.Add(new DialogueLineNode("alto_intro", playerDisplayName, introLine2_Alto, "larry_plea"));

            DialogueLineNode choiceNode = new DialogueLineNode("larry_plea", npcDisplayName, introLine3_LarryPrompt);
            choiceNode.choices.Add(new DialogueChoiceOption(choice1_DirectRescueButton, "result_direct_rescue", OnChooseDirectRescue));
            choiceNode.choices.Add(new DialogueChoiceOption(choice2_InfoThenRescueButton, "info_then_rescue_1"));
            choiceNode.choices.Add(new DialogueChoiceOption(choice3_BetrayButton, "betray_info_1"));
            choiceNode.choices.Add(new DialogueChoiceOption(choice4_IgnoreButton, null, OnChooseIgnore));
            nodes.Add(choiceNode);

            // Seçim 1 Sonucu
            nodes.Add(new DialogueLineNode("result_direct_rescue", npcDisplayName, choice1_ResultText, null));

            // Seçim 2 Akışı
            nodes.Add(new DialogueLineNode("info_then_rescue_1", playerDisplayName, choice2_AltoAskIntel, "info_then_rescue_2"));
            nodes.Add(new DialogueLineNode("info_then_rescue_2", npcDisplayName, choice2_LarryGivesIntel, "info_then_rescue_confirm"));

            DialogueLineNode confirmRescue = new DialogueLineNode("info_then_rescue_confirm", playerDisplayName, choice2_AltoConfirm);
            confirmRescue.choices.Add(new DialogueChoiceOption(choice2_ReleaseButton, "result_used_rescue", OnChooseInfoThenRescue));
            nodes.Add(confirmRescue);

            nodes.Add(new DialogueLineNode("result_used_rescue", npcDisplayName, choice2_ResultSevered, null));

            // Seçim 3 Akışı
            nodes.Add(new DialogueLineNode("betray_info_1", playerDisplayName, choice3_AltoFalsePromise, "betray_info_2"));

            DialogueLineNode betrayDecision = new DialogueLineNode("betray_info_2", npcDisplayName, choice3_LarryTrustsAndGivesIntel);
            betrayDecision.choices.Add(new DialogueChoiceOption(choice3A_LeaveAliveButton, "result_betray_alive", OnChooseBetrayLeaveAlive));
            betrayDecision.choices.Add(new DialogueChoiceOption(choice3B_KillButton, "result_betray_kill", OnChooseBetrayKill));
            nodes.Add(betrayDecision);

            nodes.Add(new DialogueLineNode("result_betray_alive", npcDisplayName, choice3A_ResultBetrayedAlive, null));
            nodes.Add(new DialogueLineNode("result_betray_kill", npcDisplayName, choice3B_ResultKilled, null));

            return nodes;
        }

        private List<DialogueLineNode> BuildPostDecisionDialogue()
        {
            List<DialogueLineNode> nodes = new List<DialogueLineNode>();

            switch (_attitude)
            {
                case LarryAttitude.GratefulAlly:
                    nodes.Add(new DialogueLineNode("start", npcDisplayName, postDecision_AllyText, null));
                    break;
                case LarryAttitude.SeveredDistant:
                    nodes.Add(new DialogueLineNode("start", npcDisplayName, postDecision_SeveredText, null));
                    break;
                case LarryAttitude.HostileBetrayed:
                    nodes.Add(new DialogueLineNode("start", npcDisplayName, postDecision_HostileText, null));
                    break;
            }

            return nodes;
        }

        private void OnChooseDirectRescue()
        {
            _attitude = LarryAttitude.GratefulAlly;
            _outcome = LarryChoiceOutcome.RescuedDirectlyAlly;
            _decisionFinalized = true;
            StoryDecisionState.SetLarryResult(_outcome, _attitude, gainedIntel: false);
            ApplyAttitudeVisual();
        }

        private void OnChooseInfoThenRescue()
        {
            _attitude = LarryAttitude.SeveredDistant;
            _outcome = LarryChoiceOutcome.UsedForInfoThenRescued;
            _decisionFinalized = true;
            StoryDecisionState.SetLarryResult(_outcome, _attitude, gainedIntel: true);
            ApplyAttitudeVisual();
        }

        private void OnChooseBetrayLeaveAlive()
        {
            _attitude = LarryAttitude.HostileBetrayed;
            _outcome = LarryChoiceOutcome.BetrayedLeftAlive;
            _decisionFinalized = true;
            StoryDecisionState.SetLarryResult(_outcome, _attitude, gainedIntel: true);
            ApplyAttitudeVisual();
        }

        private void OnChooseBetrayKill()
        {
            _currentHealth = 0f;
            _attitude = LarryAttitude.Dead;
            _outcome = LarryChoiceOutcome.BetrayedKilled;
            _decisionFinalized = true;
            StoryDecisionState.SetLarryResult(_outcome, _attitude, gainedIntel: true);

            Collider col = GetComponent<Collider>();
            if (col != null) col.enabled = false;

            CharacterAnimationDriver animDriver = GetComponent<CharacterAnimationDriver>();
            if (animDriver != null) animDriver.SetDead(true);

            transform.position = new Vector3(transform.position.x, 0.45f, transform.position.z);
            transform.rotation = Quaternion.Euler(90f, transform.eulerAngles.y, 0f);
            NoiseRingVisual.Spawn(transform.position, 1.4f, 0.35f, new Color(0.95f, 0.2f, 0.2f, 0.9f));
        }

        private void OnChooseIgnore()
        {
            _attitude = LarryAttitude.CaptiveNeutral;
            _outcome = LarryChoiceOutcome.Ignored;
            _decisionFinalized = false;
            StoryDecisionState.SetLarryResult(_outcome, _attitude, gainedIntel: false);
        }

        private void FaceEachOther()
        {
            if (playerTarget == null) return;

            Vector3 toPlayer = playerTarget.position - transform.position;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude > 0.001f)
            {
                transform.rotation = Quaternion.LookRotation(toPlayer.normalized, Vector3.up);
                playerTarget.rotation = Quaternion.LookRotation(-toPlayer.normalized, Vector3.up);
            }
        }

        private void ApplyAttitudeVisual()
        {
            if (bodyRenderer == null) return;

            Color targetColor = neutralColor;
            switch (_attitude)
            {
                case LarryAttitude.GratefulAlly:
                    targetColor = allyColor;
                    break;
                case LarryAttitude.SeveredDistant:
                    targetColor = severedColor;
                    break;
                case LarryAttitude.HostileBetrayed:
                    targetColor = hostileColor;
                    break;
            }

            if (_runtimeMaterial == null)
            {
                _runtimeMaterial = new Material(bodyRenderer.sharedMaterial);
                bodyRenderer.material = _runtimeMaterial;
            }

            if (_runtimeMaterial.HasProperty("_BaseColor"))
            {
                _runtimeMaterial.SetColor("_BaseColor", targetColor);
            }
            else if (_runtimeMaterial.HasProperty("_Color"))
            {
                _runtimeMaterial.SetColor("_Color", targetColor);
            }
        }

        private string GetAttitudeDisplayLabel()
        {
            switch (_attitude)
            {
                case LarryAttitude.GratefulAlly: return label_Ally;
                case LarryAttitude.SeveredDistant: return label_Severed;
                case LarryAttitude.HostileBetrayed: return label_Hostile;
                case LarryAttitude.Dead: return label_Dead;
                default: return label_Neutral;
            }
        }
    }
}
