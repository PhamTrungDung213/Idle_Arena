# SPEC 01 + 02 — AI Arena Idle: "Chiến lược gia LLM" & "Ngoại giao có hậu quả"

> **Dành cho:** AI lập trình (Claude Code / Antigravity / Cursor...) đang làm việc trong dự án `E:\Unity_Projects\BoringIdea` (Unity `6000.6.10f1`).
> **Mục tiêu chung:** Làm cho 4 AI (`Bíp`, `Cọc`, `Mưu`, `Keo`) *thật sự* có kế hoạch và có quan hệ với nhau, thay vì chỉ chạy bảng điểm Utility rồi nói chuyện cho đẹp.
> **Thứ tự bắt buộc:** Làm **Phần 1** → test xanh → rồi mới làm **Phần 2**. Phần 2 dùng lại dữ liệu và hạ tầng của Phần 1.

---

## 0. Đọc trước khi code (BẮT BUỘC)

Spec này viết dựa trên bản báo cáo tổng kết dự án, **không phải từ việc đọc code**. Tên file, tên class, tên hàm bên dưới là *gợi ý*. Trước khi viết bất cứ thứ gì:

1. Đọc các file sau và ghi chú ngắn (trong phần trả lời, không cần tạo file) cách chúng đang hoạt động:
   - `Scripts/AI/AIAgent.cs` — cách tính Utility, cách chọn mục tiêu / chiêu / mua sắm / trade.
   - `Scripts/AI/AIMemoryStore.cs` — `CivilityMask`, `ClassExperience`, `TradeCautionWeight`, `ShieldRespectWeight`, Ký ức Cốt lõi.
   - `Scripts/AI/LocalMemoryRetriever.cs` — cách dựng ngữ cảnh 4 dòng (~320 token).
   - `Scripts/AI/AIChronicleStore.cs` — cách ghi nhật ký.
   - `Scripts/StateMachine/SectionController.cs` — 4 giai đoạn, thời điểm chuyển giai đoạn.
   - `Scripts/Combat/CombatResolver.cs` và các class behavior.
   - `Scripts/Chat/ChatManager.cs`, `ExternalApiKeyDialogueProvider.cs` và các provider Offline / Local / API — cách gọi LLM, rate limiter, timeout, lọc `"thought": true`.
   - `Scripts/Tests/Editor/AIArenaCoreTests.cs` — phong cách test hiện tại.
2. Nếu thực tế code **mâu thuẫn** với spec này (tên khác, kiến trúc khác, giai đoạn khác...), **ưu tiên code thực tế**, điều chỉnh thiết kế cho khớp và nói rõ bạn đã đổi gì. Nếu mâu thuẫn nghiêm trọng thì dừng lại và hỏi người dùng.

### Ràng buộc chung (áp dụng cho cả hai phần)

- **26/26 EditMode test hiện có phải tiếp tục PASS.** Không được sửa số liệu cân bằng của 4 tướng, vũ khí, kinh tế (HP/ATK/DEF, tỉ lệ rơi, giá shop...) trừ khi spec nói rõ.
- **Không tăng khựng frame.** Mọi cuộc gọi LLM là **bất đồng bộ**, không bao giờ chặn main thread. Quyết định trong trận vẫn chạy `< 1ms` như hiện tại.
- **Chế độ Offline phải chơi được trọn vẹn**, không cần mạng, không cần LLM. LLM chỉ là "nâng cấp", không phải điều kiện.
- **Hot-swap 3 chế độ não AI** (Offline / Local / API) phải tiếp tục hoạt động giữa trận mà không mất dữ liệu.
- Mọi hằng số cân chỉnh đặt trong **ScriptableObject config** (không hard-code trong logic), có giá trị mặc định hợp lý.
- Dùng RNG có seed sẵn của dự án để test xác định (deterministic).
- Không thêm web server / socket mới. Tận dụng provider LLM sẵn có.
- Lưu/khôi phục giữa trận (`ai_arena_progress.json`) phải bao gồm trạng thái mới.
- Không phát sinh cảnh báo Console trong Play Mode. Tuân thủ code style hiện tại. Tránh cấp phát (GC alloc) trong hot path.

---

# PHẦN 1 — LLM làm "Chiến lược gia", Utility làm "Người thực thi"

## 1.1. Vấn đề cần giải quyết

Hiện tại LLM chỉ lo lời nói / nội tâm, còn mọi hành động do Utility AI quyết. Hệ quả: AI nói "tao sẽ trả thù Cọc" nhưng hành động không liên quan gì đến câu đó, nên người xem thấy AI "diễn", không thấy AI "nghĩ".

## 1.2. Ý tưởng

Thêm một tầng **Ý định chiến lược (`StrategicIntent`)** nằm giữa bộ nhớ và Utility:

```
Bộ nhớ + trạng thái trận ──► IIntentProvider ──► StrategicIntent ──► IntentModifiers ──► Utility AI (cộng bias có giới hạn)
                                  ▲                                                          │
                      Offline: RuleBased                                                     ▼
                      Local/API: LLM (fallback RuleBased)                          Hành động thật (đánh, mua, trade...)
```

- LLM (hoặc luật offline) **chỉ đề ra "ý định"** dạng dữ liệu có cấu trúc, gọi **thưa** (vài lần mỗi hiệp).
- Utility AI **vẫn là người ra quyết định cuối cùng**, nhưng điểm số bị "nghiêng" theo ý định. Nhờ vậy lời nói, kế hoạch và hành động liên kết với nhau, mà vẫn nhanh và an toàn.

## 1.3. Cấu trúc dữ liệu `StrategicIntent`

Serialize bằng JSON (dùng thư viện JSON mà dự án đang dùng, ví dụ `JsonUtility` hoặc Newtonsoft nếu đã có; không thêm dependency mới nếu không cần).

```json
{
  "version": 1,
  "targets": [
    { "name": "Cọc", "priority": 0.8 },
    { "name": "Mưu", "priority": -0.4 }
  ],
  "aggression": 0.6,
  "caution": 0.3,
  "greed": 0.4,
  "trust": [ { "name": "Keo", "delta": 0.2 } ],
  "bluff": false,
  "public_line": "Cọc, lần trước ngươi chơi bẩn. Hôm nay ta tính sổ.",
  "inner_thought": "Cọc yếu máu, nhưng Mưu mới là kẻ đáng ngại hơn...",
  "plan_summary": "Dồn Cọc sớm, tránh động vào Mưu."
}
```

| Trường | Miền giá trị | Ý nghĩa |
|---|---|---|
| `targets[].priority` | `[-1, 1]` | `> 0`: muốn tấn công; `< 0`: muốn tránh đánh / bảo vệ. Chỉ cho phép đối thủ còn sống, tối đa 3 phần tử. |
| `aggression` | `[0, 1]` | Ưu tiên chiêu gây sát thương, đánh liều. |
| `caution` | `[0, 1]` | Ưu tiên phòng thủ: khiên, hồi máu, tránh trận chiến. |
| `greed` | `[0, 1]` | Ưu tiên tích Coin / Túi Đầu Tư / bán đồ so với mua đồ chiến đấu. |
| `trust[].delta` | `[-0.5, 0.5]` | Điều chỉnh **tạm thời trong hiệp này** độ tin với một đối thủ (ảnh hưởng quyết định trade). |
| `bluff` | `bool` | `true` = `public_line` được phép nói ngược với ý định thật (AI đang lừa). |
| `public_line` | `≤ 120` ký tự | Câu nói ra kênh chat chung. |
| `inner_thought` | `≤ 160` ký tự | Đẩy vào kênh **Nội tâm**. |
| `plan_summary` | `≤ 80` ký tự | Hiển thị ở Hồ sơ AI + ghi nhật ký. |

> **Khoảng chừa cho Phần 2:** thêm sẵn trường tùy chọn `diplomacy` (object, có thể vắng mặt). Ở Phần 1 trường này được **parse nhưng bỏ qua**. Xem mục 2.4.

## 1.4. Các thành phần cần làm

Đặt trong `Scripts/AI/Intent/` (hoặc thư mục tương đương nếu cấu trúc khác):

| Thành phần | Trách nhiệm |
|---|---|
| `StrategicIntent` | Dữ liệu ở 1.3 + giá trị mặc định "trung tính". |
| `IIntentProvider` | `Task<StrategicIntent> RequestIntentAsync(AIAgent agent, IntentContext ctx, CancellationToken ct)` |
| `RuleBasedIntentProvider` | Sinh intent **xác định, không cần mạng**, từ tính cách + `AIMemoryStore` (xem 1.6). Đây là fallback và chế độ Offline. |
| `LlmIntentProvider` | Dùng provider LLM sẵn có (Local / Gemini / OpenAI / Custom), có timeout, rate limit, fallback. |
| `IntentPromptBuilder` | Dựng prompt gọn (xem 1.7). |
| `IntentValidator` | Parse + làm sạch + kẹp giá trị (xem 1.5). |
| `IntentModifiers` | Struct nhẹ (không cấp phát) chứa các bias đã tính sẵn mà `AIAgent` đọc khi chấm điểm. |
| `IntentScheduler` | Quyết định *khi nào* xin intent (xem 1.8). |
| `IntentConfigSO` | Mọi hằng số: timeout, trần ảnh hưởng, hệ số bias, độ dài chuỗi, bật/tắt tính năng. |

## 1.5. Validate & làm sạch (quan trọng nhất về an toàn)

LLM có thể trả về rác. `IntentValidator` phải:

1. Bóc code fence ` ```json `, lấy object `{...}` đầu tiên; bỏ phần `"thought": true` như provider hiện có đã làm.
2. Parse thất bại → trả `null` để scheduler dùng fallback. **Không bao giờ ném exception ra ngoài.**
3. Kẹp mọi số vào miền cho phép ở bảng 1.3; thay `NaN`/`Infinity` bằng 0.
4. `targets[].name`, `trust[].name`: ánh xạ không phân biệt hoa thường/dấu về đúng AI; **tên lạ, tên chính mình, hoặc AI đã bị loại → bỏ phần tử đó.**
5. Cắt chuỗi theo độ dài tối đa; loại ký tự điều khiển; không để chuỗi rỗng thành câu nói.
6. Bỏ qua mọi trường không biết (không tin dữ liệu lạ).
7. Chuỗi do LLM sinh ra chỉ được **hiển thị**, tuyệt đối không dùng làm lệnh hay đường dẫn.

## 1.6. Intent → Utility (`IntentModifiers`)

Nguyên tắc: **Ý định chỉ làm nghiêng cán cân, không thay thế Utility.**

- Điểm cuối = `điểmUtilityGốc + bias`, trong đó `bias` bị **kẹp** ở `±MaxIntentInfluence` (config, mặc định gợi ý `0.35` so với thang điểm chuẩn hóa của Utility; hãy đọc `AIAgent` để quy đổi đúng thang).
- Ánh xạ gợi ý:
  - Chọn mục tiêu: `bias = targets[x].priority × TargetBiasScale`.
  - Chọn chiêu / hành động: `aggression` cộng cho hành động gây sát thương; `caution` cộng cho Khiên / Hồi Máu / hành động an toàn.
  - Mua sắm & bán đồ GĐ2: `greed` cộng cho Túi Đầu Tư, bán đồ dự bị; trừ cho vật phẩm chiến đấu (và ngược lại).
  - Trade GĐ2: `trust.delta` cộng/trừ vào độ tin dùng để chấp nhận / từ chối / lừa.
- Bias **hết hạn** khi kết thúc hiệp (hoặc khi có intent mới). Có thể suy giảm dần theo lượt (`IntentDecayPerTurn`, mặc định nhẹ).
- Các hành động **bất hợp lệ theo luật** vẫn bị loại như cũ; intent không bao giờ được phép tạo ra hành động không hợp lệ.

**Ghi nhận mức "làm theo kế hoạch" (follow-through):** mỗi hiệp, tính tỉ lệ lượt đánh vào mục tiêu `priority` cao nhất và ghi vào Chronicle. Dùng để debug xem intent có thực sự ảnh hưởng hành vi không.

### `RuleBasedIntentProvider` (Offline / Fallback)

Sinh `StrategicIntent` **xác định** (cùng trạng thái + cùng seed → cùng kết quả) từ:
- Tính cách AI và `CivilityMask`.
- Kẻ đã phản bội / đánh mình nhiều nhất (trả thù) → `priority` cao.
- Kẻ mạnh nhất đang dẫn đầu → `priority` vừa.
- Trạng thái máu / tiền của bản thân → `caution`, `greed`.
- `public_line` / `inner_thought`: tái dùng **provider thoại Offline hiện có**, không viết lại hệ thống thoại.

## 1.7. Prompt cho LLM (tham khảo)

Gọn, ngữ cảnh vào **≤ ~600 token**, đầu ra tối đa ~320 token. Dùng lại 4 dòng từ `LocalMemoryRetriever` làm phần ký ức.

```
[HỆ THỐNG]
Bạn là {TênAI}, tính cách: {mô tả tính cách ngắn}. Mức "vỏ lịch sự" hiện tại: {CivilityMask}.
Bạn đang chuẩn bị cho một hiệp đấu tay tư (mỗi người chỉ có một người thắng).
Chỉ trả về MỘT object JSON đúng schema bên dưới, không giải thích, không markdown.
Nếu bluff=true thì public_line có thể nói dối; nếu bluff=false thì public_line phải khớp với kế hoạch thật.
Chỉ được nhắc tên các đối thủ còn sống trong danh sách.

[SCHEMA]
{ "version":1, "targets":[{"name":str,"priority":-1..1}], "aggression":0..1, "caution":0..1,
  "greed":0..1, "trust":[{"name":str,"delta":-0.5..0.5}], "bluff":bool,
  "public_line":str(<=120), "inner_thought":str(<=160), "plan_summary":str(<=80) }

[TRẠNG THÁI]
Vòng {n}, hiệp {m}. Bạn: {class}, HP {x}/{y}, Coin {c}, vũ khí {w}.
Đối thủ: {tên} ({class}, HP, Coin, vũ khí, mức nguy hiểm) × 3.
Bảng điểm vòng: {…}

[KÝ ỨC LIÊN QUAN]
{4 dòng từ LocalMemoryRetriever}
```

## 1.8. Khi nào gọi? (`IntentScheduler`)

- **Mặc định:** mỗi AI xin intent **1 lần mỗi hiệp, ngay khi bắt đầu GĐ2** (lúc này đã biết tướng của mọi người, trước khi mua sắm / trade). 4 yêu cầu chạy song song nhưng qua rate limiter sẵn có.
- **Re-plan (tùy chọn, bật bằng config, mặc định tắt):** tối đa 1 lần mỗi hiệp khi xảy ra biến cố lớn (bản thân `HP < 30%`, có người bị loại, bị phản bội/đánh bất ngờ bằng đòn lớn).
- **Timeout** `IntentTimeoutSeconds` (mặc định ~8s). Hết hạn / lỗi mạng / JSON hỏng / chế độ Offline → dùng ngay `RuleBasedIntentProvider`. Kết quả LLM đến **muộn** (sau khi GĐ3 đã bắt đầu) → bỏ, ghi log.
- Đổi chế độ não AI giữa chừng → hủy request đang chạy, dùng rule-based cho hiệp hiện tại, từ hiệp sau dùng chế độ mới.
- Tôn trọng bộ giới hạn tần suất gọi API hiện có. Khi chạm giới hạn → rule-based.

## 1.9. Hiển thị & ghi nhật ký

- `public_line` → kênh chat chung (qua pipeline chat sẵn có, giữ nguyên hiệu ứng blip / giọng riêng).
- `inner_thought` → kênh Nội tâm.
- `plan_summary` → **Hồ sơ AI**: thêm dòng "Kế hoạch hiện tại".
- Toàn bộ intent đã áp dụng (kèm nguồn: `LLM` hay `RuleBased`, thời gian trả lời) → `AIChronicleStore`.
- Nếu `bluff = true`: **chỉ người xem được biết** (hiển thị nhãn nhỏ "đang nói dối" ở Nội tâm hoặc Hồ sơ AI), các AI khác không biết.

## 1.10. Kiểm thử Phần 1 (thêm vào `Tests/Editor/`)

1. **Validator:** JSON hợp lệ; JSON hỏng; có code fence; có phần `thought`; số ngoài miền bị kẹp; tên lạ / tên chính mình / AI đã bị loại bị loại bỏ; chuỗi quá dài bị cắt; trường lạ bị bỏ qua.
2. **Modifiers:** priority dương làm tăng khả năng chọn mục tiêu đó, priority âm làm giảm; bias **không vượt** `MaxIntentInfluence`; hành động bất hợp lệ không bao giờ được chọn dù intent muốn.
3. **Xác định:** `RuleBasedIntentProvider` cùng trạng thái + cùng seed → cùng intent.
4. **Fallback:** provider LLM timeout / trả rác / ném lỗi → rơi về rule-based, trận không bị kẹt.
5. **Hot-swap:** đổi chế độ giữa lúc có request đang chạy không gây lỗi, không mất ký ức.
6. **Mô phỏng 120 hiệp FFA với intent bật (rule-based):** tỉ lệ thắng 4 tướng vẫn nằm trong dải mà bộ test cân bằng hiện tại chấp nhận; phân bố mục tiêu bị nhắm **khác có ý nghĩa** so với khi tắt intent (chứng minh intent có tác dụng).
7. **Lưu/khôi phục:** intent đang hiệu lực được lưu và khôi phục đúng khi thoát giữa trận.

## 1.11. Tiêu chí hoàn thành Phần 1

- [ ] 26 test cũ + test mới đều PASS, 0 lỗi / 0 cảnh báo Console trong Play Mode.
- [ ] Offline: mỗi hiệp mỗi AI có intent rule-based, hành vi mục tiêu bị ảnh hưởng thấy rõ.
- [ ] Local/API: intent từ LLM được áp dụng; tắt mạng thì tự rơi về Offline không treo game.
- [ ] Hồ sơ AI hiển thị "Kế hoạch hiện tại"; Chronicle ghi intent và follow-through.
- [ ] Không có khựng frame khi gọi LLM (kiểm tra Profiler: không có spike do parse/gọi mạng trên main thread).
- [ ] Mọi hằng số nằm trong `IntentConfigSO`; có công tắc bật/tắt toàn bộ tính năng.

---

# PHẦN 2 — Ngoại giao có hậu quả: Đình chiến, Liên minh, Phản bội

> Chỉ bắt đầu khi Phần 1 hoàn thành và test xanh.

## 2.1. Vấn đề cần giải quyết

Khi lời nói không ràng buộc gì thì chat chỉ là trang trí. Cần một hệ thống mà **lời hứa là có thật, có thể giữ hoặc bị phá, và phá thì phải trả giá** — để sinh ra những câu chuyện tự nhiên (đồng minh quay lưng, trả thù, mất lòng tin).

## 2.2. Nguyên tắc thiết kế (quan trọng)

1. **Lời hứa là "cam kết", không phải "tường chắn".** Engine **không** chặn cứng việc đánh đồng minh. Thay vào đó, đánh người đã ký hiệp ước = **Phản bội**, kích hoạt hậu quả. AI tự cân nhắc giữ lời hay phá.
2. **Chỉ có một người thắng mỗi hiệp**, nên liên minh luôn có hạn sử dụng. Đây là nguồn kịch tính: kẻ nào ra tay trước, vào lúc nào.
3. **Phản bội phải có lợi ngắn hạn, có hại dài hạn** để không có chiến lược hiển nhiên nào luôn thắng.
4. **Mọi thứ phải chạy được ở chế độ Offline.** LLM chỉ *gợi ý* ai đề nghị gì / nói gì (qua Phần 1); việc chấp nhận, phá lời, hậu quả đều do luật và Utility quyết, nên xác định và test được.

## 2.3. Các loại hiệp ước

| Loại | Thời hạn | Nội dung cam kết |
|---|---|---|
| **Đình chiến (`Ceasefire`)** | `CeasefireTurns` lượt (mặc định gợi ý `2`) | Hai bên không đánh nhau. Hết hạn thì tự hủy, **không** tính là phản bội. |
| **Liên minh (`Alliance`)** | Đến hết hiệp, hoặc khi chỉ còn `≤ 2` người sống | Không đánh nhau + hưởng thưởng phối hợp (xem 2.5). |

Quy tắc kèm theo (đều là config):
- Mỗi AI tối đa **1 Liên minh** cùng lúc; có thể có nhiều Đình chiến nếu config cho phép (mặc định `1`).
- Hiệp ước **chỉ tồn tại trong một hiệp**, hết hiệp là hủy (nhưng **độ tin cậy** `Trust` thì giữ lại xuyên hiệp / xuyên vòng).
- Người bị loại khỏi trận thì mọi hiệp ước của họ hủy, không tính phản bội.
- Khi chỉ còn 2 người sống, mọi Liên minh / Đình chiến giữa hai người đó **hết hiệu lực** (không phạt) — để trận cuối luôn đánh thật.
- Sau khi phá hiệp ước, AI bị **cooldown** `PactCooldownTurns` (mặc định `2` lượt) không được đề nghị hiệp ước mới.
- Giới hạn đề nghị: tối đa **1 đề nghị / AI / lượt** (tránh spam).

## 2.4. Luồng đề nghị – chấp nhận

**Hai thời điểm cho phép đề nghị:**
1. **Cửa sổ Ngoại giao trước trận:** một bước ngắn ngay đầu GĐ3 (trước lượt đầu tiên). Xử lý theo **thứ tự cố định** của thứ tự lượt (D6), không cần thời gian thực. Có hiển thị tin nhắn để người xem theo dõi (có thể kéo dài vài giây).
2. **Đầu mỗi lượt** của GĐ3 (AI nào đang có lượt có thể đề nghị tối đa 1 hiệp ước).

**Nguồn đề nghị:**
- `StrategicIntent.diplomacy` (từ Phần 1) — bổ sung schema, tùy chọn:
  ```json
  "diplomacy": {
    "propose": [ { "to": "Mưu", "type": "Alliance" } ],
    "betray_plan": { "target": "Mưu", "trigger": "when_2_left" }
  }
  ```
  `betray_plan.trigger ∈ { "never", "opportunistic", "when_enemy_low", "when_2_left" }`.
- `RuleBasedIntentProvider` cũng sinh được `diplomacy` (xem tính cách + `Trust` + kẻ thù chung) để Offline vẫn có ngoại giao.
- `IntentValidator` mở rộng để validate khối này (tên hợp lệ, `type` hợp lệ, `trigger` hợp lệ, bỏ nếu đang cooldown...).

**Quyết định chấp nhận (do code, không do LLM):** hàm `AcceptScore` xác định, gợi ý các thành phần:
- `Trust(người đề nghị → mình)` — cao thì dễ nhận.
- Có **kẻ thù chung** / kẻ đang dẫn đầu đáng ngại không.
- Mình đang yếu (`HP` thấp) thì thiên về nhận hơn.
- Tính cách (`CivilityMask`, độ hợp tác) và **lịch sử bị phản bội** (đã bị lừa thì cảnh giác).
- Người đề nghị đang bị **Truy nã** thì khó được nhận.
- Cộng nhẹ bias từ intent của người nhận.
- Dùng RNG có seed cho phần ngẫu nhiên nhỏ để test xác định.

Kết quả (chấp nhận / từ chối) kèm lời thoại ngắn lên chat chung (hoặc thì thầm nếu làm bản bí mật ở 2.9).

## 2.5. Lợi ích của hiệp ước (để việc ký kết đáng giá)

- **Phối hợp tấn công (`FocusFireBonus`)**: nếu hai đồng minh `Alliance` cùng đánh một mục tiêu trong cùng lượt, đòn đánh sau cộng thêm `+X%` sát thương (mặc định gợi ý `8%`). Giữ nhỏ để không phá cân bằng, và **phải đi qua `CombatResolver`**, không sửa chỉ số tướng.
- **Giảm áp lực:** trong Utility, mục tiêu là bạn hiệp ước nhận **bias âm** khi chọn đánh (xem 2.7), nên đồng minh thật sự ít bị đánh.

## 2.6. Phản bội & hậu quả

**Định nghĩa:** AI A tấn công AI B khi giữa họ đang có hiệp ước còn hiệu lực **và** còn `≥ 3` người sống ⇒ sự kiện **`Betrayal(A→B)`**.

**Lợi ích ngắn hạn (cám dỗ):**
- **`BackstabBonus`**: đòn *đầu tiên* A đánh B sau khi phá lời cộng `+X%` sát thương (mặc định gợi ý `25%`), chỉ một lần. Đây là thứ khiến phản bội hấp dẫn về mặt Utility.

**Hậu quả dài hạn:**
- `Trust(B→A)` giảm mạnh (`TrustBetrayalVictimDelta`, ví dụ `-1.0`).
- Nếu hiệp ước là **công khai**: `Trust(người thứ ba→A)` giảm vừa (`TrustBetrayalWitnessDelta`, ví dụ `-0.4`). Nếu **bí mật**: người thứ ba không biết.
- A bị gắn **`Wanted` (Truy nã)** trong `WantedDurationRounds` hiệp (mặc định `2`): AI khác có bias muốn đánh A, và người **kết liễu** A trong thời gian đó nhận `+WantedKillReward` Coin do hệ thống trả (mặc định gợi ý `8C`, đặt trong config để dễ cân kinh tế).
- A giảm nhẹ `CivilityMask` (lộ bản chất), B được ghi **Ký ức Cốt lõi** "bị A phản bội ở Vòng N" (dùng cơ chế 12 slot bất tử sẵn có; nếu đầy thì theo luật thay thế hiện có).
- Phát hiệu ứng nổi **`PHẢN BỘI!`**, tin nhắn hệ thống, ghi `Chronicle`.

**Khi bị phản bội, B tự do hành xử:** bias trả thù tự nhiên đến từ `Trust` thấp + Ký ức Cốt lõi; kết hợp Phần 1 thì ở hiệp sau LLM/rule-based sẽ có intent trả thù.

**Giữ lời cũng được thưởng:** khi hiệp ước kết thúc đúng hạn mà không ai phá → `Trust` hai bên tăng nhẹ (`TrustHonoredDelta`, ví dụ `+0.15`).

## 2.7. Tích hợp vào Utility (`AIAgent`)

- **Chọn mục tiêu:** đối tác hiệp ước có penalty (`PactTargetPenalty`), nhưng penalty này **có thể bị vượt** bởi các thành phần khác (gần chết, `BackstabBonus`, `betray_plan.trigger` đã kích hoạt, tính cách tàn nhẫn). *Không được chặn cứng.*
- **`betray_plan.trigger`:**
  - `when_2_left`: AI chờ đến khi hiệp ước sắp tự hết hiệu lực (còn 3 người sống, kẻ thứ ba sắp chết) rồi chủ động ra tay trước người kia.
  - `when_enemy_low`: ra tay khi kẻ thù chung gần chết, tránh bị đối tác cướp mạng.
  - `opportunistic`: phá khi `BackstabBonus + cơ hội hạ gục` đủ lớn so với cái giá `Trust`/`Wanted`.
  - `never`: chỉ phá khi bị tấn công trước.
- **Cân nhắc cái giá:** AI nên tính (đơn giản hóa cũng được) `lợi = bonus + xác suất thắng tăng` so với `giá = Trust mất + Wanted + bias thù hận`, và phá lời chỉ khi `lợi > giá`. Tính cách quyết định trọng số.
- **Tự vệ:** AI bị đánh bởi đối tác hiệp ước ⇒ hiệp ước tự hủy, ghi `Betrayal` cho kẻ đánh trước.

## 2.8. Dữ liệu cần thêm

Đặt trong `Scripts/Diplomacy/` (hoặc tương đương):

| Thành phần | Trách nhiệm |
|---|---|
| `PactType`, `Pact` | Loại, hai bên, lượt bắt đầu / hết hạn, công khai hay bí mật, trạng thái. |
| `DiplomacyState` | Danh sách hiệp ước đang hiệu lực + `Wanted` + cooldown, gắn vào `SectionController`. Có serialize để lưu giữa trận. |
| `DiplomacyService` | Tạo / hủy / hết hạn hiệp ước, phát hiện `Betrayal`, áp dụng hậu quả. |
| `ProposalResolver` | Tính `AcceptScore`, xử lý cửa sổ ngoại giao và đề nghị theo lượt. |
| `TrustMatrix` | Trong `AIMemoryStore`: `Trust[i→j] ∈ [-1, 1]`, lưu bền, xuyên vòng. |
| `DiplomacyConfigSO` | Mọi hằng số nêu trên. |

Bắn sự kiện qua cơ chế event hiện có để UI / Chronicle / Chat lắng nghe, **không** để `DiplomacyService` gọi thẳng UI.

## 2.9. UI & hiển thị

**Bắt buộc (MVP):**
- Biểu tượng hiệp ước nhỏ trên thẻ AI (🤝 liên minh / đình chiến) kèm tên đối tác; nhãn **TRUY NÃ** cho kẻ đang bị Wanted.
- Hiệu ứng nổi `PHẢN BỘI!`, `LIÊN MINH!`, `ĐÌNH CHIẾN!` dùng hệ FloatingText + pooling sẵn có.
- Dòng tin hệ thống trong chat chung cho mỗi sự kiện ngoại giao.
- Hồ sơ AI: thêm mục "Quan hệ" hiển thị `Trust` với 3 đối thủ và các hiệp ước đang có.

**Mở rộng (làm sau MVP, mỗi mục độc lập):**
- **Hiệp ước bí mật:** cờ `secret`; chỉ hai bên và **người xem** biết (hiện ở kênh riêng/Nội tâm), AI thứ ba không biết. Phản bội một hiệp ước bí mật không bị trừ `Trust` ở người thứ ba.
- **Treo thưởng do AI bỏ tiền:** AI trả Coin để đặt tiền thưởng lên đầu một đối thủ.

## 2.10. Kiểm thử Phần 2

1. **Vòng đời hiệp ước:** tạo → hết hạn đúng số lượt → tự hủy không phạt; Liên minh hủy khi hiệp kết thúc hoặc còn `≤ 2` người; hủy khi một bên bị loại.
2. **Phát hiện phản bội:** đánh đối tác khi còn `≥ 3` người ⇒ `Betrayal`; đánh khi chỉ còn 2 người ⇒ **không** phản bội; đánh người không có hiệp ước ⇒ không phản bội.
3. **Hậu quả:** `BackstabBonus` chỉ áp dụng cho đòn đầu tiên; `Trust` thay đổi đúng lượng; `Wanted` gắn đúng thời hạn; người kết liễu kẻ bị Wanted nhận đúng thưởng một lần; Ký ức Cốt lõi được tạo.
4. **Đề nghị:** giới hạn 1 đề nghị/AI/lượt; cooldown sau khi phá lời; không đề nghị với người đã bị loại; `AcceptScore` tăng/giảm đúng chiều theo `Trust`, kẻ thù chung, Wanted.
5. **Xác định:** cùng seed + cùng trạng thái → cùng chuỗi sự kiện ngoại giao.
6. **Intent khối `diplomacy`:** validator loại đề nghị sai tên/loại/trigger; fallback rule-based vẫn sinh được ngoại giao khi LLM lỗi.
7. **Lưu/khôi phục:** thoát giữa trận khi đang có hiệp ước / Wanted / cooldown → vào lại còn nguyên.
8. **Mô phỏng 120+ hiệp FFA với ngoại giao bật:**
   - Tỉ lệ thắng 4 tướng vẫn nằm trong dải bộ test cân bằng hiện tại chấp nhận.
   - Tỉ lệ hiệp có Liên minh **> 0** và tỉ lệ Liên minh bị phản bội **nằm giữa 5% và 60%** (không phải luôn luôn giữ lời, cũng không phải luôn luôn phản). Nếu ngoài dải này, chỉnh config và báo cáo con số.
   - Không có trận nào bị kẹt vô hạn.
9. **Kinh tế:** thưởng Wanted không làm các test kinh tế hiện có thất bại.

## 2.11. Tiêu chí hoàn thành Phần 2

- [ ] Tất cả test cũ + Phần 1 + Phần 2 PASS; 0 lỗi / 0 cảnh báo Console.
- [ ] Offline: AI tự đề nghị, tự chấp nhận / từ chối, tự phản bội theo `Trust` + tính cách, quan sát được trong chat.
- [ ] Có LLM: `diplomacy` trong intent ảnh hưởng ai đề nghị gì, phá lời khi nào (qua `betray_plan`), nhưng mọi hậu quả vẫn do luật xử lý.
- [ ] Người xem thấy rõ: ai liên minh với ai, ai vừa phản bội, ai đang bị truy nã, `Trust` giữa các AI.
- [ ] Trạng thái ngoại giao được lưu & khôi phục giữa trận.
- [ ] Mọi hằng số nằm trong `DiplomacyConfigSO`, có công tắc tắt toàn bộ ngoại giao (tắt = game chạy y như sau Phần 1).

---

## Thứ tự công việc đề xuất

1. Đọc code (mục 0), báo cáo ngắn những điểm khác với spec.
2. **Phần 1:** `StrategicIntent` + `IntentValidator` + test validator → `RuleBasedIntentProvider` + `IntentModifiers` tích hợp `AIAgent` + test → `IntentScheduler` + `LlmIntentProvider` + fallback + test → UI Hồ sơ AI + Chronicle → mô phỏng 120 hiệp.
3. **Phần 2:** `TrustMatrix` + `DiplomacyState` + serialize → `DiplomacyService` (vòng đời + phản bội + hậu quả) + test → `ProposalResolver` + cửa sổ ngoại giao ở `SectionController` + tích hợp Utility → mở rộng schema `diplomacy` trong intent → UI → mô phỏng.
4. Cuối mỗi phần: chạy toàn bộ test, chạy Play Mode kiểm tra Console, tóm tắt thay đổi (file mới, file sửa, config mới, số liệu mô phỏng).

## Ngoài phạm vi (KHÔNG làm trong spec này)

- Mô hình hóa hành vi đối thủ chi tiết (sẽ làm ở phần sau).
- Sự kiện ngẫu nhiên theo mùa / thay đổi meta.
- Cược của người xem, thì thầm can thiệp, bình luận viên.
- Self-play tối ưu trọng số.
- Thay đổi số liệu cân bằng tướng / vũ khí / kinh tế nền.
