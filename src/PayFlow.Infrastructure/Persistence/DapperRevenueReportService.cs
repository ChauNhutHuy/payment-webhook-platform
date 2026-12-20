using Dapper;
using Microsoft.Data.SqlClient;
using PayFlow.Application.Abstractions;
using PayFlow.Domain.Enums;

namespace PayFlow.Infrastructure.Persistence;

public sealed class DapperRevenueReportService(string connectionString) : IRevenueReportService
{
    public async Task<IReadOnlyList<DailyRevenueItem>> GetDailyRevenueAsync(
        Guid tenantId,
        DateTimeOffset fromInclusive,
        DateTimeOffset toExclusive,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                CAST(TransactionDate AS DATE) AS [Date],
                SUM(Amount) AS TotalRevenue,
                COUNT(1) AS TransactionCount
            FROM BankTransactions
            WHERE TenantId = @TenantId
              AND Status = @Status
              AND TransactionDate >= @From
              AND TransactionDate < @To
            GROUP BY CAST(TransactionDate AS DATE)
            ORDER BY [Date];
            """;

        await using var connection = new SqlConnection(connectionString);
        var command = new CommandDefinition(
            sql,
            new
            {
                TenantId = tenantId,
                Status = (int)BankTransactionStatus.Matched,
                From = fromInclusive,
                To = toExclusive
            },
            cancellationToken: cancellationToken);

        var rows = await connection.QueryAsync<DailyRow>(command);

        return rows
            .Select(r => new DailyRevenueItem(
                DateOnly.FromDateTime(r.Date),
                r.TotalRevenue,
                r.TransactionCount))
            .ToList();
    }

    public async Task<IReadOnlyList<MonthlyRevenueItem>> GetMonthlyRevenueAsync(
        Guid tenantId,
        DateTimeOffset fromInclusive,
        DateTimeOffset toExclusive,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                YEAR(TransactionDate) AS [Year],
                MONTH(TransactionDate) AS [Month],
                SUM(Amount) AS TotalRevenue,
                COUNT(1) AS TransactionCount
            FROM BankTransactions
            WHERE TenantId = @TenantId
              AND Status = @Status
              AND TransactionDate >= @From
              AND TransactionDate < @To
            GROUP BY YEAR(TransactionDate), MONTH(TransactionDate)
            ORDER BY [Year], [Month];
            """;

        await using var connection = new SqlConnection(connectionString);
        var command = new CommandDefinition(
            sql,
            new
            {
                TenantId = tenantId,
                Status = (int)BankTransactionStatus.Matched,
                From = fromInclusive,
                To = toExclusive
            },
            cancellationToken: cancellationToken);

        var rows = await connection.QueryAsync<MonthlyRevenueItem>(command);
        return rows.ToList();
    }

    private sealed record DailyRow(DateTime Date, decimal TotalRevenue, int TransactionCount);
}
