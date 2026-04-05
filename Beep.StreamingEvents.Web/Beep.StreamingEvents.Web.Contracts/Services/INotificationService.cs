namespace Beep.StreamingEvents.Web.Contracts.Services;

/// <summary>Abstraction for showing toast notifications in the UI.</summary>
public interface INotificationService
{
    void ShowSuccess(string message);
    void ShowError(string message);
    void ShowWarning(string message);
    void ShowInfo(string message);
}
