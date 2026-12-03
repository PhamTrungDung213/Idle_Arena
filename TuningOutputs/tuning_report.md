# Báo Cáo Tinh Chỉnh Self-Play (Part 6)

- **Thời gian:** 2026-12-03 09:23:20 UTC
- **Kết luận kiểm định (`S_val`):** **Không có cải thiện đáng tin cậy trên S_val (chênh lệch -0.124 < biên 0.015). Giữ nguyên cấu hình hiện tại.**
- **Fitness (`S_val`):** Baseline `-0.909` (±`0.343` CI95) → Best `-1.033` (±`0.099` CI95)

## 1. So sánh Baseline vs. Ứng viên Tốt nhất trên `S_val`
| Chỉ số | Baseline | Tốt nhất (Best) | Chênh lệch |
|---|---:|---:|---:|
| Mean DramaScore | 56.6/100 | 56.3/100 | -0.3/100 |
| BoringHiepRate | 14.7% | 12.2% | -2.5% |
| AllianceRoundRate | 69.0% | 67.4% | -1.6% |
| Betrayal / Alliance | 64.5% | 62.8% | -1.7% |
| Min AI Signature Dist | 0.040 | 0.030 | -0.010 |
| Chiến Binh WR | 25.6% | 23.7% | -1.9% |
| Pháp Sư WR | 25.2% | 25.6% | +0.4% |
| Xạ Thủ WR | 27.9% | 29.3% | +1.4% |
| Hiệp Sĩ WR | 21.3% | 21.5% | +0.2% |
| Bíp WR | 28.3% | 28.5% | +0.2% |
| Cọc WR | 23.3% | 26.3% | +3.0% |
| Mưu WR | 24.4% | 24.1% | -0.3% |
| Keo WR | 24.0% | 21.1% | -2.9% |

## 2. Khác biệt Tham số (Baseline → Best)
| Tham số | Nhóm | Cũ | Mới |
|---|---|---:|---:|
| `Intent.TargetBiasScale` | Intent | 12.000 | 14.489 |
| `Intent.MaxIntentInfluence` | Intent | 14.000 | 10.589 |
| `Intent.IntentDecayPerTurn` | Intent | 0.080 | 0.073 |
| `Intent.AggressionBiasScale` | Intent | 5.500 | 3.773 |
| `Intent.CautionBiasScale` | Intent | 6.500 | 6.611 |
| `Diplomacy.AcceptThreshold` | Diplomacy | 0.780 | 0.734 |
| `Diplomacy.BackstabBonusPercent` | Diplomacy | 0.250 | 0.287 |
| `Diplomacy.FocusFireBonusPercent` | Diplomacy | 0.080 | 0.083 |
| `Diplomacy.PactTargetPenalty` | Diplomacy | 11.000 | 11.058 |
| `Diplomacy.WantedTargetBonus` | Diplomacy | 8.000 | 7.909 |
| `Diplomacy.BetrayalThresholdBias` | Diplomacy | 0.500 | -2.130 |
| `Diplomacy.TrustBetrayalVictimDelta` | Diplomacy | -1.000 | -0.973 |
| `Diplomacy.TrustBetrayalWitnessDelta` | Diplomacy | -0.400 | -0.277 |
| `Diplomacy.TrustHonoredDelta` | Diplomacy | 0.150 | 0.168 |
| `Diplomacy.WantedKillRewardCoin` | Diplomacy | 8.000 | 7.000 |
| `OpponentModel.MaxModelInfluence` | OpponentModel | 0.200 | 0.161 |
| `OpponentModel.ModelDecayPerHiep` | OpponentModel | 0.970 | 0.974 |
| `OpponentModel.ConfidenceK` | OpponentModel | 6.000 | 5.143 |
| `OpponentModel.MinConfidenceToAct` | OpponentModel | 0.220 | 0.245 |
| `OpponentModel.AvoidGrudgerWeight` | OpponentModel | 1.450 | 1.278 |
| `Personality.Bip.Aggressiveness` | Personality | 0.350 | 0.332 |
| `Personality.Bip.Deception` | Personality | 0.180 | 0.100 |
| `Personality.Coc.Aggressiveness` | Personality | 0.920 | 0.874 |
| `Personality.Coc.Deception` | Personality | 0.300 | 0.307 |
| `Personality.Muu.Aggressiveness` | Personality | 0.600 | 0.597 |
| `Personality.Muu.Deception` | Personality | 0.860 | 0.877 |
| `Personality.Keo.Aggressiveness` | Personality | 0.520 | 0.449 |
| `Personality.Keo.Deception` | Personality | 0.680 | 0.712 |
| `Season.Extreme.CritDamageMult` | SeasonModifier | 1.250 | 1.247 |
| `Season.Treachery.BackstabMult` | SeasonModifier | 1.500 | 1.327 |

## 3. Đường cong học (CEM Learning Curve)
| Thế hệ | Best Fitness | Elite Mean | Pop Mean | Mean σ |
|---:|---:|---:|---:|---:|
| 1 | -0.773 | -0.911 | -1.206 | 0.150 |
| 2 | -0.773 | -0.902 | -1.080 | 0.123 |
| 3 | -0.773 | -0.898 | -1.125 | 0.098 |
| 4 | -0.773 | -0.834 | -1.044 | 0.082 |
| 5 | -0.773 | -1.043 | -1.150 | 0.068 |
| 6 | -0.773 | -0.925 | -1.102 | 0.059 |
| 7 | -0.773 | -0.797 | -0.996 | 0.055 |
| 8 | -0.773 | -0.923 | -1.113 | 0.113 |
