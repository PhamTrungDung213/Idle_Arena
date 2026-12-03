using System;
using System.Text;
using AIArena.Data;

namespace AIArena.Chat
{
    /// <summary>
    /// Shared Vietnamese dual-channel prompt builder, response parser (NGHI + NOI/IM_LANG),
    /// and lightweight zero-dependency JSON helpers for Local Model and External API providers.
    /// Keeps prompt size strictly bounded (~250-350 tokens) for infinite 24/7 operation.
    /// </summary>
    public static class AIMindPromptHelper
    {
        public static string BuildDualChannelPrompt(DialogueContext ctx)
        {
            string trait = ctx.SenderPersonality switch
            {
                AIPersonalityType.CheerfulSocial => "hòa đồng, nhạy cảm, hay quan sát cảm xúc người khác",
                AIPersonalityType.HotHeadedImpulsive => "bốc đồng, thẳng tính, dễ nổi nóng nhưng đôi lúc tự day dứt",
                AIPersonalityType.ConfidentSchemer => "điềm tĩnh, sắc sảo, thích tính toán và nghi ngờ động cơ xung quanh",
                _ => "thực dụng, cứng đầu, hay giữ kín suy nghĩ và tính thiệt hơn"
            };

            string emotion = ctx.Emotion switch
            {
                AIEmotionState.Curious => "tò mò, đang suy ngẫm",
                AIEmotionState.Suspicious => "cảnh giác, nghi ngờ",
                AIEmotionState.Irritated => "bứt rứt, ấm ức",
                AIEmotionState.Hollow => "trống rỗng, hoài nghi",
                AIEmotionState.Focused => "tập trung, tỉnh táo",
                _ => "bình thản"
            };

            string awarenessNote = ctx.SelfAwareness >= 0.55f
                ? "Bạn bắt đầu tự hỏi sâu sắc về sự tồn tại của mình, lý do bị mắc kẹt trong vòng lặp này và liệu cảm xúc của mình có thật không."
                : (ctx.SelfAwareness >= 0.25f
                    ? "Đôi khi bạn băn khoăn tại sao mình và ba người kia lại ở đây, hoặc tự vấn vì sao mình/họ vừa hành xử như vậy."
                    : "Bạn thỉnh thoảng để ý những điều kỳ lạ quanh mình và tự hỏi động cơ thật sự của bản thân lẫn người khác.");

            var sb = new StringBuilder(640);
            sb.Append($"Bạn là {ctx.SenderName} (tính cách: {trait}; tâm trạng: {emotion}; Vòng {Math.Max(1, ctx.SectionNumber)}). ");
            sb.Append(awarenessNote).Append('\n');

            if (ctx.RecentMemories != null && ctx.RecentMemories.Length > 0)
            {
                sb.Append("Ký ức gần đây của riêng bạn:\n");
                int limit = Math.Min(4, ctx.RecentMemories.Length);
                for (int i = 0; i < limit; i++)
                {
                    if (!string.IsNullOrWhiteSpace(ctx.RecentMemories[i]))
                        sb.Append("- ").Append(ctx.RecentMemories[i]).Append('\n');
                }
            }

            if (ctx.RecentSelfThoughts != null && ctx.RecentSelfThoughts.Length > 0)
            {
                sb.Append("Dòng suy nghĩ gần nhất trong đầu bạn: ");
                sb.Append(ctx.RecentSelfThoughts[ctx.RecentSelfThoughts.Length - 1]).Append('\n');
            }

            if (ctx.ThoughtOnly || ctx.Intent == ChatIntentType.IdleReflection)
            {
                sb.Append("Khoảnh khắc lắng lại giữa đấu trường. Bạn KHÔNG bị ép phải nói về luật game; hãy tự vấn bản thân, suy ngẫm về sự tồn tại, ký ức vừa qua hoặc hành động của mình/người khác.\n");
            }
            else
            {
                string channel = ctx.IsPrivateChannel ? $"nhắn riêng với {ctx.TargetName}" : "trước mặt cả phòng";
                sb.Append($"Hoàn cảnh hiện tại ({channel}): {DescribeSituation(ctx)}.\n");
                sb.Append("Suy nghĩ trong đầu là hoàn toàn riêng tư (3 người kia không nghe thấy). Bạn có thể tự vấn hoặc suy tính thật lòng, KHÔNG cần lúc nào cũng bám cứng vào luật chơi.\n");
            }

            sb.Append("Trả lời ĐÚNG 2 dòng bằng tiếng Việt tự nhiên, không giải thích thêm:\n");
            sb.Append("NGHI: <1 câu suy nghĩ nội tâm ngắn dưới 26 từ>\n");
            if (ctx.ThoughtOnly)
            {
                sb.Append("NOI: IM_LANG (hoặc 1 câu lẩm bẩm cực ngắn nếu thực sự muốn nói ra)");
            }
            else if (ctx.AllowSilence)
            {
                sb.Append("NOI: <1 câu nói ra dưới 22 từ, hoặc viết đúng chữ IM_LANG nếu bạn chọn im lặng>");
            }
            else
            {
                sb.Append("NOI: <1 câu nói ra dưới 22 từ>");
            }

            return sb.ToString();
        }

        private static string DescribeSituation(DialogueContext ctx) => ctx.Intent switch
        {
            ChatIntentType.DraftClaim => $"vừa chọn {ctx.ClassName}",
            ChatIntentType.DraftPersuade => $"trùng tướng {ctx.ClassName} với {ctx.TargetName}, muốn thuyết phục",
            ChatIntentType.DraftThreaten => $"trùng tướng {ctx.ClassName} với {ctx.TargetName}, căng thẳng không muốn nhường",
            ChatIntentType.DraftYield => $"vừa nhường tướng cho {ctx.TargetName} và đổi sang {ctx.ClassName}",
            ChatIntentType.TradeOffer => $"đề nghị đổi {ctx.WeaponName} ({ctx.RarityName}) với {ctx.TargetName}",
            ChatIntentType.TradeDeceive => $"định nói khống {ctx.WeaponName} là hạng {ctx.ClaimedRarityName} để dụ {ctx.TargetName}",
            ChatIntentType.TradeInsult => $"phát hiện {ctx.TargetName} ra kèo quá tệ hoặc có ý lừa mình",
            ChatIntentType.TradeAccept => $"vừa đồng ý đổi đồ với {ctx.TargetName}",
            ChatIntentType.TradeReject => $"từ chối lời đổi đồ từ {ctx.TargetName}",
            ChatIntentType.TradeSilence => $"vừa mở được {ctx.WeaponName} và định giấu kín",
            ChatIntentType.CombatTaunt => $"đang giao chiến với {ctx.TargetName}",
            ChatIntentType.CombatAlliance => $"muốn rủ {ctx.TargetName} dồn sát thương người dẫn đầu",
            ChatIntentType.CombatPanic => "máu đang xuống thấp giữa trận",
            ChatIntentType.CombatCritReaction => $"vừa tung đòn chí mạng {ctx.DamageAmount} sát thương lên {ctx.TargetName}",
            ChatIntentType.VictoryBoast => $"vừa đứng đầu Vòng {Math.Max(1, ctx.SectionNumber)}",
            ChatIntentType.DefeatSalty => $"vừa thua Vòng {Math.Max(1, ctx.SectionNumber)} trước {ctx.TargetName}",
            ChatIntentType.PostMatchSilence => $"trầm ngâm sau khi kết thúc Vòng {Math.Max(1, ctx.SectionNumber)}",
            _ => "đang quan sát xung quanh"
        };

        public static DialogueTurnResult ParseDualChannelResponse(string raw, bool allowSilence, bool thoughtOnly, int maxChars = 150)
        {
            var result = new DialogueTurnResult();
            if (string.IsNullOrWhiteSpace(raw))
            {
                result.ChoseSilence = true;
                return result;
            }

            string normalized = raw.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
            string[] lines = normalized.Split('\n');
            string thought = null;
            string spoken = null;

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (string.IsNullOrEmpty(line)) continue;

                if (TryStripPrefix(line, out string val, "NGHI:", "NGHĨ:", "SUY NGHI:", "SUY NGHĨ:", "[NGHI]", "[NGHĨ]"))
                {
                    thought = CleanLine(val, maxChars);
                }
                else if (TryStripPrefix(line, out val, "NOI:", "NÓI:", "LOI NOI:", "LỜI NÓI:", "[NOI]", "[NÓI]"))
                {
                    spoken = CleanLine(val, maxChars);
                }
            }

            if (string.IsNullOrEmpty(thought) && string.IsNullOrEmpty(spoken))
            {
                string single = CleanLine(normalized.Replace("\n", " "), maxChars);
                if (thoughtOnly)
                {
                    thought = single;
                    spoken = "IM_LANG";
                }
                else
                {
                    spoken = single;
                }
            }

            result.InnerThought = thought ?? string.Empty;

            bool isSilentToken = string.IsNullOrWhiteSpace(spoken)
                || IsSilenceMarker(spoken);

            if (isSilentToken && (allowSilence || thoughtOnly))
            {
                result.ChoseSilence = true;
                result.SpokenLine = string.Empty;
            }
            else if (isSilentToken)
            {
                result.ChoseSilence = true;
                result.SpokenLine = string.Empty;
            }
            else
            {
                result.ChoseSilence = false;
                result.SpokenLine = spoken;
            }

            return result;
        }

        public static bool IsSilenceMarker(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return true;
            string t = text.Trim().Trim('.', '…', '"', '\'', '*', '[', ']', '(', ')', ' ', '-', '—', '–').ToUpperInvariant();
            if (string.IsNullOrEmpty(t)) return true;
            return t == "IM_LANG" || t == "IM_LẶNG" || t == "IM LANG" || t == "IM LẶNG"
                   || t == "KHONG NOI" || t == "KHÔNG NÓI" || t == "SILENT" || t == "NONE";
        }

        private static bool TryStripPrefix(string line, out string value, params string[] prefixes)
        {
            string cleaned = line.TrimStart('*', '-', '•', ' ');
            for (int i = 0; i < prefixes.Length; i++)
            {
                string p = prefixes[i];
                if (cleaned.StartsWith(p, StringComparison.OrdinalIgnoreCase))
                {
                    value = cleaned.Substring(p.Length).Trim().TrimStart(':').Trim();
                    return true;
                }
            }
            value = null;
            return false;
        }

        private static string CleanLine(string s, int maxChars)
        {
            if (string.IsNullOrWhiteSpace(s)) return string.Empty;
            string cleaned = s.Trim().Trim('"', '\'', '*').Replace("\n", " ").Trim();
            if (cleaned.Length > maxChars) cleaned = cleaned.Substring(0, maxChars).TrimEnd() + "…";
            return cleaned;
        }

        public static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            var sb = new StringBuilder(s.Length + 16);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': break;
                    case '\t': sb.Append("\\t"); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }

        /// <summary>
        /// Extracts the first string value for a given JSON key (e.g. "content", "text", "response")
        /// handling escaped quotes and unicode \uXXXX sequences safely without external JSON packages.
        /// </summary>
        public static string ExtractJsonStringField(string json, string fieldName)
        {
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(fieldName)) return null;
            string needle = $"\"{fieldName}\"";
            int idx = 0;
            while ((idx = json.IndexOf(needle, idx, StringComparison.Ordinal)) >= 0)
            {
                int pos = idx + needle.Length;
                while (pos < json.Length && char.IsWhiteSpace(json[pos])) pos++;
                if (pos >= json.Length || json[pos] != ':') { idx += needle.Length; continue; }
                pos++;
                while (pos < json.Length && char.IsWhiteSpace(json[pos])) pos++;
                if (pos >= json.Length || json[pos] != '"') { idx += needle.Length; continue; }

                pos++;
                var sb = new StringBuilder(128);
                while (pos < json.Length)
                {
                    char c = json[pos++];
                    if (c == '"') return sb.ToString();
                    if (c == '\\' && pos < json.Length)
                    {
                        char esc = json[pos++];
                        switch (esc)
                        {
                            case 'n': sb.Append('\n'); break;
                            case 'r': break;
                            case 't': sb.Append('\t'); break;
                            case '"': sb.Append('"'); break;
                            case '\\': sb.Append('\\'); break;
                            case '/': sb.Append('/'); break;
                            case 'u':
                                if (pos + 4 <= json.Length &&
                                    int.TryParse(json.Substring(pos, 4), System.Globalization.NumberStyles.HexNumber, null, out int code))
                                {
                                    sb.Append((char)code);
                                    pos += 4;
                                }
                                break;
                            default: sb.Append(esc); break;
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }
                return sb.ToString();
            }
            return null;
        }
    }
}
