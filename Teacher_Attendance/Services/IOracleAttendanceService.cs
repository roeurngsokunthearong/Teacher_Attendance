using Teacher_Attendance.Models.Entities;

namespace Teacher_Attendance.Services;

public interface IOracleAttendanceService
{
    Task<string> CheckInAsync(int teacherId, DateTime workDate, DateTime checkInTime, string cutoffHm = "08:15");
    Task ApproveLeaveAsync(int leaveId, string decision);
    Task<int> GetMonthlyLateCountAsync(int teacherId, int year, int month);
    Task SaveTeacherPhotoAsync(int teacherId, IFormFile photoFile);
    Task SaveLeaveAttachmentAsync(int leaveId, IFormFile file);
}