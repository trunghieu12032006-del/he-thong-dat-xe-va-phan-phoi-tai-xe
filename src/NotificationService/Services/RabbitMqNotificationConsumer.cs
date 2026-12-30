using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using NotificationService.Hubs;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Shared.Contracts.Events;
using Shared.Contracts.Messaging;

namespace NotificationService.Services;

public sealed class RabbitMqNotificationConsumer : BackgroundService
{
    private readonly IHubContext<TripsHub> _hubContext;
    private readonly RabbitMqSettings _rabbitSettings;
    private readonly ILogger<RabbitMqNotificationConsumer> _logger;
    private IConnection? _connection;
    private IModel? _channel;

    public RabbitMqNotificationConsumer(
        IHubContext<TripsHub> hubContext,
        IOptions<RabbitMqSettings> rabbitSettings,
        ILogger<RabbitMqNotificationConsumer> logger)
    {
        _hubContext = hubContext;
        _rabbitSettings = rabbitSettings.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                _connection = RabbitMqConnectionHelper.CreateConnectionWithRetry(_rabbitSettings, _logger, stoppingToken);
                _channel = _connection.CreateModel();
                RabbitMqConnectionHelper.EnsureTopology(_channel);

                var consumer = new EventingBasicConsumer(_channel);
                consumer.Received += (_, ea) =>
                {
                    HandleNotificationAsync(ea, stoppingToken).GetAwaiter().GetResult();
                };

                _channel.BasicConsume(
                    queue: RabbitMqConstants.TripStatusChangedQueue,
                    autoAck: false,
                    consumer: consumer);

                _logger.LogInformation(
                    "NotificationService đang lắng nghe sự kiện từ hàng đợi '{Queue}'...",
                    RabbitMqConstants.TripStatusChangedQueue);

                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Mất kết nối RabbitMQ trong NotificationService. Thử kết nối lại sau 5 giây...");
                _channel?.Dispose();
                _connection?.Dispose();
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task HandleNotificationAsync(BasicDeliverEventArgs ea, CancellationToken cancellationToken)
    {
        try
        {
            var json = Encoding.UTF8.GetString(ea.Body.ToArray());
            var evt = JsonSerializer.Deserialize<TripStatusChangedEvent>(json);

            if (evt is null)
            {
                _channel?.BasicAck(ea.DeliveryTag, multiple: false);
                return;
            }

            _logger.LogInformation(
                "Đẩy thông báo SignalR cho hành khách {PassengerId} - Chuyến {TripId}: {OldStatus} -> {NewStatus}",
                evt.PassengerId, evt.TripId, evt.OldStatus, evt.NewStatus);

            // Gửi realtime đến hành khách theo nhóm passengerId
            await _hubContext.Clients
                .Group($"passenger:{evt.PassengerId}")
                .SendAsync("TripStatusChanged", evt, cancellationToken);

            // Gửi realtime đến client đang theo dõi trực tiếp tripId
            await _hubContext.Clients
                .Group($"trip:{evt.TripId}")
                .SendAsync("TripStatusChanged", evt, cancellationToken);

            // Gửi realtime đến màn hình tổng quan / điều phối
            await _hubContext.Clients
                .Group("dashboard")
                .SendAsync("TripStatusChanged", evt, cancellationToken);

            _channel?.BasicAck(ea.DeliveryTag, multiple: false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi khi xử lý thông báo SignalR từ RabbitMQ.");
            _channel?.BasicNack(ea.DeliveryTag, multiple: false, requeue: true);
        }
    }

    public override void Dispose()
    {
        _channel?.Dispose();
        _connection?.Dispose();
        base.Dispose();
    }
}
