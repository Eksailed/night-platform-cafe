using System;
using UnityEngine;

namespace NightPlatform.Economy
{
    public class WalletService
    {
        public int Balance { get; private set; }

        public event Action<int> OnBalanceChanged;

        public WalletService(int initialBalance = 250)
        {
            Balance = Mathf.Max(0, initialBalance);
        }

        public void SetBalance(int amount)
        {
            Balance = Mathf.Max(0, amount);
            OnBalanceChanged?.Invoke(Balance);
        }

        public void Add(int amount)
        {
            if (amount <= 0)
            {
                return;
            }

            Balance += amount;
            OnBalanceChanged?.Invoke(Balance);
        }

        public bool TrySpend(int amount)
        {
            if (amount < 0)
            {
                return false;
            }

            if (amount == 0)
            {
                return true;
            }

            if (Balance < amount)
            {
                return false;
            }

            Balance -= amount;
            OnBalanceChanged?.Invoke(Balance);
            return true;
        }
    }
}
