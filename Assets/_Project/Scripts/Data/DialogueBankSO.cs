using System;
using System.Collections.Generic;
using UnityEngine;

namespace AIArena.Data
{
    [Serializable]
    public sealed class DialogueTemplateGroup
    {
        public AIPersonalityType Personality;
        public ChatIntentType Intent;
        [Tooltip("True = polite early-game mask; False = true self revealed later")]
        public bool IsMaskedPolite;
        [TextArea(1, 2)]
        public List<string> Lines = new();
    }

    [CreateAssetMenu(fileName = "DialogueBankSO", menuName = "AI Arena/Config/Dialogue Bank")]
    public sealed class DialogueBankSO : ScriptableObject
    {
        public List<DialogueTemplateGroup> Groups = new();

        public string PickLine(AIPersonalityType personality, ChatIntentType intent, bool usePoliteMask, System.Random rng)
        {
            var pool = GetLines(personality, intent, usePoliteMask);
            if (pool == null || pool.Count == 0)
            {
                return string.Empty;
            }

            return pool[rng.Next(pool.Count)];
        }

        /// <summary>
        /// Returns ONLY lines belonging to the exact requested personality (never borrowing another AI's voice!).
        /// Falls back from masked <-> unmasked within the same personality, or null if absent.
        /// </summary>
        public IReadOnlyList<string> GetLines(AIPersonalityType personality, ChatIntentType intent, bool usePoliteMask)
        {
            DialogueTemplateGroup exact = null;
            DialogueTemplateGroup fallbackMask = null;

            for (int i = 0; i < Groups.Count; i++)
            {
                var g = Groups[i];
                if (g.Intent != intent || g.Personality != personality || g.Lines == null || g.Lines.Count == 0) continue;

                if (g.IsMaskedPolite == usePoliteMask)
                {
                    exact = g;
                    break;
                }

                if (fallbackMask == null)
                {
                    fallbackMask = g;
                }
            }

            var chosen = exact ?? fallbackMask;
            return chosen != null && chosen.Lines.Count > 0 ? chosen.Lines : null;
        }
    }
}
