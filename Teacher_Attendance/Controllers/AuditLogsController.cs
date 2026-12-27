using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Teacher_Attendance.Models;

namespace Teacher_Attendance.Controllers;

[Authorize]
public class AuditLogsController(AttendanceDbContext context) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(string? entity, string? actionType)
    {
        var query = context.AuditLogs.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(entity))
        {
            query = query.Where(a => a.EntityName == entity);
        }

        if (!string.IsNullOrWhiteSpace(actionType))
        {
            query = query.Where(a => a.ActionType == actionType);
        }

        var logs = await query
            .OrderByDescending(a => a.CreatedAt)
            .Take(200)
            .ToListAsync();

        ViewBag.Entity = entity;
        ViewBag.ActionType = actionType;
        return View(logs);
    }
}