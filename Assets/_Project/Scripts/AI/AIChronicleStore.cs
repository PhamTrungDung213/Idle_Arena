using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using AIArena.Core;
using AIArena.Data;
using UnityEngine;

namespace AIArena.AI
{
    [Serializable]
    public sealed class ChronicleRecord
    {
        public string Timestamp;
        public int Section;
        public int Round;
        public int AiId;
        public string SenderName;
        public string SenderColorHex;
        public int TargetAiId = -1;
        public string TargetName;
        public ChronicleEntryKind Kind;
        public string ChannelId;
        public string Subject;
        public float EmotionalWeight;
        public string Text;
    }

    /// <summary>
    /// Tier 1 Append-Only Lifetime Chronicle Store (ai_chronicle.jsonl).
    /// Records every notable event, era summary, spoken line, and inner thought across infinite sessions.
    /// Never loads the whole file into RAM: uses batched 10s disk flushes, 25 MB auto-rotation,
    /// a strictly bounded 250-entry/AI salient index (~60 KB RAM), and fast 64 KB tail-seeking for chat restore.
    /// </summary>
    public sealed class AIChronicleStore
    {
        public const string ActiveFileName = "ai_chronicle.jsonl";
        public const long RotationBytes = 25L * 1024L * 1024L;
        public const int MaxSalientPerAi = 250;

        private readonly List<ChronicleRecord> _pendingWrites = new(64);
        private readonly Dictionary<int, List<ChronicleRecord>> _salientByAi = new();
        private long _totalLineCount;
        private long _totalBytes;

        public long TotalLineCount => _totalLineCount;
        public long TotalBytes => _totalBytes;
        public bool Enabled { get; set; } = true;

        public AIChronicleStore(bool loadExisting = true)
        {
            if (loadExisting)
            {
                ReloadIndexAndStats();
            }
        }

        public void Append(ChronicleRecord record)
        {
            if (!Enabled || record == null || string.IsNullOrWhiteSpace(record.Text)) return;
            if (string.IsNullOrEmpty(record.Timestamp))
                record.Timestamp = DateTime.Now.ToString("HH:mm:ss");

            _pendingWrites.Add(record);
            _totalLineCount++;
            _totalBytes += Encoding.UTF8.GetByteCount(record.Text) + 120;

            IndexIfSalient(record);
        }

        public void Flush()
        {
            if (_pendingWrites.Count == 0) return;

            try
            {
                string path = SaveSystem.GetFullPath(ActiveFileName);
                RotateIfOversized(path);

                var sb = new StringBuilder(_pendingWrites.Count * 180);
                for (int i = 0; i < _pendingWrites.Count; i++)
                {
                    sb.Append(JsonUtility.ToJson(_pendingWrites[i], false));
                    sb.Append('\n');
                }

                File.AppendAllText(path, sb.ToString(), Encoding.UTF8);
                _pendingWrites.Clear();
                RefreshDiskByteStats();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AIChronicleStore] Flush skipped safely: {ex.Message}");
            }
        }

        public IReadOnlyList<ChronicleRecord> GetSalientIndexForAi(int aiId)
        {
            return _salientByAi.TryGetValue(aiId, out var list) ? list : Array.Empty<ChronicleRecord>();
        }

        /// <summary>
        /// Reads only the last ~64 KB of the active JSONL file to recover up to maxPerChannel recent
        /// Public and InnerThought entries without ever loading multi-megabyte archives into RAM.
        /// </summary>
        public void ReadRecentChatTail(int maxPerChannel, out List<ChronicleRecord> publicTail, out List<ChronicleRecord> thoughtTail)
        {
            publicTail = new List<ChronicleRecord>(maxPerChannel);
            thoughtTail = new List<ChronicleRecord>(maxPerChannel);

            try
            {
                Flush();
                string path = SaveSystem.GetFullPath(ActiveFileName);
                if (!File.Exists(path)) return;

                var tailLines = ReadTailLines(path, maxBytes: 96 * 1024);
                for (int i = 0; i < tailLines.Count; i++)
                {
                    var rec = ParseLineSafe(tailLines[i]);
                    if (rec == null || string.IsNullOrWhiteSpace(rec.Text)) continue;

                    if (rec.Kind == ChronicleEntryKind.Thought || rec.ChannelId == "thoughts")
                    {
                        thoughtTail.Add(rec);
                        if (thoughtTail.Count > maxPerChannel) thoughtTail.RemoveAt(0);
                    }
                    else if (rec.Kind == ChronicleEntryKind.Spoken || rec.Kind == ChronicleEntryKind.Narrator)
                    {
                        if (string.IsNullOrEmpty(rec.ChannelId) || rec.ChannelId == "public")
                        {
                            publicTail.Add(rec);
                            if (publicTail.Count > maxPerChannel) publicTail.RemoveAt(0);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AIChronicleStore] Tail read failed safely: {ex.Message}");
            }
        }

        public void ReloadIndexAndStats()
        {
            _salientByAi.Clear();
            _totalLineCount = 0;
            _totalBytes = 0;

            try
            {
                string dir = SaveSystem.SaveDirectory;
                if (!Directory.Exists(dir)) return;

                string[] files = Directory.GetFiles(dir, "ai_chronicle*.jsonl");
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);

                for (int f = 0; f < files.Length; f++)
                {
                    var info = new FileInfo(files[f]);
                    _totalBytes += info.Length;

                    using var reader = new StreamReader(files[f], Encoding.UTF8);
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        if (string.IsNullOrWhiteSpace(line)) continue;
                        _totalLineCount++;

                        // Fast pre-filter before JsonUtility so millions of chatter lines scan effortlessly
                        if (line.Contains("\"Kind\":0") || line.Contains("\"Kind\":3") || line.Contains("\"EmotionalWeight\":-0.") || line.Contains("\"EmotionalWeight\":0."))
                        {
                            var rec = ParseLineSafe(line);
                            if (rec != null) IndexIfSalient(rec);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AIChronicleStore] Index scan fallback: {ex.Message}");
            }
        }

        public void ResetAllChronicles()
        {
            _pendingWrites.Clear();
            _salientByAi.Clear();
            _totalLineCount = 0;
            _totalBytes = 0;

            try
            {
                string dir = SaveSystem.SaveDirectory;
                if (!Directory.Exists(dir)) return;
                foreach (string file in Directory.GetFiles(dir, "ai_chronicle*.jsonl"))
                {
                    File.Delete(file);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AIChronicleStore] Reset skipped: {ex.Message}");
            }
        }

        public string FormatStatsSummary()
        {
            string sizeStr = _totalBytes >= 1024 * 1024
                ? $"{_totalBytes / (1024f * 1024f):0.0} MB"
                : $"{Mathf.Max(0, Mathf.CeilToInt(_totalBytes / 1024f))} KB";
            return $"Nhật ký trọn đời: {_totalLineCount:N0} dòng · {sizeStr}";
        }

        private void IndexIfSalient(ChronicleRecord rec)
        {
            if (rec.AiId < 0) return;
            bool salient = rec.Kind == ChronicleEntryKind.Event
                           || rec.Kind == ChronicleEntryKind.EraSummary
                           || Mathf.Abs(rec.EmotionalWeight) >= 0.35f;
            if (!salient) return;

            if (!_salientByAi.TryGetValue(rec.AiId, out var list))
            {
                list = new List<ChronicleRecord>(64);
                _salientByAi[rec.AiId] = list;
            }

            list.Add(rec);
            if (list.Count > MaxSalientPerAi)
            {
                // Preserve early founding memories (first 24) & recent memories by evicting the lowest-weight middle entry!
                int evictIdx = 24;
                float lowestWeight = float.MaxValue;
                int searchEnd = Mathf.Min(list.Count - 40, list.Count - 1);
                for (int i = 24; i < searchEnd; i++)
                {
                    float w = Mathf.Abs(list[i].EmotionalWeight) + (list[i].Kind == ChronicleEntryKind.EraSummary ? 0.5f : 0f);
                    if (w < lowestWeight)
                    {
                        lowestWeight = w;
                        evictIdx = i;
                    }
                }
                if (evictIdx >= 0 && evictIdx < list.Count)
                {
                    list.RemoveAt(evictIdx);
                }
            }
        }

        private void RotateIfOversized(string activePath)
        {
            if (!File.Exists(activePath)) return;
            var info = new FileInfo(activePath);
            if (info.Length < RotationBytes) return;

            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string rotated = SaveSystem.GetFullPath($"ai_chronicle_{stamp}.jsonl");
            File.Move(activePath, rotated);
        }

        private void RefreshDiskByteStats()
        {
            try
            {
                string dir = SaveSystem.SaveDirectory;
                if (!Directory.Exists(dir)) return;
                long bytes = 0;
                foreach (string f in Directory.GetFiles(dir, "ai_chronicle*.jsonl"))
                {
                    bytes += new FileInfo(f).Length;
                }
                _totalBytes = bytes;
            }
            catch { }
        }

        private static List<string> ReadTailLines(string path, int maxBytes)
        {
            var result = new List<string>(96);
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            long start = Math.Max(0L, fs.Length - maxBytes);
            fs.Seek(start, SeekOrigin.Begin);
            using var sr = new StreamReader(fs, Encoding.UTF8);
            if (start > 0) sr.ReadLine(); // Discard partial first line after mid-file seek
            string line;
            while ((line = sr.ReadLine()) != null)
            {
                if (!string.IsNullOrWhiteSpace(line)) result.Add(line);
            }
            return result;
        }

        private static ChronicleRecord ParseLineSafe(string line)
        {
            try { return JsonUtility.FromJson<ChronicleRecord>(line); }
            catch { return null; }
        }
    }
}
