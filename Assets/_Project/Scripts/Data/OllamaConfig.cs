using UnityEngine;

namespace AIArena.Data
{
    [CreateAssetMenu(fileName = "OllamaConfig", menuName = "AI Arena/Config/Ollama LLM Config")]
    public sealed class OllamaConfig : ScriptableObject
    {
        public string EndpointUrl = "http://localhost:11434/api/generate";
        public string ModelName = "qwen2.5:3b";
        [Range(1f, 15f)] public float RequestTimeoutSeconds = 4.0f;
        [Range(20, 140)] public int MaxResponseChars = 110;
        [Range(0.1f, 1.5f)] public float Temperature = 0.85f;
    }
}
