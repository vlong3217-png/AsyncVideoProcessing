
using System.Text.Json;
using RabbitMQ.Client;
using Media.Shared.Messages;

namespace Media.Api.Services;

public class RabbitMqService
{
    private readonly IConfiguration _configuration;

    public RabbitMqService(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public async Task PublishAsync(VideoProcessingMessage message)
    {
        var hostName = _configuration["RabbitMQ:HostName"]
            ?? throw new InvalidOperationException("Thieu HostName.");

        var userName = _configuration["RabbitMQ:UserName"]
            ?? throw new InvalidOperationException("Thieu UserName.");

        var password = _configuration["RabbitMQ:Password"]
            ?? throw new InvalidOperationException("Thieu Password.");

        var queueName = _configuration["RabbitMQ:QueueName"]
            ?? throw new InvalidOperationException("Thieu QueueName.");

        var factory = new ConnectionFactory
        {
            HostName = hostName,
            UserName = userName,
            Password = password
        };

        await using var connection = await factory.CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync();

        await channel.QueueDeclareAsync(
            queue: queueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null
        );

        var body = JsonSerializer.SerializeToUtf8Bytes(message);

        var properties = new BasicProperties
        {
            ContentType = "application/json",
            DeliveryMode = DeliveryModes.Persistent
        };

        await channel.BasicPublishAsync(
            exchange: "",
            routingKey: queueName,
            mandatory: true,
            basicProperties: properties,
            body: body
        );
    }
}
