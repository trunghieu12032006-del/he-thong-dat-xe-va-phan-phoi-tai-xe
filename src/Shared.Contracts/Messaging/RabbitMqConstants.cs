namespace Shared.Contracts.Messaging;

public static class RabbitMqConstants
{
    public const string ExchangeName = "ridehailing.events";

    public const string TripMatchRequestedQueue = "trip.match.requested";
    public const string TripMatchRequestedRoutingKey = "trip.match.requested";

    public const string TripStatusChangedQueue = "trip.status.changed";
    public const string TripStatusChangedRoutingKey = "trip.status.changed";
}

public sealed class RabbitMqSettings
{
    public string HostName { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string UserName { get; set; } = "guest";
    public string Password { get; set; } = "guest";
    public int MaxRetryAttempts { get; set; } = 10;
    public int RetryDelaySeconds { get; set; } = 3;
}
