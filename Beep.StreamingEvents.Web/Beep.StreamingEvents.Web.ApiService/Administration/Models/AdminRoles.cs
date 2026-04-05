namespace Beep.StreamingEvents.Web.ApiService.Administration.Models;

public static class AdminRoles
{
    public const string Admin    = "admin";
    public const string Operator = "operator";
    public const string Viewer   = "viewer";

    public static readonly IReadOnlyList<string> All = [Admin, Operator, Viewer];
}
