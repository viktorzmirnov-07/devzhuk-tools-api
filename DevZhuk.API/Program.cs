using DevZhuk.API.PlanningPoker;

namespace DevZhuk.API;

public class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        // Add services to the container.

        builder.Services.AddControllers();
        builder.Services.AddMemoryCache();
        builder.Services.AddSingleton<PokerRooms>();
        var pokerOrigin = builder.Configuration["Poker:AllowedOrigin"];
        builder.Services.AddCors(options => options.AddPolicy("PlanningPoker", policy =>
        {
            if (!string.IsNullOrWhiteSpace(pokerOrigin))
                policy.WithOrigins(pokerOrigin).WithHeaders("Authorization", "Content-Type")
                    .WithMethods("GET", "POST", "PUT", "DELETE");
        }));
        // Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddSwaggerGen();

        var app = builder.Build();

        // Configure the HTTP request pipeline.
        if (app.Environment.IsDevelopment())
        {
            app.UseSwagger();
            app.UseSwaggerUI();
        }

        app.UseHttpsRedirection();

        app.UseCors();
        app.UseAuthorization();


        app.MapControllers();

        app.Run();
    }
}
