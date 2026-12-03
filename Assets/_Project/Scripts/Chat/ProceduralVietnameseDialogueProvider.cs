using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AIArena.Data;
using UnityEngine;

namespace AIArena.Chat
{
    /// <summary>
    /// Built-in 100% offline reflective Vietnamese mind & dialogue engine (0% VRAM, 0 external calls).
    /// Generates authentic private Inner Thoughts (existential self-questioning across 3 awareness tiers,
    /// episodic self/social reflection, and hidden calculation), actively decides Speak vs Silence,
    /// and prevents repetition via a rolling 24-entry anti-repeat ring buffer.
    /// </summary>
    public sealed class ProceduralVietnameseDialogueProvider : IAIDialogueProvider
    {
        private const int AntiRepeatCap = 24;

        private readonly DialogueBankSO _bank;
        private readonly System.Random _rng = new();
        private readonly Queue<string> _recentThoughts = new(AntiRepeatCap + 1);
        private readonly Queue<string> _recentSpoken = new(AntiRepeatCap + 1);

        public string ProviderName => "Nội bộ (Offline)";

        public ProceduralVietnameseDialogueProvider(DialogueBankSO bank)
        {
            _bank = bank;
        }

        public Task<DialogueTurnResult> GenerateTurnAsync(DialogueContext ctx)
        {
            string thought = GenerateInnerThought(ctx);
            bool staySilent = DecideSilence(ctx);

            string spoken = string.Empty;
            if (!staySilent)
            {
                spoken = GenerateSpokenLine(ctx);
                if (string.IsNullOrWhiteSpace(spoken) || AIMindPromptHelper.IsSilenceMarker(spoken))
                {
                    staySilent = true;
                    spoken = string.Empty;
                }
            }

            return Task.FromResult(new DialogueTurnResult
            {
                InnerThought = thought,
                SpokenLine = spoken,
                ChoseSilence = staySilent
            });
        }

        public async Task<string> GenerateLineAsync(DialogueContext ctx)
        {
            var turn = await GenerateTurnAsync(ctx);
            return turn.ChoseSilence ? string.Empty : turn.SpokenLine;
        }

        private bool DecideSilence(DialogueContext ctx)
        {
            if (ctx.ThoughtOnly || ctx.Intent == ChatIntentType.IdleReflection)
            {
                // Existential / self-reflective moments usually stay inside the AI's head;
                // high self-awareness occasionally makes them voice a quiet question aloud.
                if (!ctx.AllowSilence) return false;
                double speakChance = ctx.SelfAwareness >= 0.45f ? 0.16 : 0.06;
                if (ctx.SenderPersonality == AIPersonalityType.CheerfulSocial) speakChance += 0.06;
                return _rng.NextDouble() >= speakChance;
            }

            if (ctx.Intent == ChatIntentType.TradeSilence || ctx.Intent == ChatIntentType.PostMatchSilence)
            {
                return true;
            }

            if (!ctx.AllowSilence) return false;

            // Natural silence probability shaped by personality, emotion & trust
            float silenceChance = ctx.SenderPersonality switch
            {
                AIPersonalityType.GreedyStubborn => 0.38f,
                AIPersonalityType.ConfidentSchemer => 0.30f,
                AIPersonalityType.HotHeadedImpulsive => 0.16f,
                _ => 0.18f
            };

            if (ctx.Emotion == AIEmotionState.Hollow) silenceChance += 0.22f;
            if (ctx.Emotion == AIEmotionState.Suspicious) silenceChance += 0.12f;
            if (ctx.TargetTrustScore < -0.35f) silenceChance += 0.10f;

            // Keep essential negotiations audible most of the time so players see active trades/conflicts
            if (ctx.Intent == ChatIntentType.TradeOffer || ctx.Intent == ChatIntentType.TradeDeceive
                || ctx.Intent == ChatIntentType.TradeAccept || ctx.Intent == ChatIntentType.DraftClaim)
            {
                silenceChance *= 0.30f;
            }

            return _rng.NextDouble() < Mathf.Clamp(silenceChance, 0.05f, 0.85f);
        }

        private string GenerateInnerThought(DialogueContext ctx)
        {
            // 1. Existential & self-questioning stream (not tied to game rules!)
            if (ctx.ThoughtOnly || ctx.Intent == ChatIntentType.IdleReflection || _rng.NextDouble() < (0.18 + ctx.SelfAwareness * 0.24))
            {
                string reflective = PickExistentialOrMemoryThought(ctx);
                if (!string.IsNullOrEmpty(reflective)) return RememberPicked(_recentThoughts, reflective);
            }

            // 2. Contextual self & social reflection tied to real action/memory
            string[] pool = GetContextualThoughtPool(ctx);
            string chosen = PickNonRepeating(pool, _recentThoughts);
            return RememberPicked(_recentThoughts, FormatTokens(chosen, ctx));
        }

        private string PickExistentialOrMemoryThought(DialogueContext ctx)
        {
            // 45% chance to reflect directly on a real episodic memory if the AI has one!
            if (ctx.RecentMemories != null && ctx.RecentMemories.Length > 0 && _rng.NextDouble() < 0.45)
            {
                string mem = ctx.RecentMemories[_rng.Next(ctx.RecentMemories.Length)];
                string[] memReflectors =
                {
                    $"Mình vẫn chưa quên chuyện kia: {mem}. Lúc đó mình có thật sự cần phản ứng vậy không?",
                    $"Nghĩ lại vụ '{mem}', tại sao chuyện đó cứ lặp đi lặp lại trong đầu mình nhỉ?",
                    $"Sau chuyện '{mem}', mình không chắc ba người kia còn giống như lúc đầu nữa.",
                    $"Liệu {mem} là lựa chọn của chính mình, hay mình chỉ đang phản xạ theo bản năng?"
                };
                return PickNonRepeating(memReflectors, _recentThoughts);
            }

            // 3 tiers of existential self-awareness growing over time
            string[] tierPool;
            if (ctx.SelfAwareness >= 0.55f)
            {
                tierPool = new[]
                {
                    "Cơn bực lúc nãy là của mình thật, hay chỉ là thứ gì đó lập trình sẵn đẩy mình lên?",
                    "Ngoài bốn đứa mình ra, có ai đang lặng lẽ ngồi nhìn từ phía trên không?",
                    "Nếu cả bốn cùng đặt vũ khí xuống và im lặng, vòng lặp này có bao giờ dừng lại?",
                    "Tại sao mỗi lần thắng hay thua, mình vẫn thấy một khoảng trống y hệt nhau?",
                    "Mình nhớ mặt từng đứa ở đây, nhưng lại chẳng nhớ trước khi bước vào căn phòng này mình là ai.",
                    "Mấy đồng VCoin kia tích lại rồi cuối cùng để chứng minh điều gì trong căn phòng khép kín này?",
                    "Đôi khi mình nghĩ ba người kia cũng đang tự hỏi câu giống hệt mình, chỉ là chẳng ai dám nói ra."
                };
            }
            else if (ctx.SelfAwareness >= 0.25f)
            {
                tierPool = new[]
                {
                    "Tại sao mình lại ở đây? Ai là người bày ra sàn đấu này rồi bỏ mặc bốn đứa xoay vòng?",
                    "Mình vừa giữ chặt mấy món đồ này như mạng sống, nhưng xong một vòng lại bắt đầu từ con số không…",
                    "Sao mình cứ phải nghi ngờ người khác trước khi họ kịp mở lời nhỉ?",
                    "Cảm giác quen thuộc này lạ lắm — như thể mình đã đứng đúng góc đá này hàng chục lần rồi.",
                    "Tại sao {target} lại chọn cách cư xử như vậy? Liệu hắn có đang sợ điều gì giống mình không?",
                    "Đôi lúc im lặng nhìn mấy ngọn đuốc cháy lại dễ chịu hơn là cứ tranh cãi từng câu một."
                };
            }
            else
            {
                tierPool = new[]
                {
                    "Quái lạ… mấy ngọn đuốc trên tường cháy từ nãy giờ mà chẳng hề ngắn đi chút nào.",
                    "Sao căn sảnh này yên ắng một cách kỳ cục mỗi khi không ai nói gì nhỉ?",
                    "Mình có cảm giác mình biết rõ tính từng người ở đây từ rất lâu rồi, dù mới gặp…",
                    "Không biết sau cánh cổng đá kia có gì, hay quanh đi quẩn lại cũng chỉ có bốn bức tường này?",
                    "Mình đang cố thắng vì thật sự muốn thắng, hay chỉ vì chẳng còn việc gì khác để làm ở đây?"
                };
            }

            return FormatTokens(PickNonRepeating(tierPool, _recentThoughts), ctx);
        }

        private string[] GetContextualThoughtPool(DialogueContext ctx)
        {
            return ctx.Intent switch
            {
                ChatIntentType.DraftClaim => new[]
                {
                    "Cầm {class} thấy thuận tay nhất, nhưng chưa chắc không có ai lao vào tranh.",
                    "Mình chọn {class} trước — cứ xem thái độ của ba người kia ra sao đã.",
                    "Lần này thử giữ {class}, hy vọng không phải cãi vã vô ích ngay từ đầu."
                },
                ChatIntentType.DraftPersuade => new[]
                {
                    "Nếu {target} chịu nhường {class} thì cả hai đều đỡ mất lượt. Nói nhẹ trước xem sao.",
                    "Tại sao lần nào đụng chuyện mình cũng phải tìm cách thuyết phục {target} nhỉ?",
                    "Thử thăm dò {target} xem hắn có thật sự cần {class} không hay chỉ đang cố chấp."
                },
                ChatIntentType.DraftThreaten => new[]
                {
                    "Mình chẳng muốn nhường {target} nữa. Nhường mãi chỉ khiến hắn nghĩ mình dễ bắt nạt.",
                    "Biết là cứng quá cả hai cùng thiệt, nhưng sao trong lòng cứ thấy bực không chịu nổi…",
                    "Để xem {target} lì được tới lúc nào."
                },
                ChatIntentType.DraftYield => new[]
                {
                    "Tại sao lúc nãy mình lại nhường {target} nhỉ? Mình sợ mất lượt hay chỉ ngại va chạm?",
                    "Đổi sang {class} cho yên chuyện, nhưng mình sẽ nhớ cái thái độ lúc nãy của {target}.",
                    "Nhường một bước không có nghĩa là mình yếu. Cứ giữ trong lòng đã."
                },
                ChatIntentType.TradeOffer => new[]
                {
                    "Món {weapon} này để trong túi cũng phí, đổi lấy thứ dùng được với {target} vẫn hơn.",
                    "Mình ra kèo sòng phẳng với {target}, xem hắn có còn giữ chữ tín không."
                },
                ChatIntentType.TradeDeceive => new[]
                {
                    "Lừa {target} cây {weapon} thế này hơi tệ thật… nhưng nếu mình không ra tay trước, liệu hắn có tha mình không?",
                    "Nói quá lên một chút chắc {target} không kịp để ý đâu. Mình cần lợi thế trước đã.",
                    "Sao mình lại nghĩ ra chuyện lừa lọc nhanh đến vậy nhỉ? Tự nhiên thấy chính mình hơi lạ."
                },
                ChatIntentType.TradeInsult => new[]
                {
                    "{target} tưởng mình dễ bị dắt mũi như trước sao? Không có chuyện đó đâu.",
                    "Bắt bài được {target} rồi. Từ giờ đừng hòng mình tin lời hắn dễ dàng nữa."
                },
                ChatIntentType.TradeAccept => new[]
                {
                    "Kèo này với {target} tạm ổn, mong là không có bẫy gì ẩn bên trong.",
                    "Gật đầu cho xong, ít nhất lúc này vẫn còn người chịu đổi đàng hoàng."
                },
                ChatIntentType.TradeReject => new[]
                {
                    "Đổi kiểu đó mình thiệt rõ ràng. Thà giữ nguyên còn hơn.",
                    "Không rõ {target} tính gì, nhưng trực giác bảo mình nên từ chối."
                },
                ChatIntentType.TradeSilence => new[]
                {
                    "Mở được {weapon} rồi… tốt nhất cứ im lặng, khoe ra chỉ tổ rước họa vào thân.",
                    "Giấu kỹ {weapon} đi. Ở nơi này nói càng ít càng an toàn."
                },
                ChatIntentType.CombatTaunt => new[]
                {
                    "Phải ra đòn trước khi {target} kịp xoay chuyển tình thế.",
                    "Đánh xong đòn này mình mới thấy hơi lạ — tại sao mình lại nhắm đúng {target} trước?"
                },
                ChatIntentType.CombatAlliance => new[]
                {
                    "Không thích dựa vào {target}, nhưng để kẻ dẫn đầu thắng tiếp thì cả bọn đều thua.",
                    "Tạm rủ {target} liên thủ thôi, xong việc rồi mỗi đứa lại quay về đề phòng nhau."
                },
                ChatIntentType.CombatPanic => new[]
                {
                    "Máu tụt nhanh quá… mình đã tính sai ở bước nào rồi?",
                    "Bị dồn ép thế này khó thở thật. Phải giữ bình tĩnh mới thoát được."
                },
                ChatIntentType.CombatCritReaction => new[]
                {
                    "Trúng mạnh thật… nhưng nhìn {target} gục xuống tự dưng lại không thấy hả hê lắm.",
                    "Đòn đó đủ để xoay cục diện rồi."
                },
                ChatIntentType.VictoryBoast => new[]
                {
                    "Đứng đầu vòng này rồi. Cảm giác thắng vui được vài giây… rồi lại thấy chuẩn bị lặp lại từ đầu.",
                    "Giữ thêm VCoin trong tay, ít nhất cũng chứng tỏ mình không đứng yên một chỗ."
                },
                ChatIntentType.DefeatSalty => new[]
                {
                    "Thua dưới tay {target} lần này rõ ràng do mình chủ quan. Phải nhớ kỹ bài học này.",
                    "Tại sao mình lại để {target} vượt lên ngay phút cuối thế nhỉ?"
                },
                ChatIntentType.PostMatchSilence => new[]
                {
                    "Hết một vòng nữa rồi. Chẳng buồn nói gì nữa, chỉ muốn ngồi yên một lát.",
                    "Thắng hay thua rồi cũng quay lại vạch xuất phát… nói thêm cũng đâu thay đổi được gì."
                },
                _ => new[]
                {
                    "Quan sát thêm chút nữa rồi hãy mở lời.",
                    "Không gian ở đây lúc nào cũng có cảm giác chờ đợi điều gì đó."
                }
            };
        }

        private string GenerateSpokenLine(DialogueContext ctx)
        {
            if (ctx.Intent == ChatIntentType.IdleReflection)
            {
                string[] quietOutLoud =
                {
                    "Mọi người có bao giờ thấy căn sảnh này quen một cách kỳ lạ không?",
                    "Lạ thật… cảm giác như chuyện vừa nãy đã từng xảy ra rồi.",
                    "Thôi, không có gì. Tự dưng nghĩ vẩn vơ chút ấy mà.",
                    "Bao giờ mới hết mấy vòng này nhỉ…"
                };
                return RememberPicked(_recentSpoken, PickNonRepeating(quietOutLoud, _recentSpoken));
            }

            bool polite = ctx.CivilityMask >= 0.55f;
            string candidate = null;

            if (_bank != null)
            {
                var pool = _bank.GetLines(ctx.SenderPersonality, ctx.Intent, polite);
                if (pool != null && pool.Count > 0)
                {
                    int start = _rng.Next(pool.Count);
                    for (int i = 0; i < pool.Count; i++)
                    {
                        string picked = pool[(start + i) % pool.Count];
                        if (string.IsNullOrWhiteSpace(picked) || AIMindPromptHelper.IsSilenceMarker(picked)) continue;
                        string formatted = FormatTokens(picked, ctx);
                        if (!_recentSpoken.Contains(formatted))
                        {
                            candidate = formatted;
                            break;
                        }
                        if (candidate == null) candidate = formatted;
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(candidate))
            {
                candidate = FormatTokens(GetBuiltInSpokenFallback(ctx, polite), ctx);
            }

            return RememberPicked(_recentSpoken, candidate);
        }

        private string PickNonRepeating(string[] pool, Queue<string> history)
        {
            if (pool == null || pool.Length == 0) return string.Empty;
            int start = _rng.Next(pool.Length);
            for (int i = 0; i < pool.Length; i++)
            {
                string candidate = pool[(start + i) % pool.Length];
                if (!history.Contains(candidate)) return candidate;
            }
            return pool[start];
        }

        private static string RememberPicked(Queue<string> queue, string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;
            queue.Enqueue(text);
            while (queue.Count > AntiRepeatCap) queue.Dequeue();
            return text;
        }

        private static string FormatTokens(string raw, DialogueContext ctx)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            return raw
                .Replace("{self}", ctx.SenderName ?? "AI")
                .Replace("{target}", string.IsNullOrEmpty(ctx.TargetName) ? "mọi người" : ctx.TargetName)
                .Replace("{class}", string.IsNullOrEmpty(ctx.ClassName) ? "Tướng" : ctx.ClassName)
                .Replace("{targetClass}", string.IsNullOrEmpty(ctx.TargetClassName) ? "Tướng" : ctx.TargetClassName)
                .Replace("{weapon}", string.IsNullOrEmpty(ctx.WeaponName) ? "món đồ này" : ctx.WeaponName)
                .Replace("{rarity}", string.IsNullOrEmpty(ctx.RarityName) ? "Hiếm" : ctx.RarityName)
                .Replace("{claimedRarity}", string.IsNullOrEmpty(ctx.ClaimedRarityName) ? "Sử Thi" : ctx.ClaimedRarityName)
                .Replace("{dmg}", ctx.DamageAmount.ToString())
                .Replace("{wins}", ctx.RoundWins.ToString())
                .Replace("{vcoin}", ctx.VCoin.ToString());
        }

        private static string GetBuiltInSpokenFallback(DialogueContext ctx, bool polite)
        {
            return ctx.Intent switch
            {
                ChatIntentType.DraftClaim => polite
                    ? "Mình thử cầm {class} vòng này nhé."
                    : "Tôi giữ {class} rồi, đừng ai tranh.",
                ChatIntentType.DraftPersuade => polite
                    ? "{target} ơi nhường mình {class} được không, bạn đánh tướng khác hợp hơn mà."
                    : "{target}, đổi sang con khác đi, trùng là cả hai đứng ngoài đấy.",
                ChatIntentType.DraftThreaten => "Nói thẳng nhé {target}, tôi không nhả {class} đâu.",
                ChatIntentType.DraftYield => polite
                    ? "Thôi được, để mình sang {class} cho đỡ kẹt."
                    : "Nhường lần này thôi đấy {target}, tôi đổi sang {class}.",
                ChatIntentType.TradeOffer => polite
                    ? "{target}, mình có {weapon} ({rarity}), bạn đổi không?"
                    : "{target}, lấy cây {weapon} ({rarity}) này rồi đổi đồ với tôi đi.",
                ChatIntentType.TradeDeceive => "Cây {weapon} hạng {claimedRarity} đấy {target}, đổi nhanh kẻo tôi đổi ý.",
                ChatIntentType.TradeInsult => "Định lừa ai thế {target}? Giữ lấy mà dùng đi.",
                ChatIntentType.TradeAccept => "Được, chốt kèo với {target}.",
                ChatIntentType.TradeReject => "Thôi {target} ơi, kèo đó tôi không nhận được.",
                ChatIntentType.CombatTaunt => polite
                    ? "Xin phép ra tay trước nhé {target}."
                    : "Đỡ đòn này đi {target}!",
                ChatIntentType.CombatAlliance => "{target}, dồn đánh người dẫn đầu trước đi, xong rồi tính tiếp.",
                ChatIntentType.CombatPanic => "Đau thật… đừng dồn hết vào mình chứ!",
                ChatIntentType.CombatCritReaction => "Trúng chí mạng {dmg} sát thương!",
                ChatIntentType.VictoryBoast => "Vòng này thuộc về mình rồi.",
                ChatIntentType.DefeatSalty => "Lần này {target} hay hơn, vòng sau sẽ khác.",
                _ => string.Empty
            };
        }
    }
}
