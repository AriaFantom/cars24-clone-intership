using MongoDB.Driver;

namespace backend.Services;

public sealed class RewardsHealthWorker(MarketplaceStore store, RewardsService rewards,
    ILogger<RewardsHealthWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var transactionReady = await rewards.TransactionsAvailableAsync(stoppingToken);
                var reviews = await store.DealCompletions.CountDocumentsAsync(x => x.Status == "AwaitingReview", cancellationToken: stoppingToken);
                var vouchers = await store.Vouchers.CountDocumentsAsync(x => x.Status == "Pending", cancellationToken: stoppingToken);
                var discrepancies = 0;
                foreach (var wallet in await store.Wallets.Find(Builders<backend.Models.PointsWallet>.Filter.Empty).Limit(1000).ToListAsync(stoppingToken))
                {
                    var last = await store.WalletLedger.Find(x => x.UserId == wallet.UserId).SortByDescending(x => x.CreatedAtUtc).FirstOrDefaultAsync(stoppingToken);
                    if (last is not null && last.BalanceAfter != wallet.Balance) discrepancies++;
                }
                var level = transactionReady && discrepancies == 0 ? LogLevel.Information : LogLevel.Warning;
                logger.Log(level, "Rewards health: transactions {TransactionReady}, pending reviews {Reviews}, voucher backlog {Vouchers}, ledger discrepancies {Discrepancies}",
                    transactionReady, reviews, vouchers, discrepancies);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception error) { logger.LogError(error, "Rewards health check failed"); }
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
    }
}
