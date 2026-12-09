# Tuần 5 — Integration Test với `WebApplicationFactory` & Testcontainers

## 1. Vấn đề nó giải quyết
- Unit test (Tuần 4) chỉ kiểm tra từng mảnh rời trong RAM (có mock `IOrderRepository`), nên **không bắt được** lỗi ở ranh giới I/O:
  - Cấu hình `UNIQUE INDEX` / SQL Server error `2601`/`2627` khi 2 webhook trùng đập song song.
  - Dịch LINQ sang T-SQL, mapping EF Core, thứ tự middleware, JSON deserialization, xác thực `X-Api-Key`, đăng ký DI.
  - Hành vi thật của MongoDB (`raw_webhooks`), Redis (`SET EX`), và Kafka (`produce` → `consume` → `retry` → `dlt`).

## 2. Bản chất kỹ thuật & Hành trình của 1 Integration Test
1. **Testcontainers (`IAsyncLifetime` + `ICollectionFixture`):**
   - Gọi Docker Engine API để bật container thật (SQL Server 2022, MongoDB 7, Redis 7, Kafka 7.6.0) gắn vào **ephemeral host port** ngẫu nhiên, kèm container phụ **Ryuk (Resource Reaper)** tự dọn dẹp nếu process test crash.
   - Chia sẻ 1 container cho nhiều test class qua `[CollectionDefinition]` + `ICollectionFixture<T>` để tránh cold-start và nổ RAM; bật song song SQL + Mongo + Redis bằng `Task.WhenAll`.
2. **`WebApplicationFactory<Program>` & Bẫy Minimal Hosting:**
   - Khởi động nguyên `Program.cs` (DI, Routing, Middleware, Auth) ngay trong RAM bằng `TestServer` (không tốn port TCP cho API).
   - **Bẫy thực tế đã gặp:** `ConfigureAppConfiguration` chạy *sau* khi `Program.cs` đọc `builder.Configuration.GetConnectionString("SqlServer")`. Phải dùng `builder.UseSetting(...)` để bơm connection string của Testcontainers vào *trước* `WebApplication.CreateBuilder(args)`, và tách DB riêng (`InitialCatalog = "PayFlowTests"`) thay vì `master`.
3. **Chống trùng 2 lớp (Idempotency) & Bảo mật Audit:**
   - Fast-path `ExistsByGatewayTransactionIdAsync` + lớp bảo vệ cuối cùng **`UNIQUE INDEX (GatewayTransactionId)`** trên SQL Server (`EfOrderRepository` bắt `SqlException` `2601`/`2627` → `DuplicateGatewayTransactionException` → trả `200 OK` `Duplicate` ngay cả dưới race condition `Task.WhenAll`).
   - Lưu raw JSON vào MongoDB `raw_webhooks` nhưng **lọc bỏ `X-Api-Key`, `Authorization`, `Cookie`** trước khi lưu.
4. **Kafka Retry → DLT (`KafkaRetryRouter`):**
   - `EnableAutoCommit = false`; chỉ `consumer.Commit(...)` **sau khi** xử lý xong hoặc đã đẩy thành công sang `notification.retry.1` / `notification.dlt` kèm header `x-retry-count` và `x-last-error` (at-least-once).

## 3. Nó hỏng theo những cách nào (và kết quả Bài phá hệ thống)
- **Test pollution:** Nhiều test dùng chung 1 DB container mà hardcode mã đơn hoặc `COUNT(*)` toàn bảng → chạy lẻ xanh, chạy chung đỏ. **Khắc phục:** mỗi test sinh `Guid` riêng và assert theo đúng key của test đó.
- **Flaky async test (Kafka):** Assert trước khi consumer kịp nhận → phải dùng vòng đọc có timeout (`ConsumeOneWithTimeout` / `TaskCompletionSource` + timeout), không dùng `Task.Delay` mù quáng.
- **Chaos Test — SQL Server mất kết nối giữa request (`DatabaseFailureChaosTests`):**
  - Trỏ `SqlServer` sang port đóng (`Connect Timeout=2`) → API trả **`500 Internal Server Error`** (không nuốt lỗi trả `200 OK` giả). Nhờ đó SePay sẽ retry lại khi DB hồi phục và đơn vẫn được xử lý nhất quán.

## 4. Dùng ở đâu trong PayFlow & Số liệu đo
- `PayFlow.Domain.Tests`: 18 passed (47 ms)
- `PayFlow.Application.Tests`: 6 passed (82 ms) — thêm 2 test idempotency (`Duplicate` fast-path + concurrent `DuplicateGatewayTransactionException`)
- `PayFlow.IntegrationTests`: **11 passed** (~22s tổng cộng cho cả **4 container thật**: SQL Server, MongoDB, Redis, Kafka):
  - `SePayWebhookTests` (8 tests: SQL+Mongo+Redis happy path, duplicate tuần tự, duplicate song song `Task.WhenAll`, 3 case `401`, thiếu trường `400`, JSON hỏng `400`).
  - `KafkaRetryDltTests` (2 tests: `payment.confirmed` happy path, `notification.requested` → `notification.retry.1` → `notification.dlt`).
  - `DatabaseFailureChaosTests` (1 test: SQL Server unreachable → `500`).
