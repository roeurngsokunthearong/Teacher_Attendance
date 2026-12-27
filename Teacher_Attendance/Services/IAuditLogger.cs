namespace Teacher_Attendance.Services;

public interface IAuditLogger
{
    Task LogAsync(
        string entityName,
        string? entityId,
        string actionType,
        string? oldValue = null,
        string? newValue = null,
        string? actorName = null);
}