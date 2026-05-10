using Beep.StreamingEvents.Web.Web.Constants;
using Microsoft.AspNetCore.Components.Routing;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Layout;

public partial class BeginnerNavMenu
{
    private IReadOnlyList<NavigationSection> Sections { get; } =
    [
        new(
            "START HERE",
            [
                new("Clusters", NavConstants.BeginnerHome, Icons.Material.Filled.Home, NavLinkMatch.All)
            ]),
        new(
            "SETTINGS",
            [
                new("Beginner Settings", NavConstants.BeginnerSettings, Icons.Material.Filled.Settings)
            ])
    ];

    private NavigationLinkItem AdvancedModeLink { get; } =
        new("Open Settings & Advanced View", NavConstants.BeginnerSettings, Icons.Material.Filled.RocketLaunch, Class: "beep-nav-upgrade-link");
}