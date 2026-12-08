# Ghi chú Tuần 3: Git Flow & CI/CD với GitHub Actions

## 1. Kiến trúc thực thi của GitHub Actions
```text
Workflow (.github/workflows/ci.yml)
 ├── Job 1: build-and-test  ──► Ephemeral Runner VM #1 (ubuntu-latest)
 │    └── Steps (chạy tuần tự, dùng chung ổ đĩa của VM #1)
 └── Job 2: docker (needs: build-and-test) ──► Ephemeral Runner VM #2
      └── Steps (ổ đĩa trống → phải actions/checkout@v4 lại từ đầu)
```
- **Job ≠ Background Job (.NET):** Mỗi Job là một **máy ảo tạm thời (ephemeral runner VM)** độc lập, chạy xong là hủy.
- Các Job mặc định chạy **song song** và **cách ly hoàn toàn** (không thấy file của nhau trừ khi dùng `upload-artifact` / `download-artifact`). Dùng `needs:` để tạo thứ tự phụ thuộc (DAG).
- Các Step trong cùng 1 Job chạy **tuần tự** trên cùng 1 VM và dùng chung filesystem; 1 Step fail thì cả Job dừng và fail.

---

## 2. Cấu trúc pipeline `PayFlow CI` (`.github/workflows/ci.yml`)
- **Trigger (`on:`):** Chạy trên `push` và `pull_request` vào `main`, `develop`. Với PR, GitHub chạy trên merge commit giả lập để kiểm tra trước khi merge.
- **Job `build-and-test`:**
  - `actions/cache@v4` cache `~/.nuget/packages` theo key `${{ runner.os }}-nuget-${{ hashFiles('**/*.csproj') }}` + fallback `restore-keys`. Sửa `.cs` không đổi `.csproj` → **cache hit**.
  - Tách riêng `dotnet restore`, `dotnet build --no-restore -c Release`, `dotnet test --no-build -c Release` để tránh lặp việc và khoanh vùng lỗi nhanh.
- **Job `docker` (`needs: build-and-test`):**
  - `permissions: contents: read, packages: write` — nguyên tắc **least privilege** cho `secrets.GITHUB_TOKEN`.
  - **Phân tách PR vs `main`:**
    - Trên **PR**: vẫn build Docker image để kiểm tra `Dockerfile`, nhưng **skip** bước login và đặt `push: false` (không đẩy image rác lên GHCR).
    - Khi **push vào `main`**: login GHCR bằng `GITHUB_TOKEN`, dùng `docker/metadata-action@v5` ép lowercase tên repo + gắn tag `sha-<commit>` và `latest`, sau đó `push: true`.
  - Dùng Buildx + `cache-from: type=gha` / `cache-to: type=gha,mode=max` để giữ Docker multi-stage layer cache giữa các lần chạy trên ephemeral VM.

---

## 3. Phân biệt CI vs CD, Bảo mật Secret & Bẫy Cache
- **CI (Continuous Integration):** Tự động build, lint, chạy test trên mỗi push/PR để phát hiện lỗi tích hợp sớm.
- **Continuous Delivery vs Continuous Deployment:**
  - *Delivery:* Tự động đóng gói artifact/image (như đẩy lên GHCR), sẵn sàng release nhưng deploy lên Production cần phê duyệt/kích hoạt.
  - *Deployment:* Tự động deploy thẳng lên Production sau khi pass pipeline (kèm health check & rollback).
- **Bảo mật Secret:**
  - Không bao giờ hardcode secret trong `.yml` hay code. Dùng `${{ secrets.XXX }}` (GitHub tự mask `***` trong log).
  - Nếu lỡ commit secret lên Git: **chỉ xóa và commit lại là KHÔNG an toàn** vì lịch sử Git vẫn còn lưu. Phải **Revoke/Rotate key ngay lập tức**.
- **Rủi ro của Cache trong CI:**
  - *Stale cache:* Key không gắn với file định nghĩa/lock → dùng nhầm dependency cũ.
  - *Cache eviction:* Giới hạn dung lượng (10 GB/repo trên GitHub Actions), cache Docker `mode=max` phình to có thể đẩy bay cache khác.
  - *Cache poisoning:* Phải cô lập quyền ghi cache giữa PR và nhánh `main`.
  - *Phản tác dụng:* Cache thư mục quá lớn nhưng đổi liên tục → tốn thời gian upload/download hơn build lại.

---

## 4. Gợi ý cải tiến nhỏ cho `ci.yml` sau này
- Thêm `concurrency` để hủy run cũ nếu push nhiều commit liên tiếp trên cùng 1 PR (tiết kiệm phút chạy CI).
- Bật **Branch Protection** trên `main` yêu cầu status check `build-and-test` và `docker` xanh mới cho merge.
