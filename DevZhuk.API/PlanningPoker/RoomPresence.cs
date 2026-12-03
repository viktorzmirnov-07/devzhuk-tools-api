using System.Data.Common;

namespace DevZhuk.API.PlanningPoker;

internal sealed class RoomPresence(PokerRooms rooms, ILogger<RoomPresence> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await rooms.RemoveInactivePlayers(stoppingToken);
            }
            catch (DbException failure) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(failure, "Could not remove inactive poker players.");
            }
        }
    }
}
