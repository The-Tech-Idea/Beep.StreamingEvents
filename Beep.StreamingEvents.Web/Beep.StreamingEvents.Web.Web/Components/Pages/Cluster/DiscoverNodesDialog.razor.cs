using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using Beep.StreamingEvents.Web.Contracts.Services;
using TheTechIdea.Beep.StreamandEvents;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;

public partial class DiscoverNodesDialog
{
    [CascadingParameter] private IMudDialogInstance MudDialog { get; set; } = default!;
    [Inject]             private IDialogService DialogService { get; set; } = default!;
    [Inject]             private IStreamingAdminClient AdminClient { get; set; } = default!;

    private MudForm _form = default!;
    private readonly NodeDiscoveryRequest _request = new() { RegisterDiscovered = false };
    private readonly HashSet<string> _selectedUrls = new(StringComparer.OrdinalIgnoreCase);
    private string _addressesText = string.Empty;
    private string _portsText = "9090, 9091, 9092, 9093";
    private NodeDiscoveryResult? _result;
    private bool _isBusy;
    private string? _error;
    private string? _statusMessage;
    private Severity _statusSeverity = Severity.Info;

    private bool HasSelectableNodes  => _result?.Nodes.Any(node => !node.AlreadyRegistered) == true;
    private int  SelectedCount        => _result is null ? 0 : _result.Nodes.Count(n => _selectedUrls.Contains(n.Url));
    private int  SelectedAddableCount => _result is null ? 0 : _result.Nodes.Count(n => !n.AlreadyRegistered && _selectedUrls.Contains(n.Url));
    private int  SelectedRegisteredCount => _result is null ? 0 : _result.Nodes.Count(n => n.AlreadyRegistered && _selectedUrls.Contains(n.Url));
    private int  AddableCount         => _result?.Nodes.Count(node => !node.AlreadyRegistered) ?? 0;

    private async Task Discover()
    {
        await _form.ValidateAsync().ConfigureAwait(false);
        if (!_form.IsValid)
            return;

        _error = null;
        _statusMessage = null;
        _request.Addresses = SplitValues(_addressesText);
        _request.Ports = ParsePorts(_portsText);

        if (!_request.IncludeLocalMachine
            && string.IsNullOrWhiteSpace(_request.NetworkPrefix)
            && _request.Addresses.Count == 0)
        {
            _error = "Enable local scan, add an explicit address, or provide a network prefix.";
            return;
        }

        _isBusy = true;
        try
        {
            var result = await AdminClient.DiscoverNodesAsync(_request).ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                _error = result.ErrorMessage ?? "Discovery failed.";
                return;
            }

            _result = result.Value;
            SeedSelection();
            SetDiscoveryStatus();
        }
        finally
        {
            _isBusy = false;
        }
    }

    private async Task AddSelected()
    {
        if (_result is null)
            return;

        var selectedUrls = _result.Nodes
            .Where(node => !node.AlreadyRegistered && _selectedUrls.Contains(node.Url))
            .Select(node => node.Url)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (selectedUrls.Count == 0)
        {
            _error = "Select one or more discovered nodes to add.";
            return;
        }

        _error = null;
        _statusMessage = null;
        _isBusy = true;

        try
        {
            var request = new NodeDiscoveryRequest
            {
                Addresses = selectedUrls,
                IncludeLocalMachine = false,
                Ports = new List<int>(),
                TimeoutMs = _request.TimeoutMs,
                RegisterDiscovered = true,
            };

            var result = await AdminClient.DiscoverNodesAsync(request).ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                _error = result.ErrorMessage ?? "Failed to add selected nodes.";
                return;
            }

            MergeRegisteredNodes(result.Value);
            _statusSeverity = result.Value.AddedCount > 0 ? Severity.Success : Severity.Info;
            _statusMessage = result.Value.AddedCount > 0
                ? $"Added {result.Value.AddedCount} selected node(s) to the registry."
                : "Selected nodes were already present in the registry.";
        }
        finally
        {
            _isBusy = false;
        }
    }

    private void Close() => MudDialog.Close(DialogResult.Ok(_result));

    private void Cancel() => MudDialog.Cancel();

    private async Task RemoveSelected()
    {
        if (_result is null) return;

        var toRemove = _result.Nodes
            .Where(n => n.AlreadyRegistered && _selectedUrls.Contains(n.Url))
            .ToList();

        if (toRemove.Count == 0)
        {
            _error = "Select one or more already-registered nodes to remove.";
            return;
        }

        var confirmationMessage = toRemove.Count == 1
            ? $"Are you sure you want to remove node '{toRemove[0].NodeId}' from the registry?"
            : $"Are you sure you want to remove {toRemove.Count} selected nodes from the registry?";

        var confirmed = await DialogService.ShowMessageBoxAsync(
            "Remove Registered Nodes",
            confirmationMessage,
            yesText: "Remove",
            cancelText: "Cancel").ConfigureAwait(false);

        if (confirmed != true)
            return;

        _error = null;
        _statusMessage = null;
        _isBusy = true;
        var removed = 0;
        var failed  = new List<string>();
        try
        {
            foreach (var node in toRemove)
            {
                var result = await AdminClient.AdminRemoveNodeAsync(node.NodeId).ConfigureAwait(false);
                if (result.IsSuccess)
                {
                    removed++;
                    _selectedUrls.Remove(node.Url);
                }
                else
                    failed.Add($"{node.NodeId}: {result.ErrorMessage}");
            }

            // Flip AlreadyRegistered to false so removed nodes become selectable-to-add again.
            _result = new NodeDiscoveryResult
            {
                Nodes = _result.Nodes
                    .Select(n => toRemove.Any(r => string.Equals(r.Url, n.Url, StringComparison.OrdinalIgnoreCase))
                        ? new DiscoveredNodeInfo
                          {
                              NodeId = n.NodeId, Url = n.Url, Role = n.Role,
                              Status = n.Status, LeaderUrl = n.LeaderUrl, Label = n.Label,
                              TopicCount = n.TopicCount, Uptime = n.Uptime, Version = n.Version,
                              AlreadyRegistered = false,
                              DiscoverySource   = n.DiscoverySource,
                          }
                        : n)
                    .OrderBy(n => n.NodeId, StringComparer.OrdinalIgnoreCase)
                    .ToList(),
                ProbedUrls = _result.ProbedUrls,
                AddedCount = _result.AddedCount,
            };

            _statusSeverity = removed > 0 ? Severity.Success : Severity.Warning;
            _statusMessage  = removed > 0
                ? $"Removed {removed} node(s) from the registry."
                  + (failed.Count > 0 ? $" {failed.Count} failed: {string.Join(", ", failed)}" : "")
                : $"Could not remove: {string.Join(", ", failed)}";
        }
        finally
        {
            _isBusy = false;
        }
    }

    private bool IsSelected(DiscoveredNodeInfo node) => _selectedUrls.Contains(node.Url);

    private void SetSelected(DiscoveredNodeInfo node, bool selected)
    {
        if (selected)
            _selectedUrls.Add(node.Url);
        else
            _selectedUrls.Remove(node.Url);
    }

    private void SelectAllMissing()
    {
        _selectedUrls.Clear();
        if (_result is null)
            return;

        foreach (var url in _result.Nodes.Where(node => !node.AlreadyRegistered).Select(node => node.Url))
            _selectedUrls.Add(url);
    }

    private void ClearSelection() => _selectedUrls.Clear();

    private static List<string> SplitValues(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return new List<string>();

        return text.Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static List<int> ParsePorts(string? text)
    {
        var ports = SplitValues(text)
            .Select(value => int.TryParse(value, out var port) ? port : 0)
            .Where(port => port > 0 && port <= 65535)
            .Distinct()
            .ToList();

        return ports.Count > 0 ? ports : new List<int> { 9090, 9091, 9092, 9093 };
    }

    private static string FormatUptime(TimeSpan uptime)
    {
        if (uptime == TimeSpan.Zero)
            return "—";
        if (uptime.TotalDays >= 1)
            return $"{(int)uptime.TotalDays}d {uptime.Hours}h";
        if (uptime.TotalHours >= 1)
            return $"{(int)uptime.TotalHours}h {uptime.Minutes}m";
        return $"{Math.Max(1, (int)uptime.TotalMinutes)}m";
    }

    private void SeedSelection()
    {
        _selectedUrls.Clear();
        if (_result is null || _request.RegisterDiscovered)
            return;

        foreach (var url in _result.Nodes.Where(node => !node.AlreadyRegistered).Select(node => node.Url))
            _selectedUrls.Add(url);
    }

    private void SetDiscoveryStatus()
    {
        if (_result is null)
        {
            _statusMessage = null;
            return;
        }

        var alreadyRegistered = _result.Nodes.Count(node => node.AlreadyRegistered);
        var newlyDiscovered = _result.Nodes.Count - alreadyRegistered;

        if (_request.RegisterDiscovered)
        {
            _statusSeverity = _result.Nodes.Count > 0 ? Severity.Success : Severity.Info;
            _statusMessage = $"{_result.Nodes.Count} node(s) found. {_result.AddedCount} node(s) added to the registry.";
            return;
        }

        _statusSeverity = _result.Nodes.Count > 0 ? Severity.Info : Severity.Warning;
        _statusMessage = _result.Nodes.Count > 0
            ? $"{_result.Nodes.Count} node(s) found. {newlyDiscovered} node(s) can be added. {alreadyRegistered} already exist in the registry."
            : "No nodes responded to the selected scan targets.";
    }

    private void MergeRegisteredNodes(NodeDiscoveryResult registrationResult)
    {
        if (_result is null)
        {
            _result = registrationResult;
            return;
        }

        var merged = _result.Nodes.ToDictionary(node => node.Url, StringComparer.OrdinalIgnoreCase);
        foreach (var updated in registrationResult.Nodes)
        {
            merged[updated.Url] = new DiscoveredNodeInfo
            {
                NodeId = updated.NodeId,
                Url = updated.Url,
                Role = updated.Role,
                Status = updated.Status,
                LeaderUrl = updated.LeaderUrl,
                Label = string.IsNullOrWhiteSpace(updated.Label) ? updated.NodeId : updated.Label,
                TopicCount = updated.TopicCount,
                Uptime = updated.Uptime,
                Version = updated.Version,
                AlreadyRegistered = true,
                DiscoverySource = string.IsNullOrWhiteSpace(updated.DiscoverySource)
                    ? merged.TryGetValue(updated.Url, out var existing) ? existing.DiscoverySource : string.Empty
                    : updated.DiscoverySource,
            };
        }

        _result = new NodeDiscoveryResult
        {
            Nodes = merged.Values.OrderBy(node => node.NodeId, StringComparer.OrdinalIgnoreCase).ToList(),
            ProbedUrls = _result.ProbedUrls,
            AddedCount = _result.AddedCount + registrationResult.AddedCount,
        };

        foreach (var url in registrationResult.Nodes.Select(node => node.Url))
            _selectedUrls.Remove(url);
    }
}