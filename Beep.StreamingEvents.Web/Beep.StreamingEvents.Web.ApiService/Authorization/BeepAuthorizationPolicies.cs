namespace Beep.StreamingEvents.Web.ApiService.Authorization;

/// <summary>All authorization policy names used across the Beep streaming admin API.</summary>
public static class BeepAuthorizationPolicies
{
    public const string AdminOnly         = "AdminOnly";
    public const string ProducerOrAdmin   = "ProducerOrAdmin";
    public const string ConsumerOrAbove   = "ConsumerOrAbove";
    public const string ViewerOrAbove     = "ViewerOrAbove";
    public const string SchemaAdminOrAdmin = "SchemaAdminOrAdmin";

    // Role name constants
    public const string RoleAdmin       = "Admin";
    public const string RoleProducer    = "Producer";
    public const string RoleConsumer    = "Consumer";
    public const string RoleViewer      = "Viewer";
    public const string RoleSchemaAdmin = "SchemaAdmin";
    public const string RoleTenantAdmin = "TenantAdmin";
}
