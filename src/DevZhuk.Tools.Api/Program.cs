using System.Threading.RateLimiting;
using DevZhuk.Tools.Api.PlanningPoker;
using DevZhuk.Tools.Application.PlanningPoker;
using DevZhuk.Tools.Infrastructure.PlanningPoker;
using DevZhuk.Tools.Api.Security;
using Microsoft.AspNetCore.DataProtection;

namespace DevZhuk.Tools.Api;

public class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        var config = builder.Configuration;
        var development = builder.Environment.IsDevelopment();
        builder.Services.AddSingleton<PokerDatabase>();
        builder.Services.AddSingleton<IPokerRoomStore, PokerRoomStore>();
        builder.Services.AddSingleton<IArcadeStore, ArcadeStore>();
        builder.Services.AddSingleton<PokerRooms>();
        builder.Services.AddSingleton<PokerVisitor>();
        builder.Services.AddHostedService<RoomPresence>();
        builder.Services.AddControllers();
        var dataProtection = builder.Services.AddDataProtection();
        if (PokerDatabase.UsesSqlite(config))
        {
            var directory = Path.GetDirectoryName(PokerDatabase.SqlitePath(config, builder.Environment))!;
            dataProtection.PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(directory, "keys")))
                .SetApplicationName("DevZhuk.PlanningPoker");
        }
        builder.Services.AddSingleton(new AdminAccess(config));

        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy("Admin", context => RequestLimit(context, 20));
            options.AddPolicy("RoomEntry", context => RequestLimit(context, 60));
            options.AddPolicy("ArcadeRecovery", context => RequestLimit(context, 20));
        });

        var frontendOrigins = new PokerOrigins(config);
        builder.Services.AddSingleton(frontendOrigins);
        builder.Services.AddCors(options => options.AddPolicy("Frontend", policy => policy
            .WithOrigins(frontendOrigins.Values).WithHeaders("Authorization", "Content-Type")
            .WithMethods("GET", "POST", "PUT", "DELETE").AllowCredentials()));
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddSwaggerGen();

        var app = builder.Build();
        var database = app.Services.GetRequiredService<PokerDatabase>();
        app.Logger.LogInformation("Planning Poker storage: {Provider}; SQLite file: {Path}",
            database.Provider, database.FilePath);
        if (development)
        {
            app.UseSwagger();
            app.UseSwaggerUI();
        }
        else
        {
            app.UseHttpsRedirection();
        }

        app.UseCors();
        app.UseRateLimiter();
        app.MapControllers();
        app.Run();
    }

    private static RateLimitPartition<string> RequestLimit(HttpContext context, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = TimeSpan.FromMinutes(1) });
}
