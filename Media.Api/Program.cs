
using Microsoft.EntityFrameworkCore;
using Media.Data.Data;
using Media.Api.Endpoints;
using Media.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection"),
        sqlOptions => sqlOptions.MigrationsAssembly("Media.Api")));

builder.Services.AddSingleton<RabbitMqService>();

var app = builder.Build();

app.MapVideoEndpoints();
app.MapJobEndpoints();

app.Run();
