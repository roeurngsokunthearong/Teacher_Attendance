using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Teacher_Attendance.Models;
using Teacher_Attendance.Models.Entities;
using Teacher_Attendance.Services;

namespace Teacher_Attendance.Controllers;

[Authorize]
public class SchedulesController(
    AttendanceDbContext context,
    IAuditLogger? auditLogger = null) : Controller
{
    public async Task<IActionResult> Index(string? shift, string? search)
    {
        var query = context.Teachers.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(shift) &&
            !string.Equals(shift, "All", StringComparison.OrdinalIgnoreCase))
        {
            var normalizedShift = shift.Trim();
            query = query.Where(t => t.ShiftName == normalizedShift);
        }

        var teachers = await query
            .OrderBy(t => t.TeacherCode)
            .ToListAsync();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim();
            teachers = teachers
                .Where(t =>
                    t.TeacherCode.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    t.FullName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrWhiteSpace(t.Department) &&
                     t.Department.Contains(q, StringComparison.OrdinalIgnoreCase)))
                .ToList();
        }

        var allTeachers = await context.Teachers.AsNoTracking().ToListAsync();

        var scheduleRows = await context.TeacherSchedules
            .AsNoTracking()
            .OrderByDescending(s => s.UpdatedAt)
            .ThenByDescending(s => s.ScheduleId)
            .ToListAsync();

        var schedulesMap = scheduleRows
            .GroupBy(s => s.TeacherId)
            .ToDictionary(g => g.Key, g => g.First());

        ViewBag.SelectedShift = string.IsNullOrWhiteSpace(shift) ? "All" : shift;
        ViewBag.SearchTerm = search ?? string.Empty;
        ViewBag.TotalCount = allTeachers.Count;
        ViewBag.MorningCount = allTeachers.Count(t =>
            string.Equals(t.ShiftName, "Morning", StringComparison.OrdinalIgnoreCase));
        ViewBag.AfternoonCount = allTeachers.Count(t =>
            string.Equals(t.ShiftName, "Afternoon", StringComparison.OrdinalIgnoreCase));
        ViewBag.SchedulesMap = schedulesMap;

        return View(teachers);
    }

    [HttpPost]
    [Authorize(Roles = "ADMIN")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangeShift(int teacherId, string shiftName)
    {
        var normalized = shiftName.Trim();
        if (normalized is not ("Morning" or "Afternoon"))
        {
            TempData["Error"] = "Invalid shift selected.";
            return RedirectToAction(nameof(Index));
        }

        var teacher = await context.Teachers.FirstOrDefaultAsync(t => t.TeacherId == teacherId);
        if (teacher is null)
        {
            TempData["Error"] = "Teacher not found.";
            return RedirectToAction(nameof(Index));
        }

        var oldShift = teacher.ShiftName;
        if (string.Equals(oldShift, normalized, StringComparison.OrdinalIgnoreCase))
        {
            TempData["Success"] = $"Shift for {teacher.FullName} is already {normalized}.";
            return RedirectToAction(nameof(Index));
        }

        teacher.ShiftName = normalized;
        await context.SaveChangesAsync();

        if (auditLogger is not null)
        {
            await auditLogger.LogAsync(
                entityName: "TEACHERS",
                entityId: teacher.TeacherId.ToString(),
                actionType: "CHANGE_SHIFT",
                oldValue: $"Shift={oldShift}",
                newValue: $"Shift={normalized} ({teacher.TeacherCode} - {teacher.FullName})",
                actorName: User.Identity?.Name);
        }

        TempData["Success"] = $"Updated shift for {teacher.FullName} to {normalized}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Authorize(Roles = "ADMIN")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateSchedule(
        int teacherId,
        string? teachingDays,
        string? building,
        string? room,
        string? notes)
    {
        var teacher = await context.Teachers
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.TeacherId == teacherId);

        if (teacher is null)
        {
            TempData["Error"] = "Teacher not found.";
            return RedirectToAction(nameof(Index));
        }

        var schedule = await context.TeacherSchedules
            .OrderByDescending(s => s.UpdatedAt)
            .ThenByDescending(s => s.ScheduleId)
            .FirstOrDefaultAsync(s => s.TeacherId == teacherId);

        var oldValue = schedule is null
            ? null
            : $"Shift={schedule.ShiftName}, Days={schedule.TeachingDays ?? ""}, Bldg={schedule.Building ?? ""}, Room={schedule.Room ?? ""}";

        var normalizedShift = string.IsNullOrWhiteSpace(teacher.ShiftName)
            ? "Morning"
            : teacher.ShiftName.Trim();
        var normalizedDays = NormalizeNullable(teachingDays) ?? "Mon-Fri";

        if (schedule is null)
        {
            schedule = new TeacherSchedule
            {
                TeacherId = teacherId,
                ShiftName = normalizedShift,
                DayOfWeek = normalizedDays,
                TeachingDays = normalizedDays,
                Building = NormalizeNullable(building),
                Room = NormalizeNullable(room),
                Notes = NormalizeNullable(notes),
                UpdatedAt = DateTime.UtcNow
            };
            context.TeacherSchedules.Add(schedule);
        }
        else
        {
            schedule.ShiftName = normalizedShift;
            schedule.DayOfWeek = normalizedDays;
            schedule.TeachingDays = normalizedDays;
            schedule.Building = NormalizeNullable(building);
            schedule.Room = NormalizeNullable(room);
            schedule.Notes = NormalizeNullable(notes);
            schedule.UpdatedAt = DateTime.UtcNow;
        }

        await context.SaveChangesAsync();

        if (auditLogger is not null)
        {
            var newValue =
                $"Code={teacher.TeacherCode}, Shift={schedule.ShiftName}, Days={schedule.TeachingDays ?? ""}, Bldg={schedule.Building ?? ""}, Room={schedule.Room ?? ""}";

            await auditLogger.LogAsync(
                entityName: "TEACHER_SCHEDULES",
                entityId: teacherId.ToString(),
                actionType: "UPDATE_SCHEDULE",
                oldValue: oldValue,
                newValue: newValue,
                actorName: User.Identity?.Name);
        }

        TempData["Success"] = $"Saved schedule for {teacher.FullName}.";
        return RedirectToAction(nameof(Index));
    }

    private static string? NormalizeNullable(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
