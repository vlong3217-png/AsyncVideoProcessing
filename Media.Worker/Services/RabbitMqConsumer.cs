
using System.Text.Json;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Media.Shared.Messages;

namespace Media.Worker.Services;

public class RabbitMqConsumer : BackgroundService
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<RabbitMqConsumer> _logger;
    private readonly IServiceScopeFactory _scopeFactory;

    public RabbitMqConsumer(
        IConfiguration configuration,
        ILogger<RabbitMqConsumer> logger,
        IServiceScopeFactory scopeFactory)
    {
        _configuration = configuration;
        _logger = logger;
        _scopeFactory = scopeFactory;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        var factory = new ConnectionFactory
        {
            HostName = _configuration["RabbitMQ:HostName"]
                ?? throw new InvalidOperationException("Missing HostName"),

            UserName = _configuration["RabbitMQ:UserName"]
                ?? throw new InvalidOperationException("Missing UserName"),

            Password = _configuration["RabbitMQ:Password"]
                ?? throw new InvalidOperationException("Missing Password")
        };

        var queueName = _configuration["RabbitMQ:QueueName"]
            ?? throw new InvalidOperationException("Missing QueueName");

        IConnection? connection = null;
        while (!stoppingToken.IsCancellationRequested && connection == null)
        {
            try
            {
                connection = await factory.CreateConnectionAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "RabbitMQ not ready yet. Retrying in 3 seconds...");
                await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
            }
        }

        if (connection == null)
        {
            return;
        }

        await using var managedConnection = connection;

        await using var channel =
            await managedConnection.CreateChannelAsync(
                cancellationToken: stoppingToken);

        await channel.QueueDeclareAsync(
            queue: queueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);

        await channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: 1,
            global: false,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);

        consumer.ReceivedAsync += async (sender, args) =>
        {
            try
            {
                var message = JsonSerializer.Deserialize<VideoProcessingMessage>(
                    args.Body.ToArray());

                if (message == null)
                {
                    _logger.LogWarning("Received an empty message.");

                    await channel.BasicNackAsync(
                        args.DeliveryTag,
                        multiple: false,
                        requeue: false);

                    return;
                }

                _logger.LogInformation(
                    "Received Job {JobId}, Video {VideoId}, Task {TaskType}",
                    message.JobId,
                    message.VideoId,
                    message.TaskType);

                using var scope = _scopeFactory.CreateScope();

                var processingService = scope.ServiceProvider
                    .GetRequiredService<VideoProcessingService>();

                await processingService.ProcessAsync(message.JobId);

                await channel.BasicAckAsync(
                    args.DeliveryTag,
                    multiple: false);

                _logger.LogInformation(
                    "Job {JobId} acknowledged.",
                    message.JobId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing message. Redelivered={Redelivered}", args.Redelivered);

                await channel.BasicNackAsync(
                    args.DeliveryTag,
                    multiple: false,
                    requeue: !args.Redelivered);
            }
        };

        await channel.BasicConsumeAsync(
            queue: queueName,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        _logger.LogInformation(
            "Worker is listening to queue {QueueName}",
            queueName);

        await Task.Delay(Timeout.Infinite, stoppingToken);
    }
}
