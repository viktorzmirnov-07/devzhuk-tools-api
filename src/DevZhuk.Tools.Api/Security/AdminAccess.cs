using System.Security.Cryptography;
using System.Text;

using DevZhuk.Tools.Infrastructure.Configuration;

namespace DevZhuk.Tools.Api.Security;

public sealed class AdminAccess
{
    private readonly byte[] passwordHash;

    public AdminAccess(IConfiguration configuration)
    {
        var password = Secrets.Required(configuration, "Admin:Password");
        if (password.Length > 256)
            throw new InvalidOperationException("Admin:Password must be at most 256 characters.");
        passwordHash = Hash(password);
    }

    internal bool IsAuthorized(string authorization)
    {
        if (authorization.Length > 1500 || !authorization.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
            return false;

        Span<byte> decoded = stackalloc byte[1125];
        if (!Convert.TryFromBase64String(authorization[6..], decoded, out var length))
            return false;

        var value = Encoding.UTF8.GetString(decoded[..length]);
        if (!value.StartsWith("admin:", StringComparison.Ordinal) || value.Length is <= 6 or > 262)
            return false;

        return CryptographicOperations.FixedTimeEquals(passwordHash, Hash(value[6..]));
    }

    private static byte[] Hash(string password) => SHA256.HashData(Encoding.UTF8.GetBytes(password));
}
