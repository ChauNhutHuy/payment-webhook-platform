# Tuần 6 — EF Core sâu và tối ưu SQL (Đang cập nhật)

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

---

## Việc làm tiếp buổi tối (Chặng 6A tiếp + Chặng 6B)
1. Chạy `dotnet test tests/PayFlow.IntegrationTests` kiểm chứng Migration `InitialCreate` chạy xanh trên SQL Server Testcontainer.
2. Viết Integration Test **bài phá hệ thống Lost Update** (2 webhook `TX-1` 100k + `TX-2` 150k bắn `Task.WhenAll` vào cùng 1 đơn `250k`) → quan sát `DbUpdateConcurrencyException` → thêm cơ chế retry concurrency.
3. Chặng 6B:
   - N+1 Query (tạo cố tình & bắt bằng SQL log).
   - Seed 100.000+ giao dịch, phân tích B-Tree Index, Execution Plan, `OFFSET` vs Keyset Pagination.
   - Báo cáo doanh thu theo ngày/tháng: EF Core vs Dapper, ghi bảng benchmark trước/sau vào `README.md`.
   - Chốt 3 câu hỏi phỏng vấn Tuần 6 vào `IV_QA.md`.
