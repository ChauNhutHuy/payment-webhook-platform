# Ghi chú Tuần 2: Docker Compose, Cấu hình & Kafka bằng thực nghiệm

## 1. Docker Compose & Network Internals
- **Vì sao container không gọi được container khác qua `localhost`?**
  - Mỗi container chạy trong một **network namespace (`netns`)** riêng → có interface loopback `lo` (`127.0.0.1`) riêng.
  - Gọi `localhost:6379` từ `payflow-api` là gọi chính container `payflow-api` → `Connection refused`.
  - Gọi qua tên service (`redis:6379`, `kafka:9092`): Embedded DNS (`127.0.0.11`) của Docker phân giải tên service thành IP nội bộ trên `user-defined bridge network` và đi qua cặp `veth`.
- **`depends_on` mặc định vs `condition: service_healthy`:**
  - Mặc định chỉ chờ container đích chuyển sang `running` (process vừa start, DB chưa sẵn sàng nhận query).
  - `service_healthy` chờ lệnh `healthcheck` trả exit code `0` rồi mới start service phụ thuộc.
- **Bẫy Volume path với `apache/kafka:3.9.0`:**
  - Đường dẫn lưu dữ liệu mặc định của image `apache/kafka:3.9.0` là `/var/lib/kafka/data`. Nếu mount volume nhầm vào `/tmp/kraft-combined-logs` mà không set `KAFKA_LOG_DIRS`, dữ liệu topic sẽ bị mất khi recreate container.

---

## 2. Kafka KRaft & Bẫy `KAFKA_ADVERTISED_LISTENERS`
- **KRaft:** Thay thế Zookeeper bằng giao thức đồng thuận Raft tích hợp thẳng vào Broker → nhẹ, khởi động nhanh.
- **2 Listener bắt buộc khi chạy Docker + App trên Host (Windows):**
  - `PLAINTEXT://kafka:9092` — cho các container nội bộ Docker (`payflow-api`, `payflow-kafka-ui`).
  - `EXTERNAL://localhost:29092` — cho app chạy trực tiếp trên Windows (`labs/KafkaLab`).

---

## 3. Hành trình 1 message `payment.confirmed`
```
[Producer] ──► [Kafka Broker: Topic -> Partitions (Append-only Log)] ──► [Consumer Group]
```
- **Producer:**
  - Chọn Partition bằng `hash(key) % numPartitions` (`murmur2` ở Java, `CRC32` ở `Confluent.Kafka`/`librdkafka`). Cùng `key = orderId` → cùng Partition → đảm bảo **thứ tự theo đơn hàng**, đồng thời high cardinality tránh **Hot Partition**.
  - Gom batch theo `linger.ms` (mặc định `5 ms` trong `Confluent.Kafka`, `0 ms` trong Java) và `batch.size` — điều kiện nào tới trước thì gửi.
  - `acks=all` + `enable.idempotence=true` (kèm `min.insync.replicas=2` trên cluster production 3 broker) để không mất và không trùng khi Producer retry.
- **Broker:**
  - Mỗi Partition là **append-only commit log** trên đĩa; tốc độ cao nhờ **Sequential Disk I/O**, **OS Page Cache**, và **Zero-copy (`sendfile`)**.
  - Khi giới hạn RAM container Kafka (vd `2 GB`), phải giữ `KAFKA_HEAP_OPTS` khoảng `1 GB` để chừa RAM cho **OS Page Cache**.
- **Consumer & Consumer Group:**
  - **Quy tắc vàng:** 1 Partition chỉ gán cho tối đa **1 Consumer** trong cùng 1 Consumer Group. Số Consumer > số Partition → Consumer dư sẽ `idle`.
  - **Commit TRƯỚC xử lý (*At-most-once*):** crash → **MẤT dữ liệu**.
  - **Commit SAU xử lý (*At-least-once*):** crash trước commit → **TRÙNG lặp** → Consumer bắt buộc **Idempotent** (`ProcessedMessage(ConsumerName, MessageId)`).
  - **Graceful Shutdown vs Hard Crash:** Gọi `consumer.Close()` gửi `LeaveGroup` để rebalance ngay (<1s); crash nóng (kill đột ngột) khiến Broker phải đợi hết `session.timeout.ms` (mặc định `45s`) mới rebalance.
  - **Production pitfall:** Nên tắt `KAFKA_AUTO_CREATE_TOPICS_ENABLE=false` để tránh Kafka tự đẻ topic mới với đúng **1 Partition**.

---

## 4. Số liệu Benchmark thực tế (1.000.000 message, 200B, `acks=all`, `lz4`)
Thực hiện trên 1 Broker KRaft bị ép Linux `cgroups` (`1 CPU, 2 GB RAM` → nâng batch/tài nguyên):

| Kịch bản | Throughput | Avg Latency | p50 | p99 | Max |
| :--- | ---: | ---: | ---: | ---: | ---: |
| 1 Partition (`batch=64KB`, `linger=10ms`) | 34,131 msg/s (6.51 MB/s) | 2,158 ms | 2,107 ms | 4,790 ms | 4,986 ms |
| 3 Partition (`batch=64KB`, `linger=10ms`) | 40,509 msg/s (7.73 MB/s) | 125 ms | 97 ms | 489 ms | 1,381 ms |
| 3 Partition (tăng batch/tài nguyên 3x) | **63,621 msg/s (12.13 MB/s)** | **37.6 ms** | **6 ms** | **200 ms** | **1,001 ms** |

**Bài học rút ra:**
- Nâng từ 1 → 3 Partition trên cùng 1 Broker bị giới hạn 1 CPU chỉ tăng throughput `+18.7%` (đụng trần CPU), nhưng **giảm avg latency 17.3 lần và p99 gần 10 lần** nhờ gỡ tắc nghẽn hàng đợi trên 1 Partition.
- Tăng batch/tài nguyên tiếp tục đẩy throughput lên `+57.1%` (tổng `+86.4%` so với 1P) và hạ `p50` xuống `6 ms` (1 triệu message xong trong ~15.7s).
