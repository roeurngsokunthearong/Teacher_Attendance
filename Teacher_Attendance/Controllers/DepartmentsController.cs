using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Teacher_Attendance.Models;
using Teacher_Attendance.Models.Entities;
using Teacher_Attendance.Models.ViewModels;
using Teacher_Attendance.Services;

namespace Teacher_Attendance.Controllers;

[Authorize]
public class DepartmentsController(
    AttendanceDbContext context,
    IAuditLogger? auditLogger = null) : Controller
{
    public async Task<IActionResult> Index()
    {
        var departments = await context.Departments
            .AsNoTracking()
            .OrderBy(d => d.DeptName)
            .ToListAsync();

        var teachers = await context.Teachers
            .AsNoTracking()
            .ToListAsync();

        var pendingLeavesCount = await context.LeaveRequests
            .AsNoTracking()
            .CountAsync(l => l.ApprovalStatus == "PENDING");

        ViewBag.PendingLeavesCount = pendingLeavesCount;
        ViewBag.DepartmentList = departments;
        ViewBag.TeacherCountsByDept = teachers
            .Where(t => !string.IsNullOrWhiteSpace(t.Department))
            .GroupBy(t => t.Department!.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

        return View(new DashboardViewModel
        {
            Teachers = teachers,
            PendingLeavesCount = pendingLeavesCount
        });
    }

    [Authorize(Roles = "ADMIN")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(string deptName, string? building)
    {
        if (string.IsNullOrWhiteSpace(deptName))
        {
            TempData["Error"] = "Department name is required.";
            return RedirectToAction(nameof(Index));
        }

        var cleanName = deptName.Trim();
        var cleanBuilding = string.IsNullOrWhiteSpace(building) ? "Academic Campus" : building.Trim();

        try
        {
            var exists = await context.Departments
                .AnyAsync(d => d.DeptName.ToLower() == cleanName.ToLowerInvariant());

            if (exists)
            {
                TempData["Error"] = $"Department '{cleanName}' already exists.";
                return RedirectToAction(nameof(Index));
            }

            var dept = new Department
            {
                DeptName = cleanName,
                Building = cleanBuilding
            };

            context.Departments.Add(dept);
            await context.SaveChangesAsync();

            if (auditLogger is not null)
            {
                await auditLogger.LogAsync(
                    entityName: "Departments",
                    entityId: dept.DeptId.ToString(),
                    actionType: "CREATE_DEPARTMENT",
                    newValue: $"Name={cleanName}, Building={cleanBuilding}");
            }

            TempData["Success"] = $"Added department '{cleanName}'.";
        }
        catch (Exception ex)
        {
            TempData["Error"] = ex.InnerException?.Message ?? ex.Message;
        }

        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = "ADMIN")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int deptId, string deptName, string? building)
    {
        var dept = await context.Departments.FindAsync(deptId);
        if (dept is null)
        {
            TempData["Error"] = "Department not found.";
            return RedirectToAction(nameof(Index));
        }

        if (string.IsNullOrWhiteSpace(deptName))
        {
            TempData["Error"] = "Department name is required.";
            return RedirectToAction(nameof(Index));
        }

        var cleanName = deptName.Trim();
        var cleanBuilding = string.IsNullOrWhiteSpace(building) ? "Academic Campus" : building.Trim();
        var oldName = dept.DeptName;
        var oldBuilding = dept.Building;

        dept.DeptName = cleanName;
        dept.Building = cleanBuilding;

        var affectedCount = 0;
        if (!string.Equals(oldName, cleanName, StringComparison.Ordinal))
        {
            var affectedTeachers = await context.Teachers
                .Where(t => t.Department != null && t.Department.Trim().ToLower() == oldName.Trim().ToLowerInvariant())
                .ToListAsync();

            affectedCount = affectedTeachers.Count;
            foreach (var t in affectedTeachers)
            {
                t.Department = cleanName;
            }
        }

        await context.SaveChangesAsync();

        if (auditLogger is not null)
        {
            await auditLogger.LogAsync(
                entityName: "Departments",
                entityId: dept.DeptId.ToString(),
                actionType: "EDIT_DEPARTMENT",
                oldValue: $"Name={oldName}, Building={oldBuilding}",
                newValue: $"Name={cleanName}, Building={cleanBuilding}, TeachersUpdated={affectedCount}");
        }

        TempData["Success"] = $"Updated department '{dept.DeptName}'.";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = "ADMIN")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int deptId)
    {
        var dept = await context.Departments.FindAsync(deptId);
        if (dept is null)
        {
            TempData["Error"] = "Department not found.";
            return RedirectToAction(nameof(Index));
        }

        var hasTeachers = await context.Teachers
            .AnyAsync(t => t.Department != null && t.Department.Trim().ToLower() == dept.DeptName.Trim().ToLowerInvariant());

        if (hasTeachers)
        {
            TempData["Error"] = $"Cannot delete '{dept.DeptName}' because teachers are still assigned to it.";
            return RedirectToAction(nameof(Index));
        }

        var deptName = dept.DeptName;
        var building = dept.Building;

        context.Departments.Remove(dept);
        await context.SaveChangesAsync();

        if (auditLogger is not null)
        {
            await auditLogger.LogAsync(
                entityName: "Departments",
                entityId: deptId.ToString(),
                actionType: "DELETE_DEPARTMENT",
                oldValue: $"Name={deptName}, Building={building}");
        }

        TempData["Success"] = $"Deleted department '{deptName}'.";
        return RedirectToAction(nameof(Index));
    }
}