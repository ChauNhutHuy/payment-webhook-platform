# Tuần 4 — Unit Test & Kiến trúc dễ kiểm thử (Testable Architecture)

## 1. Vấn đề nó giải quyết
- Đưa vòng phản hồi khi sửa logic nghiệp vụ từ vài phút (bật DB, gọi Postman) xuống **vài trăm mili-giây** (chạy hoàn toàn trong RAM, không I/O).
- Biến CI từ "chỉ kiểm tra code có compile được không" thành **lưới an toàn bảo vệ quy tắc nghiệp vụ thật** (đủ/thiếu/thừa tiền, hết hạn, thanh toán lặp).

## 2. Bản chất kỹ thuật & Pattern kiến trúc
1. **Rich Domain Model vs Anemic Domain Model:**
   - Đặt toàn bộ invariant nghiệp vụ trong `Order.ApplyPayment(paidAmount, paidAt)` với `private set` thay vì để entity rỗng và nhét `if/else` vào Service.
   - Kết quả: Domain test **không cần bất kỳ mock nào**, đảm bảo không chỗ nào bỏ qua quy tắc thanh toán.
2. **Functional Core, Imperative Shell:**
   - **Functional Core (`PayFlow.Domain`):** `Order`, `OrderCodeParser` hoàn toàn **deterministic** (không `DateTime.UtcNow`, không DB, không mạng). Dùng `DateTimeOffset` để tránh lệch múi giờ.
   - **Imperative Shell (`PayFlow.Application`):** `ProcessBankTransactionHandler` chỉ điều phối I/O qua interface `IOrderRepository`.
3. **Cơ chế xUnit & AAA (Arrange – Act – Assert):**
   - xUnit tạo **instance mới của test class cho từng `[Fact]` / từng dòng `[InlineData]`** → cô lập tuyệt đối trạng thái giữa các test.
   - **Code Coverage (Coverlet):** đo % dòng code (Line) và nhánh rẽ (Branch) đã được chạy qua trong `dotnet test --collect:"XPlat Code Coverage"`.
4. **Ranh giới Mocking (`NSubstitute`):**
   - **NÊN mock:** ranh giới I/O bên ngoài (`IOrderRepository`, `IPaymentGatewayClient`, `INotificationSender`, `TimeProvider`).
   - **KHÔNG NÊN mock:** EF Core `DbContext`/`DbSet` (dùng Integration Test + DB thật ở Tuần 5), Domain Entity thật, hoặc helper nội bộ (gây **over-mocking / brittle test**).

## 3. Nó hỏng theo những cách nào
- **Coverage ảo (Tautological Test):** Đạt 95% line coverage nhưng assertion lỏng lẻo → sửa sai logic (`>` thành `>=`, thiếu check `AlreadyPaid`) test vẫn xanh. Chất lượng thật được kiểm chứng bằng **Mutation Testing** (sửa sai 1 điều kiện → phải có ít nhất 1 test đỏ).
- **Flaky Test & Bug nghiệp vụ do `DateTime.UtcNow`:** Gọi cứng `DateTime.UtcNow` trong Domain làm không test được mốc biên `paidAt == ExpiresAt` và gây **báo oan đơn hết hạn** khi webhook đến trễ hoặc Reconciler chạy bù.
- **Sai thứ tự State Machine:** Check `Expired` trước `AlreadyPaid` → webhook gửi lặp sau giờ hết hạn sẽ ghi đè đơn đã `Paid` thành `Expired`.

## 4. Dùng ở đâu trong PayFlow & Số liệu đo
- `PayFlow.Domain.Tests`: 18 tests (`OrderTests`, `OrderCodeParserTests`) — **~135 ms**, **84.9% line coverage** (70.3% branch).
- `PayFlow.Application.Tests`: 4 tests (`ProcessBankTransactionHandlerTests`, mock `IOrderRepository` bằng `NSubstitute 6.2.0`, assert bằng `Shouldly 4.3.0`) — **~217 ms**, **80.9% line coverage**.
- CI (`.github/workflows/ci.yml`): thêm `--collect:"XPlat Code Coverage"` và siết `permissions: contents: read` ở cấp workflow.
