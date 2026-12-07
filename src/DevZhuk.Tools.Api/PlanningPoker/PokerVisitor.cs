using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace DevZhuk.Tools.Api.PlanningPoker;

public sealed class PokerVisitor(IDataProtectionProvider dataProtection, IWebHostEnvironment environment)
{
    private readonly IDataProtector protector = dataProtection.CreateProtector("DevZhuk.PokerVisitor");
    private readonly IDataProtector sessionProtector = dataProtection.CreateProtector("DevZhuk.PokerRoomSession");
    private readonly bool secure = !environment.IsDevelopment();

    internal string ProtectSession(string token) => sessionProtector.Protect(token);
    internal string RestoreSession(string protectedToken) => sessionProtector.Unprotect(protectedToken);

    internal Guid GetOrCreate(HttpContext context)
    {
        var cookieName = secure ? "__Host-devzhuk-visitor" : "devzhuk-visitor";
        if (context.Request.Cookies.TryGetValue(cookieName, out var cookie))
        {
            try
            {
                if (Guid.TryParse(protector.Unprotect(cookie), out var existing)) return existing;
            }
            catch (CryptographicException)
            {
                // Replace a cookie whose key or value is no longer valid.
            }
        }

        var visitor = Guid.NewGuid();
        context.Response.Cookies.Append(cookieName, protector.Protect(visitor.ToString("D")), new CookieOptions
        {
            Path = "/",
            HttpOnly = true,
            Secure = secure,
            SameSite = SameSiteMode.Strict,
            MaxAge = TimeSpan.FromDays(365)
        });
        return visitor;
    }
}
