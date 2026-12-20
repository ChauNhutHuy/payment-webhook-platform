# Tuần 6 — EF Core sâu và tối ưu SQL (Hoàn thành)

## Phần 1 (Chặng 6A): Change Tracking, Isolation Level, Concurrency (`RowVersion`) & Migrations

### 1. Vấn đề cần giải quyết: Lost Update
- Ở Tuần 5, `UNIQUE INDEX` trên `BankTransactions.GatewayTransactionId` chống được **cùng 1 webhook gửi lặp**.
- Nhưng nếu khách chuyển khoản **2 lần sát nhau** cho cùng 1 đơn hàng (`TX-01` 100k và `TX-02` 150k cho đơn `PF8888` giá 250k), 2 webhook có 2 `GatewayTransactionId` khác nhau → `UNIQUE INDEX` không chặn.
- Nếu 2 request cùng đọc `PaidAmount = 0` rồi lần lượt `UPDATE` (`100k` rồi `150k`), kết quả `Orders.PaidAmount` chỉ còn `150k` (ghi đè mất `100k`) dù bảng `BankTransactions` có đủ 2 giao dịch → **Lost Update**.

### 2. Bản chất kỹ thuật: SQL Server `READ COMMITTED` Locking
| Thao tác | Loại khóa | Tương thích | Thời gian giữ khóa |
|---|---|---|---|
| `SELECT` (Đọc) | Shared Lock (`S`) | `S` + `S` đọc chung được; bị chặn bởi `X` | **Nhả ngay** sau khi đọc xong dòng đó |
| `INSERT/UPDATE/DELETE` (Ghi) | Exclusive Lock (`X`) | Chặn cả `S` lẫn `X` của transaction khác | **Giữ tới hết transaction** (`COMMIT`/`ROLLBACK`) |

- Vì `S` lock không giữ tới cuối transaction (và `S` không chặn `S`), Request A và B cùng đọc được `PaidAmount = 0`. Khi ghi, B có đợi A `COMMIT` rồi mới lấy được `X` lock, nhưng B vẫn mang giá trị cũ `0 + 150k` vào ghi đè lên `100k` của A.
- *(Lưu ý: khi bật `READ_COMMITTED_SNAPSHOT ON` / RCSI — mặc định trên Azure SQL — `SELECT` đọc row version từ `tempdb` không cần `S` lock để reader và writer không chặn nhau, nhưng Lost Update vẫn xảy ra y hệt).*

### 3. Cơ chế EF Core Change Tracking & Optimistic Concurrency (`RowVersion`)
- **Change Tracking**: mặc định EF Core lưu `OriginalValues` snapshot trong RAM để `DetectChanges()` sinh câu `UPDATE` khi gọi `SaveChangesAsync()`. Với query chỉ đọc (tra cứu, báo cáo), luôn dùng `.AsNoTracking()` để giảm RAM và CPU (GC).
- **Cấu hình `RowVersion`** trên `Order`:
  - Domain: `public byte[] RowVersion { get; private set; } = [];`
  - Fluent API: `entity.Property(x => x.RowVersion).IsRowVersion();` (KHÔNG đánh index lên `RowVersion` vì không query theo nó và sẽ gây write amplification mỗi lần update).
  - `.IsRowVersion()` làm 3 việc: map SQL `rowversion` (8-byte tự tăng ở storage engine), `ValueGeneratedOnAddOrUpdate()`, và `IsConcurrencyToken()`.
- **Cơ chế `DbUpdateConcurrencyException`**:
  1. EF Core sinh câu `UPDATE`:
     ```sql
     UPDATE [Orders]
     SET [PaidAmount] = @p0, [Status] = @p1
     OUTPUT INSERTED.[RowVersion]
     WHERE [Id] = @p2 AND [RowVersion] = @p3; -- @p3 = OriginalValue lúc SELECT
     ```
  2. Request A vào trước: khớp `@p3`, SQL Server update dòng, tự tăng `RowVersion`, trả `1 row affected` → `COMMIT`.
  3. Request B vào sau: `RowVersion` trong DB đã đổi → `WHERE` không khớp → SQL Server **không ném lỗi SQL**, chỉ trả `0 rows affected`.
  4. EF Core kỳ vọng `1` nhưng nhận `0` → **tự động `ROLLBACK` toàn bộ transaction** (hủy cả `INSERT BankTransaction` lẫn `UPDATE Order`) và ném **`DbUpdateConcurrencyException`**.
  5. Ứng dụng bắt `DbUpdateConcurrencyException` và retry (tối đa ~3 lần) với trạng thái mới nhất từ DB để trả `200 OK` mượt mà.

### 4. Đánh đổi: Optimistic (`RowVersion`) vs Pessimistic (`UPDLOCK`)
- **Optimistic (`RowVersion`)**: không giữ lock lúc đọc, throughput cao khi xung đột hiếm/vừa (đơn hàng PayFlow). Nhược điểm: contention quá cao gây retry storm.
- **Pessimistic (`WITH (UPDLOCK, ROWLOCK)`)**: khóa row ngay lúc `SELECT` tới hết transaction. Dùng khi contention cực cao trên cùng row (ví hot, Outbox worker tranh bản ghi). Nhược điểm: lock contention, blocking, deadlock.

### 5. EF Core Migrations vs `EnsureCreatedAsync()`
- `EnsureCreatedAsync()` chỉ tạo DB mới nếu trống, không tiến hóa schema được và không tương thích `__EFMigrationsHistory` → không dùng cho Production.
- Dùng `dotnet ef migrations add` + `MigrateAsync()` (hoặc xuất SQL script cho DBA) để quản lý version schema rõ ràng.

### 6. Bài phá hệ thống Lost Update & 2 cái bẫy Change Tracker khi Retry
- **Kịch bản test (`SePayWebhookTests.PostWebhook_MultiplePartialPaymentsSentConcurrently_AccumulatesAllWithoutLostUpdate`):**
  - Tạo 1 `Order` giá `250_000m`, bắn song song **5 webhook khác `GatewayTransactionId`** (`5 x 50_000m`) bằng `Task.WhenAll`.
  - **Trước khi thêm retry:** 1 request về đích trước (`200 OK`, tăng `RowVersion`), **4 request còn lại nổ `DbUpdateConcurrencyException`** (`expected to affect 1 row(s), but actually affected 0 row(s)`) → trả `500 InternalServerError`. `RowVersion` đã chặn đứng Lost Update thành công!
- **2 cái bẫy nếu retry trên cùng `DbContext` mà KHÔNG gọi `dbContext.ChangeTracker.Clear()`:**
  1. **Stale Entity (Identity Map):** `GetByCodeAsync()` gọi lại SQL nhưng EF Core thấy `Order(Id)` đã có trong RAM → vứt kết quả mới từ DB, trả lại đúng object `Order` bẩn cũ (`PaidAmount` cộng dồn sai + `RowVersion` cũ → retry tiếp vẫn nổ).
  2. **Duplicate `Added` Entity:** `BankTransaction` của lần thử 1 vẫn ở trạng thái `Added` trong Change Tracker → lần thử 2 thêm 1 `BankTransaction` nữa → `SaveChangesAsync()` bắn 2 câu `INSERT` trùng `GatewayTransactionId` → nổ `UNIQUE INDEX`.
- **Cách xử lý chuẩn Clean Architecture:**
  - `OrderConcurrencyConflictException` (tầng `Application`): bọc lỗi với `OrderId` và thông báo rõ `RowVersion mismatch`.
  - `EfOrderRepository.SaveChangesAsync` (tầng `Infrastructure`): bắt `DbUpdateConcurrencyException` (đặt **trước** `DbUpdateException`), lấy `OrderId`, gọi **`dbContext.ChangeTracker.Clear()`**, rồi ném `OrderConcurrencyConflictException`.
  - `ProcessBankTransactionHandler`: vòng lặp `MaxConcurrencyRetries = 6`, delay jitter ngắn (`10–40ms`) + structured log `LogWarning` mỗi lần retry (`OrderId`, `GatewayTxId`, `attempt/maxRetries`, `delayMs`), `LogError` và rethrow nếu hết lượt retry.
- **Kết quả thực nghiệm (đọc từ log SQL thật):**
  - Vòng 1: 1 request thắng, 4 request retry (`attempt 1/6`).
  - Vòng 2: 1 thắng, 3 retry (`attempt 2/6`) → Vòng 3: 1 thắng, 2 retry → Vòng 4: 1 thắng, 1 retry (`attempt 4/6`) → Vòng 5: request cuối cùng thắng (`PaidAmount = 250_000m`, `Status = Paid`).
  - Tổng: **5/5 trả `200 OK`**, đủ 5 `BankTransactions`, **0 Lost Update**.
  - *Bài học:* Với $N$ request đụng cùng 1 dòng một lúc, Optimistic retry tốn tối đa $O(N^2)$ lần thử (retry storm nếu contention cực cao → lúc đó phải chuyển sang Pessimistic Lock `WITH (UPDLOCK, ROWLOCK)`).
- **Mẹo soi SQL EF Core khi test:** `dotnet test ... --logger "console;verbosity=detailed"` (có thể pipe `| Tee-Object -FilePath test.log` để xuất file đọc).

---

## Phần 2 (Chặng 6B): SARGable, N+1, `AsSplitQuery`, Index/Covering Index, Pagination & EF Core vs Dapper

1. **SARGable & B-Tree Index:**
   - Không bọc hàm lên cột trong `WHERE` (`YEAR(TransactionDate) = 2026` → non-SARGable, mất Index Seek, sai Cardinality Estimation).
   - Luôn chuyển phép tính sang tham số bằng **half-open range**: `TransactionDate >= @From AND TransactionDate < @To`.
2. **N+1 Query & Chống trộn log khi nhiều API chạy song song:**
   - N+1 là `1 + N` round-trip DB; `EXPLAIN` từng câu lẻ không thấy vì mỗi câu con rất nhanh.
   - ASP.NET Core gắn mỗi request 1 `TraceId` qua **`AsyncLocal<T>`** trong `ExecutionContext` (tự flow qua `await` sang thread khác) → lọc SQL log (`Executed DbCommand`) theo `TraceId` hoặc xem **OpenTelemetry Waterfall** để thấy ngay cầu thang `N + 1` span.
   - Sửa bằng **Projection `.Select(...)` + `.AsNoTracking()`** (ưu tiên 1 cho query đọc).
3. **Cartesian Explosion & `.AsSplitQuery()`:**
   - `.Include()` nhiều collection con sinh `LEFT JOIN` nhân chéo $M \times N$ dòng lặp lại dữ liệu cha.
   - `.AsSplitQuery()` tách thành $1 + k$ câu `SELECT` độc lập (không phải N+1), rồi EF Core ghép (`fix-up`) trong RAM.
   - *Đánh đổi:* Không atomic snapshot giữa các câu (nếu không bọc `SNAPSHOT`/`REPEATABLE READ`), tăng nhẹ round-trip, bắt buộc có `OrderBy` duy nhất khi phân trang.
4. **B-Tree Index, Key Lookup & Covering Index (`INCLUDE`):**
   - `Clustered Index` (PK, 1 cái/bảng, Leaf chứa cả dòng) vs `Non-Clustered Index` (Leaf chứa key + con trỏ về Clustered).
   - **Key Lookup:** Non-Clustered Index thiếu cột cần `SELECT`/`WHERE` → phải quay về Clustered Index tra từng dòng.
   - **Covering Index:** `(TenantId, TransactionDate) INCLUDE (Amount, Status)` — cột `INCLUDE` chỉ lưu ở Leaf pages → Index Seek & `SUM(Amount)` trực tiếp với **0 Key Lookup**.
   - **Đánh đổi:** Tăng tốc đọc, làm chậm ghi (`INSERT`/`UPDATE`/`DELETE`, Page Split), tốn RAM Buffer Pool & đĩa.
5. **`OFFSET` lớn vs Keyset Pagination:**
   - `OFFSET 90000 FETCH NEXT 50` vẫn phải quét & bỏ 90.000 dòng ($O(\text{offset})$) và dễ lặp/mất dòng khi có `INSERT` mới.
   - Keyset dùng cursor `(lastDate, lastId)` + `ORDER BY TransactionDate DESC, Id DESC` để Index Seek ($O(\log N)$); đánh đổi là UI không random jump trang bất kỳ được (chỉ Next/Prev hoặc Infinite Scroll).
6. **EF Core vs Dapper trong PayFlow:**
   - **EF Core** cho luồng Ghi (Change Tracking, `RowVersion`, Migrations) — đã implement `EfRevenueReportService`.
   - **Dapper** cho luồng Đọc/Báo cáo nặng (map thẳng `SqlDataReader` → DTO qua `IL Emit`, không `ChangeTracker`, toàn quyền viết SQL tối ưu) — đã implement `DapperRevenueReportService`.
