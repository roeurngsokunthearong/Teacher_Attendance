using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Oracle.ManagedDataAccess.Client;
using Teacher_Attendance.Models;
using Teacher_Attendance.Models.Entities;
using Teacher_Attendance.Models.ViewModels;
using Teacher_Attendance.Services;

namespace Teacher_Attendance.Controllers;

[Authorize]
public class TeachersController(
    AttendanceDbContext context,
    IOracleAttendanceService oracleService,
    IAuditLogger? auditLogger = null) : Controller
{
    private static readonly HashSet<string> AllowedImageTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg",
        "image/png",
        "image/webp"
    };

    private const long MaxPhotoBytes = 5 * 1024 * 1024;

    public async Task<IActionResult> Index()
    {
        var today = DateTime.Today;
        var teachers = await context.Teachers
            .AsNoTracking()
            .Where(t => t.Status == null || t.Status.ToUpper() != "STOPPED")
            .OrderBy(t => t.TeacherId)
            .ToListAsync();

        var monthlyRows = new List<TeacherMonthlyReportRow>();
        foreach (var t in teachers)
        {
            var lateCount = await oracleService.GetMonthlyLateCountAsync(t.TeacherId, today.Year, today.Month);
            monthlyRows.Add(new TeacherMonthlyReportRow
            {
                TeacherId = t.TeacherId,
                TeacherCode = t.TeacherCode,
                FullName = t.FullName,
                Department = t.Department,
                MonthlyLateCount = lateCount,
                HasPhoto = t.PhotoBlob is { Length: > 0 }
            });
        }

        var pendingLeavesCount = await context.LeaveRequests
            .AsNoTracking()
            .CountAsync(l => l.ApprovalStatus != null && l.ApprovalStatus.ToUpper() == "PENDING");
        ViewBag.PendingLeavesCount = pendingLeavesCount;

        ViewBag.Departments = await context.Departments
            .AsNoTracking()
            .OrderBy(d => d.DeptName)
            .Select(d => d.DeptName)
            .ToListAsync();

        var vm = new DashboardViewModel
        {
            TotalTeachers = teachers.Count,
            PendingLeavesCount = pendingLeavesCount,
            Teachers = teachers,
            MonthlyReport = monthlyRows
        };

        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Profile(int id)
    {
        var teacher = await context.Teachers
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.TeacherId == id);

        if (teacher is null)
        {
            TempData["Error"] = "Teacher not found.";
            return RedirectToAction(nameof(Index));
        }

        var today = DateTime.Today;
        var monthlyLateCount = await oracleService.GetMonthlyLateCountAsync(
            teacher.TeacherId,
            today.Year,
            today.Month);

        var leaves = await context.LeaveRequests
            .AsNoTracking()
            .Where(l => l.TeacherId == teacher.TeacherId)
            .OrderByDescending(l => l.StartDate)
            .ThenByDescending(l => l.LeaveId)
            .ToListAsync();

        var approvedLeaves = leaves
            .Where(l => string.Equals((l.ApprovalStatus ?? "").Trim(), "APPROVED", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var pendingLeavesCount = await context.LeaveRequests
            .AsNoTracking()
            .CountAsync(l => l.ApprovalStatus != null && l.ApprovalStatus.ToUpper() == "PENDING");

        ViewBag.Departments = await context.Departments
            .AsNoTracking()
            .OrderBy(d => d.DeptName)
            .Select(d => d.DeptName)
            .ToListAsync();

        ViewBag.PendingLeavesCount = pendingLeavesCount;
        ViewBag.MonthlyLateCount = monthlyLateCount;
        ViewBag.TotalLeaves = leaves.Count;
        ViewBag.ApprovedLeavesCount = approvedLeaves.Count;
        ViewBag.ApprovedLeavesDays = approvedLeaves.Sum(l => Math.Max(1, (l.EndDate.Date - l.StartDate.Date).Days + 1));
        ViewBag.PendingTeacherLeavesCount = leaves.Count(l =>
            string.Equals((l.ApprovalStatus ?? "").Trim(), "PENDING", StringComparison.OrdinalIgnoreCase));
        ViewBag.LeavesHistory = leaves;

        return View(teacher);
    }

    [HttpPost]
    [Authorize(Roles = "ADMIN")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        string? teacherCode,
        string fullName,
        string? gmail,
        string? department,
        int? hireYear,
        string? shiftName,
        string? phone,
        IFormFile? photo)
    {
        if (string.IsNullOrWhiteSpace(fullName))
        {
            TempData["Error"] = "Full Name is required.";
            return RedirectToAction(nameof(Index));
        }

        var cleanGmail = NormalizeGmail(gmail);
        if (string.IsNullOrWhiteSpace(cleanGmail))
        {
            TempData["Error"] = "Teacher Gmail is required.";
            return RedirectToAction(nameof(Index));
        }

        var finalCode = string.Empty;

        try
        {
            var allGmails = await context.Teachers
                .AsNoTracking()
                .Where(t => t.Gmail != null)
                .Select(t => t.Gmail!)
                .ToListAsync();

            if (allGmails.Any(g => string.Equals(NormalizeGmail(g), cleanGmail, StringComparison.OrdinalIgnoreCase)))
            {
                TempData["Error"] = $"Gmail '{cleanGmail}' is already used by another teacher.";
                return RedirectToAction(nameof(Index));
            }

            var cleanPhone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();

            if (!string.IsNullOrEmpty(cleanPhone))
            {
                var phoneExists = await context.Teachers
                    .AsNoTracking()
                    .AnyAsync(t =>
                        (t.Status == null || t.Status.ToUpper() != "STOPPED") &&
                        t.Phone != null &&
                        t.Phone.Trim() == cleanPhone);

                if (phoneExists)
                {
                    TempData["Error"] = $"Phone number '{cleanPhone}' is already used by another teacher.";
                    return RedirectToAction(nameof(Index));
                }
            }

            finalCode = string.IsNullOrWhiteSpace(teacherCode)
                ? await GenerateNextTeacherCodeAsync()
                : teacherCode.Trim();

            var codeExists = await context.Teachers
                .AsNoTracking()
                .AnyAsync(t => t.TeacherCode.ToUpper() == finalCode.ToUpperInvariant());

            if (codeExists)
            {
                finalCode = await GenerateNextTeacherCodeAsync();
            }

            byte[]? photoBytes = null;
            string? mimeType = null;

            if (photo is { Length: > 0 })
            {
                if (!TryValidatePhoto(photo, out var photoError))
                {
                    TempData["Error"] = photoError;
                    return RedirectToAction(nameof(Index));
                }

                await using var ms = new MemoryStream();
                await photo.CopyToAsync(ms);
                photoBytes = ms.ToArray();
                mimeType = photo.ContentType;
            }

            var normalizedYear = hireYear is >= 1 and <= 4 ? hireYear.Value : 1;

            var teacher = new Teacher
            {
                TeacherCode = finalCode,
                FullName = fullName.Trim(),
                Gmail = cleanGmail,
                Department = department?.Trim(),
                HireYear = normalizedYear,
                ShiftName = shiftName?.Trim(),
                Phone = cleanPhone,
                Status = "ACTIVE",
                PhotoBlob = photoBytes,
                PhotoMimeType = mimeType
            };

            context.Teachers.Add(teacher);
            await context.SaveChangesAsync();

            if (auditLogger is not null)
            {
                await auditLogger.LogAsync(
                    entityName: "TEACHERS",
                    entityId: teacher.TeacherId.ToString(),
                    actionType: "CREATE_TEACHER",
                    newValue: $"Code={teacher.TeacherCode}, Name={teacher.FullName}, Shift={teacher.ShiftName}",
                    actorName: User.Identity?.Name);
            }

            TempData["Success"] = $"Added teacher '{teacher.FullName}' ({teacher.TeacherCode}) successfully.";
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            TempData["Error"] = $"Teacher code '{finalCode}' already exists in Oracle (possibly STOPPED). Please try again.";
        }
        catch (Exception ex)
        {
            TempData["Error"] = ex.InnerException?.Message ?? ex.Message;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Authorize(Roles = "ADMIN")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(
        int teacherId,
        string teacherCode,
        string fullName,
        string? gmail,
        string? department,
        int? hireYear,
        string? shiftName,
        string? phone,
        string? status,
        IFormFile? photo,
        bool returnToProfile = false)
    {
        var teacher = await context.Teachers.FindAsync(teacherId);
        if (teacher is null)
        {
            TempData["Error"] = "Teacher not found.";
            return RedirectToAction(nameof(Index));
        }

        if (string.IsNullOrWhiteSpace(teacherCode) || string.IsNullOrWhiteSpace(fullName))
        {
            TempData["Error"] = "Teacher Code and Full Name are required.";
            return returnToProfile
                ? RedirectToAction(nameof(Profile), new { id = teacherId })
                : RedirectToAction(nameof(Index));
        }

        var cleanGmail = NormalizeGmail(gmail);
        if (string.IsNullOrWhiteSpace(cleanGmail))
        {
            TempData["Error"] = "Teacher Gmail is required.";
            return returnToProfile
                ? RedirectToAction(nameof(Profile), new { id = teacherId })
                : RedirectToAction(nameof(Index));
        }

        try
        {
            var otherGmails = await context.Teachers
                .AsNoTracking()
                .Where(t => t.TeacherId != teacherId && t.Gmail != null)
                .Select(t => t.Gmail!)
                .ToListAsync();

            if (otherGmails.Any(g => string.Equals(NormalizeGmail(g), cleanGmail, StringComparison.OrdinalIgnoreCase)))
            {
                TempData["Error"] = $"Gmail '{cleanGmail}' is already used by another teacher.";
                return returnToProfile
                    ? RedirectToAction(nameof(Profile), new { id = teacherId })
                    : RedirectToAction(nameof(Index));
            }

            var cleanPhone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();

            if (!string.IsNullOrEmpty(cleanPhone))
            {
                var phoneExists = await context.Teachers
                    .AsNoTracking()
                    .AnyAsync(t =>
                        t.TeacherId != teacherId &&
                        (t.Status == null || t.Status.ToUpper() != "STOPPED") &&
                        t.Phone != null &&
                        t.Phone.Trim() == cleanPhone);

                if (phoneExists)
                {
                    TempData["Error"] = $"Phone number '{cleanPhone}' is already used by another teacher.";
                    return returnToProfile
                        ? RedirectToAction(nameof(Profile), new { id = teacherId })
                        : RedirectToAction(nameof(Index));
                }
            }

            var oldStatus = teacher.Status;
            var oldShift = teacher.ShiftName;

            var cleanStatus = (status ?? teacher.Status ?? "ACTIVE").Trim().ToUpperInvariant();
            if (cleanStatus is "ACTIVE" or "STOPPED")
            {
                teacher.Status = cleanStatus;
            }

            teacher.TeacherCode = teacherCode.Trim();
            teacher.FullName = fullName.Trim();
            teacher.Gmail = cleanGmail;
            teacher.Department = department?.Trim();
            if (hireYear is >= 1 and <= 4)
            {
                teacher.HireYear = hireYear.Value;
            }
            teacher.ShiftName = shiftName?.Trim();
            teacher.Phone = cleanPhone;

            if (photo is { Length: > 0 })
            {
                if (!TryValidatePhoto(photo, out var photoError))
                {
                    TempData["Error"] = photoError;
                    return returnToProfile
                        ? RedirectToAction(nameof(Profile), new { id = teacherId })
                        : RedirectToAction(nameof(Index));
                }

                await using var ms = new MemoryStream();
                await photo.CopyToAsync(ms);
                teacher.PhotoBlob = ms.ToArray();
                teacher.PhotoMimeType = photo.ContentType;
            }

            await context.SaveChangesAsync();

            if (auditLogger is not null)
            {
                await auditLogger.LogAsync(
                    entityName: "TEACHERS",
                    entityId: teacher.TeacherId.ToString(),
                    actionType: "EDIT_TEACHER",
                    oldValue: $"Status={oldStatus}, Shift={oldShift}",
                    newValue: $"Status={teacher.Status}, Shift={teacher.ShiftName}",
                    actorName: User.Identity?.Name);
            }

            TempData["Success"] = $"Updated teacher '{teacher.FullName}' successfully.";
        }
        catch (Exception ex)
        {
            TempData["Error"] = ex.InnerException?.Message ?? ex.Message;
        }

        return returnToProfile
            ? RedirectToAction(nameof(Profile), new { id = teacherId })
            : RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Authorize(Roles = "ADMIN")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int teacherId)
    {
        var teacher = await context.Teachers.FindAsync(teacherId);
        if (teacher is null)
        {
            TempData["Error"] = "Teacher not found.";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            var oldStatus = teacher.Status;
            teacher.Status = "STOPPED";
            await context.SaveChangesAsync();

            if (auditLogger is not null)
            {
                await auditLogger.LogAsync(
                    entityName: "TEACHERS",
                    entityId: teacher.TeacherId.ToString(),
                    actionType: "STOP_TEACHER",
                    oldValue: $"Status={oldStatus}",
                    newValue: "Status=STOPPED",
                    actorName: User.Identity?.Name);
            }

            TempData["Success"] = $"'{teacher.FullName}' បានឈប់ (Status: STOPPED) — ទិន្នន័យនៅរក្សាទុកក្នុង Oracle។";
        }
        catch (Exception ex)
        {
            TempData["Error"] = ex.InnerException?.Message ?? ex.Message;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Authorize(Roles = "ADMIN")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UploadPhoto(int teacherId, IFormFile? photo, bool returnToProfile = false)
    {
        if (photo is null or { Length: 0 })
        {
            TempData["Error"] = "Please select an image file.";
            return returnToProfile
                ? RedirectToAction(nameof(Profile), new { id = teacherId })
                : RedirectToAction(nameof(Index));
        }

        if (!TryValidatePhoto(photo, out var photoError))
        {
            TempData["Error"] = photoError;
            return returnToProfile
                ? RedirectToAction(nameof(Profile), new { id = teacherId })
                : RedirectToAction(nameof(Index));
        }

        try
        {
            var teacher = await context.Teachers.FindAsync(teacherId);
            if (teacher is null)
            {
                TempData["Error"] = "Teacher not found.";
                return RedirectToAction(nameof(Index));
            }

            await using var ms = new MemoryStream();
            await photo.CopyToAsync(ms);
            teacher.PhotoBlob = ms.ToArray();
            teacher.PhotoMimeType = photo.ContentType;

            await context.SaveChangesAsync();

            if (auditLogger is not null)
            {
                await auditLogger.LogAsync(
                    entityName: "TEACHERS",
                    entityId: teacher.TeacherId.ToString(),
                    actionType: "UPLOAD_PHOTO",
                    newValue: $"Mime={teacher.PhotoMimeType}, Bytes={teacher.PhotoBlob.Length}",
                    actorName: User.Identity?.Name);
            }

            TempData["Success"] = "Teacher photo saved to Oracle.";
        }
        catch (Exception ex)
        {
            TempData["Error"] = ex.InnerException?.Message ?? ex.Message;
        }

        return returnToProfile
            ? RedirectToAction(nameof(Profile), new { id = teacherId })
            : RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> TeacherPhoto(int id)
    {
        var teacher = await context.Teachers
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.TeacherId == id);

        if (teacher?.PhotoBlob is not { Length: > 0 })
        {
            return NotFound();
        }

        return File(teacher.PhotoBlob, teacher.PhotoMimeType ?? "image/jpeg");
    }

    private static bool TryValidatePhoto(IFormFile photo, out string error)
    {
        if (photo.Length > MaxPhotoBytes)
        {
            error = "Photo size must be 5MB or less.";
            return false;
        }

        if (!AllowedImageTypes.Contains(photo.ContentType))
        {
            error = "Only JPG, PNG, and WEBP images are allowed.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex)
    {
        if (ex.InnerException is OracleException oraEx && oraEx.Number == 1)
            return true;

        return ex.InnerException?.Message.Contains("ORA-00001", StringComparison.OrdinalIgnoreCase) == true;
    }

    private static string NormalizeGmail(string? gmail) =>
        (gmail ?? string.Empty).Trim().ToLowerInvariant();

    private async Task<string> GenerateNextTeacherCodeAsync()
    {
        var codes = await context.Teachers
            .AsNoTracking()
            .Select(t => t.TeacherCode)
            .ToListAsync();

        var usedCodes = new HashSet<string>(
            codes.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()),
            StringComparer.OrdinalIgnoreCase);

        var maxNum = 1000;
        foreach (var code in usedCodes)
        {
            var digits = new string(code.Where(char.IsDigit).ToArray());
            if (int.TryParse(digits, out var n) && n > maxNum)
            {
                maxNum = n;
            }
        }

        var candidateNum = maxNum + 1;
        var candidateCode = $"T{candidateNum}";

        while (usedCodes.Contains(candidateCode))
        {
            candidateNum++;
            candidateCode = $"T{candidateNum}";
        }

        return candidateCode;
    }
}
