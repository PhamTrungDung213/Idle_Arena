using System.Collections.Generic;
using AIArena.Combat;
using AIArena.Data;

namespace AIArena.AI
{
    /// <summary>
    /// Strategy contract for evaluating candidate combat actions.
    /// Implemented by CpuUtilityEvaluator (zero GPU cost) and GpuMonteCarloEvaluator (Compute Shader + fallback).
    /// </summary>
    public interface ITacticalEvaluator
    {
        string BackendName { get; }
        float[] EvaluateActions(
            HeroUnit actor,
            IReadOnlyList<CombatActionCommand> candidates,
            IReadOnlyList<HeroUnit> allUnits,
            AiPersistentProfile memory,
            AIPersonalityConfig personality);
    }
}
