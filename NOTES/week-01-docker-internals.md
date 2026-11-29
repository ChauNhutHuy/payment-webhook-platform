# Tuần 1: Docker & Bản chất Container bên dưới OS

> Ghi chú tổng hợp từ Buổi 1 (27/11/2026) & buổi ôn tập (29/11/2026). Gắn trực tiếp với `src/PayFlow.Api/Dockerfile` và `.dockerignore`.

---

## 1. Bản chất kỹ thuật theo tài liệu chính thức (Docker / OCI / Linux)

| Khái niệm | Định nghĩa chuẩn | Cơ chế bên dưới (Under the hood) | Ví dụ nhớ nhanh |
| :--- | :--- | :--- | :--- |
| **Docker Image** | Bản mẫu chỉ đọc (**read-only template**) chứa code, runtime, thư viện, biến môi trường và lệnh chạy app. | Gồm nhiều **read-only filesystem layers** xếp chồng + 1 file **manifest/config JSON** (`ENV`, `EXPOSE`, `USER`, `ENTRYPOINT`...). Các image dùng chung base (`aspnet:10.0`) sẽ chia sẻ chung layer trên đĩa. | Công thức & bộ khuôn đóng hộp. |
| **Container** | Một thực thể đang chạy (**runnable instance**) của Image, bị cô lập với host và các container khác. | Là **Image (read-only layers)** + **1 writable layer mỏng trên cùng** + **1 hoặc nhiều Linux process** được cô lập bởi `namespaces` và giới hạn bởi `cgroups` (gắn qua UnionFS như `overlay2`). | Chiếc xe trà sữa đang mở bán. |
| **Layer** | Phần thay đổi filesystem sinh ra từ mỗi chỉ thị (`FROM`, `COPY`, `RUN`...) trong `Dockerfile`. | Mỗi layer là một tập diff được hash nội dung. Đầu vào không đổi → Docker lấy lại từ **layer cache**. | Từng lớp bánh xếp chồng lên nhau. |
| **Volume** | Cơ chế lưu trữ bền vững do Docker quản lý, tách khỏi vòng đời container. | Là thư mục thật trên **filesystem của máy chủ (host)**, được **mount đè** vào một path trong MNT namespace của container (vd `/data` của Redis). Ghi vào `/data` là ghi thẳng xuống đĩa host, bỏ qua writable layer của container. | Két sắt đặt ngoài xe. |

---

## 2. Container cô lập bằng gì? (`namespaces` & `cgroups`)

Container **không phải máy ảo mini**. Trên Linux, container là tiến trình chạy trực tiếp trên **Linux Kernel của Host OS**, được Kernel bọc bởi 2 cơ chế:

1. **Linux Namespaces — Cô lập tầm nhìn (Isolation):**
   - `PID`: bên trong container chỉ thấy process của mình (thường `PID = 1`), không thấy process của host.
   - `NET`: có network interface, IP và bảng port riêng (`8080` của container A không đụng `8080` của container B).
   - `MNT`: cây thư mục `/` tách biệt khỏi host.
   - `UTS / IPC / User`: tách hostname, bộ nhớ chia sẻ và ánh xạ UID/GID.
2. **Linux cgroups (Control Groups) — Giới hạn tài nguyên (Resource Limiting):**
   - Siết trần **CPU, RAM, Disk I/O** mà container được phép tiêu thụ.
   - Nếu vượt trần RAM đã cấp, Linux Kernel **OOM Killer** sẽ giết process ngay lập tức (`Exit Code 137` - OOMKilled).

> **Lưu ý trên Windows / macOS:** Do Windows/macOS không có Linux Kernel gốc, Docker Desktop chạy một **Linux VM siêu nhẹ** ngầm bên dưới (trên Windows là WSL 2 hoặc Hyper-V). Mọi container chạy trên **Linux Kernel bên trong VM đó**.

### Tại sao chạy VM rồi vẫn cài thêm Docker?
- **VM** giải quyết bài toán **chia hạ tầng/phần cứng** (tạo máy chủ riêng, cô lập hoàn toàn ở mức Kernel).
- **Docker** giải quyết bài toán **đóng gói & vận hành ứng dụng**:
  1. Một VM chạy nhiều service khác runtime/thư viện mà không xung đột.
  2. Đóng gói một Image duy nhất chạy giống hệt từ máy dev → staging → prod.
  3. Deploy, rollback và scale cực nhanh (tính bằng giây).

---

## 3. Áp dụng thực tế trong PayFlow (`Dockerfile` & `.dockerignore`)

Tham chiếu: `src/PayFlow.Api/Dockerfile` và `.dockerignore`.

1. **Multi-stage build (`sdk:10.0` → `aspnet:10.0`):**
   - Stage `build` dùng `mcr.microsoft.com/dotnet/sdk:10.0` để `dotnet restore` và `dotnet publish`.
   - Stage `final` dùng `mcr.microsoft.com/dotnet/aspnet:10.0` chỉ chép `/app/publish` sang. Không mang SDK hay source `.cs` vào image chạy thật → nhẹ hơn, giảm bề mặt tấn công.
2. **Tối ưu Layer Cache:**
   - Copy riêng các file `.csproj` và chạy `RUN dotnet restore` **trước** khi `COPY src/ src/`.
   - Khi chỉ sửa code C#, các layer trên không đổi → Docker dùng cache bước restore, chỉ chạy lại từ `COPY src/ src/` trở xuống.
   - *Nguyên tắc:* thứ ít đổi đặt trên, thứ hay đổi đặt dưới.
3. **`.dockerignore` (`**/bin/`, `**/obj/`, `.git/`, `.vs/`, `**/.env`):**
   - Không đẩy artifact build từ máy local vào build context (tránh lệch môi trường, làm nặng context, phá cache).
   - Chặn lộ file `.env` chứa secret lọt vào layer của image.
4. **Non-root `USER app` & cổng `8080`:**
   - Image .NET mới có sẵn user không phải root tên `app`. Chạy `USER app` để giảm rủi ro nếu app bị RCE.
   - Non-root user không có quyền bind privileged ports (`< 1024` như `80`), nên lắng nghe ở `EXPOSE 8080`.

---

## 4. Các lỗi hay gặp & Câu trả lời phỏng vấn chốt gọn

### 4 kiểu hỏng thực tế
1. **Không gắn Volume cho DB/Redis:** Chạy bình thường cho đến khi xóa/tạo lại container → writable layer bị xóa theo container → **mất sạch dữ liệu**.
2. **Đặt `COPY . .` trước `dotnet restore`:** Sửa 1 dòng code là mất cache, CI/CD tải lại toàn bộ NuGet mỗi lần build.
3. **Thiếu `.dockerignore` hoặc lọt `.env`:** Secret nằm kẹt trong lịch sử layer của image (dù layer sau có chạy `rm` thì layer trước vẫn còn).
4. **Dùng `USER app` nhưng cấu hình bind port `80` hoặc ghi vào thư mục chỉ root có quyền:** Container crash ngay lúc start (`Permission denied`).

### Câu chốt phỏng vấn (30 giây)
> *"Trên Linux, container không phải máy ảo mini mà là một hoặc một nhóm process chạy trực tiếp trên Kernel của Host OS, được cô lập bằng **Linux Namespaces** (PID, network, mount...) và giới hạn tài nguyên bằng **cgroups**. Docker Image gồm các **read-only layers** xếp chồng qua UnionFS; khi chạy thành Container sẽ có thêm một **writable layer** tạm trên cùng. Xóa container là writable layer mất, nên dữ liệu bền vững (DB, Redis) phải mount **Volume** từ filesystem của host vào."*
