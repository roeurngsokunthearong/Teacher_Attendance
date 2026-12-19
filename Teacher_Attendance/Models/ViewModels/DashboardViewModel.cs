using Teacher_Attendance.Models.Entities;

namespace Teacher_Attendance.Models.ViewModels;

public class TeacherMonthlyReportRow
{
    public int TeacherId { get; set; }
    public string TeacherCode { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
    public int MonthlyLateCount { get; set; }
    public bool HasPhoto { get; set; }
}

public class DashboardViewModel
{
    public int TotalTeachers { get; set; }
    public int PresentCount { get; set; }
    public int LateCount { get; set; }
    public int PendingLeavesCount { get; set; }
    public List<Teacher> Teachers { get; set; } = new();
    public List<AttendanceRecord> TodayRecords { get; set; } = new();
    public List<LeaveRequest> LeaveRequests { get; set; } = new();
    public List<TeacherMonthlyReportRow> MonthlyReport { get; set; } = new();
}