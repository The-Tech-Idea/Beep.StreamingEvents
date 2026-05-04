using Beep.StreamingEvents.Web.Web.Constants;

namespace Beep.StreamingEvents.Web.Web.Services.UX;

public static class UIModeRoutePolicy
{
    private static readonly string[] NeutralRoutePrefixes =
    [
        "/admin/login",
        "/admin/logout",
        "/error",
        "/setup"
    ];

    public static string GetHomeRoute(UIMode mode)
        => mode == UIMode.Beginner ? NavConstants.BeginnerHome : NavConstants.Dashboard;

    public static string? GetRedirectTarget(string? relativePath, UIMode mode)
    {
        var path = Normalize(relativePath);

        if (path == "/")
        {
            return GetHomeRoute(mode);
        }

        if (IsNeutral(path))
        {
            return null;
        }

        if (mode == UIMode.Beginner)
        {
            return IsBeginner(path) ? null : NavConstants.BeginnerHome;
        }

        return IsBeginner(path) ? NavConstants.Dashboard : null;
    }

    public static string Normalize(string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            return "/";
        }

        var path = relativePath.Trim();
        if (!path.StartsWith('/'))
        {
            path = $"/{path}";
        }

        return path.Length > 1 ? path.TrimEnd('/') : path;
    }

    private static bool IsBeginner(string path)
        => path.Equals(NavConstants.BeginnerHome, StringComparison.OrdinalIgnoreCase)
           || path.StartsWith($"{NavConstants.BeginnerHome}/", StringComparison.OrdinalIgnoreCase);

    private static bool IsNeutral(string path)
    {
        foreach (var prefix in NeutralRoutePrefixes)
        {
            if (path.Equals(prefix, StringComparison.OrdinalIgnoreCase)
                || path.StartsWith($"{prefix}/", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}