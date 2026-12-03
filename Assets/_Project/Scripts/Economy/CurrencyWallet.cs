using AIArena.Core;

namespace AIArena.Economy
{
    /// <summary>
    /// Tracks an AI's section Coin (reset every section) and persistent VCoin (kept across sections).
    /// Supports exchanging VCoin -> Coin at configured ratio (default 1:10).
    /// </summary>
    public sealed class CurrencyWallet
    {
        public int AiId { get; }
        public int Coin { get; private set; }
        public int VCoin { get; private set; }

        public CurrencyWallet(int aiId, int initialVCoin = 0)
        {
            AiId = aiId;
            VCoin = initialVCoin < 0 ? 0 : initialVCoin;
        }

        public void ResetSectionCoin(int startingCoin)
        {
            Coin = startingCoin < 0 ? 0 : startingCoin;
            Publish();
        }

        public void AddCoin(int amount)
        {
            if (amount <= 0) return;
            Coin += amount;
            Publish();
        }

        public bool TrySpendCoin(int amount)
        {
            if (amount <= 0) return true;
            if (Coin < amount) return false;
            Coin -= amount;
            Publish();
            return true;
        }

        public void AddVCoin(int amount)
        {
            if (amount <= 0) return;
            VCoin += amount;
            Publish();
        }

        public void SetVCoin(int amount)
        {
            VCoin = amount < 0 ? 0 : amount;
            Publish();
        }

        public bool TryExchangeVCoinToCoin(int vcoinAmount, int exchangeRate)
        {
            if (vcoinAmount <= 0 || exchangeRate <= 0 || VCoin < vcoinAmount)
            {
                return false;
            }

            VCoin -= vcoinAmount;
            Coin += vcoinAmount * exchangeRate;
            Publish();
            return true;
        }

        private void Publish()
        {
            EventBus.Instance.Publish(new CurrencyChangedEvent
            {
                AiId = AiId,
                Coin = Coin,
                VCoin = VCoin
            });
        }
    }
}
