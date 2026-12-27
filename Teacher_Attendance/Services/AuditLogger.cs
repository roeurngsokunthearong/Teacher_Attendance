using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Teacher_Attendance.Models;
using Teacher_Attendance.Models.Entities;

namespace Teacher_Attendance.Services;

public class AuditLogger(
    AttendanceDbContext context,
    IHttpContextAccessor httpContextAccessor) : IAuditLogger
{
    private static string? Truncate(string? value, int maxLength = 500) =>
        string.IsNullOrEmpty(value) || value.Length <= maxLength
            ? value
            : value[..maxLength];

    public async Task LogAsync(
        string entityName,
        string? entityId,
        string actionType,
        string? oldValue = null,
        string? newValue = null,
        string? actorName = null)
    {
        var httpContext = httpContextAccessor.HttpContext;
        var resolvedActor = actorName
                            ?? httpContext?.User?.Identity?.Name
                            ?? httpContext?.User?.FindFirstValue(ClaimTypes.Email)
                            ?? "System";

        var entry = new AuditLog
        {
            EntityName = entityName,
            EntityId = Truncate(entityId, 50),
            ActionType = actionType.ToUpperInvariant(),
            OldValue = Truncate(oldValue),
            NewValue = Truncate(newValue),
            ActorName = Truncate(resolvedActor, 100),
            CreatedAt = DateTime.UtcNow
        };

        context.AuditLogs.Add(entry);
        await context.SaveChangesAsync();
    }
}