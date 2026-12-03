using System;
using System.Collections.Generic;
using AIArena.AI;
using AIArena.Chat;
using AIArena.Core;
using AIArena.Data;
using UnityEngine;

namespace AIArena.StateMachine
{
    /// <summary>
    /// Focused persistence service extracted from SectionController to handle mid-section snapshot
    /// serialization, resume restoration, and backup snapshots cleanly in Documents/AIArenaIdle.
    /// </summary>
    public sealed class SectionPersistenceService
    {
        public const string ProgressSaveFileName = "ai_arena_progress.json";

        public SectionProgressSaveData BuildProgressSnapshot(SectionController ctrl, float phaseRemainingSeconds)
        {
            var snap = new SectionProgressSaveData
            {
                SaveVersion = SectionProgressSaveData.CurrentSaveVersion,
                HasActiveSection = ctrl.CurrentPhase != GamePhaseType.None && ctrl.SectionNumber > 0,
                SavedAtLocal = DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss"),
                SectionNumber = ctrl.SectionNumber,
                RoundNumber = ctrl.RoundNumber,
                CurrentPhase = ctrl.CurrentPhase,
                PhaseRemainingSeconds = Mathf.Max(1f, phaseRemainingSeconds),
                LegendaryPityPercent = ctrl.DropService.PityTracker.CurrentLegendaryPercent,
                RollsSinceLastLegendary = ctrl.DropService.PityTracker.RollsSinceLastLegendary,
                LastSectionWinnerAiId = ctrl.LastSectionWinnerAiId,
                DiplomacyStateJson = ctrl.DiplomacyService != null ? JsonUtility.ToJson(ctrl.DiplomacyService.State) : "",
                SeasonStateJson = ctrl.SeasonDirector != null ? ctrl.SeasonDirector.SerializeStateJson() : ""
            };

            for (int i = 0; i < ctrl.Agents.Count; i++)
            {
                AIAgent a = ctrl.Agents[i];
                var h = a.Hero;
                var hs = new HeroProgressSnapshot
                {
                    AiId = a.AiId,
                    DraftedClass = a.DraftedClass,
                    AssignedClass = h.ClassType,
                    IsEliminatedThisRound = h.IsEliminatedThisRound,
                    RoundWins = h.RoundWins,
                    Coin = h.Wallet.Coin,
                    EquippedWeaponId = h.Inventory.EquippedWeapon != null ? h.Inventory.EquippedWeapon.WeaponId : "",
                    PendingBonusHp = h.Inventory.PendingBonusHp,
                    PendingDamageBuffPercent = h.Inventory.PendingDamageBuffPercent,
                    PendingCooldownReduction = h.Inventory.PendingCooldownReduction,
                    PendingBlockCharges = h.Inventory.PendingBlockCharges,
                    PendingEcoCoinPayout = h.Inventory.PendingEcoCoinPayout,
                    SectionDamageDealt = h.SectionDamageDealt,
                    SectionKills = h.SectionKills,
                    ActiveIntentJson = a.ActiveIntent != null ? JsonUtility.ToJson(a.ActiveIntent) : ""
                };
                for (int r = 0; r < h.Inventory.ReserveWeapons.Count; r++)
                {
                    if (h.Inventory.ReserveWeapons[r] != null)
                        hs.ReserveWeaponIds.Add(h.Inventory.ReserveWeapons[r].WeaponId);
                }
                snap.Heroes.Add(hs);
            }

            return snap;
        }

        public void SaveAll(SectionController ctrl, float phaseRemainingSeconds)
        {
            if (ctrl == null || !ctrl.IsInitialized || ctrl.MemoryStore == null) return;

            for (int i = 0; i < ctrl.Agents.Count; i++)
            {
                ctrl.MemoryStore.SyncVCoin(ctrl.Agents[i].AiId, ctrl.Agents[i].Hero.Wallet.VCoin);
            }
            ctrl.MemoryStore.LastSectionNumber = ctrl.SectionNumber;
            ctrl.MemoryStore.Save();

            var snap = BuildProgressSnapshot(ctrl, phaseRemainingSeconds);
            SaveSystem.Save(ProgressSaveFileName, snap);
        }

        public string CreateManualBackup(SectionController ctrl, float phaseRemainingSeconds)
        {
            SaveAll(ctrl, phaseRemainingSeconds);
            SaveSystem.CreateBackupSnapshot(ProgressSaveFileName, $"Sec{ctrl.SectionNumber}_R{ctrl.RoundNumber}");
            return ctrl.MemoryStore != null ? ctrl.MemoryStore.CreateBackupSnapshot(ctrl.SectionNumber) : null;
        }

        public void DeleteProgressSnapshot()
        {
            SaveSystem.Delete(ProgressSaveFileName);
        }

        public bool TryLoadAndApplySnapshot(SectionController ctrl, out SectionProgressSaveData loadedSnapshot)
        {
            loadedSnapshot = null;
            if (!SaveSystem.Exists(ProgressSaveFileName)) return false;

            var snap = SaveSystem.LoadOrCreate<SectionProgressSaveData>(ProgressSaveFileName);
            if (!snap.HasActiveSection || snap.SectionNumber <= 0 || snap.Heroes == null || snap.Heroes.Count != ctrl.Agents.Count)
            {
                return false;
            }

            ctrl.ApplyRestoredCounters(snap.SectionNumber, Mathf.Max(1, snap.RoundNumber), snap.LastSectionWinnerAiId);
            ctrl.DropService.PityTracker.RestoreState(snap.LegendaryPityPercent, snap.RollsSinceLastLegendary);

            if (ctrl.SeasonDirector != null)
            {
                ctrl.SeasonDirector.RestoreOrMigrateState(snap.SeasonStateJson, snap.SectionNumber);
            }

            if (ctrl.DiplomacyService != null)
            {
                if (!string.IsNullOrWhiteSpace(snap.DiplomacyStateJson))
                {
                    try
                    {
                        var dipState = JsonUtility.FromJson<AIArena.Diplomacy.DiplomacyState>(snap.DiplomacyStateJson);
                        ctrl.DiplomacyService.RestoreState(dipState);
                    }
                    catch
                    {
                        ctrl.DiplomacyService.ResetForNewSection();
                    }
                }
                else
                {
                    ctrl.DiplomacyService.ResetForNewSection();
                }
            }

            for (int i = 0; i < snap.Heroes.Count; i++)
            {
                HeroProgressSnapshot hs = snap.Heroes[i];
                AIAgent a = ctrl.GetAgent(hs.AiId);
                if (a == null) continue;

                a.DraftedClass = hs.DraftedClass;
                if (hs.AssignedClass != HeroClassType.None)
                {
                    ctrl.AssignClassToAgent(a, hs.AssignedClass);
                }

                a.Hero.IsEliminatedThisRound = hs.IsEliminatedThisRound;
                a.Hero.RoundWins = hs.RoundWins;
                a.Hero.SectionDamageDealt = hs.SectionDamageDealt;
                a.Hero.SectionKills = hs.SectionKills;
                a.Hero.Wallet.ResetSectionCoin(hs.Coin);

                WeaponConfig eq = ctrl.Database.GetWeaponById(hs.EquippedWeaponId);
                var reserves = new List<WeaponConfig>(hs.ReserveWeaponIds.Count);
                for (int r = 0; r < hs.ReserveWeaponIds.Count; r++)
                {
                    WeaponConfig rw = ctrl.Database.GetWeaponById(hs.ReserveWeaponIds[r]);
                    if (rw != null) reserves.Add(rw);
                }
                a.Hero.Inventory.RestoreSnapshot(eq, reserves, hs.PendingBonusHp, hs.PendingDamageBuffPercent, hs.PendingCooldownReduction, hs.PendingBlockCharges, hs.PendingEcoCoinPayout);
                a.Hero.RecalculateMaxVitals(resetCurrent: true);

                if (!string.IsNullOrWhiteSpace(hs.ActiveIntentJson))
                {
                    try
                    {
                        var restoredIntent = JsonUtility.FromJson<AIArena.AI.Intent.StrategicIntent>(hs.ActiveIntentJson);
                        a.ApplyStrategicIntent(restoredIntent, ctrl.Database != null ? ctrl.Database.IntentConfig : null);
                    }
                    catch
                    {
                        a.ClearIntentForNewRound();
                    }
                }
                else
                {
                    a.ClearIntentForNewRound();
                }

                EventBus.Instance.Publish(new HeroStatsUpdatedEvent { AiId = a.AiId });
            }

            EventBus.Instance.Publish(new SectionChangedEvent { SectionNumber = ctrl.SectionNumber });
            EventBus.Instance.Publish(new RoundChangedEvent { SectionNumber = ctrl.SectionNumber, RoundNumber = ctrl.RoundNumber });

            loadedSnapshot = snap;
            return true;
        }
    }
}
