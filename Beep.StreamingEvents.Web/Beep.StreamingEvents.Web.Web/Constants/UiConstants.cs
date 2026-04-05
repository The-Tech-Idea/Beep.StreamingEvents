namespace Beep.StreamingEvents.Web.Web.Constants;

/// <summary>UI-wide constants for the admin shell.</summary>
public static class UiConstants
{
    public const string AppName               = "Beep Streaming Admin";
    public const string AppVersion            = "1.0.0";
    public const int    PageSize              = 25;
    public const int    ChartRefreshMs        = 2000;
    public const int    SignalRReconnectDelay = 2000;
    public const int    MaxEventTailRows      = 200;

    // Metric series names returned by the API.
    public const string MetricKeyMessagesIn   = "messages_in_per_sec";
    public const string MetricKeyMessagesOut  = "messages_out_per_sec";
}
