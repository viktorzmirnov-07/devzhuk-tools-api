using System.Threading.RateLimiting;
using DevZhuk.API.PlanningPoker;
using DevZhuk.API.Security;
using Npgsql;

namespace DevZhuk.API;

public class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        var config = builder.Configuration;
        var development = builder.Environment.IsDevelopment();
        var connection = new NpgsqlConnectionStringBuilder
        {
            Host = config["Postgres:Host"] ?? throw new InvalidOperationException("Configure Postgres:Host."),
            Port = config.GetValue("Postgres:Port", 5432),
            Database = config["Postgres:Database"] ?? "devzhuk",
            Username = config["Postgres:Username"] ?? "devzhuk_app",
            Password = Secrets.Required(config, "Postgres:Password"),
            SslMode = development ? config.GetValue("Postgres:SslMode", SslMode.VerifyFull) : SslMode.VerifyFull,
            MaxPoolSize = 20,
            Timeout = 5
        };
        builder.Services.AddSingleton<NpgsqlDataSource>(_ => NpgsqlDataSource.Create(connection.ConnectionString));
        builder.Services.AddSingleton<PokerRooms>();
        builder.Services.AddSingleton<PokerVisitor>();
        builder.Services.AddHostedService<RoomPresence>();
        builder.Services.AddControllers();
        builder.Services.AddDataProtection();
        builder.Services.AddSingleton(new AdminAccess(config));

        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy("Admin", context => RequestLimit(context, 20));
            options.AddPolicy("RoomEntry", context => RequestLimit(context, 60));
        });

        var frontendOrigins = new PokerOrigins(config);
        builder.Services.AddSingleton(frontendOrigins);
        builder.Services.AddCors(options => options.AddPolicy("Frontend", policy => policy
            .WithOrigins(frontendOrigins.Values).WithHeaders("Authorization", "Content-Type")
            .WithMethods("GET", "POST", "PUT", "DELETE").AllowCredentials()));
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddSwaggerGen();

        var app = builder.Build();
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
