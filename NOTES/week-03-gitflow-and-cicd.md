# Tuần 3 — Git Flow & CI/CD với GitHub Actions

## 1. Vấn đề nó giải quyết
- Loại bỏ hội chứng *"works on my machine"*: mọi commit/PR đều được kiểm chứng trên một **ephemeral runner** (VM Linux trắng tinh, chạy xong là hủy).
- Ngăn code lỗi build, test fail hoặc hỏng `Dockerfile` lọt vào `main` bằng cách kết hợp **CI Pipeline + Branch Protection Ruleset**.
- Tự động đóng gói và phát hành Docker image nhất quán lên **GHCR (`ghcr.io`)**.

## 2. Cơ chế hoạt động (Hành trình 1 PR qua CI/CD)
1. **Trigger:** GitHub bắt sự kiện `pull_request` / `push` trên `main`, `develop` và đọc `.github/workflows/ci.yml`.
2. **Job `build-and-test` (`ubuntu-latest`):**
   - `actions/checkout@v4` kéo source code.
   - `actions/setup-dotnet@v4` cài .NET 10 SDK.
   - `actions/cache@v4` khôi phục `~/.nuget/packages` theo cache key `${{ runner.os }}-nuget-${{ hashFiles('**/*.csproj') }}` (kèm `restore-keys` fallback). Cache Hit giúp bước `Cache NuGet` chỉ còn ~2s và `Post Cache` 0s.
   - `dotnet restore` → `dotnet build --no-restore -c Release` → `dotnet test --no-build -c Release` trên `PayFlow.slnx`.
3. **Job `docker` (`needs: build-and-test`):**
   - Chỉ chạy nếu `build-and-test` trả exit code `0` (fail-fast: test đỏ thì skip build Docker để tiết kiệm thời gian & quota).
   - Dùng `docker/setup-buildx-action@v3` + cache layer `type=gha`.
   - Bước `docker/login-action@v3` và `push: true` chỉ chạy khi `github.event_name == 'push' && github.ref == 'refs/heads/main'` — **không bao giờ push image từ PR chưa review**.
   - Dùng `GITHUB_TOKEN` (JWT ngắn hạn tự cấp theo job) với quyền tối thiểu `permissions: contents: read, packages: write`.
   - `docker/metadata-action@v5` tự chuyển tên repo sang chữ thường và gắn tag `sha-...` + `latest`.
4. **Branch Protection Ruleset (`protect-main`):**
   - Chặn trực tiếp ở server GitHub (`GH013: Repository rule violations`) nếu có ai cố `git push` thẳng lên `main`.
   - Khóa nút Merge trên PR cho tới khi cả 2 required checks (`build-and-test`, `docker`) đều xanh.

## 3. Phân biệt CI vs CD & Đánh đổi
- **CI (Continuous Integration):** Tự động tích hợp code liên tục (`restore` → `build` → `test` → `docker build`).
- **Continuous Delivery:** Tự động đóng gói & đẩy artifact đạt chuẩn lên Registry (GHCR), sẵn sàng deploy nhưng bước bấm deploy vẫn có người duyệt.
- **Continuous Deployment:** Tự động deploy thẳng lên production khi CI xanh (sẽ làm ở Tuần 11 trên Azure).
- **Git Flow vs Trunk-Based Development:**
  - *Git Flow (`main`, `develop`, `feature/*`):* Dễ kiểm soát theo đợt release, phổ biến ở nhiều team VN; nhược điểm là nhánh sống lâu dễ merge conflict.
  - *Trunk-Based:* Nhánh ngắn, merge liên tục vào `main` kèm Feature Flag; đòi hỏi bộ test tự động mạnh và CI rất nhanh.
- **GitHub Actions vs GitLab CI:** Bản chất pipeline/runner/cache/registry tương đương; khác cú pháp YAML (`.github/workflows/*.yml` vs `.gitlab-ci.yml`) và tên gọi (PR vs MR, Actions vs Pipelines, Packages vs Container Registry).

## 4. Nó hỏng theo những cách nào (từ bài phá hệ thống)
- **Push thẳng lên `main`:** Bị server GitHub chặn bằng lỗi `GH013` nhờ ruleset `protect-main`.
- **Unit test fail (`Assert.True(false)`):** `build-and-test` đỏ ở `Run tests` → job `docker` tự động bị `Skipped` nhờ `needs:`.
- **Hỏng `Dockerfile`:** `build-and-test` xanh, nhưng `docker` đỏ ở bước `Build and push Docker image`.
- **Lỗi phổ biến khác ngoài thực tế:** lộ secret trong YAML/log; cache bẩn do cache key không gắn hash của `*.csproj`/`packages.lock.json`; quên chặn `push` trên PR làm ghi đè tag `:latest`; có CI nhưng quên bật Branch Protection.

## 5. Dùng ở đâu trong PayFlow & Số liệu đo
- File workflow: `.github/workflows/ci.yml` + Badge CI trên `README.md`.
- Thời gian chạy `build-and-test` khi Cache Hit NuGet: **~38s** (`Cache NuGet`: 2s, `Post Cache`: 0s, `Restore`: 10s, `Build`: 11s, `Test`: 6s).
- Docker image tự động đẩy lên `ghcr.io/chaunhuthuy/payment-webhook-platform` khi merge vào `main`.
