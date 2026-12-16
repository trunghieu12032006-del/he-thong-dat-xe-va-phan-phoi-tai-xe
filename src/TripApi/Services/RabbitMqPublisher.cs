using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using Shared.Contracts.Events;
using Shared.Contracts.Messaging;

namespace TripApi.Services;

public interface IRabbitMqPublisher
{
    void PublishTripMatchRequested(TripMatchRequestedEvent evt);
    void PublishTripStatusChanged(TripStatusChangedEvent evt);
}

public sealed class RabbitMqPublisher : IRabbitMqPublisher, IDisposable
{
    private readonly IConnection _connection;
    private readonly IModel _channel;
    private readonly ILogger<RabbitMqPublisher> _logger;
    private readonly object _publishLock = new();

    public RabbitMqPublisher(IOptions<RabbitMqSettings> settings, ILogger<RabbitMqPublisher> logger)
    {
        _logger = logger;
        _connection = RabbitMqConnectionHelper.CreateConnectionWithRetry(settings.Value, logger);
        _channel = _connection.CreateModel();
        RabbitMqConnectionHelper.EnsureTopology(_channel);
    }

    public void PublishTripMatchRequested(TripMatchRequestedEvent evt)
    {
        PublishMessage(RabbitMqConstants.TripMatchRequestedRoutingKey, evt);
        _logger.LogInformation(
            "Đã đẩy yêu cầu ghép tài xế cho chuyến {TripId} vào RabbitMQ.",
            evt.TripId);
    }

    public void PublishTripStatusChanged(TripStatusChangedEvent evt)
    {
        PublishMessage(RabbitMqConstants.TripStatusChangedRoutingKey, evt);
        _logger.LogInformation(
            "Đã phát sự kiện thay đổi trạng thái chuyến {TripId}: {OldStatus} -> {NewStatus}.",
            evt.TripId, evt.OldStatus, evt.NewStatus);
    }

    private void PublishMessage<T>(string routingKey, T payload)
    {
        var json = JsonSerializer.Serialize(payload);
        var body = Encoding.UTF8.GetBytes(json);

        lock (_publishLock)
        {
            var properties = _channel.CreateBasicProperties();
            properties.Persistent = true;
            properties.ContentType = "application/json";

            _channel.BasicPublish(
                exchange: RabbitMqConstants.ExchangeName,
                routingKey: routingKey,
                basicProperties: properties,
                body: body);
        }
    }

    public void Dispose()
    {
        _channel.Dispose();
        _connection.Dispose();
    }
}
