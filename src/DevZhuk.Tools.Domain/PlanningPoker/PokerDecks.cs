namespace DevZhuk.Tools.Domain.PlanningPoker;

public static class PokerDecks
{
    public static readonly string[] Fibonacci = ["0", "1", "2", "3", "5", "8", "13", "21", "34", "55", "89", "?", "☕"];

    public static string[]? Find(string? deck, string[]? customCards) => deck switch
    {
        null or "fibonacci" => Fibonacci,
        "modified-fibonacci" => ["0", "½", "1", "2", "3", "5", "8", "13", "20", "40", "100", "?", "☕"],
        "t-shirts" => ["XS", "S", "M", "L", "XL", "?", "☕"],
        "powers-of-2" => ["0", "1", "2", "4", "8", "16", "32", "64", "?", "☕"],
        "custom" => CustomDeck(customCards),
        _ => null
    };

    private static string[]? CustomDeck(string[]? cards)
    {
        if (cards is not { Length: >= 2 and <= 24 }) return null;

        var trimmed = cards.Select(card => card?.Trim() ?? "").ToArray();
        return trimmed.All(card => card is { Length: >= 1 and <= 12 } && !card.Any(char.IsControl)) &&
            trimmed.Distinct(StringComparer.Ordinal).Count() == trimmed.Length ? trimmed : null;
    }
}
