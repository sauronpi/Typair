namespace Typair.Services;

public interface IAccessibilityPermission
{
    bool HasAccess { get; }
    bool RequestAccessAndOpenSettings();
}
