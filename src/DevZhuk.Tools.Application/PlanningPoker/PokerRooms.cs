using System.Security.Cryptography;
using DevZhuk.Tools.Domain.PlanningPoker;

namespace DevZhuk.Tools.Application.PlanningPoker;

public sealed class PokerRooms(IPokerRoomStore store)
{
    public async Task<JoinedRoom> Create(
        string name, string gameName, string[] deck, bool autoReveal, PokerAppearance? appearance, Guid visitor,
        Func<string, string> protectSession,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            var room = new PokerRoom
            {
                Code = RandomNumberGenerator.GetHexString(10),
                GameName = gameName,
                Deck = deck,
                AutoReveal = autoReveal
            };
            var joined = room.Join(name, appearance, visitor, protectSession);
            if (await store.TryInsert(room, visitor, cancellationToken)) return joined;
        }
    }

    public Task<T> Access<T>(string code, Func<PokerRoom?, T> operation, CancellationToken cancellationToken,
        Guid? joiningVisitor = null) => store.Update<T>(code, room =>
    {
        if (room is null) return new(operation(null));
        var previousVersion = room.Version;
        room.RestoreLegacyPlayers();
        room.RemoveInactivePlayers();
        var activePlayers = room.Players.Count;
        var previouslyRevealed = room.Revealed;
        var lobby = room.TicTacToe;
        var result = operation(activePlayers == 0 ? null : room);
        if (room.Version == previousVersion && !room.PresenceChanged) return new(result);

        var revealed = !previouslyRevealed && room.Revealed;
        return new(result, true, room.Players.Count > activePlayers ? joiningVisitor : null,
            revealed ? 1 : 0, revealed ? room.Players.Count(player => player.Vote is not null) : 0,
            Arcade.Completed(lobby, room));
    }, cancellationToken);

    public async Task RemoveInactivePlayers(CancellationToken cancellationToken)
    {
        foreach (var code in await store.GetExpiredCodes(cancellationToken))
            await Access<object?>(code, _ => null, cancellationToken);
    }

    public Task<PokerMetrics> GetMetrics(CancellationToken cancellationToken) => store.GetMetrics(cancellationToken);
}
