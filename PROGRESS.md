# Tiến độ học tập PayFlow

## Tuần hiện tại: Tuần 7 — Redis và caching

## Checklist Tuần 0
- [ ] Xác định bài toán thực tế & ngành mục tiêu (ghi chép vào `docs/discovery.md`). *(Đã chọn: Sân cầu lông; hiện `docs/discovery.md` đang là bản mẫu Digital Goods từ remote)*
- [ ] Tìm hiểu cơ chế Webhook của cổng thanh toán (SePay/VietQR sandbox).
- [x] Khởi tạo Git repo, cấu hình `.gitignore`, `README.md`. (Đã đẩy lên remote `main`)
- [x] Dựng khung solution Clean Architecture theo chuẩn .NET:
  - `PayFlow.Domain`
  - `PayFlow.Application`
  - `PayFlow.Infrastructure`
  - `PayFlow.Api`
  - `PayFlow.Worker`
  - Các project test tương ứng.
- [x] Verify build solution thành công.

## Checklist Tuần 1
- [x] Viết `Dockerfile` multi-stage cho `PayFlow.Api` (build/runtime, user non-root `app`, port `8080`).
- [x] Tạo `.dockerignore`.
- [x] Endpoint `GET /health` trả 200 (`Healthy`).
- [x] Thực nghiệm Volume với Redis (`payflow_redis_data`) — kiểm chứng mất dữ liệu khi không gắn volume và giữ nguyên dữ liệu khi gắn volume.
- [x] Chạy SQL Server, MongoDB bằng container *(đã dựng chung trong `docker-compose.yml` cùng Redis & API, kiểm chứng `Healthy`)*.

## Checklist Tuần 2
- [x] `docker-compose.yml` dựng `api` + `sqlserver` + `mongodb` + `redis` + healthcheck + `depends_on: service_healthy`.
- [x] Cấu hình môi trường qua `.env` (git-ignored) + `.env.example` và biến môi trường `__` cho .NET.
- [x] Thêm Kafka (KRaft) + Kafka UI vào `docker-compose.yml`.
- [x] Kafka mini-lab (producer/consumer console + bài phá hệ thống + benchmark 1 triệu message).

## Checklist Tuần 3
- [x] Quy ước nhánh (`main`, `develop`, `feature/*`), quy ước commit.
- [x] Workflow `.github/workflows/ci.yml`: restore, build, test, build Docker image, push lên GHCR (`ghcr.io`) khi merge vào `main`.
- [x] Cache NuGet (`hashFiles('**/*.csproj')`) + Cache Docker Buildx (`type=gha`); bật Branch Protection Ruleset (`protect-main`) bắt buộc CI xanh.
- [x] Gắn Badge CI trong `README.md`.
- [x] Bài phá hệ thống CI: chặn `git push` trực tiếp lên `main` (`GH013`), làm fail unit test (skip job `docker`), làm hỏng `Dockerfile`.

## Checklist Tuần 4
- [x] Domain: `Order.ApplyPayment(...)` (đủ/thiếu/thừa tiền, hết hạn, thanh toán lặp) + `OrderCodeParser`.
- [x] Application: `ProcessBankTransactionHandler` + `IOrderRepository`.
- [x] Unit test với xUnit (`Fact`, `Theory`, `InlineData`), `Shouldly`, `NSubstitute` (22 tests xanh, ~350ms).
- [x] Coverlet đo coverage (`Domain` 84.9%, `Application` 80.9%), tích hợp `--collect:"XPlat Code Coverage"` và siết `permissions: contents: read` trong CI.
- [x] Chốt 3 câu hỏi phỏng vấn Tuần 4 trong `IV_QA.md` và ghi note vào `NOTES/week-04-unit-testing.md`.

## Checklist Tuần 5
- [x] `WebApplicationFactory<Program>` chạy API thật trong bộ nhớ (`builder.UseSetting` + `ICollectionFixture` + `IAsyncLifetime`).
- [x] Testcontainers thật cho cả 4 hệ thống: SQL Server 2022, MongoDB 7 (`raw_webhooks`, lọc bỏ secret header), Redis 7 (`webhook:processed:*`), Kafka 7.6.0.
- [x] Integration test webhook hợp lệ (cập nhật `Order` + tạo `BankTransaction` + lưu MongoDB + ghi Redis marker).
- [x] Integration test idempotency: gửi trùng webhook 2 lần tuần tự và song song (`Task.WhenAll`) → chỉ tạo đúng 1 `BankTransaction` nhờ `UNIQUE INDEX` SQL Server (`2601`/`2627`).
- [x] Integration test Kafka: produce/consume `payment.confirmed` + luồng lỗi `notification.requested` → `notification.retry.1` → `notification.dlt` kèm header `x-retry-count` / `x-last-error`.
- [x] Bài phá hệ thống: mất kết nối SQL Server → trả `500` (không false-ack `200`), sai/thiếu API key (`401`), sai định dạng JSON & thiếu trường (`400`).
- [x] Chốt 3 câu hỏi phỏng vấn Tuần 5 trong `IV_QA.md` và ghi note vào `NOTES/week-05-integration-testing.md`.

## Checklist Tuần 6
- [x] Cài `Microsoft.EntityFrameworkCore.Design` (`10.0.6`) + local tool `dotnet-ef` (`10.0.6`), tạo EF Core Migration `InitialCreate` (đủ 3 index: `GatewayTransactionId` UNIQUE, `(TenantId, Code)` UNIQUE, `(TenantId, TransactionDate)`), chuyển `PayFlowWebApplicationFactory` từ `EnsureCreatedAsync()` sang `MigrateAsync()`.
- [x] Thêm Concurrency Token `RowVersion` (`byte[]`, `.IsRowVersion()` → SQL `rowversion`) vào `Order` & `PayFlowDbContext`.
- [x] Chạy Integration Test kiểm chứng Migration + bài phá hệ thống Lost Update (5 webhook khác `GatewayTransactionId` x `50k` bắn song song vào cùng 1 đơn `250k`) → quan sát 4/5 nổ `DbUpdateConcurrencyException`, thêm `OrderConcurrencyConflictException`, `dbContext.ChangeTracker.Clear()` ở `EfOrderRepository`, và vòng retry có jitter + `ILogger` ở `ProcessBankTransactionHandler` (5/5 `200 OK`, `PaidAmount == 250k`).
- [x] Báo cáo doanh thu theo ngày/tháng: viết bằng EF Core (`EfRevenueReportService`) và Dapper (`DapperRevenueReportService`) qua `IRevenueReportService`.
- [x] Chốt 4 câu hỏi phỏng vấn Tuần 6 vào `IV_QA.md` và hoàn thiện `NOTES/week-06-efcore-and-sql-optimization.md`. *(Bỏ qua lab seed 100k dòng theo yêu cầu để chuyển sang Tuần 7)*.

## Checklist Tuần 7
- [ ] Khóa chống xử lý trùng cho webhook: `SET key value NX EX ttl` theo `GatewayTransactionId` + hiểu vì sao vẫn cần `UNIQUE` ở DB.
- [ ] Cache trạng thái đơn cho endpoint tra cứu (`Cache-Aside`); invalidate khi đơn đổi trạng thái.
- [ ] Rate limiting cho API tra cứu (Redis hoặc middleware có sẵn, so sánh).
- [ ] Bài phá hệ thống: tắt Redis giữa chừng (fail-open vs fail-closed) và quan sát cache stampede khi TTL hết đồng loạt.
- [ ] Chốt 3 câu hỏi phỏng vấn Tuần 7 vào `IV_QA.md` và ghi note vào `NOTES/week-07-redis-and-caching.md`.

## Chỗ chưa hiểu (hỏi lại buổi sau)
*(Chưa có)*

## Nhật ký buổi học
- **24/11/2026**: Buổi 0 — Khởi động lộ trình, làm rõ bài toán PayFlow và bắt đầu Tuần 0.
- **27/11/2026**: Buổi 1 — Dựng xong khung solution .NET 10, học sâu cơ chế Docker (Image vs Container, Registry, Layer Cache, Volume, Non-root & cổng 8080), viết `Dockerfile` multi-stage + `GET /health` + `.dockerignore`, và chạy test thực nghiệm Volume với Redis.
- **29/11/2026**: Buổi 2A — Ôn tập bản chất Docker dưới OS (`namespaces`, `cgroups`, UnionFS/overlay2) và lưu vào `NOTES/week-01-docker-internals.md`; hiểu cơ chế `user-defined bridge network`, Linux Bridge, `veth`, Embedded DNS `127.0.0.11`; tạo `.env`, `.env.example`, `docker-compose.yml` chạy `api` + `sqlserver` + `mongodb` + `redis` (`Healthy`, `/health` trả `200`). Bắt đầu lý thuyết Chặng 2B (Kafka).
- **06/12/2026**: Buổi 2B — Hoàn thành Tuần 2: hiểu sâu hành trình 1 message trong Kafka (Producer hash/batch/acks/idempotence, Broker append-only log/ISR/Page Cache, Consumer Group/Offset/Rebalance/session.timeout.ms); thêm Kafka KRaft + Kafka UI vào `docker-compose.yml`; code `labs/KafkaLab` (`Confluent.Kafka`) và chạy đủ bài phá hệ thống + benchmark 1 triệu message (`1P` 34k msg/s p99 4.8s → `3P` 40.5k msg/s p99 489ms → tuned 63.6k msg/s p50 6ms); chốt 6 câu hỏi phỏng vấn Tuần 0 & Tuần 2 trong `INTERVIEW_QA.md` và lưu ghi chú vào `NOTES/week-02-compose-and-kafka.md`.
- **07/12/2026**: Buổi 3 — Hoàn thành Tuần 3 (Git Flow & CI/CD với GitHub Actions): ôn tập & chốt bản chất Docker Compose/Kafka; chạy & verify `.github/workflows/ci.yml` (Cache NuGet hit ~38s, build & push Docker image lên GHCR); bật Branch Protection Ruleset `protect-main`; thực hiện bài phá hệ thống CI (`GH013` chặn push thẳng `main`, fail unit test, hỏng `Dockerfile`); gắn Badge CI vào `README.md` và lưu ghi chú vào `NOTES/week-03-gitflow-and-cicd.md`.
- **07/12/2026**: Buổi 4 — Hoàn thành Tuần 4 (Unit Test & Kiến trúc dễ kiểm thử): nắm rõ Rich Domain Model, Functional Core / Imperative Shell, Code Coverage vs Mutation Testing, ranh giới Mocking (`NSubstitute` + `Shouldly`), và bẫy `DateTime.UtcNow` / thứ tự State Machine trong thanh toán; dựng 22 Unit Test (`Domain` 84.9%, `Application` 80.9%), tích hợp Coverlet + hardening `permissions` vào CI, lưu Q&A vào `IV_QA.md` và ghi chú vào `NOTES/week-04-unit-testing.md`.
- **09/12/2026**: Buổi 5 — Hoàn thành Tuần 5 (Integration Test với `WebApplicationFactory` & Testcontainers): dựng `BankTransaction`, `PayFlowDbContext` (`UNIQUE INDEX` trên `GatewayTransactionId`), `MongoRawWebhookStore` (lọc bỏ secret header), `RedisWebhookMarkerStore`, `KafkaRetryRouter`, và `POST /api/webhooks/sepay`; viết 11 Integration Test chạy trên 4 Testcontainers thật (SQL Server 2022, MongoDB 7, Redis 7, Kafka 7.6.0) gồm idempotency tuần tự & song song (`Task.WhenAll`), luồng Kafka Retry → DLT, và Chaos test mất kết nối DB (tổng 35/35 tests xanh); lưu Q&A vào `IV_QA.md` và ghi chú vào `NOTES/week-05-integration-testing.md`.
- **09/12/2026 (Chiều)**: Buổi 6A (Phần 1) — Bắt đầu Tuần 6 (nhánh `feature/week6-efcore-sql`): học sâu SQL Server `READ COMMITTED` locking (`S` lock nhả ngay sau khi đọc vs `X` lock giữ tới hết transaction, RCSI), lỗi Lost Update khi 2 webhook khác `GatewayTransactionId` cùng cập nhật 1 `Order`, cơ chế EF Core Change Tracking + `RowVersion` (`IsRowVersion()`) & `DbUpdateConcurrencyException` (`rows affected = 0` → rollback), và EF Core Migrations vs `EnsureCreatedAsync()`. Đã thêm `Order.RowVersion`, cài `dotnet-ef` `10.0.6`, sinh migration `InitialCreate`, chuyển test sang `MigrateAsync()`. Tối làm tiếp: chạy test Lost Update + retry concurrency, rồi sang Chặng 6B (N+1, 100k+ seed, Execution Plan, Dapper).
- **10/12/2026**: Buổi 6A (Hoàn thành) — Chạy xanh Integration Tests trên Migration `InitialCreate`; thực hiện bài phá hệ thống Lost Update (`5 x 50k` song song vào 1 đơn `250k`) và quan sát trực tiếp 4/5 request nổ `DbUpdateConcurrencyException` trong log SQL (`--logger "console;verbosity=detailed"`); cài `Microsoft.Extensions.Logging.Abstractions`, tạo `OrderConcurrencyConflictException`, dọn `dbContext.ChangeTracker.Clear()` tránh 2 bẫy (Stale Entity & Duplicate Added Entity), thêm retry jitter + structured logging (`MaxConcurrencyRetries = 6`) trong `ProcessBankTransactionHandler` → test xanh 5/5 `200 OK`, đủ `250k`. Đã đi qua lý thuyết Chặng 6B (N+1, B-Tree Index/Key Lookup/Covering Index, `OFFSET` vs Keyset, EF Core vs Dapper); buổi sau vào thẳng thực hành seed 100k+ & benchmark.
- **11/12/2026**: Buổi 6B (Khởi động & Đào sâu nền tảng) — Ôn & đào sâu bản chất EF Core `ChangeTracker` (`EntityEntry`, Snapshot `OriginalValues` vs `CurrentValues`, `DetectChanges()`, `AsNoTracking()`), phân biệt vai trò `Order` vs `BankTransaction` vs `raw_webhooks`, 3 cách xử lý 2 user sửa 2 cột khác nhau trên cùng 1 dòng (`RowVersion` + 3-Way Merge `GetDatabaseValuesAsync()` trong `catch`, `[ConcurrencyCheck]` và bẫy kiểm tra mọi token trong `WHERE`, `ExecuteUpdateAsync` cho field độc lập), và quy tắc SARGable (`TransactionDate >= @From AND TransactionDate < @To` thay vì bọc hàm trong `WHERE`). Đã cài `Dapper` (`2.1.100`) vào `PayFlow.Infrastructure` và bật `payflow-sqlserver`. Buổi sau vào thẳng code 3 file báo cáo doanh thu (`IRevenueReportService`, EF Core, Dapper), dựng `labs/SqlPerfLab` seed 100k+ dòng & đo Execution Plan.
- **20/12/2026**: Buổi 6B (Hoàn thành Tuần 6 & chuyển sang Tuần 7) — Đào sâu SARGable (B-Tree Seek vs Scan, Cardinality Estimation), EF Core `ChangeTracker` internals (`StateManager`, `InternalEntityEntry`, Identity Map, `DetectChanges()`), cơ chế tách SQL log theo từng request (`AsyncLocal<T>` + `TraceId` / OpenTelemetry Waterfall), Cartesian Explosion & `.AsSplitQuery()`, Covering Index (`INCLUDE`), và `OFFSET` vs Keyset Pagination. Hoàn thiện `IRevenueReportService`, `EfRevenueReportService`, `DapperRevenueReportService`; chốt 4 câu Q&A Tuần 6 vào `IV_QA.md`, hoàn thiện `NOTES/week-06-efcore-and-sql-optimization.md`, push & đồng bộ nhánh, khởi động Tuần 7 (Redis & Caching).
