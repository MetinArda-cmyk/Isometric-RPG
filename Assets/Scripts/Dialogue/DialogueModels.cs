using System;
using System.Collections.Generic;
using UnityEngine;

namespace IsometricRPG.Dialogue
{
    public enum LarryAttitude
    {
        CaptiveNeutral,
        GratefulAlly,
        SeveredDistant,
        HostileBetrayed,
        Dead
    }

    public enum LarryChoiceOutcome
    {
        None,
        RescuedDirectlyAlly,
        UsedForInfoThenRescued,
        BetrayedLeftAlive,
        BetrayedKilled,
        Ignored
    }

    [Serializable]
    public class DialogueChoiceOption
    {
        public string label;
        public string nextNodeId;
        public Action onSelected;

        public DialogueChoiceOption(string label, string nextNodeId, Action onSelected = null)
        {
            this.label = label;
            this.nextNodeId = nextNodeId;
            this.onSelected = onSelected;
        }
    }

    [Serializable]
    public class DialogueLineNode
    {
        public string id;
        public string speakerName;
        public string text;
        public string nextNodeId;
        public List<DialogueChoiceOption> choices = new List<DialogueChoiceOption>();

        public DialogueLineNode(string id, string speakerName, string text, string nextNodeId = null)
        {
            this.id = id;
            this.speakerName = speakerName;
            this.text = text;
            this.nextNodeId = nextNodeId;
        }
    }

    /// <summary>
    /// Stores persistent story flags for NPC decisions so future systems
    /// (such as Larry's stealth-follow ally AI or critical-mission ambush) can query them.
    /// </summary>
    public static class StoryDecisionState
    {
        public static LarryChoiceOutcome LarryOutcome { get; private set; } = LarryChoiceOutcome.None;
        public static LarryAttitude LarryCurrentAttitude { get; private set; } = LarryAttitude.CaptiveNeutral;
        public static bool HasCampIntelFromLarry { get; private set; }
        public static bool LarryWillAssistInfiltration => LarryOutcome == LarryChoiceOutcome.RescuedDirectlyAlly;
        public static bool LarryWillAmbushCriticalMission => LarryOutcome == LarryChoiceOutcome.BetrayedLeftAlive;

        public static void SetLarryResult(LarryChoiceOutcome outcome, LarryAttitude attitude, bool gainedIntel)
        {
            LarryOutcome = outcome;
            LarryCurrentAttitude = attitude;
            if (gainedIntel)
            {
                HasCampIntelFromLarry = true;
            }
        }

        public static void Reset()
        {
            LarryOutcome = LarryChoiceOutcome.None;
            LarryCurrentAttitude = LarryAttitude.CaptiveNeutral;
            HasCampIntelFromLarry = false;
        }
    }
}
