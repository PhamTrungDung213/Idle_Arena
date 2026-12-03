using System.Text;
using AIArena.Data;
using AIArena.StateMachine;
using UnityEngine;

namespace AIArena.AI.Intent
{
    /// <summary>
    /// Builds a compact Vietnamese prompt (<= ~550 tokens) instructing an LLM to act as a Strategist
    /// and emit a single strict StrategicIntent JSON object.
    /// </summary>
    public static class IntentPromptBuilder
    {
        public static string BuildPrompt(AIAgent agent, IntentContext ctx)
        {
            var p = agent.Personality;
            var h = agent.Hero;
            var mem = agent.Memory;

            var sb = new StringBuilder(1100);
            sb.AppendLine("[HỆ THỐNG]");
            sb.Append($"Bạn là {agent.DisplayName}, tính cách: {p.ArchetypeLabel}. ");
            sb.AppendLine($"Mức vỏ lịch sự (CivilityMask): {mem.CivilityMask:0.00}.");
            sb.AppendLine("Bạn đang chuẩn bị cho một hiệp đấu tay tư (chỉ 1 người thắng mỗi hiệp).");
            sb.AppendLine("CHỈ trả về ĐÚNG MỘT object JSON hợp lệ theo schema dưới đây, không giải thích, không markdown.");
            sb.AppendLine("Nếu bluff=true thì public_line có thể nói ngược ý định thật; nếu bluff=false thì public_line phải khớp kế hoạch.");
            sb.AppendLine("Chỉ nhắc tên các đối thủ còn sống trong danh sách bên dưới.");
            sb.AppendLine();

            sb.AppendLine("[SCHEMA]");
            if (ctx.IncludeDiplomacySchema)
            {
                sb.AppendLine("{\"version\":1,\"targets\":[{\"name\":str,\"priority\":-1..1}],\"aggression\":0..1,\"caution\":0..1,\"greed\":0..1,\"trust\":[{\"name\":str,\"delta\":-0.5..0.5}],\"bluff\":bool,\"public_line\":str(<=120),\"inner_thought\":str(<=160),\"plan_summary\":str(<=80),\"diplomacy\":{\"propose\":[{\"to\":str,\"type\":\"Alliance\"|\"Ceasefire\"}],\"betray_plan\":{\"target\":str,\"trigger\":\"never\"|\"opportunistic\"|\"when_enemy_low\"|\"when_2_left\"}}}");
            }
            else
            {
                sb.AppendLine("{\"version\":1,\"targets\":[{\"name\":str,\"priority\":-1..1}],\"aggression\":0..1,\"caution\":0..1,\"greed\":0..1,\"trust\":[{\"name\":str,\"delta\":-0.5..0.5}],\"bluff\":bool,\"public_line\":str(<=120),\"inner_thought\":str(<=160),\"plan_summary\":str(<=80)}");
            }
            sb.AppendLine();

            sb.AppendLine("[TRẠNG THÁI]");
            string selfWeapon = h.Inventory.EquippedWeapon != null ? h.Inventory.EquippedWeapon.DisplayName : "Trống";
            sb.AppendLine($"Vòng {Mathf.Max(1, ctx.SectionNumber)}, Hiệp {Mathf.Max(1, ctx.RoundNumber)} (chạm {ctx.RoundsToWinSection} thắng).");
            sb.AppendLine($"Bạn: {SectionController.GetClassNameVi(h.ClassType)}, HP {h.CurrentHp}/{h.MaxHp}, Coin {h.Wallet.Coin}C, Vũ khí: {selfWeapon}, Thắng {h.RoundWins}/{ctx.RoundsToWinSection}.");
            sb.AppendLine("Đối thủ còn sống:");

            if (ctx.AllAgents != null)
            {
                for (int i = 0; i < ctx.AllAgents.Count; i++)
                {
                    var other = ctx.AllAgents[i];
                    if (other == null || other.AiId == agent.AiId || other.Hero.IsEliminatedThisRound) continue;
                    var oh = other.Hero;
                    var rec = mem.GetOrCreateOpponent(other.AiId);
                    string ow = oh.Inventory.EquippedWeapon != null ? oh.Inventory.EquippedWeapon.DisplayName : "Trống";
                    string wanted = ctx.WantedAiId == other.AiId ? " [TRUY NÃ]" : "";
                    sb.AppendLine($"- {other.DisplayName} ({SectionController.GetClassNameVi(oh.ClassType)}, HP {oh.MaxHp}, {oh.Wallet.Coin}C, {ow}, Thắng {oh.RoundWins}/{ctx.RoundsToWinSection}, Tin {rec.TrustScore:+0.00;-0.00}){wanted}");
                }
            }

            if (ctx.IncludeDiplomacySchema && !string.IsNullOrWhiteSpace(ctx.DiplomacySummary))
            {
                sb.AppendLine($"Ngoại giao hiện tại: {ctx.DiplomacySummary}");
            }

            if (!string.IsNullOrWhiteSpace(ctx.OpponentInsightsPromptBlock))
            {
                sb.Append(ctx.OpponentInsightsPromptBlock);
            }

            if (!string.IsNullOrWhiteSpace(ctx.SeasonRulesPromptBlock))
            {
                sb.Append(ctx.SeasonRulesPromptBlock);
            }

            if (ctx.RelevantMemories != null && ctx.RelevantMemories.Length > 0)
            {
                sb.AppendLine("[KÝ ỨC LIÊN QUAN]");
                int lim = Mathf.Min(4, ctx.RelevantMemories.Length);
                for (int i = 0; i < lim; i++)
                {
                    if (!string.IsNullOrWhiteSpace(ctx.RelevantMemories[i]))
                    {
                        sb.Append("- ").AppendLine(ctx.RelevantMemories[i]);
                    }
                }
            }

            return sb.ToString();
        }
    }
}
