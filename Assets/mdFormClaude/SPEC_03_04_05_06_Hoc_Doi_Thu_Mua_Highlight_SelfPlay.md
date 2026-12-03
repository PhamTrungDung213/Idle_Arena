# SPEC 03 + 04 + 05 + 06 — AI Arena Idle: Học đối thủ · Xoay luật theo mùa · Highlight & Bình luận viên · Tinh chỉnh bằng self-play

> **Dành cho:** AI lập trình đang làm việc trong dự án `E:\Unity_Projects\BoringIdea` (Unity `6000.6.10f1`).
> **Trạng thái hiện tại (theo báo cáo gần nhất):** Phần 1 (Strategic Intent) và Phần 2 (Ngoại giao: Liên minh / Đình chiến / Phản bội / Truy Nã) **đã xong**. 135 script, 86 ScriptableObject config, **56/56 EditMode test PASS**, Standalone64 biên dịch sạch 28/28 assembly, 0 lỗi / 0 cảnh báo Console.
> **Mục tiêu chung:** AI biết *học* từ đối thủ, luật chơi *thay đổi* để không bao giờ bị "giải xong", người xem *thấy* được kịch tính, và bộ tham số được *tinh chỉnh bằng dữ liệu* thay vì chỉnh tay.

## Thứ tự làm (BẮT BUỘC): **3 → 5 → 4 → 6**

Mỗi phần xong, test xanh, báo cáo ngắn, rồi mới sang phần sau.

```
Phần 3 (Học đối thủ) ──► hook OnRuleChange ─────────────────────┐
                    └──► các tham số học (tunable) ─────────────┼──► Phần 6 (Self-play)
Phần 5 (Highlight)   ──► DramaMetrics ──┬──► Phần 4 (chọn mùa) ─┤
                                        └──────────────────────►┘
Phần 4 (Mùa)         ──► các modifier làm "kịch bản" cho Phần 6
```

- **Phần 3** đi trước vì Phần 4 chỉ có ý nghĩa khi AI đã có thứ để quên / học lại.
- **Phần 5** đi trước Phần 4 và 6 vì nó tạo ra `DramaMetrics` (thước đo "độ chán") mà hai phần kia dùng.
- **Phần 6** đi cuối vì mọi thay đổi cơ chế đều làm bộ trọng số cũ mất giá trị.

---

## 0. Đọc trước khi code (BẮT BUỘC)

Spec viết dựa trên báo cáo tổng kết, **không phải từ việc đọc code**. Tên file / class bên dưới là *gợi ý*. Trước khi viết gì, hãy đọc và ghi chú ngắn (trong phần trả lời, không tạo file) cách các thành phần này đang hoạt động:

- `Scripts/AI/Intent/*` (`IntentScheduler`, `RuleBasedIntentProvider`, `LlmIntentProvider`, `IntentValidator`, `IntentPromptBuilder`, `IntentModifiers`) và `IntentConfigSO`.
- `Scripts/Diplomacy/*` (`DiplomacyService`, `ProposalResolver`, `TrustMatrix`, `DiplomacyState`) và `DiplomacyConfigSO`.
- `Scripts/AI/AIAgent.cs`, `AIMemoryStore.cs`, `LocalMemoryRetriever.cs`, `AIChronicleStore.cs`.
- Hệ thống **event** hiện có (nơi các hành động chiến đấu, trade, ngoại giao được phát ra).
- `SectionController.cs`, `CombatResolver.cs`, hệ kỹ năng / hồi chiêu, hệ kinh tế (Cửa hàng riêng, Chợ, Trade GĐ2, độ hiếm).
- `ClassSkillsAndMultiTierBalanceTests.cs` — khung **mô phỏng 200 Vòng** đang có; tái dùng làm nền cho mọi mô phỏng mới.
- UI: Hồ sơ AI / Bảng Soi AI, `CornerHUDView.cs`, tab Chat (nút `< >`, `RectMask2D`), hệ FloatingText có pooling, `WindowManager.cs`, `ProjectConfigBuilder.cs`.

Nếu thực tế code **mâu thuẫn** với spec (tên khác, kiến trúc khác...), **ưu tiên code thực tế**, điều chỉnh thiết kế cho khớp và nói rõ đã đổi gì. Mâu thuẫn nghiêm trọng thì dừng lại và hỏi người dùng.

### Ràng buộc chung (áp dụng cho cả bốn phần)

- **56/56 test hiện có phải tiếp tục PASS** ở mọi thời điểm. Standalone64 vẫn biên dịch sạch, 0 lỗi / 0 cảnh báo Console trong Play Mode.
- **Không sửa số liệu cân bằng nền** (HP/ATK/DEF 4 hệ tướng, số liệu kỹ năng, vũ khí, tỉ lệ rơi, giá cơ bản) trừ khi spec nói rõ. Tỉ lệ thắng 4 hệ phải giữ quanh mốc ~24–26%.
- **Offline phải chơi được trọn vẹn.** LLM luôn là phần nâng cấp, có timeout + fallback; mọi cuộc gọi LLM **bất đồng bộ**, không chặn main thread; quyết định trong trận vẫn `< 1ms`.
- **Hot-swap 3 chế độ não AI** (Offline / Local / API) giữa trận vẫn hoạt động.
- Mọi hằng số nằm trong **ScriptableObject config** có giá trị mặc định hợp lý, mỗi hệ thống mới có **công tắc bật/tắt** (tắt = game chạy y như trước khi thêm).
- Dùng RNG có seed của dự án để mô phỏng / test xác định (deterministic).
- **Lưu / khôi phục giữa trận** (`ai_arena_progress.json`) phải gồm trạng thái mới, có **số phiên bản + migration**: file save cũ phải nạp được, không crash.
- **UI mới phải vừa cả 7 preset cửa sổ vuông (640×640 → 1280×1280)**. Bắt buộc đo kiểm trong Play Mode ở 640 và 1280 (không chồng chữ, không tràn, không lệch tâm). Không dùng ký tự thiếu glyph trong font TMP hiện có (đã từng gây cảnh báo với ký tự `✓`); dùng sprite icon thay vì emoji.
- Giao tiếp giữa các hệ thống qua **event**, không để logic gọi thẳng UI. Tránh cấp phát (GC alloc) trong hot path. Không thêm dependency / web server mới.
- **Mô phỏng headless:** lõi mô phỏng (chiến đấu, kinh tế, ngoại giao, AI) phải chạy được không cần Scene / UI / `Time.deltaTime`. Không được rò rỉ trạng thái `static` giữa hai lần chạy (cùng seed → cùng kết quả).

---

# PHẦN 3 — AI học đối thủ (Opponent Modeling)

## 3.1. Vấn đề

AI hiện chỉ học ở mức "hệ tướng nào thắng nhiều" (`ClassExperience`) và độ tin (`TrustMatrix`). Chưa có AI nào nhận ra "Cọc luôn đánh người yếu máu nhất" rồi tự điều chỉnh. Vì vậy AI chưa *thông minh dần lên* như người xem kỳ vọng.

## 3.2. Ý tưởng

```
Sự kiện công khai ─► ObservationRecorder ─► OpponentModel[quan sát viên][đối thủ] ─► Predictor ─► PredictedBehavior
                                                                                          │
                       ┌───────────────────────┬────────────────────┬──────────────────────┘
                       ▼                       ▼                    ▼
                 Utility (bias có trần)   Trade/Ngoại giao     Intent (RuleBased + prompt LLM)
```

Mỗi AI giữ một **mô hình nhẹ** về từng đối thủ, cập nhật từ những gì nó *quan sát được*, dự đoán đối thủ sắp làm gì, rồi *phản ứng* (né, phủ đầu, ăn theo, từ chối, đề phòng phản bội).

## 3.3. Chỉ học từ thông tin công khai (QUAN TRỌNG)

Mỗi AI **chỉ được dùng thông tin mà một người chơi thật sẽ thấy**. Cấm dùng:
- Nội dung tab Nội tâm, `bluff`, `StrategicIntent` của đối thủ.
- Đồ bị giấu trong Trade GĐ2 (chỉ được học "đã lừa" **sau khi vụ lừa bị lộ**).
- Số liệu kinh tế / tiền chưa hiển thị công khai.

Cần test chứng minh không rò rỉ thông tin riêng (xem 3.10).

## 3.4. Đặc trưng được ghi nhận

Mỗi đặc trưng là một **ước lượng xác suất** dạng Beta có suy giảm: lưu `alpha`, `beta` (số mẫu có/không, nhân hệ số suy giảm theo thời gian). `mean = alpha/(alpha+beta)`; `confidence = n/(n+k)` với `n = alpha+beta`, `k` trong config.

| Nhóm | Đặc trưng | Nguồn sự kiện |
|---|---|---|
| Chọn mục tiêu | `pHitLowestHp`, `pHitLeader`, `pRevenge` (đánh kẻ vừa đánh nó), `pHitMe`, `pFocusFire` | sự kiện tấn công |
| Hành động | `pSkill`, `pDefend` (khiên/hồi), `pSkillWhenLowHp` | sự kiện dùng chiêu / hành động |
| Kinh tế | `pOfferTrade`, `pAcceptTrade`, `pSellItem`, `pDeceive` (chỉ khi lừa đã lộ) | sự kiện trade |
| Ngoại giao | `pProposePact`, `pAcceptPact`, `pHonorPact`, `pBetray`, thiên hướng thời điểm phản bội (`còn 3 người` / `kẻ thù chung gần chết` / khác) | sự kiện ngoại giao (Phần 2) |

- Có thể điều kiện hóa nhẹ theo bối cảnh (ví dụ `pSkill` theo nhóm HP của người hành động; `pBetray` theo số người còn sống). Khi số mẫu của nhóm `< MinSamplesForContext` thì **lùi về ước lượng không điều kiện**.
- Mô hình khóa theo **AI đối thủ** (Bíp / Cọc / Mưu / Keo), có thể kèm hệ tướng hiện tại.
- Dùng cấu trúc nhỏ, không cấp phát khi cập nhật (mảng cố định theo enum đặc trưng).

## 3.5. Dự đoán (`Predictor`)

```
PredictedBehavior Predict(observer, opponent, context):
  float[] targetDist     // xác suất đối thủ sẽ đánh từng người ở lượt tới (4 phần tử, tổng = 1)
  float   pAttackMe
  float   pBetray        // nếu đang có hiệp ước với observer
  float   pHonestTrade
  float   confidence     // 0..1
```

- `targetDist`: với mỗi ứng viên `t`, điểm = tổ hợp (hệ số trong config) của `pHitLowestHp × độ-yếu-máu(t)`, `pHitLeader × là-kẻ-dẫn-đầu(t)`, `pRevenge × vừa-đánh-đối-thủ(t)`, rồi `softmax`.
- Khi `confidence < MinConfidenceToAct` → trả về **prior trung tính** (phân phối đều / prior theo tính cách) để AI chưa học đủ không bị lệch.
- Kết quả dự đoán được **cache theo lượt** (không tính lại nhiều lần trong một lượt).

## 3.6. Phản ứng (tiêu thụ dự đoán)

Mọi tác động là **bias cộng có trần** `MaxModelInfluence` (mặc định gợi ý `0.20` trên thang điểm Utility chuẩn hóa), nhân với `confidence × ModelTrust` (xem 3.7). Không bao giờ tạo hành động bất hợp lệ.

| Nơi dùng | Phản ứng |
|---|---|
| Chọn hành động | Nếu mình được dự đoán là mục tiêu kế tiếp với xác suất cao → tăng bias Khiên / Hồi máu; nếu tính cách hung hăng thì thay vào đó nghiêng về **phủ đầu**. |
| Chọn mục tiêu | Nếu đối thủ A được dự đoán sẽ dồn vào người B đang yếu → có thể **ăn theo** (đánh B, tận dụng `FocusFireBonus` nếu có liên minh) hoặc **cướp mạng** nếu B sắp chết. |
| Trade | `pDeceive` cao → giảm điểm chấp nhận / tăng mức kiểm tra đề nghị. |
| Ngoại giao | Thêm vào `AcceptScore`: `− w × pBetray(người đề nghị)`; khi tự quyết định phản bội, cân nhắc `pBetray` của đối tác (nếu đối tác hay phản bội sớm thì ra tay trước). |
| Intent | `RuleBasedIntentProvider` dùng dự đoán để đặt `targets` / `caution` / `diplomacy`. `IntentPromptBuilder` thêm khối `[NHẬN ĐỊNH]` mỗi đối thủ ≤ ~25 token để LLM cũng "biết" những gì AI đã học. **Không thêm lượt gọi LLM mới.** |

## 3.7. Tự hiệu chuẩn (chống tự tin sai)

- Mỗi lần có `targetDist` được đưa ra và hành động thực tế xảy ra → cập nhật `PredictionAccuracy` (gợi ý: EMA của log-score hoặc Brier score).
- `ModelTrust ∈ [0,1]` suy ra từ `PredictionAccuracy` **so với baseline phân phối đều**. Dự đoán không tốt hơn ngẫu nhiên → `ModelTrust → 0` (mô hình tự tắt ảnh hưởng).
- Hiển thị `PredictionAccuracy` trong Hồ sơ AI.

## 3.8. Nhớ & quên

- Lưu trong `AIMemoryStore`, **xuyên hiệp / xuyên vòng**, có version + migration.
- Suy giảm: mỗi hiệp nhân `ModelDecayPerHiep` (mặc định gợi ý `0.97`); trần mẫu hiệu dụng `MaxEffectiveSamples` (mặc định gợi ý `60`) để mô hình luôn thích nghi được.
- **Hook thay đổi luật:** `OpponentModelStore.OnRuleChange(float confidenceDecay)` — giảm độ tin của mọi ước lượng khi luật thay đổi (Phần 4 sẽ gọi hook này khi đổi mùa). Phần 3 chỉ cần cung cấp hook và test nó.
- Khi một nhận định đạt ngưỡng cực mạnh (`confidence ≥ 0.85` và `mean` rất lệch), có thể đề cử thành **Ký ức Cốt lõi** theo luật 12 slot sẵn có (tối đa 1 nhận định cho mỗi đối thủ).

## 3.9. Hiển thị

- **Hồ sơ AI / Bảng Soi AI:** thêm mục **"Nhận định về đối thủ"**: mỗi đối thủ tối đa 3 dòng sinh từ template (ví dụ "hay đánh người yếu máu", kèm thanh độ tin và số mẫu) + dòng "Độ chính xác dự đoán". Dùng thanh cuộn hiện có, vừa preset 640×640.
- **Tab Nội tâm:** khi một nhận định vừa vượt ngưỡng hoặc đảo chiều mạnh, in một dòng template ngắn (có cooldown để không spam). Đây là cách người xem *thấy* AI đang học.
- Ghi sự kiện "nhận định mới / đảo chiều" vào `Chronicle`.

## 3.10. Kiểm thử Phần 3

Tạo trong test assembly các **bot chính sách cố định** (ép hành vi qua cơ chế override quyết định, chỉ dùng trong test): `LowestHpHunter` (luôn đánh người yếu máu nhất), `LeaderBasher` (luôn đánh kẻ dẫn đầu), `Grudger` (luôn trả đũa), `Backstabber` (luôn phản bội khi còn 3 người), `Liar` (luôn lừa trong trade).

1. **Hội tụ:** quan sát từng bot trong `N` hiệp → ước lượng đặc trưng tương ứng vượt ngưỡng; `confidence` tăng đơn điệu theo số mẫu.
2. **Không rò rỉ:** thay đổi nội dung Nội tâm / `bluff` / đồ giấu của đối thủ **không làm đổi** mô hình của quan sát viên cho đến khi thông tin đó được công khai.
3. **Suy giảm:** mô hình giảm độ tin theo `ModelDecayPerHiep`; `OnRuleChange` giảm đúng hệ số; trần mẫu hoạt động.
4. **Tự hiệu chuẩn:** đối thủ hành xử ngẫu nhiên → `ModelTrust` về gần 0, ảnh hưởng lên Utility gần như bằng 0; bot cố định → `ModelTrust` cao.
5. **Giới hạn ảnh hưởng:** bias từ mô hình **không vượt** `MaxModelInfluence`; hành động bất hợp lệ không bao giờ được chọn.
6. **Phản ứng đúng chiều:** khi mình là mục tiêu dự đoán → tăng bias phòng thủ; khi `pBetray` của đối tác cao → `AcceptScore` giảm; khi `pDeceive` cao → điểm chấp nhận trade giảm.
7. **Xác định:** cùng seed → cùng chuỗi dự đoán và quyết định.
8. **Lưu / khôi phục:** thoát giữa trận rồi vào lại, mô hình còn nguyên; nạp save cũ (không có mô hình) không lỗi.
9. **Mô phỏng "AI thông minh hơn":** bàn có 1 AI bật mô hình + 3 bot chính sách cố định, 200 hiệp: tỉ lệ thắng của AI bật mô hình **cao hơn rõ rệt** so với cùng AI đó tắt mô hình (đặt ngưỡng ban đầu `+6` điểm phần trăm, chỉnh theo thực tế và báo cáo con số); tỉ lệ thắng theo thứ tự hiệp **tăng dần** (đường cong học).
10. **Không phá cân bằng:** cả 4 AI bật mô hình, tỉ lệ thắng 4 hệ tướng vẫn trong dải hiện tại; không xuất hiện vòng lặp phản ứng bất ổn (không hiệp nào vượt giới hạn lượt).
11. **Hiệu năng:** cập nhật / dự đoán không cấp phát, không tăng thời gian quyết định đáng kể (Profiler).

## 3.11. Tiêu chí hoàn thành Phần 3

- [ ] Toàn bộ test cũ + mới PASS; 0 lỗi / 0 cảnh báo Console.
- [ ] Offline: AI nhận ra thói quen đối thủ và đổi hành vi tương ứng, quan sát được qua Hồ sơ AI + Nội tâm.
- [ ] LLM: khối `[NHẬN ĐỊNH]` có trong prompt, không phát sinh thêm lượt gọi LLM.
- [ ] Mô phỏng 3.10 mục 9 và 10 đạt, kèm bảng số liệu.
- [ ] Có công tắc tắt toàn bộ; `OnRuleChange` hoạt động (để Phần 4 dùng).

---

# PHẦN 5 — Highlight, Bình luận viên & Số đo "độ chán"

> Làm **sau Phần 3, trước Phần 4**. Phần này **không thay đổi luật chơi / cân bằng**, chỉ quan sát, hiển thị và đo.

## 5.1. Vấn đề

Phản bội, truy nã, trả thù đã có, nhưng với người xem chúng chỉ là vài dòng lướt qua trong chat. Đồng thời chưa có con số nào trả lời câu hỏi "hiệp này có chán không?" — thứ mà Phần 4 và 6 cần.

## 5.2. Bốn thành phần

1. `HighlightDetector` — phát hiện và chấm điểm các khoảnh khắc.
2. `CommentaryService` — bình luận viên (template Offline, tùy chọn LLM).
3. UI — ticker, tab "Bình luận", màn "Khoảnh khắc đáng nhớ", Mối thù.
4. `DramaMetrics` — số đo độ kịch tính, dùng chung cho Phần 4 và 6.

## 5.3. Các loại khoảnh khắc (`HighlightType`)

Điểm cơ bản `0–100` (config), cộng điều chỉnh theo bối cảnh. Danh sách bắt đầu:

| Loại | Điều kiện phát hiện | Điểm gợi ý |
|---|---|---|
| `Betrayal` | sự kiện Phản bội (Phần 2) | 85 |
| `Comeback` | thắng hiệp sau khi từng `≤ 15%` HP (hoặc từng xếp cuối về HP) | 80 |
| `Revenge` | hạ gục AI đã phản bội / hạ mình ở hiệp hoặc vòng trước (đối chiếu `TrustMatrix` + Chronicle) | 75 |
| `WantedDown` | kẻ đang Truy Nã bị hạ | 70 |
| `AllianceEndsInBlood` | liên minh kết thúc bằng việc một bên hạ chính đồng minh | 60 |
| `Upset` | người thắng hiệp có xác suất thắng ước tính **thấp nhất** trước hiệp | 55 |
| `ScamRevealed` | vụ lừa trong trade bị lộ | 50 |
| `FinalDuel` | còn 2 người, cả hai `≤ 40%` HP | 50 |
| `KillSteal` | đòn kết liễu vào mục tiêu đang bị người khác đánh còn `≤ 10%` HP | 45 |
| `ClutchDefense` | khiên / hồi chặn hoặc bù `≥ 40%` HP tối đa trong một lượt | 40 |
| `Streak` | thắng 3 hiệp liên tiếp | 40 |
| `BigHit` | một đòn `≥ 35%` HP tối đa mục tiêu (kể cả chí mạng / phản ứng nguyên tố lớn) | 35 |
| `LegendaryDrop` | rơi vật phẩm Legendary | 30 |
| `FirstBlood` | đòn gây sát thương đầu tiên của hiệp | 15 |

- **Chống nhàm:** `điểm × noveltyFactor`, giảm nếu cùng loại đã xảy ra `≥ 2` lần trong `5` hiệp gần nhất (`NoveltyWindow`, `NoveltyPenalty` trong config).
- `Upset` cần một **bộ ước lượng sức mạnh** trước hiệp: nếu `AIAgent` / Utility đã có hàm đánh giá mối đe dọa thì **tái dùng**; nếu chưa, viết `StrengthEstimator` đơn giản (HP, ATK/DEF, vũ khí, thế khắc hệ).
- `HighlightEvent`: loại, vòng / hiệp / lượt, các bên liên quan, điểm, mã template, payload số liệu. Mỗi hiệp giữ **top `3`**; lịch sử lưu **top `50`** (xuyên phiên).

## 5.4. Bình luận viên (`CommentaryService`)

- `CommentatorProfile` (ScriptableObject): tên hiển thị (mặc định "Bình Luận Viên"), phong cách. Cấu hình được.
- **Offline = template:** mỗi `HighlightType` có `≥ 4` template với placeholder `{actor} {target} {class} {hp} {n}` (n = số lần lặp, ví dụ "lần thứ ba"). Có bộ nhớ chống lặp (không dùng lại một template trong `K` lần gần nhất).
- **Hàng đợi ưu tiên + giãn cách:** tối đa 1 câu live mỗi `CommentaryMinGap` giây, trừ khoảnh khắc điểm `≥ 80` được chen ngang.
- **Chỉ dùng thông tin công khai:** bình luận viên **không** được dùng nội dung Nội tâm, `bluff`, hay thông tin giấu.
- **LLM (tùy chọn, Local/API):** chỉ để **viết lại** câu bình luận cho top-3 khoảnh khắc cuối hiệp, trong **một lượt gọi gộp**. Có timeout, rate limit, fallback về template. Validator: `≤ 110` ký tự, chỉ nhắc tên AI có thật, không nội dung bị cấm, bỏ phần `"thought": true`. Không có LLM → vẫn đầy đủ tính năng.

## 5.5. Rivalry (Mối thù) — chỉ hiển thị

`RivalryTracker` đếm theo cặp AI: số lần hạ nhau, số lần phản bội, số lần trả thù, thắng đối đầu. Quy ra **cấp Mối thù 0–3** (ngưỡng trong config).
- Hiển thị trong Hồ sơ AI ("Tử thù: Cọc — 3 lần phản bội").
- Bình luận viên được dẫn chiếu ("lần thứ ba Cọc hạ Bíp!").
- **Không** tạo hiệu ứng gameplay mới (Trust / Truy Nã đã lo phần đó).

## 5.6. UI

- **Ticker một dòng** trên hoặc dưới đấu trường (chọn vị trí sao cho không đè HUD, `CornerHUDView` hay thẻ chân tướng), hiện câu bình luận ~3–4 giây rồi mờ; màu / viền theo mức điểm.
- **Tab chat "Bình luận":** nhật ký bình luận; dùng nút `< >` và `RectMask2D` đã có.
- **Màn "Khoảnh khắc đáng nhớ"** ở GĐ4 (tổng kết): top 3 khoảnh khắc của hiệp, mỗi dòng gồm icon loại + mô tả ngắn + mức sao `1–5`. Vừa 640×640.
- **Stinger:** hiệu ứng nổi (FloatingText pooling) + SFX nếu dự án có `AudioManager`, cho khoảnh khắc điểm `≥ 70`.
- **Cấm** chỉnh `Time.timeScale` hoặc làm lệch bất kỳ bộ đếm gameplay nào. Nếu muốn "khựng hình", chỉ làm ở lớp hình ảnh thuần túy (tùy chọn, mặc định tắt).
- Icon loại khoảnh khắc là **sprite**, không dùng emoji / ký tự ngoài font atlas.

## 5.7. `DramaMetrics` (dùng chung cho Phần 4 và 6)

Tính cho **mỗi hiệp**, thuần dữ liệu, **không phụ thuộc UI** (chạy được trong mô phỏng headless):

| Số đo | Ý nghĩa |
|---|---|
| `HighlightCount`, `MaxHighlightScore`, `SumTop3Score` | lượng và chất của khoảnh khắc |
| `LeadChanges` | số lần "người dẫn đầu tổng HP%" đổi chủ |
| `TimeToFirstBlood` | số lượt đến khi có sát thương đầu tiên |
| `ComebackFlag` | có người lật kèo không |
| `BetrayalCount`, `AllianceCount`, `ProposalCount` | độ sôi nổi của ngoại giao |
| `StallTurns` | số lượt không ai mất HP |
| `DominanceIndex` | tỉ lệ thời gian người thắng giữ top HP `> 80%` (cao = hiệp nhàm) |

- `DramaScore` `0–100` = tổng có trọng số (trọng số trong config) của các số đo đã chuẩn hóa.
- `BoringHiepRate` = tỉ lệ hiệp có `DramaScore < BoringThreshold` (config). **Đây là số đo tiêu đề cho cả dự án.**
- Ghi `DramaScore` mỗi hiệp vào `Chronicle`; cung cấp `DramaStats` tổng hợp (trung bình, p10, `BoringHiepRate`) theo hiệp / vòng / mùa / lần chạy mô phỏng.

## 5.8. Kiểm thử Phần 5

1. Mỗi loại khoảnh khắc được phát hiện đúng từ kịch bản sự kiện dựng sẵn, và **không** phát hiện sai ở kịch bản đối chứng.
2. `noveltyFactor` giảm điểm khi lặp; top-3 / top-50 chọn đúng thứ tự.
3. Bình luận: template đủ placeholder, chống lặp, giãn cách, ưu tiên điểm cao chen ngang.
4. **Không rò rỉ:** `CommentaryService` không nhận / không dùng dữ liệu Nội tâm, `bluff`, đồ giấu (kiểm tra bằng test có dữ liệu "bẫy").
5. LLM bình luận: JSON/chuỗi hỏng, tên lạ, quá dài, timeout → fallback template, không ném exception.
6. `RivalryTracker` đếm đúng; cấp Mối thù đúng ngưỡng; lưu / khôi phục đúng.
7. `DramaMetrics`: các số đo tính đúng trên kịch bản dựng sẵn (hiệp một chiều → `DominanceIndex` cao, `DramaScore` thấp; hiệp lật kèo + phản bội → `DramaScore` cao); thuần dữ liệu, chạy headless.
8. Mô phỏng 200 hiệp: báo cáo `BoringHiepRate`, phân bố `DramaScore`, số khoảnh khắc trung bình mỗi hiệp (kỳ vọng ban đầu `1–4`). Đây là **số liệu nền (baseline)** cho Phần 4 và 6, lưu vào file báo cáo.
9. **Không đổi gameplay:** kết quả mô phỏng với Phần 5 bật / tắt **giống hệt** nhau (cùng seed → cùng kết quả trận).
10. UI: không lỗi / cảnh báo; đo kiểm Play Mode ở 640×640 và 1280×1280.

## 5.9. Tiêu chí hoàn thành Phần 5

- [ ] Test cũ + mới PASS; 0 lỗi / 0 cảnh báo Console.
- [ ] Người xem thấy ticker, tab Bình luận, màn Khoảnh khắc đáng nhớ, Mối thù trong Hồ sơ AI.
- [ ] Offline đầy đủ; LLM chỉ là lớp viết lại, rơi về template khi lỗi.
- [ ] `DramaMetrics` + `BoringHiepRate` chạy được headless, đã có báo cáo baseline.
- [ ] Bật / tắt Phần 5 không làm thay đổi kết quả trận (kiểm chứng bằng test).

---

# PHẦN 4 — Xoay luật theo mùa (Seasons & Rule Modifiers)

> Chỉ bắt đầu khi Phần 3 và 5 đã xong và test xanh.

## 4.1. Vấn đề

Khi luật cố định, AI học xong sẽ hội tụ về một lối chơi "tối ưu" và game lại nhàm. Cần luật thay đổi theo chu kỳ để kiến thức đã học trở nên lỗi thời và AI phải thích nghi lại, đồng thời tạo vòng lặp dài hạn (mùa, nhà vô địch) cho game idle.

## 4.2. Khái niệm

- **Mùa (Season):** gồm `RoundsPerSeason` Vòng (mặc định gợi ý `10`; test dùng giá trị nhỏ). Mỗi mùa có `1–2` **Luật mùa** (modifier).
- **Sự kiện Vòng (Round Event):** mỗi Vòng có xác suất `RoundEventChance` (mặc định gợi ý `0.35`) kích hoạt **một** modifier nhỏ chỉ kéo dài trong Vòng đó. Không kích hoạt khi luật mùa đang gắn cờ `blocksEvents`.
- **Giải mùa:** điểm mùa = số Vòng thắng (đồng điểm so số hiệp thắng). Hết mùa → **Nhà Vô Địch Mùa** + các danh hiệu phụ.

## 4.3. Hệ modifier dựa trên dữ liệu

Không viết `if (mùa == X)` rải rác. Mọi luật là **ScriptableObject** `RuleModifierSO`:

| Trường | Ý nghĩa |
|---|---|
| `id`, `displayName`, `description`, `icon` | định danh + hiển thị |
| `category` | `Combat` / `Economy` / `Diplomacy` / `Class` |
| `tags` | ví dụ `Drama`, `Defensive`, `Aggressive`, `Diplomacy`, `Economy` (phục vụ chọn mùa) |
| `effects[]` | danh sách hiệu ứng có kiểu (bảng dưới) |
| `classPowerDelta[4]` | ước lượng tác động lên 4 hệ tướng (`-1..1`, do người thiết kế khai báo; được kiểm chứng bằng mô phỏng) |
| `exclusiveWith[]` | modifier không được đi cùng |
| `blocksEvents` | có chặn Sự kiện Vòng không |

**Các kiểu hiệu ứng (`RuleEffect`):**

| Kiểu | Tham số |
|---|---|
| `DamageDealtMult` / `DamageTakenMult` | bộ lọc: hệ tướng, nguồn (cận chiến / tầm xa / phản ứng nguyên tố / `skillId`), hệ nguyên tố |
| `HealingMult`, `ShieldGainMult`, `LifestealMult` | hệ số |
| `StatMult` | hệ tướng, chỉ số (HP / ATK / DEF / tỉ lệ chí mạng / sát thương chí mạng) |
| `CooldownDelta` | `skillId` hoặc tất cả, số lượt |
| `SkillDisabled` / `SkillRandomDisabled` | `skillId` hoặc "chọn ngẫu nhiên từ danh sách bằng RNG seed lúc khai mùa, ghi lại và hiển thị" |
| `CoinGainMult`, `ShopPriceMult`, `SellValueMult` | hệ số |
| `RarityWeightShift`, `TradeRarityFloorDelta` | bậc hiếm, độ lệch |
| `DiplomacyParam` | tham số của Phần 2 (`BackstabBonus`, `FocusFireBonus`, `CeasefireTurns`, `WantedKillReward`, `AllianceEnabled`...), phép `Mult` / `Add` |

**`RuleModifierService`** là điểm duy nhất truy vấn:
- `Get(key, filter)` trả về giá trị đã gộp (tích các hệ số, tổng các độ lệch).
- Có **trần an toàn** (ví dụ hệ số gộp nằm trong `[MultCapMin, MultCapMax]`, mặc định `[0.5, 2.0]`).
- Dựng bảng tra cứu **một lần khi luật đổi**, truy vấn `O(1)`, không cấp phát.
- Hệ thống hiện có (`CombatResolver`, hồi máu / khiên, hồi chiêu, kinh tế, Trade, đọc `DiplomacyConfigSO`) **đọc qua service này**, không đọc thẳng hằng số khi có thể bị modifier ảnh hưởng. Lưu ý đọc `DiplomacyConfigSO` phải đi qua service để Phần 2 tự nhận modifier.

## 4.4. AI phải "biết" luật mùa

- **Utility** phải thấy modifier: nếu Utility đang dùng công thức sát thương rút gọn riêng thì phải chuyển sang dùng chung hàm ước lượng của `CombatResolver` hoặc đọc qua `RuleModifierService`, tránh trường hợp luật đổi nhưng AI vẫn tính theo luật cũ. Kỹ năng bị cấm không bao giờ được chọn.
- **Intent / LLM:** thêm khối `[LUẬT MÙA]` `≤ ~100` token vào `IntentPromptBuilder`; `RuleBasedIntentProvider` dùng luật mùa (ví dụ "Mùa Phản Trắc" → thiên về `betray_plan: opportunistic`).
- **Khi đổi mùa:**
  - Gọi `OpponentModelStore.OnRuleChange(SeasonChangeConfidenceDecay)` (mặc định gợi ý `0.5`).
  - `ClassExperience` kéo một phần về trung tính (`SeasonChangeExperienceReset`, mặc định gợi ý `0.3`), **chỉ với hệ tướng bị modifier tác động** (`|classPowerDelta| > 0`).
  - `TrustMatrix` hồi quy nhẹ về `0` (`SeasonTrustRegression`, mặc định gợi ý `0.25`) — "người ta quên dần".
  - **Giữ nguyên** Ký ức Cốt lõi.

## 4.5. Chọn luật cho mùa tiếp theo (`SeasonDirector`)

`PlanNextSeason(history, stats, rng)`:

1. Tập ứng viên = modifier đang bật, **không** nằm trong `NoRepeatSeasons` mùa gần nhất (mặc định `2`), không xung đột `exclusiveWith`.
2. Số luật mỗi mùa: `ModifiersPerSeason` (mặc định: `1` cho mùa 1–3, `2` từ mùa 4).
3. **Ràng buộc cân bằng:** tổng `classPowerDelta` của các luật được chọn, theo từng hệ tướng, nằm trong `[-NetPowerCap, +NetPowerCap]` (mặc định `0.15`); luôn có ít nhất một luật khác `category` so với mùa trước.
4. **Chọn có định hướng (counter-meta)**, dùng thống kê mùa vừa rồi (gồm `DramaStats` từ Phần 5):
   - Hệ tướng thắng `> DominantClassThreshold` (mặc định `30%`) → tăng trọng số các luật làm yếu nó; hệ `< 18%` → tăng trọng số luật làm mạnh nó.
   - `BoringHiepRate` cao hơn ngưỡng → tăng trọng số luật có tag `Drama`.
   - Tỉ lệ liên minh / phản bội ngoài dải kỳ vọng → tăng trọng số luật tag `Diplomacy`.
5. Chọn ngẫu nhiên có trọng số bằng RNG có seed (xác định).
6. Ghi `SeasonPlan` + **lý do** vào Chronicle và hiển thị ngắn gọn trên banner khai mùa (ví dụ "Lý do: Xạ Thủ thắng 33% mùa trước").

## 4.6. Thư viện luật khởi đầu (giá trị là *điểm xuất phát*, chỉnh bằng mô phỏng)

| Luật | Ý tưởng hiệu ứng |
|---|---|
| Mùa Máu Loãng | Hồi máu `×0.5`, hút máu tắt |
| Mùa Bão Nguyên Tố | Sát thương phản ứng nguyên tố `×1.4` |
| Mùa Tầm Xa | Sát thương tầm xa `×1.10`, cận chiến `×0.90` |
| Mùa Giáp Sắt | Hiệu quả DEF `×1.2`, sát thương chí mạng `×0.85` |
| Mùa Cực Đoan | Tỉ lệ chí mạng `+10%`, sát thương chí mạng `×1.25`, HP `×0.9` |
| Mùa Chớp Nhoáng | Hồi chiêu `−1` lượt |
| Mùa Cấm Thuật | Một kỹ năng ngẫu nhiên bị cấm cả mùa (hiển thị rõ) |
| Mùa Vàng Ròng | Thu Coin `×1.4`, giá Shop `×1.25` |
| Mùa Khan Hiếm | Dịch trọng số độ hiếm xuống, sàn độ hiếm Trade nâng lên |
| Mùa Phản Trắc | `BackstabBonus ×1.5`, `WantedKillReward ×1.5` (tag `Drama`, `Diplomacy`) |
| Mùa Liên Thủ | `FocusFireBonus ×2`, `BackstabBonus ×0.5` (tag `Diplomacy`) |
| Mùa Hòa Bình Giả | `CeasefireTurns ×2`, không cho lập hiệp ước ở lượt đầu |

Sự kiện Vòng (nhỏ, một Vòng): *Giờ Vàng* (Coin `×1.5`), *Nguyệt Thực* (mọi sát thương `×1.15`), *Sương Mù* (tỉ lệ chí mạng `+8%`), *Thiết Quân Luật* (không hồi máu ở lượt đầu), v.v.

## 4.7. Vòng đời mùa, danh hiệu & lưu trữ

- `SeasonState`: chỉ số mùa, Vòng trong mùa, luật đang hiệu lực (kèm kết quả `SkillRandomDisabled` đã bốc), điểm mùa, trạng thái RNG. Có serialize.
- `SeasonHistoryStore`: mỗi mùa lưu luật, bảng điểm, nhà vô địch, `DramaStats`, danh hiệu.
- **Danh hiệu tự động từ Chronicle:** *Nhà Vô Địch Mùa N*, *Kẻ Phản Bội Vĩ Đại* (nhiều phản bội nhất), *Bàn Tay Sắt* (nhiều hạ gục nhất), *Thương Nhân Gian Xảo* (nhiều vụ lừa thành công nhất)... Huy hiệu hiển thị trong Hồ sơ AI.
- **Migration:** save cũ chưa có mùa → bắt đầu "Mùa 1: Khởi Nguyên" (không luật) tại Vòng hiện tại.

## 4.8. UI

- **Banner khai mùa** (đầu mùa, vài giây hoặc bấm tắt): tên mùa, icon + 1 dòng mỗi luật, dòng "Lý do".
- **Chỉ báo "Luật mùa"** nhỏ thường trực ở HUD (không đè thẻ góc), bấm / di chuột xem danh sách; Sự kiện Vòng có chỉ báo riêng + hiệu ứng nổi khi bắt đầu.
- **Đại Sảnh Danh Vọng:** panel cuộn đơn giản liệt kê các mùa đã qua, nhà vô địch, danh hiệu.
- Tất cả vừa 640×640 → 1280×1280.

## 4.9. Kiểm thử Phần 4

1. Modifier áp đúng giá trị, hết hạn đúng thời điểm; Sự kiện Vòng chỉ sống một Vòng; `blocksEvents` hoạt động.
2. `RuleModifierService`: gộp hệ số đúng, trần an toàn, không cấp phát khi truy vấn; hệ thống hiện có đọc qua service (kiểm tra bằng test với modifier giả).
3. Kỹ năng bị cấm không bao giờ được AI chọn; Utility phản ánh đúng modifier (ví dụ Hồi máu `×0.5` → AI bớt ưu tiên hồi).
4. Chọn mùa: không lặp trong `NoRepeatSeasons`; không vi phạm `exclusiveWith`; ràng buộc `NetPowerCap`; xác định theo seed; counter-meta tăng trọng số đúng chiều khi một hệ thống trị / `BoringHiepRate` cao.
5. Đổi mùa: gọi `OnRuleChange`; `ClassExperience` chỉ bị kéo với hệ bị ảnh hưởng; `TrustMatrix` hồi quy; Ký ức Cốt lõi giữ nguyên.
6. Lưu / khôi phục giữa mùa (kể cả `SkillRandomDisabled` đã bốc, trạng thái RNG); nạp save cũ → "Mùa 1: Khởi Nguyên".
7. **Mô phỏng từng luật riêng lẻ** (mỗi luật `100` hiệp): không hệ tướng nào `< 12%` hoặc `> 40%` tỉ lệ thắng; không hiệp nào vượt giới hạn lượt; dấu của tác động đo được khớp dấu `classPowerDelta` (với `|delta| ≥ 0.05`).
8. **Mô phỏng xoay vòng 6 mùa** (seed cố định): tỉ lệ thắng trung bình từng hệ tướng trong `[20%, 30%]`; báo cáo `DramaScore` và `BoringHiepRate` so với baseline Phần 5 (assert nhẹ: `BoringHiepRate` không tệ hơn baseline quá `5` điểm phần trăm; mục tiêu là cải thiện, hãy báo cáo con số).
9. **Tính "lỗi thời" của kiến thức:** sau khi đổi mùa, `PredictionAccuracy` của mô hình đối thủ giảm rồi hồi phục (chứng minh AI phải học lại).

## 4.10. Tiêu chí hoàn thành Phần 4

- [ ] Test cũ + Phần 3, 5 + Phần 4 đều PASS; 0 lỗi / 0 cảnh báo Console.
- [ ] Có ít nhất 12 luật mùa + 4 Sự kiện Vòng chạy được, mô phỏng theo 4.9 đạt.
- [ ] Người xem thấy banner, chỉ báo luật, Đại Sảnh Danh Vọng; AI hành xử khác rõ rệt giữa các mùa.
- [ ] Hệ thống cũ đọc luật qua `RuleModifierService`; công tắc tắt = game như trước (không modifier, không mùa).
- [ ] Lưu / khôi phục + migration save cũ hoạt động.

---

# PHẦN 6 — Tinh chỉnh bằng Self-play (công cụ Editor / batchmode)

> **Chỉ bắt đầu khi Phần 3, 4, 5 đã xong và ổn định.** Đây là *công cụ thiết kế game* chạy ngoài runtime, **không** nằm trong bản build người chơi.

## 6.1. Mục tiêu & phạm vi

Dùng hàng nghìn trận mô phỏng headless để **tìm bộ tham số tốt hơn** cho hành vi AI, ngoại giao, mô hình đối thủ và độ lớn của luật mùa, với mục tiêu: game **kịch tính hơn** mà vẫn **cân bằng** và các AI vẫn **khác nhau**.

Lưu ý thiết kế: đây là **tinh chỉnh thiết kế tập trung** (một bộ tham số cho cả bàn, đánh giá bằng chỉ số của cả hệ thống), **không** phải đồng tiến hóa để tạo AI mạnh nhất. Mục tiêu không phải "AI thắng nhiều nhất" mà là "game hay nhất".

## 6.2. Không gian tham số (`TuningSpaceSO`)

Liệt kê **tường minh** (không dùng reflection tự động) các tham số được phép chỉnh: đường dẫn field trong ScriptableObject, `min`, `max`, mặc định, nhóm. Bản đầu **tối đa ~40 tham số**:

| Nhóm | Ví dụ |
|---|---|
| Intent | `TargetBiasScale`, `MaxIntentInfluence`, `IntentDecayPerTurn` |
| Ngoại giao | trọng số `AcceptScore`, `BackstabBonus`, `FocusFireBonus`, `PactTargetPenalty`, các `TrustDelta`, `WantedKillReward` |
| Học đối thủ | `MaxModelInfluence`, `ModelDecayPerHiep`, `k` (độ tin), `MinConfidenceToAct` |
| Tính cách (từng AI) | trọng số Utility: hung hăng, tham lam, thận trọng, thù dai, hòa đồng... |
| Luật mùa | độ lớn hiệu ứng của một số modifier (trong biên an toàn) |

**Danh sách đóng băng (TUYỆT ĐỐI KHÔNG chỉnh):** chỉ số nền 4 hệ tướng, số liệu kỹ năng, vũ khí, tỉ lệ rơi, giá cơ bản, ngưỡng của các test hiện có.

## 6.3. Hàm mục tiêu (fitness)

Đánh giá một bộ tham số = chạy `E` hiệp × `S` seed (config; mặc định gợi ý `200 × 6`) trên các **kịch bản** cố định: `{không luật, 2 luật mùa ngẫu nhiên cố định}` (cùng kịch bản cho mọi ứng viên để so sánh công bằng).

```
Fitness =  w_drama   · mean(DramaScore)/100
         − w_bore    · BoringHiepRate
         − w_bal     · PenaltyBalance        // tỉ lệ thắng 4 hệ lệch khỏi 25% quá ±3 điểm
         − w_ai      · PenaltyAIParity       // tỉ lệ thắng 4 AI (Bíp/Cọc/Mưu/Keo) lệch quá dải
         − w_ident   · PenaltyHomogeneity    // 4 AI quá giống nhau về hành vi
         − w_diplo   · PenaltyDiplomacyBand  // tỉ lệ liên minh / phản bội ngoài dải kỳ vọng
```

- **Chữ ký hành vi** mỗi AI: vector `[tỉ lệ tấn công, phòng thủ, đề nghị trade, chấp nhận trade, lừa, đề nghị hiệp ước, phản bội, HP trung bình khi hạ gục, ...]`. `PenaltyHomogeneity` phạt khi khoảng cách chuẩn hóa giữa hai AI bất kỳ nhỏ hơn ngưỡng — để việc tối ưu **không biến cả bốn AI thành một**.
- **Dải kỳ vọng ngoại giao** (config, điểm xuất phát): tỉ lệ hiệp có liên minh `30–80%`, tỉ lệ liên minh bị phản bội `15–50%`.
- **Ràng buộc cứng (loại ứng viên ngay):** có hiệp vượt `1.5 × MaxTurns`, tham số `NaN` / ngoài biên, ngoại lệ trong mô phỏng, hoặc hệ tướng nào `< 12%` / `> 40%`.
- Mọi trọng số `w_*` trong `TuningObjectiveSO`, mặc định ưu tiên: không vi phạm cân bằng > kịch tính > phần còn lại.

## 6.4. Thuật toán

- Dùng **Cross-Entropy Method (CEM)** trên không gian đã chuẩn hóa `[0,1]^d`: lấy `λ` mẫu từ Gaussian đường chéo → giữ tỉ lệ ưu tú (`25%`) → cập nhật trung bình / độ lệch có làm mượt, có sàn `σ_min` và khởi động lại khi kẹt. (Có thể thay bằng ES `(μ/μ, λ)` nếu AI lập trình thấy thuận tiện hơn; miễn là xác định theo seed và có checkpoint.)
- **Mặc định:** `λ = 24`, `30` thế hệ; cấu hình được. Tool **in ước lượng thời gian** từ thông lượng đo được (hiệp / giây) trước khi chạy.
- **Common random numbers:** mọi ứng viên trong cùng một thế hệ dùng **cùng tập seed** để giảm nhiễu so sánh.
- **Checkpoint** mỗi thế hệ (JSON); chạy lại từ checkpoint phải cho **đúng cùng kết quả** như chạy liền.
- Chạy được bằng **batchmode** để chạy qua đêm, ví dụ:
  `Unity.exe -batchmode -nographics -projectPath <path> -executeMethod AIArena.Tuning.TuningRunner.Run -tuningConfig <path> -logFile <path>`
- Phiên bản đầu chạy tuần tự. *(Mở rộng tùy chọn: chia ứng viên cho nhiều tiến trình `-shard i/N`, mỗi tiến trình ghi JSON kết quả rồi gộp.)*

## 6.5. Chống quá khớp (overfitting)

- Hai tập seed tách biệt: **huấn luyện** `S_train` và **kiểm định** `S_val` (khác hẳn nhau).
- Sau khi chạy, lấy top `3` ứng viên đánh giá lại trên `S_val` (kèm khoảng tin cậy). Chỉ chấp nhận nếu fitness kiểm định **vượt baseline** (bộ tham số hiện tại) với một biên `AcceptMargin` **và** thỏa mọi ràng buộc cứng.
- Nếu không cải thiện đáng kể → báo "không có cải thiện đáng tin cậy". Đó là **kết quả hợp lệ**, không ép áp dụng.

## 6.6. Áp dụng kết quả (không bao giờ tự động)

- Menu Editor: `Tools/AI Arena/Tuning/Apply Best…` hiện **bảng khác biệt** (tham số, giá trị cũ → mới) và yêu cầu xác nhận.
- Trước khi ghi: **sao lưu** các asset sắp đổi vào `…/Config/Backups/yyyyMMdd_HHmm/`.
- Sau khi áp dụng: nhắc chạy toàn bộ test (hoặc chạy giúp nếu API cho phép).
- Menu `Revert Last Apply` khôi phục từ bản sao lưu.
- **Không bao giờ** đổi tham số trong danh sách đóng băng, kể cả khi người dùng nhập tay đường dẫn (validator chặn).

## 6.7. Đầu ra

- `TuningResult.json`: bộ tham số tốt nhất, metric, lịch sử các thế hệ.
- `tuning_report.md` (đọc được bằng mắt): bảng baseline vs. tối ưu trên `S_val` (tỉ lệ thắng 4 hệ, 4 AI, `DramaScore`, `BoringHiepRate`, tỉ lệ liên minh / phản bội, chữ ký hành vi), khác biệt tham số, đường cong học, cảnh báo.
- **Người dùng đọc báo cáo trước khi áp dụng.**

## 6.8. Kiểm thử Phần 6

1. **Bộ tối ưu hóa:** trên hàm tổng hợp (ví dụ hình cầu 8 chiều) hội tụ trong số thế hệ quy định với seed cố định.
2. **Xác định & checkpoint:** cùng cấu hình + seed → cùng kết quả; dừng giữa chừng rồi chạy tiếp → giống hệt chạy liền.
3. **Biên & đóng băng:** tham số luôn trong `[min, max]`; tham số đóng băng không bao giờ bị đổi.
4. **Cách ly mô phỏng:** hai lần chạy liên tiếp cùng genome + cùng seed cho metric **giống hệt** (không rò rỉ trạng thái `static`).
5. **Từng thành phần fitness:** đưa số liệu tổng hợp vào → mỗi penalty cho kết quả đúng (kể cả ràng buộc cứng loại ứng viên).
6. **Áp dụng / hoàn tác:** apply rồi revert → asset trở về đúng như ban đầu (so sánh từng field); sao lưu được tạo.
7. **Smoke test batchmode:** 1 thế hệ, quần thể nhỏ, vài hiệp, chạy xong không lỗi và sinh đủ file đầu ra.
8. **Kiểm định:** ứng viên tốt trên `S_train` nhưng kém trên `S_val` bị loại.

## 6.9. Tiêu chí hoàn thành Phần 6

- [ ] Một lần chạy đầy đủ cho ra `tuning_report.md`, so baseline với bộ tối ưu trên tập kiểm định.
- [ ] Hoặc có cải thiện `DramaScore` / `BoringHiepRate` mà **không vi phạm** ràng buộc cân bằng và độ khác biệt giữa 4 AI, hoặc báo cáo rõ "không có cải thiện đáng tin cậy".
- [ ] Sau khi áp dụng bộ tham số: toàn bộ test PASS, 0 lỗi / 0 cảnh báo Console.
- [ ] Công cụ không có trong bản build người chơi (chỉ Editor / assembly Editor).
- [ ] Apply / Revert hoạt động, có sao lưu.

---

## Thứ tự công việc đề xuất

1. Đọc code (mục 0), báo cáo ngắn những điểm khác với spec.
2. **Phần 3:** cấu trúc `OpponentModel` + `ObservationRecorder` + test hội tụ / không rò rỉ → `Predictor` + tự hiệu chuẩn → tích hợp Utility / Trade / Ngoại giao / Intent → UI Hồ sơ AI + Nội tâm → bot chính sách cố định + mô phỏng "AI thông minh hơn".
3. **Phần 5:** `HighlightDetector` + test → `DramaMetrics` (headless) + báo cáo baseline → `CommentaryService` + template → `RivalryTracker` → UI (ticker, tab, màn Khoảnh khắc đáng nhớ) → kiểm chứng "bật / tắt không đổi kết quả trận".
4. **Phần 4:** `RuleModifierSO` + `RuleModifierService` + chuyển hệ thống cũ đọc qua service → thư viện luật + Sự kiện Vòng → `SeasonState` / `SeasonDirector` / hook đổi mùa → UI → mô phỏng từng luật + xoay 6 mùa.
5. **Phần 6:** `TuningSpaceSO` + `TuningObjectiveSO` → bộ tối ưu + test tổng hợp → vòng đánh giá headless + cách ly trạng thái → checkpoint + batchmode → kiểm định + báo cáo → Apply / Revert.
6. Cuối mỗi phần: chạy toàn bộ test, chạy Play Mode kiểm tra Console, tóm tắt (file mới, file sửa, config mới, số liệu mô phỏng).

## Ngoài phạm vi (KHÔNG làm trong spec này)

- Cược VCoin và thì thầm / can thiệp của người xem (đã loại).
- Thay đổi chỉ số nền 4 hệ tướng, kỹ năng, vũ khí, kinh tế nền.
- Thêm art / animation mới (trừ icon sprite tối thiểu cho khoảnh khắc, luật mùa, huy hiệu).
- Đồng tiến hóa để tạo "AI mạnh nhất" (Phần 6 là tinh chỉnh thiết kế, không phải thi đấu AI).
