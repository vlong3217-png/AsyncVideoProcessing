using Microsoft.EntityFrameworkCore;
using Media.Data.Data;
using Media.Worker.Services;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddScoped<VideoProcessingService>();

builder.Services.AddHostedService<RabbitMqConsumer>();

var host = builder.Build();

host.Run();
