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

### Câu 1: CI khác CD ở đâu? (Phân biệt Continuous Delivery vs Continuous Deployment)
- **Trả lời của bạn**:
CI tự động tích hợp quy trình kiểm tra PR có lỗi không, CD tự động deploy lên production
- **AI Góp ý**:
  - **Điểm đúng:** Phân biệt đúng ranh giới giữa CI (tích hợp & kiểm tra code) và CD (phát hành/deploy).
  - **Bổ sung chuẩn kỹ thuật (tách rõ 2 mức của CD):**
    - **CI (Continuous Integration):** Tự động `restore` → `build` → `test` → `docker build` mỗi khi có commit/PR trên môi trường sạch (ephemeral runner) để phát hiện lỗi sớm.
    - **Continuous Delivery:** Tự động đóng gói artifact đạt chuẩn (ví dụ đẩy Docker image lên GHCR) ở trạng thái **sẵn sàng deploy bất kỳ lúc nào**, nhưng bước đẩy lên production vẫn có bước duyệt thủ công.
    - **Continuous Deployment:** Tự động deploy thẳng lên production ngay khi pipeline xanh, không cần bấm tay.

---

### Câu 2: Vì sao không để secret dạng thô trong YAML? Trong PayFlow ta login & push lên GHCR an toàn bằng cách nào?
- **Trả lời của bạn**:
nó tự động tạo secret key để push lên
- **AI Góp ý**:
  - **Điểm đúng:** Đúng cơ chế GitHub tự sinh token tạm cho job.
  - **Bổ sung đầy đủ 2 vế:**
    1. **Vì sao cấm ghi secret thô trong YAML/code:** Git lưu toàn bộ lịch sử commit mãi mãi — kể cả có xóa ở commit sau thì secret vẫn nằm trong `git log` (và bot scan GitHub chỉ mất vài giây để lấy key nếu repo public).
    2. **Cách PayFlow làm chuẩn:** Dùng `${{ secrets.GITHUB_TOKEN }}` — một **JWT ngắn hạn tự sinh theo từng job** và tự hủy khi job kết thúc, đồng thời siết quyền tối thiểu bằng block `permissions: contents: read, packages: write` (Principle of Least Privilege). Với secret ngoài (connection string, API key), lưu trong **GitHub Actions Secrets** (mã hóa ở server và tự mask khỏi log).

---

### Câu 3: Khi nào nên dùng cache trong CI (như NuGet), và khi nào cache gây lỗi khó hiểu hoặc phản tác dụng?
- **Trả lời của bạn**:
cache những phần ít thay đổi như nguyên cái NuGet; vế sau chưa rõ
- **AI Góp ý**:
  - **Điểm đúng:** Nắm đúng nguyên tắc vàng — chỉ cache **dependency ít thay đổi nhưng tốn thời gian tải** (`~/.nuget/packages`, Docker build layers).
  - **3 trường hợp cache gây lỗi khó hiểu hoặc phản tác dụng:**
    1. **Cache key đặt quá lỏng (Stale Cache):** Không hash theo `**/*.csproj` hoặc `packages.lock.json` → đổi/nâng cấp thư viện nhưng CI vẫn lôi cache cũ ra dùng, gây lỗi version mismatch khó debug.
    2. **Cache thư mục build output (`bin/`, `obj/`):** Dễ dính file `.dll` cũ còn sót lại giữa các nhánh, phá vỡ tính sạch (clean build) của CI.
    3. **Cache quá to hoặc thay đổi liên tục:** Thời gian nén/tải cache từ GitHub Cache storage còn lâu hơn tự `dotnet restore` mới, đồng thời nhanh chạm quota 10 GB/repo.
