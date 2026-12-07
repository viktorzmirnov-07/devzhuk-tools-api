namespace DevZhuk.Tools.Api.PlanningPoker;

public sealed class PokerOrigins
{
    internal string[] Values { get; }

    public PokerOrigins(IConfiguration configuration)
    {
        var origins = configuration["Poker:AllowedOrigins"] ?? configuration["Poker:AllowedOrigin"];
        Values = origins?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [];
        if (Values.Length == 0)
            throw new InvalidOperationException("Configure Poker:AllowedOrigins.");
    }

    internal bool Allows(string origin) => Values.Contains(origin, StringComparer.Ordinal);
}
