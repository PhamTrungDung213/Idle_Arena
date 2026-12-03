using AIArena.Core;
using AIArena.Data;

namespace AIArena.Economy
{
    public sealed class TradeProposal
    {
        public int InitiatorAiId;
        public int TargetAiId;
        public WeaponConfig OfferedWeapon;
        public WeaponConfig RequestedWeapon;
        public int CoinSweetenerFromInitiator;
        public ItemRarity ClaimedOfferedRarity;
        public bool IsDeception;
    }

    /// <summary>
    /// Atomically validates and executes weapon/coin swaps between two AIs during Phase 2.
    /// </summary>
    public sealed class TradeService
    {
        public bool TryExecuteTrade(
            TradeProposal proposal,
            HeroClassType initiatorClass,
            HeroInventory initiatorInventory,
            CurrencyWallet initiatorWallet,
            HeroClassType targetClass,
            HeroInventory targetInventory,
            CurrencyWallet targetWallet)
        {
            if (proposal == null || proposal.OfferedWeapon == null || proposal.RequestedWeapon == null)
            {
                return false;
            }

            if (!initiatorInventory.ContainsWeapon(proposal.OfferedWeapon) ||
                !targetInventory.ContainsWeapon(proposal.RequestedWeapon))
            {
                return false;
            }

            if (proposal.CoinSweetenerFromInitiator > 0 && initiatorWallet.Coin < proposal.CoinSweetenerFromInitiator)
            {
                return false;
            }

            if (proposal.CoinSweetenerFromInitiator < 0 && targetWallet.Coin < -proposal.CoinSweetenerFromInitiator)
            {
                return false;
            }

            // Execute atomic swap
            initiatorInventory.RemoveWeapon(proposal.OfferedWeapon, initiatorClass);
            targetInventory.RemoveWeapon(proposal.RequestedWeapon, targetClass);

            initiatorInventory.AddWeapon(proposal.RequestedWeapon, initiatorClass);
            targetInventory.AddWeapon(proposal.OfferedWeapon, targetClass);

            if (proposal.CoinSweetenerFromInitiator > 0)
            {
                initiatorWallet.TrySpendCoin(proposal.CoinSweetenerFromInitiator);
                targetWallet.AddCoin(proposal.CoinSweetenerFromInitiator);
            }
            else if (proposal.CoinSweetenerFromInitiator < 0)
            {
                int delta = -proposal.CoinSweetenerFromInitiator;
                targetWallet.TrySpendCoin(delta);
                initiatorWallet.AddCoin(delta);
            }

            EventBus.Instance.Publish(new TradeResolvedEvent
            {
                InitiatorAiId = proposal.InitiatorAiId,
                TargetAiId = proposal.TargetAiId,
                OfferedItemName = proposal.OfferedWeapon.DisplayName,
                RequestedItemName = proposal.RequestedWeapon.DisplayName,
                CoinDelta = proposal.CoinSweetenerFromInitiator,
                Accepted = true,
                WasDeception = proposal.IsDeception,
                DeceptionRevealed = proposal.IsDeception
            });

            return true;
        }
    }
}
