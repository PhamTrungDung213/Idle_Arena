using System;
using System.Collections.Generic;
using AIArena.Core;

namespace AIArena.Combat
{
    /// <summary>
    /// Rolls 6-sided dice (1..6) for all active combatants and produces descending turn order
    /// with deterministic tie-breaking.
    /// </summary>
    public static class TurnOrderRoller
    {
        public static int[] RollTurnOrder(IReadOnlyList<HeroUnit> activeUnits, System.Random rng, out Dictionary<int, int> displayedRolls)
        {
            displayedRolls = new Dictionary<int, int>(activeUnits.Count);
            var entries = new List<(int aiId, int face, int tieBreaker)>(activeUnits.Count);

            for (int i = 0; i < activeUnits.Count; i++)
            {
                HeroUnit unit = activeUnits[i];
                if (unit == null || !unit.IsAlive) continue;
                int face = rng.Next(1, 7); // 1..6 inclusive
                int tie = rng.Next(0, 100000);
                displayedRolls[unit.AiId] = face;
                entries.Add((unit.AiId, face, tie));
            }

            entries.Sort((a, b) =>
            {
                int cmp = b.face.CompareTo(a.face);
                return cmp != 0 ? cmp : b.tieBreaker.CompareTo(a.tieBreaker);
            });

            var order = new int[entries.Count];
            for (int i = 0; i < entries.Count; i++)
            {
                order[i] = entries[i].aiId;
            }

            EventBus.Instance.Publish(new DiceRolledEvent
            {
                AiOrder = order,
                RollByAiId = displayedRolls
            });

            return order;
        }
    }
}
