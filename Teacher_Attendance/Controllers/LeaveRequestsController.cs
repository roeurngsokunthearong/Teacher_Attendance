using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Teacher_Attendance.Models;
using Teacher_Attendance.Models.ViewModels;
using Teacher_Attendance.Services;

namespace Teacher_Attendance.Controllers;

[Authorize]
public class LeaveRequestsController(
    AttendanceDbContext context,
    IOracleAttendanceService oracleService,
    IAuditLogger? auditLogger = null) : Controller
{
    private sealed record LeaveOverlapInfo(int LeaveId, string ApprovalStatus, DateTime StartDate, DateTime EndDate);

    public async Task<IActionResult> Index(
        DateTime? fromDate = null,
        DateTime? toDate = null,
        string? status = null,
        string? search = null)
    {
        var today = DateTime.Today;
        var startDate = (fromDate ?? new DateTime(today.Year, today.Month, 1)).Date;
        var endDate = (toDate ?? new DateTime(today.Year, today.Month, DateTime.DaysInMonth(today.Year, today.Month))).Date;

        if (endDate < startDate)
        {
            (startDate, endDate) = (endDate, startDate);
        }

        var selectedStatus = string.IsNullOrWhiteSpace(status) ? "ALL" : status.Trim().ToUpperInvariant();
        var cleanSearch = (search ?? string.Empty).Trim();

        var teachers = await context.Teachers
            .AsNoTracking()
            .Where(t => t.Status != "STOPPED")
            .OrderBy(t => t.FullName)
            .ToListAsync();

        var allLeaves = await context.LeaveRequests
            .AsNoTracking()
            .Include(l => l.Teacher)
            .OrderByDescending(l => l.LeaveId)
            .ToListAsync();

        var filteredLeaves = allLeaves
            .Where(l => l.StartDate.Date <= endDate && l.EndDate.Date >= startDate)
            .ToList();

        if (selectedStatus != "ALL")
        {
            filteredLeaves = filteredLeaves
                .Where(l => string.Equals((l.ApprovalStatus ?? "PENDING").Trim(), selectedStatus, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        if (!string.IsNullOrWhiteSpace(cleanSearch))
        {
            var digitsOnly = new string(cleanSearch.Where(char.IsDigit).ToArray());
            var hasId = int.TryParse(digitsOnly, NumberStyles.Integer, CultureInfo.InvariantCulture, out var reqId);

            filteredLeaves = filteredLeaves
                .Where(l =>
                    (hasId && l.LeaveId == reqId) ||
                    $"#{l.LeaveId}".Contains(cleanSearch, StringComparison.OrdinalIgnoreCase) ||
                    (l.Teacher?.FullName?.Contains(cleanSearch, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (l.Teacher?.TeacherCode?.Contains(cleanSearch, StringComparison.OrdinalIgnoreCase) ?? false))
                .ToList();
        }

        var vm = new DashboardViewModel
        {
            TotalTeachers = teachers.Count,
            PendingLeavesCount = allLeaves.Count(l => string.Equals((l.ApprovalStatus ?? "").Trim(), "PENDING", StringComparison.OrdinalIgnoreCase)),
            Teachers = teachers,
            LeaveRequests = filteredLeaves
        };

        ViewBag.FromDate = startDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        ViewBag.ToDate = endDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        ViewBag.SelectedStatus = selectedStatus;
        ViewBag.SearchQuery = cleanSearch;
        ViewBag.PendingLeavesCount = vm.PendingLeavesCount;

        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> Review(int leaveId)
    {
        var current = await context.LeaveRequests
            .AsNoTracking()
            .Include(l => l.Teacher)
            .FirstOrDefaultAsync(l => l.LeaveId == leaveId);

        if (current is null)
        {
            TempData["Error"] = "Leave request not found.";
            return RedirectToAction(nameof(Index));
        }

        var history = await context.LeaveRequests
            .AsNoTracking()
            .Include(l => l.Teacher)
            .Where(l => l.TeacherId == current.TeacherId)
            .OrderByDescending(l => l.StartDate)
            .ThenByDescending(l => l.LeaveId)
            .ToListAsync();

        ViewBag.CurrentLeave = current;
        return View(history);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestLeave(
        int teacherId,
        DateTime startDate,
        DateTime endDate,
        string? reason,
        IFormFile? attachment)
    {
        var start = startDate.Date;
        var end = endDate.Date;

        if (end < start)
        {
            TempData["Error"] = "ថ្ងៃបញ្ចប់ច្បាប់មិនអាចតូចជាងថ្ងៃចាប់ផ្ដើមទេ។";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            var overlap = await FindOverlappingLeaveAsync(
                teacherId: teacherId,
                startDate: start,
                endDate: end,
                excludeLeaveId: null,
                onlyApproved: false);

            if (overlap is not null)
            {
                var s = overlap.StartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var e = overlap.EndDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                TempData["Error"] = $"គ្រូរូបនេះមានសំណើច្បាប់ជាន់ថ្ងៃគ្នារួចហើយ (#{overlap.LeaveId} • {overlap.ApprovalStatus}: {s} ដល់ {e})។";
                return RedirectToAction(nameof(Index));
            }

            byte[]? blob = null;
            string? fileName = null;

            if (attachment is { Length: > 0 })
            {
                await using var ms = new MemoryStream();
                await attachment.CopyToAsync(ms);
                blob = ms.ToArray();
                fileName = attachment.FileName;
            }

            var entry = context.LeaveRequests.Add(new());
            var entity = entry.Entity;

            entity.TeacherId = teacherId;
            entity.StartDate = start;
            entity.EndDate = end;
            entity.Reason = (reason ?? string.Empty).Trim();
            entity.ApprovalStatus = "PENDING";
            entity.AttachmentBlob = blob;
            entity.AttachmentName = fileName;

            await context.SaveChangesAsync();

            if (auditLogger is not null)
            {
                await auditLogger.LogAsync(
                    entityName: "LeaveRequests",
                    entityId: entity.LeaveId.ToString(),
                    actionType: "REQUEST_LEAVE",
                    newValue: $"TeacherId={teacherId}, {start:yyyy-MM-dd}..{end:yyyy-MM-dd}");
            }

            TempData["Success"] = "បានបញ្ជូនសំណើសុំច្បាប់ #" + entity.LeaveId + " រួចរាល់។";
        }
        catch (Exception ex)
        {
            TempData["Error"] = "មានបញ្ហាក្នុងការបញ្ជូនសំណើសុំច្បាប់៖ " + ex.GetBaseException().Message;
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateStatus(
        int leaveId,
        string? status,
        string? fromDate = null,
        string? toDate = null,
        string? statusFilter = null)
    {
        var decision = (status ?? string.Empty).Trim().ToUpperInvariant();
        if (decision is not ("APPROVED" or "REJECTED"))
        {
            return RedirectToAction(nameof(Index), new { fromDate, toDate, status = statusFilter });
        }

        try
        {
            if (decision == "APPROVED")
            {
                var target = await context.LeaveRequests
                    .AsNoTracking()
                    .Where(l => l.LeaveId == leaveId)
                    .Select(l => new { l.TeacherId, l.StartDate, l.EndDate })
                    .FirstOrDefaultAsync();

                if (target is null)
                {
                    TempData["Error"] = "រកមិនឃើញសំណើសុំច្បាប់នេះទេ។";
                    return RedirectToAction(nameof(Index), new { fromDate, toDate, status = statusFilter });
                }

                var approvedOverlap = await FindOverlappingLeaveAsync(
                    teacherId: target.TeacherId,
                    startDate: target.StartDate.Date,
                    endDate: target.EndDate.Date,
                    excludeLeaveId: leaveId,
                    onlyApproved: true);

                if (approvedOverlap is not null)
                {
                    var s = approvedOverlap.StartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    var e = approvedOverlap.EndDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    TempData["Error"] = $"មិនអាច Approve #{leaveId} បានទេ ព្រោះជាន់ជាមួយសំណើដែលបាន Approve រួច (#{approvedOverlap.LeaveId} • {s} ដល់ {e})។";
                    return RedirectToAction(nameof(Index), new { fromDate, toDate, status = statusFilter });
                }
            }

            await oracleService.ApproveLeaveAsync(leaveId, decision);

            if (auditLogger is not null)
            {
                await auditLogger.LogAsync(
                    entityName: "LeaveRequests",
                    entityId: leaveId.ToString(),
                    actionType: decision == "APPROVED" ? "APPROVE_LEAVE" : "REJECT_LEAVE",
                    oldValue: "PENDING",
                    newValue: decision);
            }

            TempData["Success"] = "បានកំណត់ស្ថានភាពសំណើសុំច្បាប់ #" + leaveId + " ទៅជា " + decision + "។";
        }
        catch (Exception ex)
        {
            TempData["Error"] = "មានបញ្ហាក្នុងការកែស្ថានភាពសំណើ៖ " + ex.GetBaseException().Message;
        }

        return RedirectToAction(nameof(Index), new { fromDate, toDate, status = statusFilter });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditLeave(
        int leaveId,
        DateTime startDate,
        DateTime endDate,
        string? reason,
        IFormFile? attachment,
        string? fromDate = null,
        string? toDate = null,
        string? statusFilter = null)
    {
        var start = startDate.Date;
        var end = endDate.Date;

        if (end < start)
        {
            TempData["Error"] = "ថ្ងៃបញ្ចប់ច្បាប់មិនអាចតូចជាងថ្ងៃចាប់ផ្ដើមទេ។";
            return RedirectToAction(nameof(Index), new { fromDate, toDate, status = statusFilter });
        }

        var leave = await context.LeaveRequests.FirstOrDefaultAsync(l => l.LeaveId == leaveId);
        if (leave is null)
        {
            TempData["Error"] = "រកមិនឃើញសំណើសុំច្បាប់ #" + leaveId + " ទេ។";
            return RedirectToAction(nameof(Index), new { fromDate, toDate, status = statusFilter });
        }

        var currentStatus = (leave.ApprovalStatus ?? string.Empty).Trim().ToUpperInvariant();
        if (currentStatus == "APPROVED")
        {
            TempData["Error"] = "សំណើសុំច្បាប់ដែលបាន Approve រួចហើយ មិនអាចកែប្រែបានទេ។";
            return RedirectToAction(nameof(Index), new { fromDate, toDate, status = statusFilter });
        }

        try
        {
            var overlap = await FindOverlappingLeaveAsync(
                teacherId: leave.TeacherId,
                startDate: start,
                endDate: end,
                excludeLeaveId: leaveId,
                onlyApproved: false);

            if (overlap is not null)
            {
                var s = overlap.StartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var e = overlap.EndDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                TempData["Error"] = $"កាលបរិច្ឆេទជាន់ជាមួយសំណើច្បាប់ផ្សេង (#{overlap.LeaveId} • {overlap.ApprovalStatus}: {s} ដល់ {e})។";
                return RedirectToAction(nameof(Index), new { fromDate, toDate, status = statusFilter });
            }

            var oldStart = leave.StartDate.Date;
            var oldEnd = leave.EndDate.Date;

            leave.StartDate = start;
            leave.EndDate = end;
            leave.Reason = string.IsNullOrWhiteSpace(reason) ? leave.Reason : reason.Trim();

            if (attachment is { Length: > 0 })
            {
                await using var ms = new MemoryStream();
                await attachment.CopyToAsync(ms);
                leave.AttachmentBlob = ms.ToArray();
                leave.AttachmentName = attachment.FileName;
            }

            await context.SaveChangesAsync();

            if (auditLogger is not null)
            {
                await auditLogger.LogAsync(
                    entityName: "LeaveRequests",
                    entityId: leave.LeaveId.ToString(),
                    actionType: "EDIT_LEAVE",
                    oldValue: $"{oldStart:yyyy-MM-dd}..{oldEnd:yyyy-MM-dd}",
                    newValue: $"{start:yyyy-MM-dd}..{end:yyyy-MM-dd}");
            }

            TempData["Success"] = "បានកែប្រែសំណើសុំច្បាប់ #" + leave.LeaveId + " រួចរាល់។";
        }
        catch (Exception ex)
        {
            TempData["Error"] = "មានបញ្ហាក្នុងការកែប្រែសំណើសុំច្បាប់៖ " + ex.GetBaseException().Message;
        }

        return RedirectToAction(nameof(Index), new { fromDate, toDate, status = statusFilter });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteLeave(
        int leaveId,
        string? fromDate = null,
        string? toDate = null,
        string? statusFilter = null)
    {
        var leave = await context.LeaveRequests.FirstOrDefaultAsync(l => l.LeaveId == leaveId);
        if (leave is null)
        {
            TempData["Error"] = "រកមិនឃើញសំណើសុំច្បាប់ #" + leaveId + " ទេ។";
            return RedirectToAction(nameof(Index), new { fromDate, toDate, status = statusFilter });
        }

        var currentStatus = (leave.ApprovalStatus ?? string.Empty).Trim().ToUpperInvariant();
        if (currentStatus == "APPROVED")
        {
            TempData["Error"] = "សំណើសុំច្បាប់ដែលបាន Approve រួចហើយ មិនអាចលុបបានទេ។";
            return RedirectToAction(nameof(Index), new { fromDate, toDate, status = statusFilter });
        }

        try
        {
            var teacherId = leave.TeacherId;
            var startDate = leave.StartDate.Date;
            var endDate = leave.EndDate.Date;

            context.LeaveRequests.Remove(leave);
            var affected = await context.SaveChangesAsync();

            if (affected == 0)
            {
                TempData["Error"] = "មិនមាន row ណាត្រូវបានលុបទេ (#" + leaveId + ")។";
                return RedirectToAction(nameof(Index), new { fromDate, toDate, status = statusFilter });
            }

            if (auditLogger is not null)
            {
                await auditLogger.LogAsync(
                    entityName: "LeaveRequests",
                    entityId: leaveId.ToString(),
                    actionType: "DELETE_LEAVE",
                    oldValue: $"TeacherId={teacherId}, {startDate:yyyy-MM-dd}..{endDate:yyyy-MM-dd}");
            }

            TempData["Success"] = "បានលុបសំណើសុំច្បាប់ #" + leaveId + " រួចរាល់។";
        }
        catch (Exception ex)
        {
            TempData["Error"] = "មានបញ្ហាក្នុងការលុបសំណើសុំច្បាប់៖ " + ex.GetBaseException().Message;
        }

        return RedirectToAction(nameof(Index), new { fromDate, toDate, status = statusFilter });
    }

    public async Task<IActionResult> DownloadAttachment(int leaveId)
    {
        var leave = await context.LeaveRequests
            .AsNoTracking()
            .FirstOrDefaultAsync(l => l.LeaveId == leaveId);

        if (leave?.AttachmentBlob is not { Length: > 0 })
        {
            return NotFound();
        }

        var fileName = string.IsNullOrWhiteSpace(leave.AttachmentName)
            ? "leave_" + leaveId + ".bin"
            : leave.AttachmentName;

        return File(leave.AttachmentBlob, "application/octet-stream", fileName);
    }

    private async Task<LeaveOverlapInfo?> FindOverlappingLeaveAsync(
        int teacherId,
        DateTime startDate,
        DateTime endDate,
        int? excludeLeaveId,
        bool onlyApproved)
    {
        var query = context.LeaveRequests
            .AsNoTracking()
            .Where(l =>
                l.TeacherId == teacherId &&
                l.StartDate <= endDate &&
                l.EndDate >= startDate);

        if (excludeLeaveId.HasValue)
        {
            query = query.Where(l => l.LeaveId != excludeLeaveId.Value);
        }

        if (onlyApproved)
        {
            query = query.Where(l => l.ApprovalStatus == "APPROVED");
        }

        return await query
            .OrderByDescending(l => l.LeaveId)
            .Select(l => new LeaveOverlapInfo(
                l.LeaveId,
                l.ApprovalStatus ?? "PENDING",
                l.StartDate,
                l.EndDate))
            .FirstOrDefaultAsync();
    }
}