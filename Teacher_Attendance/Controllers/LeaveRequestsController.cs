using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Teacher_Attendance.Models;
using Teacher_Attendance.Models.ViewModels;
using Teacher_Attendance.Services;

namespace Teacher_Attendance.Controllers;

[Authorize]
public class LeaveRequestsController(AttendanceDbContext context, IOracleAttendanceService oracleService) : Controller
{
    public async Task<IActionResult> Index(DateTime? fromDate = null, DateTime? toDate = null, string? status = null)
    {
        var today = DateTime.Today;
        var startDate = (fromDate ?? new DateTime(today.Year, today.Month, 1)).Date;
        var endDate = (toDate ?? new DateTime(today.Year, today.Month, DateTime.DaysInMonth(today.Year, today.Month))).Date;

        if (endDate < startDate)
        {
            (startDate, endDate) = (endDate, startDate);
        }

        var selectedStatus = string.IsNullOrWhiteSpace(status) ? "ALL" : status.Trim().ToUpperInvariant();

        var teachers = await context.Teachers
            .AsNoTracking()
            .Where(t => t.Status != "STOPPED")
            .OrderBy(t => t.FullName)
            .ToListAsync();

        var leaveRequests = await context.LeaveRequests
            .AsNoTracking()
            .Include(l => l.Teacher)
            .OrderByDescending(l => l.LeaveId)
            .ToListAsync();

        var vm = new DashboardViewModel
        {
            TotalTeachers = teachers.Count,
            PendingLeavesCount = leaveRequests.Count(l => l.ApprovalStatus == "PENDING"),
            Teachers = teachers,
            LeaveRequests = leaveRequests
        };

        ViewBag.FromDate = startDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        ViewBag.ToDate = endDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        ViewBag.SelectedStatus = selectedStatus;
        ViewBag.PendingLeavesCount = vm.PendingLeavesCount;

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestLeave(
        int teacherId,
        DateTime startDate,
        DateTime endDate,
        string reason,
        IFormFile? attachment)
    {
        if (endDate.Date < startDate.Date)
        {
            TempData["Error"] = "ថ្ងៃបញ្ចប់ច្បាប់មិនអាចតូចជាងថ្ងៃចាប់ផ្ដើមទេ។";
            return RedirectToAction(nameof(Index));
        }

        try
        {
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
            entity.StartDate = startDate.Date;
            entity.EndDate = endDate.Date;
            entity.Reason = (reason ?? string.Empty).Trim();
            entity.ApprovalStatus = "PENDING";
            entity.AttachmentBlob = blob;
            entity.AttachmentName = fileName;

            await context.SaveChangesAsync();

            TempData["Success"] = "បានបញ្ជូនសំណើសុំច្បាប់ #" + entity.LeaveId + " រួចរាល់។";
        }
        catch (Exception ex)
        {
            var errMsg = ex.GetBaseException().Message;
            TempData["Error"] = "មានបញ្ហាក្នុងការបញ្ជូនសំណើសុំច្បាប់៖ " + errMsg;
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
            await oracleService.ApproveLeaveAsync(leaveId, decision);
            TempData["Success"] = "បានកំណត់ស្ថានភាពសំណើសុំច្បាប់ #" + leaveId + " ទៅជា " + decision + "។";
        }
        catch (Exception ex)
        {
            var errMsg = ex.GetBaseException().Message;
            TempData["Error"] = "មានបញ្ហាក្នុងការកែស្ថានភាពសំណើ៖ " + errMsg;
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
        if (endDate.Date < startDate.Date)
        {
            TempData["Error"] = "ថ្ងៃបញ្ចប់ច្បាប់មិនអាចតូចជាងថ្ងៃចាប់ផ្ដើមទេ។";
            return RedirectToAction(nameof(Index), new { fromDate, toDate, status = statusFilter });
        }

        var leave = await context.LeaveRequests.FindAsync(leaveId);
        if (leave is null)
        {
            TempData["Error"] = "រកមិនឃើញសំណើសុំច្បាប់នេះទេ។";
            return RedirectToAction(nameof(Index), new { fromDate, toDate, status = statusFilter });
        }

        if (string.Equals(leave.ApprovalStatus, "APPROVED", StringComparison.OrdinalIgnoreCase))
        {
            TempData["Error"] = "សំណើសុំច្បាប់ដែលបាន Approve រួចហើយ មិនអាចកែប្រែបានទេ។";
            return RedirectToAction(nameof(Index), new { fromDate, toDate, status = statusFilter });
        }

        try
        {
            leave.StartDate = startDate.Date;
            leave.EndDate = endDate.Date;
            leave.Reason = (reason ?? string.Empty).Trim();

            if (attachment is { Length: > 0 })
            {
                await using var ms = new MemoryStream();
                await attachment.CopyToAsync(ms);
                leave.AttachmentBlob = ms.ToArray();
                leave.AttachmentName = attachment.FileName;
            }

            await context.SaveChangesAsync();

            TempData["Success"] = "បានកែប្រែសំណើសុំច្បាប់ #" + leave.LeaveId + " រួចរាល់។";
        }
        catch (Exception ex)
        {
            var errMsg = ex.GetBaseException().Message;
            TempData["Error"] = "មានបញ្ហាក្នុងការកែប្រែសំណើសុំច្បាប់៖ " + errMsg;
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
        var leave = await context.LeaveRequests.FindAsync(leaveId);
        if (leave is null)
        {
            TempData["Error"] = "រកមិនឃើញសំណើសុំច្បាប់នេះទេ។";
            return RedirectToAction(nameof(Index), new { fromDate, toDate, status = statusFilter });
        }

        if (string.Equals(leave.ApprovalStatus, "APPROVED", StringComparison.OrdinalIgnoreCase))
        {
            TempData["Error"] = "សំណើសុំច្បាប់ដែលបាន Approve រួចហើយ មិនអាចលុបបានទេ។";
            return RedirectToAction(nameof(Index), new { fromDate, toDate, status = statusFilter });
        }

        try
        {
            context.LeaveRequests.Remove(leave);
            await context.SaveChangesAsync();

            TempData["Success"] = "បានលុបសំណើសុំច្បាប់ #" + leaveId + " រួចរាល់។";
        }
        catch (Exception ex)
        {
            var errMsg = ex.GetBaseException().Message;
            TempData["Error"] = "មានបញ្ហាក្នុងការលុបសំណើសុំច្បាប់៖ " + errMsg;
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
}