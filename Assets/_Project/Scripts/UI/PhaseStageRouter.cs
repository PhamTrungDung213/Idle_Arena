using AIArena.Core;
using AIArena.Data;
using AIArena.StateMachine;
using UnityEngine;

namespace AIArena.UI
{
    /// <summary>
    /// Single-scene zero-reload stage router that cleanly switches between all 4 Dark Fantasy Phase Views
    /// (GĐ1 Draft Hall, GĐ2 Bazaar & Loot Chests, GĐ3 Square Combat Arena, GĐ4 Hall of Champions)
    /// with 0ms switch latency and zero GC overhead.
    /// </summary>
    public sealed class PhaseStageRouter : MonoBehaviour
    {
        [SerializeField] private Phase1DraftStageView _phase1DraftStage;
        [SerializeField] private Phase2MarketStageView _phase2MarketStage;
        [SerializeField] private CombatTurnStripView _phase3CombatStrip;
        [SerializeField] private Phase4VictoryStageView _phase4VictoryStage;
        [SerializeField] private GameObject _worldArenaHeroesRoot;

        private GamePhaseType _lastAppliedPhase = GamePhaseType.None;

        public void Wire(
            Phase1DraftStageView phase1,
            Phase2MarketStageView phase2,
            CombatTurnStripView phase3Strip,
            Phase4VictoryStageView phase4,
            GameObject worldArenaHeroesRoot)
        {
            _phase1DraftStage = phase1;
            _phase2MarketStage = phase2;
            _phase3CombatStrip = phase3Strip;
            _phase4VictoryStage = phase4;
            _worldArenaHeroesRoot = worldArenaHeroesRoot;
        }

        private void OnEnable()
        {
            EventBus.Instance.Subscribe<PhaseChangedEvent>(OnPhaseChanged);
        }

        private void OnDisable()
        {
            EventBus.Instance.Unsubscribe<PhaseChangedEvent>(OnPhaseChanged);
        }

        private void Start()
        {
            if (SectionController.HasInstance && SectionController.Instance.IsInitialized)
            {
                ApplyPhase(SectionController.Instance.CurrentPhase);
            }
        }

        private void OnPhaseChanged(PhaseChangedEvent e)
        {
            ApplyPhase(e.CurrentPhase);
        }

        public void ApplyPhase(GamePhaseType phase)
        {
            bool phaseChanged = phase != _lastAppliedPhase;
            _lastAppliedPhase = phase;

            if (_phase1DraftStage != null)
            {
                bool show1 = phase == GamePhaseType.HeroSelection;
                _phase1DraftStage.gameObject.SetActive(show1);
                if (show1) _phase1DraftStage.RefreshAll();
            }

            if (_phase2MarketStage != null)
            {
                bool show2 = phase == GamePhaseType.EquipAndTrade;
                _phase2MarketStage.gameObject.SetActive(show2);
                if (show2 && phaseChanged) _phase2MarketStage.OnStageOpened();
                else if (show2) _phase2MarketStage.RefreshAll();
            }

            if (_phase3CombatStrip != null)
            {
                bool show3 = phase == GamePhaseType.Combat;
                _phase3CombatStrip.gameObject.SetActive(show3);
            }

            if (_phase4VictoryStage != null)
            {
                bool show4 = phase == GamePhaseType.SectionEnd;
                _phase4VictoryStage.gameObject.SetActive(show4);
                if (show4) _phase4VictoryStage.RefreshAll();
            }

            // Show live 3D-pedestal pixel heroes during Combat (and hide underneath Draft/Market/Victory halls)
            if (_worldArenaHeroesRoot != null)
            {
                _worldArenaHeroesRoot.SetActive(phase == GamePhaseType.Combat || phase == GamePhaseType.None);
            }
        }
    }
}
