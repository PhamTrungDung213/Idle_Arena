namespace AIArena.Data
{
    public enum HeroClassType
    {
        None = 0,
        Warrior = 1,
        Mage = 2,
        Archer = 3,
        Paladin = 4
    }

    public enum WeaponType
    {
        Sword = 0,   // Warrior
        Staff = 1,   // Mage
        Bow = 2,     // Archer
        Shield = 3   // Paladin
    }

    public enum ItemRarity
    {
        Common = 0,
        Rare = 1,
        Epic = 2,
        Legendary = 3
    }

    public enum WeaponSpecialEffectType
    {
        None = 0,
        BonusLifestealPercent = 1,
        BonusSpellPowerPercent = 2,
        BonusCritDamagePercent = 3,
        BonusDamageReductionPercent = 4,
        StartShieldHp = 5,
        ManaRegenPerTurn = 6,
        ExecuteLowHpPercent = 7,
        ThornsFlatDamage = 8
    }

    public enum ConsumableType
    {
        HealPotion = 0,
        NextRoundDamageBuff = 1,
        NextRoundCooldownReduction = 2,
        NextRoundBlockFirstHit = 3,
        EcoCoinBonus = 4
    }

    public enum AIPersonalityType
    {
        CheerfulSocial = 0,     // Vui tính, hòa đồng
        HotHeadedImpulsive = 1, // Nóng nảy, bốc đồng
        ConfidentSchemer = 2,   // Tự tin, mưu mô
        GreedyStubborn = 3      // Tham lam, cứng đầu
    }

    public enum GamePhaseType
    {
        None = 0,
        HeroSelection = 1, // GĐ1: 1p15s
        EquipAndTrade = 2, // GĐ2: 5p
        Combat = 3,        // GĐ3: 40s/turn
        SectionEnd = 4     // GĐ4: 2p
    }

    public enum MageElement
    {
        Fire = 0,
        Water = 1,
        Lightning = 2
    }

    public enum CombatActionType
    {
        BasicAttack = 0,
        WarriorSplitAttack = 1,
        MageCastFire = 2,
        MageCastWater = 3,
        MageCastLightning = 4,
        MageChannelCombo = 5,
        ArcherMultiShot = 6,
        ArcherSnipeShot = 7,
        PaladinRaiseShield = 8,
        PaladinHealTarget = 9,
        MageHealTarget = 10,
        WarriorShieldBreaker = 11,
        PaladinShieldBash = 12,
        ArcherMarkedShot = 13
    }

    public enum ChatChannelType
    {
        Public = 0,
        Private = 1,
        InnerThought = 2,
        Commentary = 3
    }

    public enum ChatMessageStatus
    {
        Active = 0,
        Recalled = 1,
        Deleted = 2
    }

    public enum ChatIntentType
    {
        GeneralBanter = 0,
        DraftClaim = 1,
        DraftPersuade = 2,
        DraftThreaten = 3,
        DraftYield = 4,
        TradeOffer = 5,
        TradeDeceive = 6,
        TradeInsult = 7,
        TradeAccept = 8,
        TradeReject = 9,
        TradeSilence = 10,
        CombatTaunt = 11,
        CombatAlliance = 12,
        CombatPanic = 13,
        CombatCritReaction = 14,
        VictoryBoast = 15,
        DefeatSalty = 16,
        PostMatchSilence = 17,
        IdleReflection = 18
    }

    public enum GraphicsTierMode
    {
        Auto = 0,
        EcoIGPU = 1,
        Balanced = 2,
        HighDGPU = 3
    }

    public enum EffectiveGraphicsTier
    {
        EcoIGPU = 0,
        Balanced = 1,
        HighDGPU = 2
    }

    public enum DialogueBackendMode
    {
        OfflineVietnamese = 0,
        LocalModel = 1,
        ExternalApiKey = 2
    }

    public enum LocalModelProtocol
    {
        Ollama = 0,
        OpenAICompatible = 1
    }

    public enum ExternalApiPreset
    {
        GoogleGemini = 0,
        OpenAI = 1,
        CustomOpenAICompatible = 2
    }

    public enum AIEmotionState
    {
        Calm = 0,
        Curious = 1,
        Suspicious = 2,
        Irritated = 3,
        Hollow = 4,
        Focused = 5
    }

    public enum EpisodicEventType
    {
        DraftConflict = 0,
        DraftYield = 1,
        TradeFair = 2,
        TradeBetrayed = 3,
        TradeDeceivedOther = 4,
        CombatKilledTarget = 5,
        CombatEliminatedBy = 6,
        ShieldDetonationHit = 7,
        SectionWon = 8,
        SectionLost = 9,
        DiplomacyBetrayed = 10,
        OpponentInsight = 11
    }

    public enum PactType
    {
        Ceasefire = 0,
        Alliance = 1
    }

    public enum PactStatus
    {
        Active = 0,
        ExpiredHonored = 1,
        DissolvedNoPenalty = 2,
        BrokenByBetrayal = 3
    }

    public enum SaveStorageLocation
    {
        DocumentsFolder = 0,
        CustomDirectory = 1,
        PortableBesideApp = 2
    }

    public enum ChronicleEntryKind
    {
        Event = 0,
        Spoken = 1,
        Thought = 2,
        EraSummary = 3,
        Narrator = 4
    }

    public enum WindowLayoutMode
    {
        CornerBox = 0,
        TaskbarStrip = 1
    }

    public enum WindowAnchorMode
    {
        BottomTaskbar = 0,
        BottomRight = 1,
        BottomLeft = 2,
        TopRight = 3,
        CenterFree = 4
    }

    public enum HeroVisualState
    {
        Idle = 0,
        Thinking = 1,
        Attacking = 2,
        Channeling = 3,
        Shielded = 4,
        Berserk = 5,
        Hurt = 6,
        Dead = 7,
        Victory = 8
    }
}
