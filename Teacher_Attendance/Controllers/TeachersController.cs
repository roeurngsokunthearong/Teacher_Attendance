using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Teacher_Attendance.Models;
using Teacher_Attendance.Models.Entities;
using Teacher_Attendance.Models.ViewModels;
using Teacher_Attendance.Services;

namespace Teacher_Attendance.Controllers;

public class TeachersController : Controller
{
    private readonly AttendanceDbContext _context;
    private readonly IOracleAttendanceService _oracleService;

    public TeachersController(AttendanceDbContext context, IOracleAttendanceService oracleService)
    {
        _context = context;
        _oracleService = oracleService;
    }

    public async Task<IActionResult> Index()
    {
        var today = DateTime.Today;
        var teachers = await _context.Teachers
            .Where(t => t.Status != "STOPPED")
            .OrderBy(t => t.TeacherId)
            .ToListAsync();

        var monthlyRows = new List<TeacherMonthlyReportRow>();
        foreach (var t in teachers)
        {
            var lateCount = await _oracleService.GetMonthlyLateCountAsync(t.TeacherId, today.Year, today.Month);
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

        var pendingLeavesCount = await _context.LeaveRequests
            .CountAsync(l => l.ApprovalStatus == "PENDING");
        ViewBag.PendingLeavesCount = pendingLeavesCount;

        ViewBag.Departments = await _context.Departments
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

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        string? teacherCode,
        string fullName,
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

        try
        {
            var cleanPhone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();

            if (!string.IsNullOrEmpty(cleanPhone))
            {
                var phoneExists = await _context.Teachers
                    .AnyAsync(t => t.Status != "STOPPED" && t.Phone != null && t.Phone.Trim() == cleanPhone);

                if (phoneExists)
                {
                    TempData["Error"] = $"Phone number '{cleanPhone}' is already used by another teacher.";
                    return RedirectToAction(nameof(Index));
                }
            }

            var finalCode = string.IsNullOrWhiteSpace(teacherCode)
                ? await GenerateNextTeacherCodeAsync()
                : teacherCode.Trim();

            byte[]? photoBytes = null;
            string? mimeType = null;

            if (photo is { Length: > 0 })
            {
                using var ms = new MemoryStream();
                await photo.CopyToAsync(ms);
                photoBytes = ms.ToArray();
                mimeType = photo.ContentType;
            }

            var normalizedYear = hireYear is >= 1 and <= 4 ? hireYear.Value : 1;

            var teacher = new Teacher
            {
                TeacherCode = finalCode,
                FullName = fullName.Trim(),
                Department = department?.Trim(),
                HireYear = normalizedYear,
                ShiftName = shiftName?.Trim(),
                Phone = cleanPhone,
                Status = "ACTIVE",
                PhotoBlob = photoBytes,
                PhotoMimeType = mimeType
            };

            _context.Teachers.Add(teacher);
            await _context.SaveChangesAsync();
            TempData["Success"] = $"Added teacher '{teacher.FullName}' ({teacher.TeacherCode}) successfully.";
        }
        catch (Exception ex)
        {
            TempData["Error"] = ex.InnerException?.Message ?? ex.Message;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(
        int teacherId,
        string teacherCode,
        string fullName,
        string? department,
        int? hireYear,
        string? shiftName,
        string? phone,
        IFormFile? photo)
    {
        var teacher = await _context.Teachers.FindAsync(teacherId);
        if (teacher is null)
        {
            TempData["Error"] = "Teacher not found.";
            return RedirectToAction(nameof(Index));
        }

        if (string.IsNullOrWhiteSpace(teacherCode) || string.IsNullOrWhiteSpace(fullName))
        {
            TempData["Error"] = "Teacher Code and Full Name are required.";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            var cleanPhone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();

            if (!string.IsNullOrEmpty(cleanPhone))
            {
                var phoneExists = await _context.Teachers
                    .AnyAsync(t => t.TeacherId != teacherId && t.Status != "STOPPED" && t.Phone != null && t.Phone.Trim() == cleanPhone);

                if (phoneExists)
                {
                    TempData["Error"] = $"Phone number '{cleanPhone}' is already used by another teacher.";
                    return RedirectToAction(nameof(Index));
                }
            }

            teacher.TeacherCode = teacherCode.Trim();
            teacher.FullName = fullName.Trim();
            teacher.Department = department?.Trim();
            if (hireYear is >= 1 and <= 4)
            {
                teacher.HireYear = hireYear.Value;
            }
            teacher.ShiftName = shiftName?.Trim();
            teacher.Phone = cleanPhone;

            if (photo is { Length: > 0 })
            {
                using var ms = new MemoryStream();
                await photo.CopyToAsync(ms);
                teacher.PhotoBlob = ms.ToArray();
                teacher.PhotoMimeType = photo.ContentType;
            }

            await _context.SaveChangesAsync();
            TempData["Success"] = $"Updated teacher '{teacher.FullName}' successfully.";
        }
        catch (Exception ex)
        {
            TempData["Error"] = ex.InnerException?.Message ?? ex.Message;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int teacherId)
    {
        var teacher = await _context.Teachers.FindAsync(teacherId);
        if (teacher is null)
        {
            TempData["Error"] = "Teacher not found.";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            // មិនលុបចេញពី Oracle ទេ — គ្រាន់តែដាក់ស្ថានភាព "បានឈប់" (STOPPED)
            teacher.Status = "STOPPED";
            await _context.SaveChangesAsync();
            TempData["Success"] = $"'{teacher.FullName}' បានឈប់ (Status: STOPPED) — ទិន្នន័យនៅរក្សាទុកក្នុង Oracle។";
        }
        catch (Exception ex)
        {
            TempData["Error"] = ex.InnerException?.Message ?? ex.Message;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UploadPhoto(int teacherId, IFormFile? photo)
    {
        if (photo is null or { Length: 0 })
        {
            TempData["Error"] = "Please select an image file.";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            var teacher = await _context.Teachers.FindAsync(teacherId);
            if (teacher is null)
            {
                TempData["Error"] = "Teacher not found.";
                return RedirectToAction(nameof(Index));
            }

            using var ms = new MemoryStream();
            await photo.CopyToAsync(ms);
            teacher.PhotoBlob = ms.ToArray();
            teacher.PhotoMimeType = photo.ContentType;

            await _context.SaveChangesAsync();
            TempData["Success"] = "Teacher photo saved to Oracle.";
        }
        catch (Exception ex)
        {
            TempData["Error"] = ex.InnerException?.Message ?? ex.Message;
        }

        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> TeacherPhoto(int id)
    {
        var teacher = await _context.Teachers.FindAsync(id);
        if (teacher?.PhotoBlob is not { Length: > 0 })
        {
            return NotFound();
        }

        return File(teacher.PhotoBlob, teacher.PhotoMimeType ?? "image/jpeg");
    }

    private async Task<string> GenerateNextTeacherCodeAsync()
    {
        var codes = await _context.Teachers
            .Select(t => t.TeacherCode)
            .ToListAsync();

        var maxNum = 1000;
        foreach (var code in codes)
        {
            if (string.IsNullOrWhiteSpace(code)) continue;
            var digits = new string(code.Where(char.IsDigit).ToArray());
            if (int.TryParse(digits, out var n) && n > maxNum)
            {
                maxNum = n;
            }
        }

        return $"T{maxNum + 1}";
    }
}