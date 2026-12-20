using Microsoft.EntityFrameworkCore;
using PayFlow.Application.Abstractions;
using PayFlow.Domain.Enums;

namespace PayFlow.Infrastructure.Persistence;

public sealed class EfRevenueReportService(PayFlowDbContext dbContext) : IRevenueReportService
{
    public async Task<IReadOnlyList<DailyRevenueItem>> GetDailyRevenueAsync(
        Guid tenantId,
        DateTimeOffset fromInclusive,
        DateTimeOffset toExclusive,
        CancellationToken cancellationToken = default)
    {
        var rows = await dbContext.BankTransactions
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId
                && x.Status == BankTransactionStatus.Matched
                && x.TransactionDate >= fromInclusive
                && x.TransactionDate < toExclusive)
            .GroupBy(x => new
            {
                x.TransactionDate.Year,
                x.TransactionDate.Month,
                x.TransactionDate.Day
            })
            .Select(g => new
            {
                g.Key.Year,
                g.Key.Month,
                g.Key.Day,
                TotalRevenue = g.Sum(x => x.Amount),
                TransactionCount = g.Count()
            })
            .OrderBy(x => x.Year)
            .ThenBy(x => x.Month)
            .ThenBy(x => x.Day)
            .ToListAsync(cancellationToken);

        return rows
            .Select(r => new DailyRevenueItem(
                new DateOnly(r.Year, r.Month, r.Day),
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
        var rows = await dbContext.BankTransactions
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId
                && x.Status == BankTransactionStatus.Matched
                && x.TransactionDate >= fromInclusive
                && x.TransactionDate < toExclusive)
            .GroupBy(x => new
            {
                x.TransactionDate.Year,
                x.TransactionDate.Month
            })
            .Select(g => new MonthlyRevenueItem(
                g.Key.Year,
                g.Key.Month,
                g.Sum(x => x.Amount),
                g.Count()))
            .OrderBy(x => x.Year)
            .ThenBy(x => x.Month)
            .ToListAsync(cancellationToken);

        return rows;
    }
}
