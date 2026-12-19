using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Teacher_Attendance.Models;
using Teacher_Attendance.Models.ViewModels;
using Teacher_Attendance.Services;

namespace Teacher_Attendance.Controllers;

[Authorize]
public class AttendanceController(AttendanceDbContext context, IOracleAttendanceService oracleService) : Controller
{
    private async Task<DashboardViewModel> BuildDashboardViewModelAsync(DateTime? fromDate = null, DateTime? toDate = null)
    {
        var today = DateTime.Today;
        var startDate = (fromDate ?? today).Date;
        var endDate = (toDate ?? startDate).Date;

        if (endDate < startDate)
        {
            (startDate, endDate) = (endDate, startDate);
        }

        var queryStart = startDate.AddDays(-1);
        var queryEndExclusive = endDate.AddDays(2);

        var teachers = await context.Teachers
            .AsNoTracking()
            .Where(t => t.Status != "STOPPED")
            .OrderBy(t => t.FullName)
            .ToListAsync();

        var totalDepartments = await context.Departments.AsNoTracking().CountAsync();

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

        var candidateRecords = await context.AttendanceRecords
            .AsNoTracking()
            .Include(a => a.Teacher)
            .Where(a => a.WorkDate >= queryStart && a.WorkDate < queryEndExclusive)
            .OrderByDescending(a => a.WorkDate)
            .ThenByDescending(a => a.CheckInTime)
            .ToListAsync();

        var todayRecords = candidateRecords
            .Where(a =>
            {
                var d = a.WorkDate.Kind == DateTimeKind.Utc ? a.WorkDate.ToLocalTime().Date : a.WorkDate.Date;
                return d >= startDate && d <= endDate;
            })
            .ToList();

        var leaveRequests = await context.LeaveRequests
            .AsNoTracking()
            .Include(l => l.Teacher)
            .OrderByDescending(l => l.LeaveId)
            .ToListAsync();

        var vm = new DashboardViewModel
        {
            TotalTeachers = teachers.Count,
            PresentCount = todayRecords.Count(r => r.Status == "PRESENT"),
            LateCount = todayRecords.Count(r => r.Status == "LATE"),
            PendingLeavesCount = leaveRequests.Count(l => l.ApprovalStatus == "PENDING"),
            Teachers = teachers,
            TodayRecords = todayRecords,
            LeaveRequests = leaveRequests,
            MonthlyReport = monthlyRows
        };

        ViewBag.FromDate = startDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        ViewBag.ToDate = endDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        ViewBag.PendingLeavesCount = vm.PendingLeavesCount;
        ViewBag.TotalDepartments = totalDepartments;
        return vm;
    }

    public async Task<IActionResult> Index()
    {
        var vm = await BuildDashboardViewModelAsync();
        return View(vm);
    }

    public async Task<IActionResult> Logs(DateTime? fromDate, DateTime? toDate)
    {
        var vm = await BuildDashboardViewModelAsync(fromDate, toDate);
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CheckIn(int teacherId, string returnAction = nameof(Logs))
    {
        try
        {
            var status = await oracleService.CheckInAsync(teacherId, DateTime.Today, DateTime.Now);
            TempData["Success"] = $"បានកត់ត្រា Check-In រួចរាល់ (ស្ថានភាព: {status})។";
        }
        catch (Exception ex)
        {
            TempData["Error"] = ToKhmerDbError(ex);
        }

        var todayStr = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return returnAction == nameof(Index)
            ? RedirectToAction(nameof(Index))
            : RedirectToAction(nameof(Logs), new { fromDate = todayStr, toDate = todayStr });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CheckOut(int attendanceId)
    {
        var record = await context.AttendanceRecords.FindAsync(attendanceId);
        if (record is null)
        {
            return RedirectToAction(nameof(Logs));
        }

        if (record.CheckOutTime is not null)
        {
            TempData["Error"] = "គ្រូរូបនេះបាន Check-Out រួចហើយ។";
            return RedirectToAction(nameof(Logs));
        }

        record.CheckOutTime = DateTime.Now;
        await context.SaveChangesAsync();
        TempData["Success"] = "បានកត់ត្រា Check-Out រួចរាល់។";
        return RedirectToAction(nameof(Logs));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditLeave(
        int leaveId,
        DateTime startDate,
        DateTime endDate,
        string reason,
        IFormFile? attachment,
        string returnAction = nameof(Index))
    {
        if (endDate.Date < startDate.Date)
        {
            TempData["Error"] = "ថ្ងៃបញ្ចប់ច្បាប់មិនអាចតូចជាងថ្ងៃចាប់ផ្ដើមទេ។";
            return RedirectToAction(returnAction == nameof(Logs) ? nameof(Logs) : nameof(Index));
        }

        var leave = await context.LeaveRequests.FindAsync(leaveId);
        if (leave is null)
        {
            TempData["Error"] = "រកមិនឃើញសំណើសុំច្បាប់នេះទេ។";
            return RedirectToAction(returnAction == nameof(Logs) ? nameof(Logs) : nameof(Index));
        }

        try
        {
            var oldStart = leave.StartDate.Date;
            var oldEnd = leave.EndDate.Date;

            leave.StartDate = startDate.Date;
            leave.EndDate = endDate.Date;
            leave.Reason = reason.Trim();

            if (attachment is { Length: > 0 })
            {
                await using var ms = new MemoryStream();
                await attachment.CopyToAsync(ms);
                leave.AttachmentBlob = ms.ToArray();
                leave.AttachmentName = attachment.FileName;
            }

            await context.SaveChangesAsync();

            if (string.Equals(leave.ApprovalStatus, "APPROVED", StringComparison.OrdinalIgnoreCase))
            {
                var oldRecords = await context.AttendanceRecords
                    .Where(a => a.TeacherId == leave.TeacherId
                                && a.Status == "ON_LEAVE"
                                && a.CheckInTime == null
                                && a.WorkDate >= oldStart
                                && a.WorkDate <= oldEnd)
                    .ToListAsync();

                if (oldRecords.Count > 0)
                {
                    context.AttendanceRecords.RemoveRange(oldRecords);
                    await context.SaveChangesAsync();
                }

                await oracleService.ApproveLeaveAsync(leave.LeaveId, "APPROVED");
            }

            TempData["Success"] = $"បានកែប្រែសំណើសុំច្បាប់ #{leave.LeaveId} រួចរាល់។";
        }
        catch (Exception ex)
        {
            TempData["Error"] = ToKhmerDbError(ex);
        }

        return RedirectToAction(returnAction == nameof(Logs) ? nameof(Logs) : nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteLeave(int leaveId, string returnAction = nameof(Index))
    {
        var leave = await context.LeaveRequests.FindAsync(leaveId);
        if (leave is null)
        {
            TempData["Error"] = "រកមិនឃើញសំណើសុំច្បាប់នេះទេ។";
            return RedirectToAction(returnAction == nameof(Logs) ? nameof(Logs) : nameof(Index));
        }

        try
        {
            var teacherId = leave.TeacherId;
            var startDate = leave.StartDate.Date;
            var endDate = leave.EndDate.Date;
            var wasApproved = string.Equals(leave.ApprovalStatus, "APPROVED", StringComparison.OrdinalIgnoreCase);

            if (wasApproved)
            {
                var leaveRecords = await context.AttendanceRecords
                    .Where(a => a.TeacherId == teacherId
                                && a.Status == "ON_LEAVE"
                                && a.CheckInTime == null
                                && a.WorkDate >= startDate
                                && a.WorkDate <= endDate)
                    .ToListAsync();

                if (leaveRecords.Count > 0)
                {
                    context.AttendanceRecords.RemoveRange(leaveRecords);
                }
            }

            context.LeaveRequests.Remove(leave);
            await context.SaveChangesAsync();

            TempData["Success"] = $"បានលុបសំណើសុំច្បាប់ #{leaveId} រួចរាល់។";
        }
        catch (Exception ex)
        {
            TempData["Error"] = ToKhmerDbError(ex);
        }

        return RedirectToAction(returnAction == nameof(Logs) ? nameof(Logs) : nameof(Index));
    }

    public async Task<IActionResult> ExportMonthlyReportCsv(int? year, int? month)
    {
        var targetYear = year ?? DateTime.Today.Year;
        var targetMonth = month ?? DateTime.Today.Month;

        var teachers = await context.Teachers
            .AsNoTracking()
            .Where(t => t.Status != "STOPPED")
            .OrderBy(t => t.FullName)
            .ToListAsync();

        var sb = new StringBuilder();
        sb.AppendLine("TeacherCode,FullName,Department,ShiftName,Year,Month,MonthlyLateCount");

        foreach (var t in teachers)
        {
            var lateCount = await oracleService.GetMonthlyLateCountAsync(t.TeacherId, targetYear, targetMonth);
            sb.Append(EscapeCsv(t.TeacherCode));
            sb.Append(',');
            sb.Append(EscapeCsv(t.FullName));
            sb.Append(',');
            sb.Append(EscapeCsv(t.Department));
            sb.Append(',');
            sb.Append(EscapeCsv(t.ShiftName));
            sb.Append(',');
            sb.Append(targetYear);
            sb.Append(',');
            sb.Append(targetMonth);
            sb.Append(',');
            sb.AppendLine(lateCount.ToString(CultureInfo.InvariantCulture));
        }

        var bytes = Encoding.UTF8.GetBytes(sb.ToString());
        var fileName = $"Attendance_Report_{targetYear}_{targetMonth:D2}.csv";
        return File(bytes, "text/csv", fileName);
    }

    private static string ToKhmerDbError(Exception ex)
    {
        var msg = $"{ex.Message} {ex.InnerException?.Message}";

        if (msg.Contains("ORA-20004", StringComparison.OrdinalIgnoreCase))
            return "ថ្ងៃបញ្ចប់ច្បាប់មិនអាចតូចជាងថ្ងៃចាប់ផ្ដើមទេ។";

        if (msg.Contains("ORA-20003", StringComparison.OrdinalIgnoreCase))
            return "គ្រូរូបនេះមានច្បាប់សម្រាក (ON_LEAVE) ដែលបានអនុម័តសម្រាប់ថ្ងៃនេះ មិនអាច Check-In បានទេ។";

        if (msg.Contains("ORA-20001", StringComparison.OrdinalIgnoreCase))
            return "គ្រូរូបនេះបាន Check-In រួចហើយសម្រាប់ថ្ងៃនេះ។";

        if (msg.Contains("ORA-20002", StringComparison.OrdinalIgnoreCase))
            return "មិនទាន់មានកំណត់ត្រា Check-In សម្រាប់ធ្វើ Check-Out ទេ។";

        if (msg.Contains("ORA-00001", StringComparison.OrdinalIgnoreCase))
            return "ទិន្នន័យនេះមានរួចហើយនៅក្នុងប្រព័ន្ធ។";

        return "មានបញ្ហាក្នុងការរក្សាទុកទិន្នន័យទៅកាន់មូលដ្ឋានទិន្នន័យ Oracle។";
    }

    private static string EscapeCsv(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "\"\"";
        }

        var escaped = value.Replace("\"", "\"\"");
        return $"\"{escaped}\"";
    }
}