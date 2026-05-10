using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Microsoft.AspNetCore.Components;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Storage;

public sealed partial class StorageMigrationDialog
{
    [Parameter, EditorRequired] public IReadOnlyList<StorageProviderDto> Providers { get; set; } = [];
    [Parameter, EditorRequired] public EventCallback<bool> OnClose { get; set; }

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;

    private readonly StorageMigrationViewModel _model = new()
    {
        Strategy = "CopyThenSwitch"
    };

    private MigrationProgressDto? _migrationProgress;
    private bool _migrationStarted;
    private bool _isBusy;
    private string? _activeMigrationId;
    private string? _error;

    private bool CanStart =>
        !string.IsNullOrEmpty(_model.SourceProviderName) &&
        !string.IsNullOrEmpty(_model.TargetProviderName) &&
        _model.SourceProviderName != _model.TargetProviderName;

    private Task Cancel() => OnClose.InvokeAsync(_migrationStarted);

    private async Task StartMigration()
    {
        if (!CanStart) return;

        _isBusy = true;
        _error = null;

        try
        {
            var result = await AdminClient.StartStorageMigrationAsync(_model).ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                _error = result.ErrorMessage ?? "Failed to start migration";
                return;
            }

            _migrationStarted = true;
            _migrationProgress = result.Value;
            _activeMigrationId = result.Value.MigrationId;
        }
        finally
        {
            _isBusy = false;
        }
    }

    private async Task AbortMigration()
    {
        if (string.IsNullOrEmpty(_activeMigrationId))
            return;

        _isBusy = true;
        _error = null;

        try
        {
            var result = await AdminClient.AbortStorageMigrationAsync(_activeMigrationId).ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                _error = result.ErrorMessage ?? "Failed to abort migration";
                return;
            }

            if (_migrationProgress is not null)
                _migrationProgress = _migrationProgress with { Status = "Aborted" };

            _migrationStarted = false;
        }
        finally
        {
            _isBusy = false;
        }
    }
}
