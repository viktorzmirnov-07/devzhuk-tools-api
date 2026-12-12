using DevZhuk.Tools.Domain.PlanningPoker;

namespace DevZhuk.Tools.Application.PlanningPoker;

public interface IPokerRoomStore
{
    Task<bool> TryInsert(PokerRoom room, Guid visitor, CancellationToken cancellationToken);
    Task<T> Update<T>(string code, Func<PokerRoom?, RoomChange<T>> update, CancellationToken cancellationToken);
    Task<IReadOnlyList<string>> GetExpiredCodes(CancellationToken cancellationToken);
    Task<PokerMetrics> GetMetrics(CancellationToken cancellationToken);
}

public sealed record PokerMetrics(long RoomsCreated, long ActiveRooms, long UniqueUsers,
    long PlayerSessions, long RoundsRevealed, long VotesRevealed);

public sealed record RoomChange<T>(T Result, bool Save = false, Guid? NewVisitor = null,
    int RoundsRevealed = 0, int VotesRevealed = 0, ArcadeDuel? Duel = null);
