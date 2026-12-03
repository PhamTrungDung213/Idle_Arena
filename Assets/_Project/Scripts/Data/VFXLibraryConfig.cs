using System;
using System.Collections.Generic;
using UnityEngine;

namespace AIArena.Data
{
    [Serializable]
    public struct VFXEntry
    {
        public string Key;
        public GameObject Prefab;
        public int PrewarmCount;
    }

    [CreateAssetMenu(fileName = "VFXLibraryConfig", menuName = "AI Arena/Config/VFX Library Config")]
    public sealed class VFXLibraryConfig : ScriptableObject
    {
        public List<VFXEntry> Entries = new();
    }
}
