using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AIArena.AI.Intent;
using AIArena.Core;
using AIArena.Data;
using UnityEngine;

namespace AIArena.Drama
{
    /// <summary>
    /// Part 5 Commentator Service:
    /// - Offline 100% playable: >= 4 curated Vietnamese templates per HighlightType with anti-repeat ring buffer.
    /// - Priority queue + CommentaryMinGap pacing (score >= 80 interrupts immediately).
    /// - Strict public-data boundary: NEVER receives/reads InnerThought, bluff, or un-revealed scams.
    /// - Optional 1-call end-of-round batched LLM rewrite for Top-3 highlights with strict validator & safe fallback.
    /// </summary>
    public sealed class CommentaryService : IDisposable
    {
        private readonly HighlightAndCommentaryConfigSO _config;
        private readonly HighlightAndDramaService _drama;
        private readonly EventBus _bus;

        private readonly List<HighlightEvent> _liveQueue = new(8);
        private readonly Queue<int> _recentTemplateIds = new(8);
        private readonly List<string> _commentaryLog = new(64);
        private float _timeSinceLastBroadcast = 999f;
        private int _templateCycleSeed;

        public IReadOnlyList<string> CommentaryLog => _commentaryLog;
        public event Action<string, HighlightEvent> OnCommentaryEmitted;

        private static readonly Dictionary<HighlightType, string[]> Templates = new()
        {
            [HighlightType.Betrayal] = new[]
            {
                "Phản Bội! {actor} vừa đâm sau lưng {target} không chút nương tay!",
                "Hiệp ước tan thành mây khói — {actor} trở mặt thẳng tay với {target}!",
                "{actor} xé bỏ lời thề, tung nhát dao chí mạng vào {target} (lần thứ {n})!",
                "Không thể tin nổi! {actor} phản bội {target} ngay giữa trận chiến!"
            },
            [HighlightType.Comeback] = new[]
            {
                "Lật Kèo Kinh Điển! {actor} từng chỉ còn {hp}% máu nhưng vẫn thắng trọn hiệp!",
                "Từ cửa tử trở về! {actor} sống sót ngoạn mục ở mốc {hp}% HP để lên ngôi!",
                "Đừng bao giờ gạch tên {actor} — màn ngược dòng không tưởng từ {hp}% máu!",
                "{actor} viết nên kỳ tích đấu trường khi lội ngược dòng từ bờ vực {hp}% HP!"
            },
            [HighlightType.Revenge] = new[]
            {
                "Nợ Máu Trả Bằng Máu! {actor} chính thức báo thù hạ gục {target}!",
                "{actor} chờ khoảnh khắc này lâu lắm rồi — {target} gục ngã trong màn trả đũa!",
                "Món nợ cũ đã thanh toán sòng phẳng: {actor} tiễn {target} rời sân!",
                "Quả báo nhãn tiền! {actor} đòi lại tất cả bằng đòn kết liễu {target}!"
            },
            [HighlightType.WantedDown] = new[]
            {
                "Săn Truy Nã Thành Công! {actor} hạ {target} và bỏ túi +{val} Coin thưởng nóng!",
                "Lệnh Truy Nã khép lại — {actor} kết liễu {target}, lĩnh trọn +{val}C!",
                "{target} phải trả giá cho vết nhơ Truy Nã trước tay {actor} (+{val}C)!",
                "Tiền thưởng +{val}C thuộc về {actor} sau pha hạ sát kẻ Truy Nã {target}!"
            },
            [HighlightType.AllianceEndsInBlood] = new[]
            {
                "Liên Minh Đẫm Máu! {actor} tự tay kết liễu chính đồng minh {target}!",
                "Đồng minh phút trước, kẻ thù phút sau — {actor} hạ gục {target} không chớp mắt!",
                "Cái kết tàn khốc cho liên minh khi {actor} tiễn luôn đồng đội {target}!",
                "Trên đấu trường này không có bạn vĩnh viễn: {actor} kết thúc {target}!"
            },
            [HighlightType.Upset] = new[]
            {
                "Địa Chấn! {actor} bị đánh giá yếu nhất trước hiệp nhưng lại là người sống sót cuối cùng!",
                "Cú lật đổ ngoài mọi dự đoán — kẻ cửa dưới {actor} thắng thuyết phục!",
                "Tất cả dự đoán đều sai bét! {actor} vượt qua thế yếu để đoạt chiến thắng!",
                "Bản lĩnh cửa dưới lên tiếng: {actor} tạo nên cú sốc lớn nhất hiệp!"
            },
            [HighlightType.ScamRevealed] = new[]
            {
                "Bóc Mẽ Lừa Đảo! Chiêu trò trao đổi của {actor} với {target} vừa bị phơi bày!",
                "Màn trao đổi gian xảo của {actor} bị lật tẩy trước toàn đấu trường!",
                "{target} phát hiện cú lừa của {actor} — uy tín của {actor} lao dốc không phanh!",
                "Chiêu lùa gà trong chợ của {actor} đã lộ nguyên hình!"
            },
            [HighlightType.FinalDuel] = new[]
            {
                "So Tài Sinh Tử! Chỉ còn {actor} và {target}, cả hai đều thoi thóp dưới {hp}% HP!",
                "Nghẹt thở từng giây: {actor} đối đầu {target} trong pha quyết đấu một mất một còn!",
                "Ai chạm trước là thắng! {actor} và {target} bước vào màn tử chiến cuối cùng!",
                "Sân đấu nín thở trước màn tay đôi cạn máu giữa {actor} và {target}!"
            },
            [HighlightType.KillSteal] = new[]
            {
                "Cướp Mạng Quá Ngọt! {actor} nhanh tay kết liễu {target} khi đối thủ chỉ còn chút máu!",
                "{actor} chọn đúng thời cơ vàng, hớt tay trên mạng hạ gục {target}!",
                "Một đòn dứt điểm gọn lẹ — {actor} cướp trọn công hạ gục {target}!",
                "Đúng lúc đúng chỗ! {actor} tung nhát chốt hạ lạnh lùng vào {target}!"
            },
            [HighlightType.ClutchDefense] = new[]
            {
                "Phòng Thủ Thần Sầu! {actor} chặn đứng và bù tới {val} sinh lực trong một lượt!",
                "Tường đồng vách sắt! {actor} hóa giải trọn vẹn áp lực bằng pha thủ {val} HP!",
                "Pha cứu nguy xuất thần của {actor}, giữ vững thế trận với {val} HP hồi/chắn!",
                "{actor} bật chế độ bất tử đúng thời điểm quyết định ({val} HP)!"
            },
            [HighlightType.Streak] = new[]
            {
                "Chuỗi Thắng Không Phanh! {actor} chạm mốc {n} hiệp thắng liên tiếp!",
                "Ai cản nổi {actor} lúc này?! Chiến thắng thứ {n} liên tiếp quá áp đảo!",
                "{actor} thống trị tuyệt đối đấu trường với chuỗi {n} trận toàn thắng!",
                "Phong độ hủy diệt! {actor} nối dài mạch bất bại lên con số {n}!"
            },
            [HighlightType.BigHit] = new[]
            {
                "SÁT THƯƠNG KHỔNG LỒ! {actor} giáng đòn {val} sát thương khiến {target} choáng váng!",
                "Một cú nổ cực nặng! {actor} thổi bay {val} HP của {target} trong chớp mắt!",
                "Đòn đánh sấm sét từ {actor} lấy đi tới {val} máu của {target}!",
                "Quá rát! {target} hứng trọn pha công kích {val} sát thương từ {actor}!"
            },
            [HighlightType.LegendaryDrop] = new[]
            {
                "HUYỀN THOẠI GIÁNG THẾ! {actor} vừa mở ra báu vật {target} cực hiếm!",
                "Cả đấu trường trầm trồ: {actor} chạm tay vào vũ khí Huyền Thoại {target}!",
                "Vận may bùng nổ! {actor} sở hữu ngay siêu phẩm {target}!",
                "Bước ngoặt trang bị: {actor} nhận được món Huyền Thoại {target}!"
            },
            [HighlightType.FirstBlood] = new[]
            {
                "CHIẾN CÔNG ĐẦU! {actor} khai hỏa vào {target} ({val} ST), mở màn hiệp đấu!",
                "{actor} không chờ đợi lâu, tung đòn mở màn {val} sát thương lên {target}!",
                "Tiếng trống khai trận vang lên — {actor} nổ phát súng đầu tiên vào {target}!",
                "{actor} chủ động phủ đầu {target} với {val} sát thương đầu tiên của hiệp!"
            }
        };

        public CommentaryService(HighlightAndCommentaryConfigSO config, HighlightAndDramaService drama, EventBus bus = null)
        {
            _config = config;
            _drama = drama;
            _bus = bus ?? EventBus.Instance;
            if (_drama != null)
            {
                _drama.OnHighlightDetected += OnHighlightDetected;
            }
        }

        public void Dispose()
        {
            if (_drama != null)
            {
                _drama.OnHighlightDetected -= OnHighlightDetected;
            }
        }

        private void OnHighlightDetected(HighlightEvent hl)
        {
            if (_config == null || !_config.EnableHighlightsAndCommentary || hl == null) return;

            hl.CommentaryText = RenderOfflineTemplate(hl);

            // High-score highlight (>= 80) interrupts pacing gap immediately!
            if (hl.FinalScore >= _config.InterruptScoreThreshold)
            {
                _liveQueue.Clear();
                EmitNow(hl, isInterrupt: true);
                return;
            }

            if (_timeSinceLastBroadcast >= _config.CommentaryMinGapSeconds)
            {
                EmitNow(hl, isInterrupt: false);
            }
            else
            {
                _liveQueue.Add(hl);
                _liveQueue.Sort((a, b) => b.FinalScore.CompareTo(a.FinalScore));
                if (_liveQueue.Count > 4) _liveQueue.RemoveAt(_liveQueue.Count - 1);
            }
        }

        public void Tick(float unscaledDeltaTime)
        {
            if (_config == null || !_config.EnableHighlightsAndCommentary) return;
            _timeSinceLastBroadcast += Mathf.Max(0f, unscaledDeltaTime);

            if (_liveQueue.Count > 0 && _timeSinceLastBroadcast >= _config.CommentaryMinGapSeconds)
            {
                var next = _liveQueue[0];
                _liveQueue.RemoveAt(0);
                EmitNow(next, isInterrupt: false);
            }
        }

        public string RenderOfflineTemplate(HighlightEvent hl)
        {
            if (hl == null) return string.Empty;
            if (!Templates.TryGetValue(hl.Type, out var pool) || pool == null || pool.Length == 0)
            {
                return $"{hl.ActorName} tạo nên khoảnh khắc đáng nhớ!";
            }

            int pick = PickNonRepeatingIndex(hl.Type, pool.Length);
            string tpl = pool[pick];
            string text = tpl
                .Replace("{actor}", string.IsNullOrEmpty(hl.ActorName) ? "Đấu sĩ" : hl.ActorName)
                .Replace("{target}", string.IsNullOrEmpty(hl.TargetName) ? "đối thủ" : hl.TargetName)
                .Replace("{class}", hl.ClassName ?? string.Empty)
                .Replace("{hp}", hl.NumericValue.ToString())
                .Replace("{val}", hl.NumericValue.ToString())
                .Replace("{n}", Mathf.Max(1, hl.RepeatCount).ToString());

            return TrimToMaxChars(text);
        }

        private int PickNonRepeatingIndex(HighlightType type, int poolLen)
        {
            int antiWindow = _config != null ? Mathf.Clamp(_config.AntiRepeatWindow, 1, poolLen - 1) : 2;
            int baseIdx = Math.Abs((_templateCycleSeed++ * 3 + (int)type * 7)) % poolLen;

            for (int attempt = 0; attempt < poolLen; attempt++)
            {
                int idx = (baseIdx + attempt) % poolLen;
                int key = ((int)type << 4) | idx;
                if (!_recentTemplateIds.Contains(key))
                {
                    _recentTemplateIds.Enqueue(key);
                    while (_recentTemplateIds.Count > antiWindow * 3) _recentTemplateIds.Dequeue();
                    return idx;
                }
            }
            return baseIdx;
        }

        private void EmitNow(HighlightEvent hl, bool isInterrupt)
        {
            _timeSinceLastBroadcast = 0f;
            string line = string.IsNullOrWhiteSpace(hl.CommentaryText) ? RenderOfflineTemplate(hl) : hl.CommentaryText;
            hl.CommentaryText = line;
            _commentaryLog.Add(line);
            if (_commentaryLog.Count > 80) _commentaryLog.RemoveAt(0);

            OnCommentaryEmitted?.Invoke(line, hl);
            _bus?.Publish(new CommentaryBroadcastEvent
            {
                HighlightType = hl.Type,
                Score = hl.FinalScore,
                Text = line,
                IsInterrupt = isInterrupt
            });
        }

        /// <summary>
        /// Optional single batched LLM rewrite call for end-of-round Top-3 highlights (SPEC 5.4).
        /// Strict validator enforces <= MaxCommentaryChars, real AI names only, strips thoughts,
        /// and falls back cleanly to Offline templates on timeout / bad JSON / network failure.
        /// </summary>
        public async Task RewriteTopHighlightsWithLlmAsync(
            IReadOnlyList<HighlightEvent> topHighlights,
            IReadOnlyList<string> validAiNames,
            IRawLlmCompleter completer,
            CancellationToken ct = default)
        {
            if (_config == null || !_config.EnableHighlightsAndCommentary || !_config.EnableLlmEndOfRoundRewrite) return;
            if (topHighlights == null || topHighlights.Count == 0 || completer == null || !completer.IsLlmAvailable) return;

            try
            {
                string prompt = BuildBatchRewritePrompt(topHighlights, validAiNames);
                string raw = await completer.CompleteRawPromptAsync(prompt, _config.LlmRewriteTimeoutSeconds, 0.7f, 220, ct);
                if (string.IsNullOrWhiteSpace(raw)) return;

                var parsed = ParseRewrittenLinesSafe(raw, topHighlights.Count);
                for (int i = 0; i < topHighlights.Count && i < parsed.Count; i++)
                {
                    if (ValidateCommentaryLine(parsed[i], validAiNames, out string clean))
                    {
                        topHighlights[i].CommentaryText = clean;
                    }
                }
            }
            catch
            {
                // Graceful fallback: existing Offline template text remains intact!
            }
        }

        public bool ValidateCommentaryLine(string candidate, IReadOnlyList<string> validAiNames, out string sanitized)
        {
            sanitized = string.Empty;
            if (string.IsNullOrWhiteSpace(candidate)) return false;

            string s = candidate.Trim().Replace("\r", " ").Replace("\n", " ");
            if (s.IndexOf("\"thought\"", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (s.IndexOf("<think>", StringComparison.OrdinalIgnoreCase) >= 0) return false;

            int maxLen = _config != null ? _config.MaxCommentaryChars : 110;
            if (s.Length > maxLen) return false;

            // Reject invented fake names (must reference at least one real AI name if validAiNames provided)
            if (validAiNames != null && validAiNames.Count > 0)
            {
                bool mentionsReal = false;
                for (int i = 0; i < validAiNames.Count; i++)
                {
                    if (!string.IsNullOrEmpty(validAiNames[i]) && s.IndexOf(validAiNames[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        mentionsReal = true;
                        break;
                    }
                }
                if (!mentionsReal) return false;
            }

            sanitized = s;
            return true;
        }

        private string BuildBatchRewritePrompt(IReadOnlyList<HighlightEvent> topHighlights, IReadOnlyList<string> validAiNames)
        {
            string names = validAiNames != null ? string.Join(", ", validAiNames) : "Bíp, Cọc, Mưu, Keo";
            var sb = new System.Text.StringBuilder(320);
            sb.AppendLine($"Bạn là {_config.CommentatorName} ({_config.CommentatorStyle}).");
            sb.AppendLine($"Chỉ nhắc các tên thật: {names}. Mỗi câu <= {_config.MaxCommentaryChars} ký tự. Chỉ trả JSON {{\"lines\":[...]}}:");
            for (int i = 0; i < topHighlights.Count && i < 3; i++)
            {
                sb.Append(i + 1).Append(". ").AppendLine(topHighlights[i].CommentaryText);
            }
            return sb.ToString();
        }

        [Serializable]
        private sealed class RewritePayload { public string[] lines; }

        private static List<string> ParseRewrittenLinesSafe(string raw, int maxCount)
        {
            var result = new List<string>(maxCount);
            int first = raw.IndexOf('{');
            int last = raw.LastIndexOf('}');
            if (first < 0 || last <= first) return result;
            try
            {
                var p = JsonUtility.FromJson<RewritePayload>(raw.Substring(first, last - first + 1));
                if (p?.lines != null)
                {
                    for (int i = 0; i < p.lines.Length && i < maxCount; i++) result.Add(p.lines[i]);
                }
            }
            catch { }
            return result;
        }

        private string TrimToMaxChars(string text)
        {
            int maxLen = _config != null ? _config.MaxCommentaryChars : 110;
            if (string.IsNullOrEmpty(text) || text.Length <= maxLen) return text ?? string.Empty;
            return text.Substring(0, maxLen - 1) + "…";
        }
    }
}
