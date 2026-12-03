using System.Collections.Generic;
using AIArena.Data;

namespace AIArena.Combat
{
    /// <summary>
    /// Encapsulated turn action (Command Pattern) used by AI brains, CombatResolver, and timeout fallback.
    /// </summary>
    public sealed class CombatActionCommand
    {
        public int ActorAiId;
        public CombatActionType ActionType;
        public List<int> TargetAiIds = new();
        public List<MageElement> ComboElements = new();

        public static CombatActionCommand CreateBasicAttack(int actorId, int targetId)
        {
            return new CombatActionCommand
            {
                ActorAiId = actorId,
                ActionType = CombatActionType.BasicAttack,
                TargetAiIds = new List<int> { targetId }
            };
        }
    }
}
