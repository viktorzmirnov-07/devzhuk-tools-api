using Microsoft.Extensions.Configuration;

namespace DevZhuk.Tools.Infrastructure.Configuration;

public static class Secrets
{
    public static string Required(IConfiguration configuration, string key)
    {
        var value = configuration[key];
        if (string.IsNullOrWhiteSpace(value) || value.StartsWith("@Microsoft.KeyVault(", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Configure a resolved secret for {key}.");

        return value;
    }
}
