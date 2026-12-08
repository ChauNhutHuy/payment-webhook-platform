# Bộ câu hỏi & Trả lời phỏng vấn (Interview Q&A)

> Ghi chép câu trả lời của bạn cho các câu hỏi phỏng vấn hóc búa theo từng tuần. AI sẽ review và góp ý giúp bạn nâng tầm lên Senior.

## Tuần 0: Tổng quan bài toán Webhook & Kiến trúc

### Câu 1: Webhook là gì? Nó khác gì với REST API truyền thống và WebSocket?
- **Trả lời của bạn**: *(Ghi lại câu trả lời theo cách hiểu của bạn)*
webhook giao tiếp từ server này gọi qua server khác
api thì giữa client và server
- **AI Góp ý**:
  - **Điểm đúng:** Nắm được Webhook là giao tiếp server-to-server.
  - **Cần bổ sung để đạt mức Senior (thiếu chiều Push/Pull và WebSocket):**
    - **REST API truyền thống (Pull):** Phía gọi chủ động hỏi (*"có giao dịch mới chưa?"*) — nếu polling liên tục gây lãng phí tài nguyên.
    - **Webhook (Push — HTTP callback):** Bản chất vẫn là HTTP `POST` bình thường, nhưng đảo chiều gọi: khi sự kiện xảy ra (tiền về), cổng thanh toán (SePay) tự bắn HTTP `POST` vào endpoint bạn đăng ký.
    - **WebSocket (Full-duplex persistent connection):** Giữ kết nối TCP mở liên tục 2 chiều (dùng cho chat, realtime dashboard); còn Webhook là HTTP ngắn hạn theo từng sự kiện (stateless, dễ mở rộng, nhưng bắt buộc phải xác thực API key/chữ ký + có cơ chế retry & đối soát).

---

### Câu 2: Khi cổng thanh toán gửi trùng Webhook (do rớt mạng hoặc retry), hệ thống của bạn làm thế nào để đảm bảo không bị cộng tiền 2 lần?
- **Trả lời của bạn**:
thứ 1 dùng transaction, và tạo 1 bảng ở db lưu để đánh dấu, xem đã cộng chưa

- **AI Góp ý**:
  - **Điểm đúng:** Đúng bản chất **Idempotency** (dùng DB transaction + lưu dấu vết giao dịch đã xử lý).
  - **Bẫy Race Condition cần chỉ rõ khi phỏng vấn:** Nếu chỉ `SELECT` kiểm tra rồi mới `INSERT/UPDATE`, 2 webhook trùng đập vào **cùng 1 mili-giây** sẽ cùng thấy "chưa có" → vẫn cộng tiền 2 lần!
  - **Cách làm chuẩn:** Đặt **`UNIQUE CONSTRAINT` trên `GatewayTransactionId`** trong bảng `BankTransaction`, rồi chạy `INSERT BankTransaction` + `UPDATE Order` + `INSERT OutboxMessage` trong **cùng 1 DB Transaction** (kèm `RowVersion` trên `Order`). Request thứ 2 đụng lỗi Unique Violation → bắt lỗi, không cộng tiền và vẫn trả `200 OK` để cổng thanh toán dừng retry.

---
### Câu 3: Tại sao đã có Redis khóa chống trùng (SET NX) rồi mà bảng giao dịch trong Database vẫn bắt buộc phải có UNIQUE CONSTRAINT?
- **Trả lời của bạn**:
để khi dữ liệu giữa 2 bên lệch 
- **AI Góp ý**:
  - **Điểm đúng:** Nhận ra trạng thái giữa Redis và DB có thể bị lệch.
  - **Nêu cụ thể 3 kịch bản làm lệch để ăn điểm tuyệt đối:**
    1. **TTL hết hạn hoặc Eviction/Restart:** Key trên Redis hết hạn (hoặc bị đẩy ra khi đầy RAM) → webhook retry muộn hoặc Reconciler chạy lại sẽ lọt qua Redis.
    2. **Redis sập (Fail-open):** Hệ thống vẫn phải nhận webhook trực tiếp xuống DB.
    3. **Redis replication bất đồng bộ:** Master chết trước khi sync key sang Replica → Replica lên thay không có key → lọt trùng.
  - **Câu chốt:** *"Redis `SET NX` chỉ là lớp **tối ưu tốc độ (fast-path)** giúp giảm tải DB; `UNIQUE CONSTRAINT` trong DB mới là **source of truth** đảm bảo tính đúng đắn tuyệt đối."*

---

## Tuần 2: Docker Compose & Kafka

### Câu 1: Vì sao cùng `key` (`orderId`) lại luôn rơi vào cùng 1 Partition, và điều đó giúp ích gì cho PayFlow?
- **Trả lời của bạn**:
Do thuật toán murmus2 giúp cùng key chia vào 1 partition , giúp cho giữ thứ tự của message 
- **AI Góp ý**:
  - **Điểm đúng:** Đúng bản chất hashing (`hash(key) % numPartitions`) giúp cùng key vào cùng 1 Partition → giữ đúng **thứ tự (ordering)** cho mọi sự kiện của cùng 1 đơn hàng (ví dụ `OrderCreated` → `PaymentConfirmed` → `Refunded`).
  - **Chỉnh nhẹ thuật ngữ & điểm cộng Senior:** Tên thuật toán là **`murmur2`** (Java client) hoặc **CRC32 (`consistent_random`)** mặc định ở `Confluent.Kafka` (.NET / `librdkafka`). Ngoài ra, chọn `key = orderId` (high cardinality) còn giúp tránh lỗi **Hot Partition** (khác với chọn `tenantId`). Lưu ý: nếu đổi số Partition của Topic giữa chừng thì `hash(key) % numPartitions` thay đổi, thứ tự của key cũ có thể bị lệch.

---

### Câu 2: Vì sao thêm Consumer vượt quá số Partition trong cùng 1 Consumer Group (ví dụ 5 Consumer cho 3 Partition) lại không tăng thông lượng?
- **Trả lời của bạn**:
vì nó chỉ chia đều cho 3 partition trừ khi thêm 1 partition thì nó mới chia đều được
- **AI Góp ý**:
  - **Điểm đúng:** Hiểu đúng số Partition giới hạn số Consumer chạy song song.
  - **Câu chốt chuẩn phỏng vấn:** Trong **cùng 1 Consumer Group**, quy tắc vàng của Kafka là **1 Partition chỉ được gán cho tối đa 1 Consumer tại một thời điểm** (để đảm bảo thứ tự đọc tuần tự trong Partition đó). Vì vậy, Topic có 3 Partition mà chạy 5 Consumer thì **2 Consumer dư sẽ ở trạng thái idle (ngồi chơi)** — chỉ đóng vai trò dự phòng (standby) khi 1 trong 3 Consumer kia chết, không hề tăng thông lượng.

---

### Câu 3: Điều gì xảy ra nếu commit offset TRƯỚC khi xử lý xong? Ngược lại, nếu commit SAU khi xử lý xong thì Consumer phải có cơ chế gì đi kèm?
- **Trả lời của bạn**:
dữ liệu có thể mất hoặc trùng lập message xử lý 2 ,3 lần
- **AI Góp ý**:
  - **Điểm đúng:** Nắm đúng 2 rủi ro lớn nhất (mất dữ liệu và trùng lặp).
  - **Tách rõ 2 chiều để trả lời rành mạch không bị lẫn:**
    1. **Commit TRƯỚC khi xử lý (*At-most-once*):** Vừa commit offset xong thì app crash trước khi xử lý → bật lại sẽ bỏ qua message đó → **MẤT dữ liệu**.
    2. **Commit SAU khi xử lý (*At-least-once*):** Xử lý xong (vd đã gửi Zalo) nhưng app crash trước khi kịp commit → bật lại đọc lại đúng offset đó → **TRÙNG lặp**.
  - **Cơ chế bắt buộc đi kèm khi commit SAU:** Consumer phải được thiết kế **Idempotent** (lưu bảng `ProcessedMessage(ConsumerName, MessageId)` với PK/UNIQUE trong DB, hoặc kiểm tra trạng thái nghiệp vụ trước khi thực thi) để có đọc lại 2–3 lần thì kết quả nghiệp vụ vẫn chỉ xảy ra đúng 1 lần.

---

## Tuần 3: Git Flow & CI/CD với GitHub Actions

### Câu 1: CI khác CD ở đâu? Trong `ci.yml` hiện tại của PayFlow đã có phần nào rồi, còn thiếu phần nào?
- **Trả lời của bạn**:
CI là mỗi lần đẩy code lên repo thì nó sẽ tự build biên dịch và kiểm tra để sớm phát hiện lỗi còn Cd dùng để đống gói image chuẩn bị ra môi trường production
- **AI Góp ý**:
  - **Điểm đúng:** Nắm chuẩn bản chất **CI (Continuous Integration)** (tự động build, test mỗi khi đẩy code/mở PR để phát hiện lỗi sớm) và bước đóng gói artifact/image chuẩn bị lên production.
  - **Bổ sung để phân biệt rõ 2 chữ CD (rất hay bị hỏi ở vòng Senior):**
    - **Continuous Delivery (CD kiểu 1):** Code qua CI → tự động đóng gói (build & push Docker image lên GHCR với tag `sha-...`/`latest`) → **sẵn sàng deploy bất cứ lúc nào**, nhưng bước bấm deploy lên Production vẫn có **người duyệt/kích hoạt thủ công**.
    - **Continuous Deployment (CD kiểu 2):** Mọi commit pass toàn bộ pipeline sẽ **tự động deploy thẳng lên Production** (kèm health check & rollback tự động) không cần can thiệp thủ công.
  - **Đối chiếu vào `ci.yml` của PayFlow:** Hiện tại ta đã có trọn **CI** (`build-and-test` + build thử Docker trên PR) và **bước đóng gói/phát hành artifact** của **Continuous Delivery** (push image lên GHCR khi merge `main`). Phần **deploy lên cloud (Azure) + health check sau deploy** sẽ làm ở **Tuần 11**.

---

### Câu 2: Vì sao không nên để secret dạng thô trực tiếp trong file workflow `.yml`? Nếu lỡ commit secret lên git rồi, chỉ xóa dòng đó và commit lại có an toàn không?
- **Trả lời của bạn**:
thứ 1 là do bảo mật để ra có thể bị lộ
- **AI Góp ý**:
  - **Điểm đúng:** Đúng lý do cốt lõi là bảo mật / rò rỉ thông tin nhạy cảm.
  - **Trả lời đủ chiều sâu kỹ thuật (đặc biệt vế 2):**
    1. **Tại sao nguy hiểm:** File `.yml` nằm trong Git repo → ai có quyền đọc repo (hoặc bot quét repo public trong vài giây) đều thấy; hơn nữa secret dạng thô dễ bị in thẳng ra **CI log** (trong khi `${{ secrets.XXX }}` được GitHub Actions tự động mask thành `***` trong log).
    2. **Xóa dòng đó và commit lại có an toàn không? — KHÔNG!** Git lưu toàn bộ lịch sử (commit graph/blob); người khác chỉ cần chạy `git log -p` là đọc lại được secret ở commit cũ.
    3. **Cách xử lý đúng chuẩn khi lỡ lộ secret:**
       - **Bước 1 (bắt buộc ngay lập tức):** **Revoke / Rotate** (thu hồi và tạo mới) key/token/password đó ngay. Coi như nó đã bị lộ vĩnh viễn.
       - **Bước 2:** Chuyển sang lưu ở **GitHub Secrets / Environment Secrets** (hoặc Azure Key Vault). Nếu cần dọn lịch sử Git, phải rewrite history (`git filter-repo`), nhưng *không bao giờ* chỉ rewrite history mà quên rotate key.

---

### Câu 3: Trong CI, khi nào nên dùng cache (NuGet, Docker layer), và khi nào cache lại gây ra lỗi khó hiểu?
- **Trả lời của bạn**:
nên dùng cache để tránh build lại repo có thể lỗi gì ta
- **AI Góp ý**:
  - **Điểm đúng:** Dùng cache để tránh tải lại dependencies (NuGet) và rebuild lại các Docker layer không đổi trên ephemeral runner VM → rút ngắn thời gian chạy CI đáng kể.
  - **Khi nào nên dùng:** Các dữ liệu **tĩnh, nặng, ít thay đổi** và gắn chặt với file định nghĩa có thể hash được (`*.csproj`, `packages.lock.json`, `package-lock.json`, Docker base layers).
  - **4 kiểu lỗi "khó hiểu" / rủi ro do cache gây ra:**
    1. **Stale cache (Cache cũ bị dính):** Đặt `key` sai (không hash file lock/csproj hoặc dùng key cố định) → nâng cấp version package nhưng CI vẫn lôi bản cũ trong cache ra dùng → *"local chạy đúng, CI lỗi lạ"*.
    2. **Cache poisoning (Đầu độc cache):** Nếu cho phép PR từ nhánh chưa tin cậy ghi đè vào cùng cache scope của nhánh `main`, attacker có thể nhét file độc vào cache. (GitHub Actions giảm thiểu bằng cách cô lập cache theo branch: PR đọc được cache từ `main`, nhưng không ghi đè ngược lên `main`).
    3. **Tốn thời gian hơn cả không cache:** Cache những thứ quá to (nhiều GB) nhưng đổi liên tục → thời gian nén + upload/download cache còn lâu hơn tải trực tiếp.
    4. **Quá hạn mức / Eviction:** GitHub Actions giới hạn tổng dung lượng cache (mặc định 10 GB/repo); nếu dùng `cache-to: type=gha,mode=max` liên tục trên nhiều nhánh PR mà không kiểm soát, cache mới sẽ đẩy bay cache NuGet của `main`.
