# Tiến độ học tập PayFlow

## Tuần hiện tại: Tuần 4 — Unit test (Vừa hoàn thành Tuần 3)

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
- [x] Quy ước nhánh (`main`, `develop`, `feature/*`), quy ước commit, mở PR #1 và merge vào `main`.
- [x] Workflow `.github/workflows/ci.yml`: restore, build, test, cache NuGet, build Docker image và push lên GHCR khi push vào `main`.
- [ ] Bật Branch Protection cho `main` + thêm Badge CI vào `README.md` + bài phá hệ thống trên PR *(người học đã nắm cách làm, tự hoàn thiện thêm trên GitHub)*.
- [x] Hiểu bản chất Workflow/Job/Step (ephemeral runner VM), phân biệt CI/CD, bảo mật secret, rủi ro cache và chốt 3 câu hỏi phỏng vấn Tuần 3.

## Chỗ chưa hiểu (hỏi lại buổi sau)
*(Chưa có)*

## Nhật ký buổi học
- **24/11/2026**: Buổi 0 — Khởi động lộ trình, làm rõ bài toán PayFlow và bắt đầu Tuần 0.
- **27/11/2026**: Buổi 1 — Dựng xong khung solution .NET 10, học sâu cơ chế Docker (Image vs Container, Registry, Layer Cache, Volume, Non-root & cổng 8080), viết `Dockerfile` multi-stage + `GET /health` + `.dockerignore`, và chạy test thực nghiệm Volume với Redis.
- **29/11/2026**: Buổi 2A — Ôn tập bản chất Docker dưới OS (`namespaces`, `cgroups`, UnionFS/overlay2) và lưu vào `NOTES/week-01-docker-internals.md`; hiểu cơ chế `user-defined bridge network`, Linux Bridge, `veth`, Embedded DNS `127.0.0.11`; tạo `.env`, `.env.example`, `docker-compose.yml` chạy `api` + `sqlserver` + `mongodb` + `redis` (`Healthy`, `/health` trả `200`). Bắt đầu lý thuyết Chặng 2B (Kafka).
- **06/12/2026**: Buổi 2B — Hoàn thành Tuần 2: hiểu sâu hành trình 1 message trong Kafka (Producer hash/batch/acks/idempotence, Broker append-only log/ISR/Page Cache, Consumer Group/Offset/Rebalance/session.timeout.ms); thêm Kafka KRaft + Kafka UI vào `docker-compose.yml`; code `labs/KafkaLab` (`Confluent.Kafka`) và chạy đủ bài phá hệ thống + benchmark 1 triệu message (`1P` 34k msg/s p99 4.8s → `3P` 40.5k msg/s p99 489ms → tuned 63.6k msg/s p50 6ms); chốt 6 câu hỏi phỏng vấn Tuần 0 & Tuần 2 trong `INTERVIEW_QA.md` và lưu ghi chú vào `NOTES/week-02-compose-and-kafka.md`.
- **08/12/2026**: Buổi 3 — Hoàn thành Tuần 3: thiết lập Git flow (`main`, `develop`, `feature/ci-pipeline`), viết `.github/workflows/ci.yml` (2 job `build-and-test` + `docker` với cache NuGet, Buildx `type=gha`, chỉ login & push GHCR khi push vào `main`); nắm bản chất Workflow/Job/Step trên ephemeral runner VM; chốt 3 câu hỏi phỏng vấn Tuần 3 (CI vs CD, secret trong Git, rủi ro cache) vào `INTERVIEW_QA.md` và lưu ghi chú vào `NOTES/week-03-git-flow-and-ci-cd.md`.
