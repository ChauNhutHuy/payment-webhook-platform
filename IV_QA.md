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


---

## Tuần 4: Unit Test & Kiến trúc dễ kiểm thử

### Câu 1: Code Coverage là gì? Vì sao đạt 95% Coverage vẫn lọt bug lên Production, và tiêu chí thật sự của một Unit Test tốt?
- **Trả lời của bạn**:
Code Coverage là gì; nghĩ test tốt là nghĩ ra được tất cả các case để test qua.
- **AI Góp ý**:
  - **Bản chất Code Coverage:** Là tỷ lệ % dòng code (Line Coverage) hoặc nhánh rẽ `if/else` (Branch Coverage) đã từng được CPU **chạy qua** trong lúc chạy test (đo bằng Coverlet).
  - **Vì sao 95% Coverage vẫn lọt bug:** Coverage chỉ đo *"code có chạy qua không"*, **không đo kết quả có đúng không**. Nếu test gọi hàm nhưng Assert hời hợt (chỉ check `!= null`, không check trạng thái `OrderStatus` hay `PaidAmount`) hoặc thiếu test điểm biên (`paidAt == ExpiresAt`), coverage vẫn cao ngất nhưng bug vẫn lọt.
  - **Tiêu chí Unit Test tốt (chuẩn Senior):** Phủ đúng các ca nghiệp vụ + điểm biên, Assert chặt trạng thái đầu ra, không gắn chặt vào chi tiết cài đặt bên trong, và **vượt qua Mutation Testing** (cố tình đảo 1 điều kiện trong code thì ít nhất 1 test phải đỏ).

---

### Câu 2: Khi nào Mock làm Unit Test trở nên vô nghĩa hoặc thành gánh nặng? Nêu ví dụ KHÔNG nên mock trong Clean Architecture .NET.
- **Trả lời của bạn**:
Khi trường hợp gọi qua bên thứ 3.
- **AI Góp ý**:
  - **Cần đảo lại cho đúng ranh giới:** Gọi **bên thứ 3 / I/O** (SePay API, Zalo API, `IOrderRepository`) chính là chỗ **NÊN mock** trong Unit Test để test chạy nhanh, không phụ thuộc mạng/dịch vụ ngoài.
  - **Những chỗ KHÔNG NÊN mock (làm test vô nghĩa hoặc thành gánh nặng):**
    1. **EF Core `DbContext` / `DbSet`:** Mock rất phức tạp và không bao giờ test được SQL sinh ra, constraint `UNIQUE`, transaction hay concurrency → phải dùng **Integration Test + DB thật (Testcontainers)** ở Tuần 5.
    2. **Domain Entity / logic thuần túy (`Order`, `OrderCodeParser`):** Dùng object thật luôn; mock cả Domain thì test không còn kiểm chứng logic nào cả.
    3. **Over-mocking (verify quá sâu từng lời gọi nội bộ):** Cứ refactor code (đổi cách viết nhưng kết quả vẫn đúng) là test đỏ hàng loạt → team chán và xóa test.

---

### Câu 3: Review PR `Order.ApplyPayment` — Rủi ro thực tế khi gọi thẳng `DateTime.UtcNow` trong Domain và đảo `Expired` lên trước `AlreadyPaid`?
- **Trả lời của bạn**:
Thứ nhất không gọi thẳng ở domain mà phải ở tầng service.
- **AI Góp ý**:
  - **Điểm đúng:** Đúng nguyên tắc tách biệt — Domain không tự gọi đồng hồ hệ thống mà nhận thời điểm từ tầng Application/Service (`TransactionDate` từ webhook hoặc `TimeProvider`).
  - **2 sự cố hệ thống thật cần chỉ rõ khi review PR:**
    1. **Gọi cứng `DateTime.UtcNow` trong Domain:** Khách chuyển tiền trước hạn nhưng webhook SePay đến trễ vài giây (hoặc Reconciler chạy bù) → hệ thống **báo oan đơn hết hạn** dù khách trả đúng hạn! Ngoài ra còn gây **Flaky Test** vì không test được mốc biên `paidAt == ExpiresAt`.
    2. **Đảo `Expired` lên trước `AlreadyPaid`:** Đơn đã `Paid` đúng hạn, sau giờ hết hạn webhook bị gửi lặp (retry) lần 2 → hệ thống thấy `paidAt > ExpiresAt` liền **ghi đè đơn đã thanh toán thành `Expired`**, làm hỏng dữ liệu tài chính.


---

## Tuần 5: Integration Test với Testcontainers

### Câu 1: Vì sao EF Core In-Memory provider dễ cho kết quả "xanh giả" so với chạy Testcontainers SQL Server thật?
- **Trả lời của bạn**:
Xanh giả là do nó chỉ giả lập trên Ram k có chạy thử trên sql thật còn test Container chạy thật có thể phất hiện lỗi
- **AI Góp ý**:
  - **Điểm đúng:** Nắm đúng bản chất In-Memory chỉ giả lập trong RAM nên bỏ sót lỗi của SQL engine thật.
  - **Nêu cụ thể 3 điểm khác biệt thực tế trong PayFlow để ăn điểm Senior:**
    1. **Không enforce `UNIQUE CONSTRAINT` / Foreign Key:** In-Memory không chặn 2 `BankTransaction` trùng `GatewayTransactionId` khi 2 webhook bắn song song (`Task.WhenAll`), trong khi SQL Server thật ném lỗi `2601/2627` giúp ta kiểm chứng được nhánh bắt `DuplicateGatewayTransactionException`.
    2. **Không dịch LINQ sang T-SQL:** Các biểu thức C# như `string.Equals(..., StringComparison.OrdinalIgnoreCase)` chạy mượt bằng LINQ-to-Objects trên In-Memory nhưng nổ `InvalidOperationException` lúc runtime trên SQL Server.
    3. **Không có Transaction / Isolation Level / `RowVersion` thật:** Mọi lỗi race condition, deadlock hoặc rollback nửa vời đều bị che giấu hoàn toàn trên In-Memory.

---

### Câu 2: Khi nhiều Integration Test dùng chung 1 container SQL Server (qua `ICollectionFixture`), bạn làm thế nào để các test không phụ thuộc thứ tự và không làm nhiễu dữ liệu của nhau?
- **Trả lời của bạn**:
Dùng test polution mỗi 1 test nên là 1 data khác nhau
- **AI Góp ý**:
  - **Điểm đúng:** Đúng giải pháp **cô lập dữ liệu (data isolation)** — mỗi test tự tạo dữ liệu riêng (`TenantId`, `OrderCode`, `GatewayTransactionId` sinh mới bằng `Guid`/random) để không đụng nhau.
  - **Chỉnh nhẹ thuật ngữ & bổ sung:** *Test pollution* là **tên của lỗi** (test này làm bẩn dữ liệu của test kia), còn giải pháp để **chống** test pollution gồm 2 cách:
    1. **Per-test unique data + scoped assertion (PayFlow đang dùng):** Mỗi test sinh `Guid` riêng và khi assert chỉ lọc đúng theo key của test đó (`CountAsync(x => x.GatewayTransactionId == gatewayTxId)`), tuyệt đối không `COUNT(*)` toàn bảng.
    2. **Reset DB giữa các test (vd dùng thư viện Respawn):** Phù hợp khi test các truy vấn thống kê/báo cáo cần biết chính xác toàn bộ bảng.

---

### Câu 3: Trong bài phá hệ thống SQL Server mất kết nối giữa request webhook, vì sao API bắt buộc phải trả `5xx` thay vì nuốt lỗi trả `200 OK`, và chuyện gì xảy ra nếu SePay gọi lại (retry) sau khi DB hồi phục?
- **Trả lời của bạn**:
Tại vì mất kết nối là lỗi thì nên trả 5xx sau khi phục hồi thì oigj lại trả lời 300
- **AI Góp ý**:
  - **Điểm đúng:** Hiểu đúng khi DB lỗi phải trả `5xx` (`500 Internal Server Error`) để báo hiệu xử lý thất bại.
  - **Chỉnh nhẹ mã HTTP & chốt luồng retry:** Khi DB hồi phục và SePay gọi lại (retry), API xử lý thành công sẽ trả **`200 OK`** (không phải `300` — nhóm `3xx` là Redirect).
  - **Lý do nghiệp vụ sống còn:** Cổng thanh toán (SePay) coi `2xx` là *"bạn đã nhận và lưu tiền an toàn, tôi ngừng retry"*. Nếu API nuốt lỗi DB rồi trả `200 OK`, giao dịch đó sẽ **biến mất vĩnh viễn** (khách đã mất tiền mà đơn không được duyệt). Trả `500` buộc SePay retry sau vài phút; và nhờ thiết kế **Idempotent** (`UNIQUE GatewayTransactionId`), nếu lỡ có lần nào đã commit trước khi rớt mạng, lần retry sau vẫn trả `200 OK` (`Duplicate`) mà không cộng tiền 2 lần.


---

## Tuần 6: EF Core sâu và tối ưu SQL

### Câu 1: N+1 Query là gì, phát hiện thế nào (kể cả khi nhiều request chạy song song), và bẫy `.Include()` nhiều bảng con xử lý ra sao?
- **Trả lời của bạn**:
N + 1 query lấy dữ liệu nhiều lần trong khi đó có thể lấy 1 lần; xem thời gian phản hồi API hoặc dùng EXPLAIN kiểm tra; khi dùng Include trên bảng con sẽ gây nặng nhưng chưa biết cách xử lý và cách tách log theo từng request.
- **AI Góp ý**:
  - **Điểm đúng:** Đúng bản chất N+1 là bắn nhiều query lặp thay vì gộp lại; latency tăng là dấu hiệu đầu tiên.
  - **Phát hiện N+1 & chống trộn log khi nhiều API chạy song song:** `EXPLAIN` từng câu lẻ dễ bỏ lọt vì mỗi câu con rất nhanh (<1ms), N+1 chết ở **số network round-trip** (`1 + N`). ASP.NET Core gắn mỗi request 1 `TraceId` (lưu trong `AsyncLocal<T>` của `ExecutionContext`, tự flow qua `await` sang thread mới) → lọc SQL log (`Executed DbCommand`) theo `TraceId` hoặc xem **OpenTelemetry Waterfall** (nhìn thấy cầu thang 101 span SQL nối đuôi nhau trong cùng 1 trace).
  - **Bẫy `.Include()` nhiều collection con (Cartesian Explosion):** `LEFT JOIN` nhiều bảng con nhân chéo $M \times N$ dòng lặp lại dữ liệu bảng cha qua mạng.
    - **Cách xử lý ưu tiên 1 (đọc API):** Dùng **Projection `.Select(...)` + `.AsNoTracking()`** sang DTO.
    - **Cách xử lý ưu tiên 2 (load entity graph nhiều collection):** Dùng **`.AsSplitQuery()`** để tách thành $1 + k$ câu `SELECT` riêng (không phải N+1). *Đánh đổi:* mất atomic snapshot giữa các câu nếu không bọc transaction `SNAPSHOT`/`REPEATABLE READ`, tăng nhẹ round-trip, và cần `OrderBy` ổn định khi phân trang.

---

### Câu 2: Trong PayFlow, khi nào dùng EF Core, khi nào dùng Dapper? Vì sao Dapper nhanh hơn EF Core ở query đọc/báo cáo nặng?
- **Trả lời của bạn**:
Dapper dành cho xuất báo cáo / truy vấn dữ liệu lớn; N+1 là nguyên nhân gây chậm nặng nhất; EF Core chậm hơn vì còn phải biên dịch sang SQL.
- **AI Góp ý**:
  - **Điểm đúng:** Nhận ra N+1 mới là thủ phạm chính gây chậm, và phân vai Dapper cho báo cáo/đọc dữ liệu lớn.
  - **Bổ sung bản chất kỹ thuật:** EF Core có **Compiled Query Cache** nên chỉ tốn công biên dịch LINQ → SQL ở lần chạy đầu. Dapper nhanh và ít tốn RAM hơn ở query đọc nặng vì:
    1. Dùng `IL Emit` map thẳng `SqlDataReader` → DTO, **không có `ChangeTracker`** (không cấp phát `InternalEntityEntry`, không Identity Map, không Snapshot `OriginalValues` → giảm áp lực GC và tránh `DetectChanges()` $O(N)$).
    2. Toàn quyền viết SQL tối ưu (CTE, Window Functions, `WITH (UPDLOCK, READPAST)`, `OPTION (RECOMPILE)`).
  - **Phân vai trong PayFlow:** **EF Core** cho luồng Ghi (Change Tracking, `RowVersion`, Migrations); **Dapper** cho báo cáo doanh thu / truy vấn đọc nặng.

---

### Câu 3: Vì sao thêm nhiều Index làm chậm thao tác ghi, và làm sao triệt tiêu Key Lookup khi chạy báo cáo doanh thu trên `BankTransactions`?
- **Trả lời của bạn**:
Thêm index làm chậm ghi vì phải sắp xếp lại thứ tự dữ liệu trên cây B-Tree; còn SUM thì nghĩ lấy dữ liệu lên rồi mới SUM để tránh Key Lookup.
- **AI Góp ý**:
  - **Điểm đúng:** Mỗi Non-Clustered Index là một cây B-Tree riêng → mỗi `INSERT`/`UPDATE`/`DELETE` phải cập nhật toàn bộ các cây, dễ gây **Page Split** (8KB page đầy) và tốn đĩa + RAM Buffer Pool.
  - **Chỉnh chỗ hiểu nhầm về Key Lookup:** Kéo dữ liệu từ Clustered Index về để lấy cột `Amount`, `Status` **chính là Key Lookup** (tốn Random I/O & Logical Reads).
  - **Giải pháp chuẩn — Covering Index (`INCLUDE`):** Mở rộng index `(TenantId, TransactionDate)` thành `(TenantId, TransactionDate) INCLUDE (Amount, Status)`. Cột `INCLUDE` chỉ nằm ở **Leaf pages** (không làm phình chiều cao cây), giúp SQL Server **Index Seek** và `SUM(Amount)` ngay tại Non-Clustered Index với **0 Key Lookup**.

---

### Câu 4: `OFFSET 90000 FETCH NEXT 50` có vấn đề gì, Keyset Pagination giải quyết ra sao và phải đánh đổi điều gì ở UI?
- **Trả lời của bạn**:
Keyset nhảy cóc thẳng tới dòng cần lấy, còn OFFSET phải duyệt qua từng dòng; về UI đoán là không sắp xếp theo ORDER được.
- **AI Góp ý**:
  - **Điểm đúng:** `OFFSET` phải quét và đếm bỏ qua 90.000 dòng ($O(\text{offset})$); Keyset dùng cursor `(lastDate, lastId)` để B-Tree **Index Seek** ($O(\log N)$).
  - **Chỉnh chỗ hiểu nhầm về UI:** Keyset **VẪN có `ORDER BY` bình thường** (và bắt buộc có cột tie-breaker duy nhất như `ORDER BY TransactionDate DESC, Id DESC`). **Đánh đổi thật sự về UI** là **không nhảy thẳng (random jump) tới trang bất kỳ** kiểu `[1] [2] ... [47] [50]` được, mà chỉ dùng cho **Next / Previous** hoặc **Infinite Scroll / Load More**. Bù lại, Keyset tránh được lỗi **lặp/mất dòng** khi có bản ghi mới chèn vào lúc user đang chuyển trang.
