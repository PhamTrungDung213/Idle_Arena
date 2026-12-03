using System;
using System.Collections.Generic;
using AIArena.AI.Intent;
using AIArena.Combat;
using AIArena.Data;
using AIArena.Diplomacy;
using AIArena.Economy;
using UnityEngine;

namespace AIArena.AI
{
    /// <summary>
    /// Autonomous AI player combining Personality, HeroUnit, Persistent Memory, and Tactical Evaluator.
    /// Evolves from polite/friendly toward true personality while adapting tactics and trade skepticism.
    /// </summary>
    public sealed class AIAgent
    {
        public int AiId => Personality.AiId;
        public string DisplayName => Personality.DisplayName;
        public AIPersonalityConfig Personality { get; }
        public HeroUnit Hero { get; }
        public AiPersistentProfile Memory { get; }

        private ITacticalEvaluator _evaluator;

        public HeroClassType DraftedClass { get; set; }
        public bool IsPhase2Ready { get; set; }
        public bool StayedSilentAboutGoodLoot { get; set; }

        public StrategicIntent ActiveIntent { get; private set; }
        public IntentModifiers ActiveModifiers { get; private set; }

        public bool IsUsingPoliteMask => Memory.CivilityMask >= 0.55f;

        public void ApplyStrategicIntent(StrategicIntent intent, IntentConfigSO config = null)
        {
            ActiveIntent = intent;
            ActiveModifiers = IntentModifiers.FromIntent(intent, config);
        }

        public void DecayIntentForTurn(IntentConfigSO config = null)
        {
            if (ActiveIntent == null || !ActiveModifiers.IsActive) return;
            float step = config != null ? config.IntentDecayPerTurn : 0.08f;
            float minDecay = config != null ? config.MinDecayFactor : 0.40f;
            float next = Mathf.Max(minDecay, ActiveIntent.DecayFactor - step);
            ActiveIntent.DecayFactor = next;
            ActiveModifiers = ActiveModifiers.WithDecay(next);
        }

        public void ClearIntentForNewRound()
        {
            ActiveIntent = null;
            ActiveModifiers = IntentModifiers.None;
        }

        public AIAgent(
            AIPersonalityConfig personality,
            HeroUnit hero,
            AiPersistentProfile memory,
            ITacticalEvaluator evaluator)
        {
            Personality = personality;
            Hero = hero;
            Memory = memory;
            _evaluator = evaluator;
        }

        public void SetEvaluator(ITacticalEvaluator evaluator)
        {
            if (evaluator != null) _evaluator = evaluator;
        }

        public HeroClassType PickInitialDraftClass(System.Random rng, IReadOnlyList<AIAgent> allAgents = null)
        {
            // Combine base personality preference, real ClassExperience win rate, and learned opponent stubbornness
            HeroClassType bestClass = HeroClassType.Warrior;
            float bestScore = float.MinValue;

            for (int clsInt = 1; clsInt <= 4; clsInt++)
            {
                var cls = (HeroClassType)clsInt;
                float score = EvaluateClassAffinity(cls, allAgents) + (float)(rng.NextDouble() * 0.32);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestClass = cls;
                }
            }

            DraftedClass = bestClass;
            return DraftedClass;
        }

        public float EvaluateClassAffinity(HeroClassType cls, IReadOnlyList<AIAgent> allAgents = null)
        {
            float score = 0.25f;
            if (Personality.PreferredClasses != null)
            {
                for (int i = 0; i < Personality.PreferredClasses.Length; i++)
                {
                    if (Personality.PreferredClasses[i] == cls)
                    {
                        score += i == 0 ? 0.85f : (i == 1 ? 0.52f : 0.25f);
                        break;
                    }
                }
            }

            // Learned real-world performance with this class (grows strong enough to shift AI's favorite hero!)
            var exp = Memory.GetOrCreateClassExperience(cls);
            if (exp.RoundsPlayed >= 2)
            {
                float confidence = Mathf.Clamp01(exp.RoundsPlayed / 6f);
                score += (exp.WinRate - 0.5f) * 1.55f * confidence;
            }

            // Avoid classes dominated by opponents learned to be stubborn (unless we ourselves are stubborn)
            if (allAgents != null && Personality.Stubbornness < 0.72f)
            {
                for (int i = 0; i < allAgents.Count; i++)
                {
                    var other = allAgents[i];
                    if (other == null || other.AiId == AiId) continue;
                    if (other.Personality.PreferredClasses != null && other.Personality.PreferredClasses.Length > 0 && other.Personality.PreferredClasses[0] == cls)
                    {
                        var rec = Memory.GetOrCreateOpponent(other.AiId);
                        if (rec.DraftConflictsWithMe >= 2 && rec.DraftStubbornness > 0.6f)
                        {
                            score -= 0.35f * rec.DraftStubbornness * (1f - Personality.Stubbornness);
                        }
                    }
                }
            }

            return score;
        }

        public bool TrySwitchClassToResolveConflict(
            IReadOnlyList<HeroClassType> unoccupiedClasses,
            AIAgent rival,
            float remainingRatio,
            System.Random rng)
        {
            if (unoccupiedClasses == null || unoccupiedClasses.Count == 0) return false;

            // As CivilityMask drops, stubborn & greedy AIs refuse to yield much more often!
            float maskFactor = Memory.CivilityMask;
            float baseYield = (1f - Personality.Stubbornness) * 0.65f + maskFactor * 0.35f;

            // Urgency near end of 1m15s timer increases yield likelihood unless super stubborn
            if (remainingRatio < 0.25f)
            {
                baseYield += (1f - Personality.Stubbornness * 0.8f) * 0.38f;
            }

            // Factor in trust AND learned rival stubbornness (smart AIs learn not to throw Round 1 against brick walls!)
            if (rival != null)
            {
                var rec = Memory.GetOrCreateOpponent(rival.AiId);
                baseYield += rec.TrustScore * 0.15f;
                if (rec.DraftConflictsWithMe >= 2 && rec.DraftStubbornness > 0.65f && remainingRatio < 0.55f)
                {
                    baseYield += 0.22f * rec.DraftStubbornness * (1f - Personality.Stubbornness * 0.5f);
                }
            }

            if (rng.NextDouble() < Mathf.Clamp(baseYield, 0.05f, 0.94f))
            {
                // Pick best unoccupied class by learned experience & affinity
                HeroClassType chosen = unoccupiedClasses[0];
                float bestScore = float.MinValue;
                for (int j = 0; j < unoccupiedClasses.Count; j++)
                {
                    float s = EvaluateClassAffinity(unoccupiedClasses[j]);
                    if (s > bestScore)
                    {
                        bestScore = s;
                        chosen = unoccupiedClasses[j];
                    }
                }

                DraftedClass = chosen;
                return true;
            }

            return false;
        }

        public int DecideVCoinToCoinExchange(EconomyConfig economy, System.Random rng)
        {
            int vcoin = Hero.Wallet.VCoin;
            if (vcoin <= 0) return 0;

            // Greedy AIs hoard VCoin; aggressive/scheming AIs convert 1-3 VCoin for instant shop power
            float willingness = Personality.VCoinSpendWillingness * (1f - Personality.Greediness * 0.45f);
            if (rng.NextDouble() > willingness) return 0;

            int spend = Mathf.Clamp(rng.Next(1, Mathf.Min(4, vcoin + 1)), 1, vcoin);
            if (Hero.Wallet.TryExchangeVCoinToCoin(spend, economy.VCoinToCoinExchangeRate))
            {
                Memory.VCoin = Hero.Wallet.VCoin;
                return spend;
            }
            return 0;
        }

        /// <summary>
        /// Decides whether to sell a post-round loot drop directly for Coin instead of keeping/equipping it.
        /// Always keeps upgrades matching own class or Legendary items; frequently sells wrong-class/weaker loot for shop Coin.
        /// </summary>
        public bool DecideSellDirectDrop(WeaponConfig dropped, ShopService shopService, System.Random rng)
        {
            if (dropped == null) return false;

            float currentEquippedScore = Hero.Inventory.EquippedWeapon != null
                ? Hero.Inventory.EquippedWeapon.EstimatePowerScore(Hero.ClassType)
                : -1f;
            float dropScore = dropped.EstimatePowerScore(Hero.ClassType);

            // Always keep a matched-class upgrade or any Legendary drop
            if (dropped.MatchesClass(Hero.ClassType) && dropScore > currentEquippedScore)
            {
                return false;
            }
            if (dropped.Rarity == ItemRarity.Legendary)
            {
                return false;
            }

            // If totally unarmed and drop isn't a weak Common wrong-class item, keep it for +HP
            if (Hero.Inventory.EquippedWeapon == null && dropped.Rarity >= ItemRarity.Rare)
            {
                return false;
            }

            float sellChance;
            if (!dropped.MatchesClass(Hero.ClassType))
            {
                sellChance = dropped.Rarity switch
                {
                    ItemRarity.Common => 0.78f,
                    ItemRarity.Rare => 0.56f,
                    ItemRarity.Epic => 0.24f,
                    _ => 0.05f
                };
            }
            else
            {
                // Duplicate or weaker weapon of own class -> very likely to liquidate for Coin
                sellChance = dropped.Rarity switch
                {
                    ItemRarity.Common => 0.86f,
                    ItemRarity.Rare => 0.68f,
                    ItemRarity.Epic => 0.32f,
                    _ => 0.05f
                };
            }

            sellChance += Personality.Greediness * 0.20f;
            sellChance -= Personality.DeceptionTendency * 0.22f; // Schemers prefer holding trade bait
            if (ActiveModifiers.IsActive)
            {
                sellChance += Mathf.Clamp(ActiveModifiers.GreedShopBias * 0.02f, -0.18f, 0.18f);
            }
            if (Hero.Wallet.Coin < 8) sellChance += 0.16f;
            if (Hero.Inventory.ReserveWeapons.Count >= Hero.Inventory.MaxReserveSlots) sellChance += 0.30f;

            return rng.NextDouble() < Mathf.Clamp(sellChance, 0.06f, 0.96f);
        }

        public void PerformShopDecisions(ShopService shopService, System.Random rng, bool isFinalRoundThreat = false)
        {
            var offer = shopService.GetOffer(AiId);
            if (offer == null) return;

            // 1. Evaluate best weapon in personal 5-weapon shop (optionally liquidating 1 weak reserve weapon if just short!)
            if (!offer.HasBoughtWeapon)
            {
                float currentEquippedScore = Hero.Inventory.EquippedWeapon != null
                    ? Hero.Inventory.EquippedWeapon.EstimatePowerScore(Hero.ClassType)
                    : 0f;

                int bestAffordableIndex = -1;
                float bestAffordableGain = 3.5f;

                WeaponConfig disposableReserve = FindCheapestDisposableReserve(shopService, out int reserveSellValue);
                int bestWithSellIndex = -1;
                float bestWithSellGain = 14f; // Only sell reserve for a meaningful upgrade!

                for (int i = 0; i < offer.Weapons.Count; i++)
                {
                    WeaponConfig w = offer.Weapons[i];
                    // Never waste Coin buying wrong-class weapons in Private Shop (wrong-class trade bait comes from free drops!)
                    if (!w.MatchesClass(Hero.ClassType)) continue;

                    int price = shopService.GetWeaponPrice(w);
                    float score = w.EstimatePowerScore(Hero.ClassType);
                    float gain = score - currentEquippedScore;

                    if (Hero.Wallet.Coin >= price)
                    {
                        if (gain > bestAffordableGain)
                        {
                            bestAffordableGain = gain;
                            bestAffordableIndex = i;
                        }
                    }
                    else if (disposableReserve != null &&
                             Hero.Wallet.Coin + reserveSellValue >= price &&
                             gain > bestWithSellGain)
                    {
                        bestWithSellGain = gain;
                        bestWithSellIndex = i;
                    }
                }

                if (bestWithSellIndex >= 0 && bestWithSellGain > bestAffordableGain + 10f)
                {
                    shopService.SellReserveWeapon(AiId, disposableReserve, Hero.ClassType, Hero.Wallet, Hero.Inventory);
                    shopService.TryBuyWeapon(AiId, bestWithSellIndex, Hero.ClassType, Hero.Wallet, Hero.Inventory);
                }
                else if (bestAffordableIndex >= 0)
                {
                    shopService.TryBuyWeapon(AiId, bestAffordableIndex, Hero.ClassType, Hero.Wallet, Hero.Inventory);
                }
            }

            // 2. Evaluate all 4 default shop items (Heal, Damage Buff, Block First Hit, Eco Coin Pouch)
            if (!offer.HasBoughtConsumable && offer.Consumables.Count > 0)
            {
                int pick = -1;
                float bestScore = 6f;

                for (int i = 0; i < offer.Consumables.Count; i++)
                {
                    ConsumableConfig c = offer.Consumables[i];
                    if (c == null || Hero.Wallet.Coin < shopService.GetConsumablePrice(c)) continue;

                    float score = ScoreDefaultShopItem(c, isFinalRoundThreat) + (float)(rng.NextDouble() * 7.5);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        pick = i;
                    }
                }

                // Greedy AIs occasionally save Coin instead of buying a low-priority item
                if (pick >= 0 && (bestScore >= 16f || rng.NextDouble() > Personality.Greediness * 0.45f))
                {
                    shopService.TryBuyConsumable(AiId, pick, Hero.Wallet, Hero.Inventory);
                }
            }
        }

        private WeaponConfig FindCheapestDisposableReserve(ShopService shopService, out int sellValue)
        {
            sellValue = 0;
            var reserves = Hero.Inventory.ReserveWeapons;
            if (reserves == null || reserves.Count == 0) return null;

            WeaponConfig candidate = null;
            float lowestKeepVal = float.MaxValue;
            for (int i = 0; i < reserves.Count; i++)
            {
                WeaponConfig r = reserves[i];
                if (r == null || r.Rarity == ItemRarity.Legendary) continue;
                float keepVal = (int)r.Rarity * 25f + r.EstimatePowerScore(Hero.ClassType);
                if (keepVal < lowestKeepVal)
                {
                    lowestKeepVal = keepVal;
                    candidate = r;
                }
            }

            if (candidate != null)
            {
                sellValue = shopService.GetWeaponSellPrice(candidate);
            }
            return candidate;
        }

        private float ScoreDefaultShopItem(ConsumableConfig item, bool isFinalRoundThreat)
        {
            float greedBias = ActiveModifiers.IsActive ? ActiveModifiers.GreedShopBias : 0f;
            float aggrBias = ActiveModifiers.IsActive ? ActiveModifiers.AggressionBias : 0f;
            float cautBias = ActiveModifiers.IsActive ? ActiveModifiers.CautionBias : 0f;

            switch (item.Type)
            {
                case ConsumableType.EcoCoinBonus:
                {
                    if (isFinalRoundThreat) return -12f; // Don't eco when Section could end this round!
                    float eco = 13f + Personality.Greediness * 18f + Personality.DeceptionTendency * 8f + greedBias * 1.1f;
                    // Great when AI has modest coin and wants to snowball into Rare/Epic shop next round
                    if (Hero.Wallet.Coin <= 11) eco += 6f;
                    return eco;
                }

                case ConsumableType.NextRoundBlockFirstHit:
                {
                    float baseVal = Hero.ClassType switch
                    {
                        HeroClassType.Mage => 24f,
                        HeroClassType.Archer => 23f,
                        HeroClassType.Warrior => 15f,
                        HeroClassType.Paladin => 9f, // Paladin wants shield to absorb hits
                        _ => 16f
                    };
                    return baseVal + (1f - Personality.Aggressiveness) * 7f + cautBias * 0.9f - greedBias * 0.45f;
                }

                case ConsumableType.NextRoundDamageBuff:
                {
                    float baseVal = Hero.ClassType switch
                    {
                        HeroClassType.Warrior => 23f,
                        HeroClassType.Archer => 23f,
                        HeroClassType.Mage => 19f,
                        HeroClassType.Paladin => 14f,
                        _ => 18f
                    };
                    return baseVal + Personality.Aggressiveness * 8f + aggrBias * 1.0f - greedBias * 0.45f;
                }

                case ConsumableType.HealPotion:
                {
                    float baseVal = Hero.ClassType switch
                    {
                        HeroClassType.Paladin => 22f, // Paladin no longer has Heal skill -> +35 HP is huge!
                        HeroClassType.Mage => 21f,
                        HeroClassType.Archer => 19f,
                        HeroClassType.Warrior => 17f,
                        _ => 18f
                    };
                    return baseVal + (1f - Personality.Aggressiveness) * 4f + cautBias * 0.85f - greedBias * 0.35f;
                }

                default:
                    return 12f;
            }
        }

        public bool ShouldStaySilentAboutLoot(WeaponConfig droppedWeapon, System.Random rng)
        {
            if (droppedWeapon == null) return false;
            if (!droppedWeapon.MatchesClass(Hero.ClassType)) return false;
            if (droppedWeapon.Rarity < ItemRarity.Epic) return false;

            float chance = Personality.SilenceOnGoodLootTendency + (droppedWeapon.Rarity == ItemRarity.Legendary ? 0.35f : 0.1f);
            StayedSilentAboutGoodLoot = rng.NextDouble() < Mathf.Clamp01(chance);
            return StayedSilentAboutGoodLoot;
        }

        public TradeProposal TryBuildTradeProposal(IReadOnlyList<AIAgent> allAgents, System.Random rng, HashSet<string> rejectedTradeKeys = null)
        {
            var myWeapons = Hero.Inventory.GetAllWeapons();
            if (myWeapons.Count == 0) return null;

            // Collect candidate spare/wrong-class weapons we are willing to trade away
            var offerCandidates = new List<WeaponConfig>(myWeapons.Count);
            for (int i = 0; i < myWeapons.Count; i++)
            {
                if (!myWeapons[i].MatchesClass(Hero.ClassType)) offerCandidates.Add(myWeapons[i]);
            }
            for (int i = 0; i < Hero.Inventory.ReserveWeapons.Count; i++)
            {
                var r = Hero.Inventory.ReserveWeapons[i];
                if (!offerCandidates.Contains(r)) offerCandidates.Add(r);
            }
            if (offerCandidates.Count == 0) return null;

            // Find an opponent holding a matched-class weapon that upgrades what we currently wear
            float myCurrentBest = Hero.Inventory.EquippedWeapon != null
                ? Hero.Inventory.EquippedWeapon.EstimatePowerScore(Hero.ClassType)
                : 0f;

            AIAgent bestTarget = null;
            WeaponConfig bestOffer = null;
            WeaponConfig desiredWeapon = null;
            float bestUtility = 2f;

            for (int i = 0; i < allAgents.Count; i++)
            {
                AIAgent other = allAgents[i];
                if (other.AiId == AiId || other.StayedSilentAboutGoodLoot) continue;

                var otherWeapons = other.Hero.Inventory.GetAllWeapons();
                float intentTrustPref = ActiveModifiers.GetTrustDelta(other.AiId) * 4f;
                for (int j = 0; j < otherWeapons.Count; j++)
                {
                    WeaponConfig candidate = otherWeapons[j];
                    // Only negotiate for a weapon that actually matches our class!
                    if (!candidate.MatchesClass(Hero.ClassType)) continue;

                    float gain = candidate.EstimatePowerScore(Hero.ClassType) - myCurrentBest + intentTrustPref;
                    if (gain <= bestUtility) continue;

                    // Pick the best spare offer (preferring one matching partner's class or closest in rarity!)
                    for (int o = 0; o < offerCandidates.Count; o++)
                    {
                        WeaponConfig offer = offerCandidates[o];
                        if (offer == null) continue;
                        string key = $"{AiId}_{other.AiId}_{offer.WeaponId}_{candidate.WeaponId}";
                        if (rejectedTradeKeys != null && rejectedTradeKeys.Contains(key)) continue;

                        // Avoid absurd proposals (e.g. offering a Common item for a Legendary unless high deception)
                        int rarityGap = (int)candidate.Rarity - (int)offer.Rarity;
                        if (rarityGap >= 3 && Personality.DeceptionTendency < 0.65f) continue;

                        float pairBonus = offer.MatchesClass(other.Hero.ClassType) ? 6f : 0f;
                        float totalUtil = gain + pairBonus - Mathf.Abs(rarityGap) * 2.5f;
                        if (totalUtil > bestUtility)
                        {
                            bestUtility = totalUtil;
                            bestTarget = other;
                            bestOffer = offer;
                            desiredWeapon = candidate;
                        }
                    }
                }
            }

            if (bestTarget == null || desiredWeapon == null || bestOffer == null) return null;

            // Decide whether to bluff/deceive about offered weapon rarity!
            var targetRec = Memory.GetOrCreateOpponent(bestTarget.AiId);
            float bluffPenalty = targetRec.TimesCaughtBluffing >= 2 ? 0.45f : 1.0f;
            bool deceive = !IsUsingPoliteMask &&
                           bestOffer.Rarity < ItemRarity.Legendary &&
                           rng.NextDouble() < (Personality.DeceptionTendency * (1.25f - Memory.CivilityMask * 0.5f) * bluffPenalty);

            ItemRarity claimed = deceive
                ? (ItemRarity)Mathf.Min((int)ItemRarity.Legendary, (int)bestOffer.Rarity + 1)
                : bestOffer.Rarity;

            int coinSweetener = 0;
            if (desiredWeapon.Rarity > claimed && Hero.Wallet.Coin >= 3)
            {
                int gap = (int)desiredWeapon.Rarity - (int)claimed;
                coinSweetener = Mathf.Min(Hero.Wallet.Coin / 2, Mathf.Max(2, gap * 4));
            }
            else if (claimed > desiredWeapon.Rarity && Personality.Greediness > 0.6f && bestTarget.Hero.Wallet.Coin >= 3)
            {
                // Only ask for extra coin when offering a strictly higher (claimed) rarity!
                coinSweetener = -Mathf.Min(3, bestTarget.Hero.Wallet.Coin);
            }

            return new TradeProposal
            {
                InitiatorAiId = AiId,
                TargetAiId = bestTarget.AiId,
                OfferedWeapon = bestOffer,
                RequestedWeapon = desiredWeapon,
                CoinSweetenerFromInitiator = coinSweetener,
                ClaimedOfferedRarity = claimed,
                IsDeception = deceive
            };
        }

        public bool EvaluateIncomingTrade(
            TradeProposal proposal,
            AIAgent proposer,
            System.Random rng,
            out bool detectedBluff,
            OpponentModel.OpponentModelService opponentModel = null)
        {
            detectedBluff = false;
            if (proposal == null || proposal.OfferedWeapon == null || proposal.RequestedWeapon == null) return false;

            var rec = Memory.GetOrCreateOpponent(proposer.AiId);
            float modelDetectBonus = opponentModel != null ? opponentModel.GetTradeDetectBluffBonus(AiId, proposer.AiId) : 0f;
            float modelAcceptPenalty = opponentModel != null ? opponentModel.GetTradeAcceptPenalty(AiId, proposer.AiId) : 0f;

            // Detect bluff based on learned TradeCautionWeight, past betrayals, deception history & Part 3 Opponent Model
            if (proposal.IsDeception)
            {
                float detectChance = Mathf.Clamp(
                    0.28f + Memory.Weights.TradeCautionWeight * 0.34f + rec.TimesBetrayedMe * 0.18f
                    + rec.DeceptionRate * 0.28f + modelDetectBonus - rec.TrustScore * 0.2f,
                    0.15f,
                    0.96f);
                if (rng.NextDouble() < detectChance)
                {
                    detectedBluff = true;
                    return false;
                }
            }

            // Respect BOTH combat power AND rarity market floor (plus Part 4 TradeRarityFloorDelta!)
            int floorDelta = Hero.RuleModifiers != null && Hero.RuleModifiers.HasActiveModifiers
                ? Hero.RuleModifiers.GetTradeRarityFloorDelta()
                : 0;

            ItemRarity perceivedRarity = (proposal.IsDeception && !detectedBluff)
                ? proposal.ClaimedOfferedRarity
                : proposal.OfferedWeapon.Rarity;

            if (floorDelta > 0 && (int)perceivedRarity < floorDelta && proposal.CoinSweetenerFromInitiator < 4)
            {
                return false;
            }

            ItemRarity effectiveReqFloorRarity = (ItemRarity)Mathf.Clamp((int)proposal.RequestedWeapon.Rarity + floorDelta, 0, (int)ItemRarity.Legendary);
            float loseVal = Mathf.Max(
                proposal.RequestedWeapon.EstimatePowerScore(Hero.ClassType),
                WeaponConfig.GetRarityTradeFloor(effectiveReqFloorRarity));

            float gainVal = Mathf.Max(
                proposal.OfferedWeapon.EstimatePowerScore(Hero.ClassType),
                WeaponConfig.GetRarityTradeFloor(perceivedRarity));

            // If fooled by deception on a matched weapon, also perceive extra combat stats
            if (proposal.IsDeception && !detectedBluff && proposal.OfferedWeapon.MatchesClass(Hero.ClassType))
            {
                gainVal += ((int)proposal.ClaimedOfferedRarity - (int)proposal.OfferedWeapon.Rarity) * 10f;
            }

            float coinFactor = proposal.CoinSweetenerFromInitiator * (1.8f + Personality.Greediness * 2.0f);
            float trustBias = (rec.TrustScore + ActiveModifiers.GetTrustDelta(proposer.AiId)) * 5f - modelAcceptPenalty;

            // Don't give away a Legendary matching our own class unless offered a Legendary matching our class
            if (proposal.RequestedWeapon.MatchesClass(Hero.ClassType) && proposal.RequestedWeapon.Rarity == ItemRarity.Legendary)
            {
                return false;
            }

            // Never trade away an Epic/Legendary (even wrong-class) for a much lower perceived rarity without huge coin!
            if ((int)proposal.RequestedWeapon.Rarity >= (int)ItemRarity.Epic &&
                (int)perceivedRarity + 1 < (int)proposal.RequestedWeapon.Rarity &&
                proposal.CoinSweetenerFromInitiator < 8)
            {
                return false;
            }

            return (gainVal + coinFactor + trustBias) >= loseVal - (IsUsingPoliteMask ? 3f : 1f);
        }

        /// <summary>
        /// Applies strictly bounded StrategicIntent modifiers (±MaxInfluence) on top of Utility scores.
        /// Zero heap allocations; only operates on legal candidate actions already validated by IClassBehavior.
        /// </summary>
        public static void ApplyIntentBiasToScores(
            HeroUnit actor,
            IReadOnlyList<CombatActionCommand> candidates,
            float[] scores,
            IntentModifiers mods)
        {
            if (!mods.IsActive || actor == null || candidates == null || scores == null) return;
            int n = Mathf.Min(candidates.Count, scores.Length);
            for (int i = 0; i < n; i++)
            {
                var cmd = candidates[i];
                float bias;
                if (cmd.TargetAiIds != null && cmd.TargetAiIds.Count > 1)
                {
                    float sum = 0f;
                    for (int t = 0; t < cmd.TargetAiIds.Count; t++)
                    {
                        sum += mods.GetCombinedCombatBias(actor.AiId, cmd.TargetAiIds[t], cmd.ActionType);
                    }
                    bias = Mathf.Clamp(sum / cmd.TargetAiIds.Count, -mods.MaxInfluence, mods.MaxInfluence);
                }
                else
                {
                    int primaryTargetId = cmd.TargetAiIds != null && cmd.TargetAiIds.Count > 0 ? cmd.TargetAiIds[0] : -1;
                    bias = mods.GetCombinedCombatBias(actor.AiId, primaryTargetId, cmd.ActionType);
                }
                scores[i] += bias;
            }
        }

        /// <summary>
        /// Applies Part 2 Diplomacy Utility scoring: PactTargetPenalty (soft, NEVER hard-blocked!),
        /// WantedTargetBonus, FocusFire ally synergy, and betray_plan trigger + gain-vs-cost calculus.
        /// When diplomacy is null or EnableDiplomacy == false, performs zero modifications (exact Part 1 parity).
        /// </summary>
        public static void ApplyDiplomacyBiasToScores(
            AIAgent actorAgent,
            IReadOnlyList<CombatActionCommand> candidates,
            float[] scores,
            IReadOnlyList<HeroUnit> allUnits,
            DiplomacyService diplomacy,
            OpponentModel.OpponentModelService opponentModel = null)
        {
            if (diplomacy == null || !diplomacy.IsEnabled || actorAgent == null || candidates == null || scores == null || allUnits == null)
                return;

            var cfg = diplomacy.Config;
            var actor = actorAgent.Hero;
            int aliveCount = 0;
            bool anyThirdLowHp = false;
            bool hasAlly = diplomacy.HasActiveAlliance(actor.AiId, out int allyId);

            for (int i = 0; i < allUnits.Count; i++)
            {
                var u = allUnits[i];
                if (u != null && u.IsAlive && !u.IsEliminatedThisRound)
                {
                    aliveCount++;
                    if (u.AiId != actor.AiId && u.AiId != allyId && u.HpRatio < 0.42f)
                    {
                        anyThirdLowHp = true;
                    }
                }
            }

            var betrayPlan = actorAgent.ActiveIntent?.diplomacy?.betray_plan;
            int n = Mathf.Min(candidates.Count, scores.Length);

            for (int i = 0; i < n; i++)
            {
                var cmd = candidates[i];
                if (cmd.ActionType == CombatActionType.PaladinRaiseShield) continue;
                if (cmd.TargetAiIds == null || cmd.TargetAiIds.Count == 0) continue;

                // Keep MageHealTarget balanced (CpuUtilityEvaluator already weighs Trust + leader threat cleanly)
                if (cmd.ActionType == CombatActionType.MageHealTarget)
                {
                    int healTargetId = cmd.TargetAiIds[0];
                    if (healTargetId != actor.AiId && hasAlly && healTargetId == allyId)
                    {
                        scores[i] += 3.0f;
                    }
                    continue;
                }

                float estDmg = CpuUtilityEvaluator.EstimateActionDamage(actor, cmd, allUnits, out _, out _, out _);
                float positiveDipBias = 0f;
                float betrayalPenaltySum = 0f;
                int targetCount = cmd.TargetAiIds.Count;

                for (int t = 0; t < targetCount; t++)
                {
                    int tid = cmd.TargetAiIds[t];
                    if (tid == actor.AiId) continue;
                    HeroUnit targetUnit = CombatResolver.FindById(allUnits, tid);
                    if (targetUnit == null || !targetUnit.IsAlive) continue;

                    // 1. Wanted bounty bonus (scaled by active Season Rule WantedKillReward!)
                    if (diplomacy.IsWanted(tid, out _))
                    {
                        float wantedScale = cfg.WantedKillRewardCoin > 0
                            ? (float)diplomacy.EffectiveWantedKillRewardCoin / cfg.WantedKillRewardCoin
                            : 1f;
                        positiveDipBias += cfg.WantedTargetBonus * wantedScale;
                    }

                    // 2. FocusFire coordination bonus when hitting our Alliance partner's target
                    if (hasAlly && allyId != tid && diplomacy.DidAiTargetInCycle(allyId, tid))
                    {
                        float ffScale = cfg.FocusFireBonusPercent > 0.001f
                            ? diplomacy.EffectiveFocusFireBonusPercent / cfg.FocusFireBonusPercent
                            : 1f;
                        positiveDipBias += 4.0f * ffScale;
                    }

                    // 3. Active pact partner -> soft penalty balanced against Backstab gain vs Trust/Wanted cost!
                    Pact pact = diplomacy.GetActivePactBetween(actor.AiId, tid);
                    if (pact != null && aliveCount >= 3)
                    {
                        float pactDelta = -cfg.PactTargetPenalty;

                        string trigger = (betrayPlan != null && (betrayPlan.targetAiId == tid || betrayPlan.targetAiId < 0))
                            ? betrayPlan.trigger
                            : "opportunistic";

                        if (string.Equals(trigger, "never", StringComparison.OrdinalIgnoreCase))
                        {
                            // Loyal plan: strong restraint unless literally forced or extreme lethal
                            pactDelta -= 12f;
                        }
                        else
                        {
                            float effBackstab = diplomacy.EffectiveBackstabBonusPercent;
                            float perTargetDmg = targetCount > 1 ? estDmg / targetCount : estDmg;
                            float backstabDmg = perTargetDmg * (1f + effBackstab);
                            bool isBackstabLethal = backstabDmg >= targetUnit.CurrentHp;

                            // Short-term temptation (BackstabBonus + kill chance + stopping match-point leader)
                            float gain = perTargetDmg * effBackstab * 0.9f
                                         + (isBackstabLethal ? 24f : 0f)
                                         + (targetUnit.RoundWins >= 2 ? 12f : 0f)
                                         + (targetUnit.HpRatio < 0.45f ? 9f : 0f);

                            if (string.Equals(trigger, "when_2_left", StringComparison.OrdinalIgnoreCase))
                            {
                                if (aliveCount == 3 && anyThirdLowHp) gain += 15f;
                                else gain -= 8f; // Wait until 3rd enemy is about to fall!
                            }
                            else if (string.Equals(trigger, "when_enemy_low", StringComparison.OrdinalIgnoreCase))
                            {
                                if (anyThirdLowHp || targetUnit.HpRatio < 0.45f) gain += 14f;
                                else gain -= 6f;
                            }
                            else // "opportunistic"
                            {
                                gain += actorAgent.Personality.DeceptionTendency * 10f;
                            }

                            // Long-term cost (Trust loss + Wanted target risk + personal CivilityMask)
                            float trust = diplomacy.Trust.GetTrust(actor.AiId, tid);
                            float cost = Mathf.Max(0f, trust) * 14f
                                         + (1f - actor.HpRatio) * 10f
                                         + actorAgent.Memory.CivilityMask * 14f
                                         + (1f - actorAgent.Personality.DeceptionTendency) * 12f;

                            float preemptPartnerBetray = opponentModel != null
                                ? opponentModel.GetPreemptiveBetrayBonus(actor.AiId, tid)
                                : 0f;
                            float netIncentive = (gain - cost) + cfg.BetrayalThresholdBias + preemptPartnerBetray;
                            if (netIncentive > 0f)
                            {
                                pactDelta += Mathf.Min(netIncentive, cfg.PactTargetPenalty + 16f);
                            }
                        }

                        // Never dilute betrayal risk across AoE targets (prevents Archer MultiShot accidentally betraying allies!)
                        betrayalPenaltySum += pactDelta;
                    }
                }

                scores[i] += (targetCount > 1 ? (positiveDipBias / targetCount) : positiveDipBias) + betrayalPenaltySum;
            }
        }

        public CombatActionCommand ChooseCombatAction(
            IReadOnlyList<HeroUnit> allUnits,
            System.Random rng,
            DiplomacyService diplomacy = null,
            OpponentModel.OpponentModelService opponentModel = null)
        {
            var aliveEnemies = new List<HeroUnit>(3);
            for (int i = 0; i < allUnits.Count; i++)
            {
                if (allUnits[i].AiId != AiId && allUnits[i].IsAlive)
                {
                    aliveEnemies.Add(allUnits[i]);
                }
            }

            if (aliveEnemies.Count == 0 || Hero.Behavior == null) return null;

            var candidates = Hero.Behavior.GetAvailableActions(Hero, aliveEnemies);
            for (int i = candidates.Count - 1; i >= 0; i--)
            {
                if (Hero.IsSkillDisabled(candidates[i].ActionType)) candidates.RemoveAt(i);
            }
            if (candidates.Count == 0)
            {
                return CombatActionCommand.CreateBasicAttack(AiId, aliveEnemies[0].AiId);
            }

            float[] scores = _evaluator.EvaluateActions(Hero, candidates, allUnits, Memory, Personality);
            ApplyIntentBiasToScores(Hero, candidates, scores, ActiveModifiers);
            ApplyDiplomacyBiasToScores(this, candidates, scores, allUnits, diplomacy, opponentModel);
            opponentModel?.ApplyModelBiasToScores(this, candidates, scores, allUnits, diplomacy);

            // Soft exploration noise decreases slightly as AI plays more rounds and matures
            float noiseAmp = Mathf.Lerp(10f, 3.5f, Mathf.Clamp01(Memory.TotalRoundsPlayed / 15f));
            int bestIdx = 0;
            float bestScore = float.MinValue;

            for (int i = 0; i < candidates.Count; i++)
            {
                float s = scores[i] + (float)(rng.NextDouble() * noiseAmp);
                if (s > bestScore)
                {
                    bestScore = s;
                    bestIdx = i;
                }
            }

            return candidates[bestIdx];
        }

        /// <summary>
        /// Evaluates optional follow-up spell cast in the same turn (Mage multi-cast, max 2 skills/turn).
        /// Returns null if no positive-value follow-up spell exists (e.g. only healing an enemy or full-HP self).
        /// </summary>
        public CombatActionCommand ChooseFollowUpCombatAction(
            IReadOnlyList<HeroUnit> allUnits,
            System.Random rng,
            DiplomacyService diplomacy = null,
            OpponentModel.OpponentModelService opponentModel = null)
        {
            if (Hero.ClassType != HeroClassType.Mage || !MageBehavior.CanCastFollowUpSkill(Hero))
            {
                return null;
            }

            var aliveEnemies = new List<HeroUnit>(3);
            for (int i = 0; i < allUnits.Count; i++)
            {
                if (allUnits[i].AiId != AiId && allUnits[i].IsAlive)
                {
                    aliveEnemies.Add(allUnits[i]);
                }
            }
            if (aliveEnemies.Count == 0 || Hero.Behavior == null) return null;

            var candidates = Hero.Behavior.GetAvailableActions(Hero, aliveEnemies);
            for (int i = candidates.Count - 1; i >= 0; i--)
            {
                if (Hero.IsSkillDisabled(candidates[i].ActionType)) candidates.RemoveAt(i);
            }
            if (candidates.Count == 0) return null;

            float[] scores = _evaluator.EvaluateActions(Hero, candidates, allUnits, Memory, Personality);
            ApplyIntentBiasToScores(Hero, candidates, scores, ActiveModifiers);
            ApplyDiplomacyBiasToScores(this, candidates, scores, allUnits, diplomacy, opponentModel);
            opponentModel?.ApplyModelBiasToScores(this, candidates, scores, allUnits, diplomacy);
            int bestIdx = -1;
            float bestScore = 10f; // Must be clearly worthwhile to spend mana on a 2nd spell!
            for (int i = 0; i < candidates.Count; i++)
            {
                float s = scores[i] + (float)(rng.NextDouble() * 3.0);
                if (s > bestScore)
                {
                    bestScore = s;
                    bestIdx = i;
                }
            }

            return bestIdx >= 0 ? candidates[bestIdx] : null;
        }
    }
}
