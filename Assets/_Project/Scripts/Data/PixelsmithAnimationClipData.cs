using System;
using UnityEngine;

namespace AIArena.Data
{
    public enum StatusEffectIconType
    {
        Burn,
        ArmorBreak,
        Marked
    }

    [Serializable]
    public struct PixelsmithFrameEvent
    {
        public int FrameIndex;
        public string EventName;
    }

    [Serializable]
    public sealed class PixelsmithAnimClip
    {
        public string ClipName;
        public bool Loop;
        public Sprite[] Frames = Array.Empty<Sprite>();
        public float[] FrameDurationsSec = Array.Empty<float>();
        public PixelsmithFrameEvent[] Events = Array.Empty<PixelsmithFrameEvent>();

        public bool IsValid => Frames != null && Frames.Length > 0;

        public float GetFrameDuration(int index)
        {
            if (FrameDurationsSec == null || FrameDurationsSec.Length == 0) return 0.10f;
            int clamped = Mathf.Clamp(index, 0, FrameDurationsSec.Length - 1);
            return Mathf.Max(0.02f, FrameDurationsSec[clamped]);
        }

        public float TotalDurationSec
        {
            get
            {
                if (Frames == null || Frames.Length == 0) return 0f;
                float sum = 0f;
                for (int i = 0; i < Frames.Length; i++) sum += GetFrameDuration(i);
                return sum;
            }
        }
    }
}
