using System.Collections.Generic;
using AIArena.Data;

namespace AIArena.Core
{
    public struct SectionChangedEvent
    {
        public int SectionNumber;
    }

    public struct RoundChangedEvent
    {
        public int SectionNumber;
        public int RoundNumber;
    }

    public struct PhaseChangedEvent
    {
        public GamePhaseType PreviousPhase;
        public GamePhaseType CurrentPhase;
        public float DurationSeconds;
        public string PhaseLabel;
    }

    public struct PhaseTimerUpdatedEvent
    {
        public GamePhaseType Phase;
        public float RemainingSeconds;
        public float TotalSeconds;
    }

    public struct HeroDraftUpdatedEvent
    {
        public int AiId;
        public HeroClassType SelectedClass;
        public bool IsConflicting;
    }

    public struct DraftResolvedEvent
    {
        public int[] EliminatedRound1AiIds;
        public int[] ActiveRound1AiIds;
    }

    public struct WeaponDroppedEvent
    {
        public int AiId;
        public string WeaponId;
        public string WeaponName;
        public ItemRarity Rarity;
        public bool MatchesClass;
        public float CurrentLegendaryChance;
    }

    public struct WeaponEquippedEvent
    {
        public int AiId;
        public string WeaponName;
        public ItemRarity Rarity;
        public bool MatchesClass;
    }

    public struct ShopPurchasedEvent
    {
        public int AiId;
        public string ItemName;
        public int Cost;
        public bool IsWeapon;
    }

    public struct WeaponSoldEvent
    {
        public int AiId;
        public string WeaponName;
        public ItemRarity Rarity;
        public int CoinGained;
        public bool WasDirectDrop;
    }

    public struct ShopOpenedForAiEvent
    {
        public int AiId;
    }

    public struct EcoCoinPayoutEvent
    {
        public int AiId;
        public int CoinGained;
    }

    public struct TradeResolvedEvent
    {
        public int InitiatorAiId;
        public int TargetAiId;
        public string OfferedItemName;
        public string RequestedItemName;
        public int CoinDelta;
        public bool Accepted;
        public bool WasDeception;
        /// <summary>
        /// True ONLY when deception became publicly known (trade accepted & item inspected, OR bluff caught red-handed).
        /// Public observers (Part 3 Opponent Modeling, Part 5 Highlights/Commentary) MUST read this instead of WasDeception.
        /// </summary>
        public bool DeceptionRevealed;
    }

    public struct CurrencyChangedEvent
    {
        public int AiId;
        public int Coin;
        public int VCoin;
    }

    public struct DiceRolledEvent
    {
        public int[] AiOrder;
        public Dictionary<int, int> RollByAiId;
    }

    public struct TurnStartedEvent
    {
        public int ActiveAiId;
        public float TurnDuration;
    }

    public struct CombatActionExecutedEvent
    {
        public int ActorAiId;
        public int[] TargetAiIds;
        public CombatActionType ActionType;
        public string Description;
    }

    public struct CombatActionTelegraphEvent
    {
        public int ActorAiId;
        public int[] TargetAiIds;
        public CombatActionType ActionType;
        public string SkillShortName;
        public string ReactionTag;
        public bool IsExecuting;
        public bool IsFollowUp;
        public string SummaryText;
    }

    public struct DamageDealtEvent
    {
        public int AttackerAiId;
        public int TargetAiId;
        public int Amount;
        public bool IsCritical;
        public bool HitShield;
        public bool IsShieldDetonation;
        public bool IsCombo;
        public string Label;
    }

    public struct HealAppliedEvent
    {
        public int HealerAiId;
        public int TargetAiId;
        public int Amount;
        public bool IsLifesteal;
    }

    public struct ShieldStateChangedEvent
    {
        public int PaladinAiId;
        public bool IsActive;
        public int RemainingRounds;
        public int AbsorbedDamageTotal;
        public int DistinctAttackerCount;
    }

    public struct HeroStatsUpdatedEvent
    {
        public int AiId;
    }

    public struct RoundEndedEvent
    {
        public int WinnerAiId; // -1 if cancelled/draw
        public int RoundNumber;
        public bool WasWalkover;
    }

    public struct SectionVictoryEvent
    {
        public int SectionNumber;
        public int WinnerAiId;
        public int VCoinAwarded;
    }

    public struct ChatMessagePostedEvent
    {
        public string ChannelId;
        public ChatChannelType ChannelType;
        public string MessageId;
        public int SenderAiId;
        public string Text;
        public string OriginalText;
        public ChatMessageStatus Status;
        public bool HasTradeCard;
        public string TradeSummary;
        public bool IsRestoredHistory;
    }

    public struct ChatMessageUpdatedEvent
    {
        public string ChannelId;
        public string MessageId;
        public ChatMessageStatus NewStatus;
        public string DisplayText;
    }

    public struct PrivateChannelOpenedEvent
    {
        public string ChannelId;
        public int AiIdA;
        public int AiIdB;
        public string DisplayTitle;
    }

    public struct GraphicsTierChangedEvent
    {
        public EffectiveGraphicsTier EffectiveTier;
        public bool GpuComputeEnabled;
        public float ParticleMultiplier;
    }

    public struct WindowLayoutChangedEvent
    {
        public WindowLayoutMode LayoutMode;
        public int Width;
        public int Height;
    }

    public struct DialogueBackendChangedEvent
    {
        public DialogueBackendMode BackendMode;
    }

    public struct DiplomacyPactChangedEvent
    {
        public string PactId;
        public PactType Type;
        public int AiA;
        public string NameA;
        public int AiB;
        public string NameB;
        public PactStatus Status;
        public bool IsSecret;
    }

    public struct DiplomacyBetrayalEvent
    {
        public int BetrayerAiId;
        public string BetrayerName;
        public int VictimAiId;
        public string VictimName;
        public PactType BrokenPactType;
        public bool IsSecret;
    }

    public struct WantedStatusChangedEvent
    {
        public int AiId;
        public string DisplayName;
        public bool IsWanted;
        public int RemainingRounds;
        public int BountyCoin;
        public int ClaimedByAiId;
        public string ClaimedByName;
    }
}
