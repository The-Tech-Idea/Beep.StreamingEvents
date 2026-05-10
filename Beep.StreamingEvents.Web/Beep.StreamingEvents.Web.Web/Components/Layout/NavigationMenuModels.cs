using Microsoft.AspNetCore.Components.Routing;

namespace Beep.StreamingEvents.Web.Web.Components.Layout;

internal sealed record NavigationLinkItem(
    string Title,
    string Href,
    string Icon,
    NavLinkMatch Match = NavLinkMatch.Prefix,
    string? Class = null);

internal sealed record NavigationGroup(
    string Title,
    string Icon,
    bool Expanded,
    IReadOnlyList<NavigationLinkItem> Links);

internal sealed record NavigationSection(
    string Title,
    IReadOnlyList<NavigationLinkItem> Links);