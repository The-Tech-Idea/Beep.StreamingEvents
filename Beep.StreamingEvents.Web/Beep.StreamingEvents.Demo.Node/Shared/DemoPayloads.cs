namespace TheTechIdea.Beep.StreamandEvents.Demo.Shared;

/// <summary>Heartbeat payload published by every node every 3 seconds.</summary>
internal record HeartbeatPayload(string NodeId, string Role, int Sequence, DateTime Timestamp);

/// <summary>E-commerce order event produced by the ControllerBroker (leader) node.</summary>
internal record OrderPayload(
    string OrderId, string CustomerId, string CustomerName,
    string Sku, string Product, int Quantity,
    decimal UnitPrice, decimal TotalAmount,
    string Currency, string PaymentMethod,
    string Status, string Region, DateTime OrderedAt);

/// <summary>Payment authorisation / outcome event (ControllerBroker).</summary>
internal record PaymentPayload(
    string PaymentId, string OrderRef,
    decimal Amount, string Currency,
    string Gateway, string Status,
    string? ErrorCode, DateTime ProcessedAt);

/// <summary>IoT sensor telemetry produced by the Broker (follower-1) node.</summary>
internal record SensorPayload(
    string SensorId, string DeviceType, string Location, string Rack,
    double Temperature, double Humidity, double VoltageV,
    bool IsAnomaly, DateTime ReadingAt);

/// <summary>Warehouse inventory adjustment produced by the Broker (follower-1) node.</summary>
internal record InventoryPayload(
    string EventId, string Sku, string Warehouse,
    string Action, int QuantityDelta, int NewStock, DateTime OccurredAt);

/// <summary>Web analytics page-view event produced by the Observer (follower-2) node.</summary>
internal record PageViewPayload(
    string PagePath, string Section, string UserId,
    string Browser, string Device, string TrafficSource,
    int DurationMs, bool IsConversion, DateTime ViewedAt);

/// <summary>User lifecycle event produced by the Observer (follower-2) node.</summary>
internal record UserEventPayload(
    string EventId, string UserId, string Action,
    string Plan, string Region, string UserAgent, DateTime OccurredAt);