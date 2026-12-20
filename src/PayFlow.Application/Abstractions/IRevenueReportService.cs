namespace PayFlow.Application.Abstractions;

public sealed record DailyRevenueItem(
    DateOnly Date,
    decimal TotalRevenue,
    int TransactionCount);

public sealed record MonthlyRevenueItem(
    int Year,
    int Month,
    decimal TotalRevenue,
    int TransactionCount);

public interface IRevenueReportService
{
    Task<IReadOnlyList<DailyRevenueItem>> GetDailyRevenueAsync(
        Guid tenantId,
        DateTimeOffset fromInclusive,
        DateTimeOffset toExclusive,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MonthlyRevenueItem>> GetMonthlyRevenueAsync(
        Guid tenantId,
        DateTimeOffset fromInclusive,
        DateTimeOffset toExclusive,
        CancellationToken cancellationToken = default);
}
