using System.Text;
using System.Text.Json;
using MatchingWorker.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Shared.Contracts.Entities;
using Shared.Contracts.Enums;
using Shared.Contracts.Events;
using Shared.Contracts.Messaging;

namespace MatchingWorker;

public sealed class Worker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly RabbitMqSettings _rabbitSettings;
    private readonly ILogger<Worker> _logger;
    private IConnection? _connection;
    private IModel? _channel;

    public Worker(
        IServiceScopeFactory scopeFactory,
        IOptions<RabbitMqSettings> rabbitSettings,
        ILogger<Worker> logger)
    {
        _scopeFactory = scopeFactory;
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

                // Xử lý tuần tự từng yêu cầu để đảm bảo không gán trùng tài xế
                _channel.BasicQos(prefetchSize: 0, prefetchCount: 1, global: false);

                var consumer = new EventingBasicConsumer(_channel);
                consumer.Received += (_, ea) =>
                {
                    HandleMessageAsync(ea, stoppingToken).GetAwaiter().GetResult();
                };

                _channel.BasicConsume(
                    queue: RabbitMqConstants.TripMatchRequestedQueue,
                    autoAck: false,
                    consumer: consumer);

                _logger.LogInformation(
                    "MatchingWorker đang lắng nghe hàng đợi '{Queue}'...",
                    RabbitMqConstants.TripMatchRequestedQueue);

                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Mất kết nối RabbitMQ trong MatchingWorker. Thử kết nối lại sau 5 giây...");
                _channel?.Dispose();
                _connection?.Dispose();
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task HandleMessageAsync(BasicDeliverEventArgs ea, CancellationToken cancellationToken)
    {
        try
        {
            var body = ea.Body.ToArray();
            var json = Encoding.UTF8.GetString(body);
            var request = JsonSerializer.Deserialize<TripMatchRequestedEvent>(json);

            if (request is null)
            {
                _logger.LogWarning("Nhận được message rỗng hoặc sai định dạng, bỏ qua.");
                _channel?.BasicAck(ea.DeliveryTag, multiple: false);
                return;
            }

            _logger.LogInformation(
                "Đang xử lý ghép tài xế cho chuyến {TripId} (Hành khách: {PassengerId})...",
                request.TripId, request.PassengerId);

            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<MatchingDbContext>();

            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            var trip = await db.Trips.FirstOrDefaultAsync(t => t.Id == request.TripId, cancellationToken);
            if (trip is null)
            {
                _logger.LogWarning("Không tìm thấy chuyến {TripId} trong Database.", request.TripId);
                await transaction.RollbackAsync(cancellationToken);
                _channel?.BasicAck(ea.DeliveryTag, multiple: false);
                return;
            }

            if (trip.Status != TripStatus.Requested)
            {
                _logger.LogInformation("Chuyến {TripId} đang ở trạng thái {Status}, bỏ qua ghép tài xế (tránh xử lý trùng).", trip.Id, trip.Status);
                await transaction.RollbackAsync(cancellationToken);
                _channel?.BasicAck(ea.DeliveryTag, multiple: false);
                return;
            }

            // Tránh gán tài xế đang bận ở bất kỳ chuyến Matched/InProgress nào khác
            var busyDriverIds = db.Trips
                .Where(t => t.DriverId != null && (t.Status == TripStatus.Matched || t.Status == TripStatus.InProgress))
                .Select(t => t.DriverId!);

            // Quy tắc: Chọn tài xế khả dụng lâu nhất chưa nhận chuyến (LastAssignedAt nhỏ nhất)
            var driver = await db.Drivers
                .Where(d => d.IsAvailable && !busyDriverIds.Contains(d.Id))
                .OrderBy(d => d.LastAssignedAt)
                .FirstOrDefaultAsync(cancellationToken);

            if (driver is null)
            {
                _logger.LogWarning("Hiện không có tài xế nào khả dụng cho chuyến {TripId}.", trip.Id);
                await transaction.RollbackAsync(cancellationToken);

                var noDriverEvent = new TripStatusChangedEvent
                {
                    TripId = trip.Id,
                    PassengerId = trip.PassengerId,
                    OldStatus = trip.Status.ToString(),
                    NewStatus = trip.Status.ToString(),
                    UpdatedAt = DateTime.UtcNow,
                    NoDriverAvailable = true,
                    Message = $"Hiện không có tài xế khả dụng cho chuyến xe {trip.Id}. Chuyến xe vẫn đang ở trạng thái chờ."
                };

                PublishStatusChanged(noDriverEvent);
                _channel?.BasicAck(ea.DeliveryTag, multiple: false);
                return;
            }

            var now = DateTime.UtcNow;
            var oldStatus = trip.Status;
            driver.IsAvailable = false;
            driver.LastAssignedAt = now;

            trip.DriverId = driver.Id;
            trip.Status = TripStatus.Matched;
            trip.UpdatedAt = now;

            db.TripEvents.Add(new TripEvent
            {
                Id = Guid.NewGuid(),
                TripId = trip.Id,
                OldStatus = oldStatus.ToString(),
                NewStatus = TripStatus.Matched.ToString(),
                CreatedAt = now
            });

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            _logger.LogInformation(
                "Ghép thành công chuyến {TripId} với tài xế {DriverId} ({DriverName} - {Plate}).",
                trip.Id, driver.Id, driver.FullName, driver.VehiclePlate);

            var statusChangedEvent = new TripStatusChangedEvent
            {
                TripId = trip.Id,
                PassengerId = trip.PassengerId,
                DriverId = driver.Id,
                DriverName = driver.FullName,
                VehiclePlate = driver.VehiclePlate,
                OldStatus = oldStatus.ToString(),
                NewStatus = TripStatus.Matched.ToString(),
                UpdatedAt = now,
                Message = $"Đã tìm thấy tài xế {driver.FullName} ({driver.VehiclePlate}) cho chuyến xe {trip.Id}."
            };

            PublishStatusChanged(statusChangedEvent);
            _channel?.BasicAck(ea.DeliveryTag, multiple: false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi khi xử lý ghép tài xế.");
            _channel?.BasicNack(ea.DeliveryTag, multiple: false, requeue: true);
        }
    }

    private void PublishStatusChanged(TripStatusChangedEvent evt)
    {
        if (_channel is null) return;

        var json = JsonSerializer.Serialize(evt);
        var body = Encoding.UTF8.GetBytes(json);

        var props = _channel.CreateBasicProperties();
        props.Persistent = true;
        props.ContentType = "application/json";

        _channel.BasicPublish(
            exchange: RabbitMqConstants.ExchangeName,
            routingKey: RabbitMqConstants.TripStatusChangedRoutingKey,
            basicProperties: props,
            body: body);
    }

    public override void Dispose()
    {
        _channel?.Dispose();
        _connection?.Dispose();
        base.Dispose();
    }
}
