using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace Shared.Contracts.Messaging;

public static class RabbitMqConnectionHelper
{
    public static IConnection CreateConnectionWithRetry(
        RabbitMqSettings settings,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        var factory = new ConnectionFactory
        {
            HostName = settings.HostName,
            Port = settings.Port,
            UserName = settings.UserName,
            Password = settings.Password,
            DispatchConsumersAsync = false,
            AutomaticRecoveryEnabled = true,
            NetworkRecoveryInterval = TimeSpan.FromSeconds(5)
        };

        var attempt = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            attempt++;

            try
            {
                logger.LogInformation(
                    "Đang kết nối RabbitMQ tại {Host}:{Port} (lần thử {Attempt}/{MaxAttempts})...",
                    settings.HostName, settings.Port, attempt, settings.MaxRetryAttempts);

                var connection = factory.CreateConnection();
                logger.LogInformation("Kết nối RabbitMQ thành công!");
                return connection;
            }
            catch (Exception ex) when (attempt < settings.MaxRetryAttempts)
            {
                logger.LogWarning(
                    ex,
                    "Chưa thể kết nối RabbitMQ. Thử lại sau {Delay}s...",
                    settings.RetryDelaySeconds);

                Thread.Sleep(TimeSpan.FromSeconds(settings.RetryDelaySeconds));
            }
        }
    }

    public static void EnsureTopology(IModel channel)
    {
        channel.ExchangeDeclare(
            exchange: RabbitMqConstants.ExchangeName,
            type: ExchangeType.Topic,
            durable: true,
            autoDelete: false);

        channel.QueueDeclare(
            queue: RabbitMqConstants.TripMatchRequestedQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null);

        channel.QueueBind(
            queue: RabbitMqConstants.TripMatchRequestedQueue,
            exchange: RabbitMqConstants.ExchangeName,
            routingKey: RabbitMqConstants.TripMatchRequestedRoutingKey);

        channel.QueueDeclare(
            queue: RabbitMqConstants.TripStatusChangedQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null);

        channel.QueueBind(
            queue: RabbitMqConstants.TripStatusChangedQueue,
            exchange: RabbitMqConstants.ExchangeName,
            routingKey: RabbitMqConstants.TripStatusChangedRoutingKey);
    }
}
