using Confluent.Kafka;

const string BootstrapServers = "localhost:29092"; // TODO 1: App chạy trên Windows, gọi Kafka qua cổng nào?
const string Topic = "payment.confirmed";

var mode = args.FirstOrDefault() ?? "producer";

if (mode == "producer")
{
    var keyMode = args.Skip(1).FirstOrDefault() ?? "same-key"; // "same-key" hoặc "diff-key"

    var config = new ProducerConfig
    {
        BootstrapServers = BootstrapServers,
        Acks = Acks.All,             // TODO 2: Mức an toàn cao nhất (Leader + toàn bộ ISR)
        EnableIdempotence = true // TODO 3: Chống ghi trùng khi Producer retry
    };

    using var producer = new ProducerBuilder<string, string>(config).Build();

    for (int i = 1; i <= 10; i++)
    {
        var key = keyMode == "same-key" ? "ORDER-101" : $"ORDER-{i}";
        var value = $"{{\"orderId\":\"{key}\",\"seq\":{i},\"amount\":150000}}";

        var result = await producer.ProduceAsync(Topic, new Message<string, string>
        {
            Key = key,
            Value = value
        });

        Console.WriteLine($"[PRODUCED] Key={key,-9} -> Partition={result.Partition.Value}, Offset={result.Offset.Value}");
    }

    producer.Flush(TimeSpan.FromSeconds(5));
}
else if (mode == "consumer")
{
    var consumerName = args.Skip(1).FirstOrDefault() ?? "C1";

    var config = new ConsumerConfig
    {
        BootstrapServers = BootstrapServers,
        GroupId = "payflow-zalo-group",
        AutoOffsetReset = AutoOffsetReset.Earliest,
        EnableAutoCommit = false // TODO 4: Tắt auto-commit để ta tự commit SAU khi xử lý xong
    };

    using var consumer = new ConsumerBuilder<string, string>(config)
        .SetPartitionsAssignedHandler((_, partitions) =>
            Console.WriteLine($"[{consumerName}] === ASSIGNED: {string.Join(", ", partitions.Select(p => $"P{p.Partition.Value}"))} ==="))
        .SetPartitionsRevokedHandler((_, partitions) =>
            Console.WriteLine($"[{consumerName}] === REVOKED:  {string.Join(", ", partitions.Select(p => $"P{p.Partition.Value}"))} ==="))
        .Build();

    consumer.Subscribe(Topic); // TODO 5: Subscribe vào topic nào?
    Console.WriteLine($"[{consumerName}] Đang lắng nghe {Topic}... (Ctrl+C để tắt)");

    while (true)
    {
        var cr = consumer.Consume();
        Console.WriteLine($"[{consumerName}] Đang xử lý: P{cr.Partition.Value} Offset={cr.Offset.Value} Key={cr.Message.Key} Val={cr.Message.Value}");

        // Giả lập gọi Zalo API mất 2 giây (để lát test tắt giữa chừng!)
        Thread.Sleep(2000);

        consumer.Commit(cr); // TODO 6: Gọi lệnh commit offset cho message vừa xử lý xong (gợi ý: consumer.Commit(...))
        Console.WriteLine($"[{consumerName}] Đã COMMIT P{cr.Partition.Value} Offset={cr.Offset.Value}");
    }
}