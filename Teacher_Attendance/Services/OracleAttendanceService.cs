using System.Data;
using Microsoft.EntityFrameworkCore;
using Oracle.ManagedDataAccess.Client;
using Teacher_Attendance.Models;

namespace Teacher_Attendance.Services;

public class OracleAttendanceService : IOracleAttendanceService
{
    private readonly AttendanceDbContext _context;

    public OracleAttendanceService(AttendanceDbContext context)
    {
        _context = context;
    }

    public async Task<string> CheckInAsync(int teacherId, DateTime workDate, DateTime checkInTime, string cutoffHm = "08:15")
    {
        var conn = _context.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open)
        {
            await conn.OpenAsync();
        }

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "PKG_TEACHER_ATTENDANCE.SP_RECORD_CHECKIN";
        cmd.CommandType = CommandType.StoredProcedure;

        var statusParam = new OracleParameter("P_STATUS_OUT", OracleDbType.Varchar2, 20)
        {
            Direction = ParameterDirection.Output
        };

        cmd.Parameters.Add(new OracleParameter("P_TEACHER_ID", OracleDbType.Int32) { Value = teacherId });
        cmd.Parameters.Add(new OracleParameter("P_WORK_DATE", OracleDbType.Date) { Value = workDate.Date });
        cmd.Parameters.Add(new OracleParameter("P_CHECK_IN", OracleDbType.TimeStamp) { Value = checkInTime });
        cmd.Parameters.Add(new OracleParameter("P_CUTOFF_HM", OracleDbType.Varchar2) { Value = cutoffHm });
        cmd.Parameters.Add(statusParam);

        await cmd.ExecuteNonQueryAsync();
        return statusParam.Value?.ToString() ?? "PRESENT";
    }

    public async Task ApproveLeaveAsync(int leaveId, string decision)
    {
        var conn = _context.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open)
        {
            await conn.OpenAsync();
        }

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "PKG_TEACHER_ATTENDANCE.SP_APPROVE_LEAVE";
        cmd.CommandType = CommandType.StoredProcedure;

        cmd.Parameters.Add(new OracleParameter("P_LEAVE_ID", OracleDbType.Int32) { Value = leaveId });
        cmd.Parameters.Add(new OracleParameter("P_DECISION", OracleDbType.Varchar2) { Value = decision });

        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<int> GetMonthlyLateCountAsync(int teacherId, int year, int month)
    {
        var conn = _context.Database.GetDbConnection();
        if (conn.State != ConnectionState.Open)
        {
            await conn.OpenAsync();
        }

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "BEGIN :result := PKG_TEACHER_ATTENDANCE.FN_MONTHLY_LATE_COUNT(:p_teacher_id, :p_year, :p_month); END;";
        cmd.CommandType = CommandType.Text;

        var resultParam = new OracleParameter("result", OracleDbType.Int32)
        {
            Direction = ParameterDirection.ReturnValue
        };

        cmd.Parameters.Add(resultParam);
        cmd.Parameters.Add(new OracleParameter("p_teacher_id", OracleDbType.Int32) { Value = teacherId });
        cmd.Parameters.Add(new OracleParameter("p_year", OracleDbType.Int32) { Value = year });
        cmd.Parameters.Add(new OracleParameter("p_month", OracleDbType.Int32) { Value = month });

        await cmd.ExecuteNonQueryAsync();
        return Convert.ToInt32(resultParam.Value?.ToString() ?? "0");
    }

    public async Task SaveTeacherPhotoAsync(int teacherId, IFormFile photoFile)
    {
        var teacher = await _context.Teachers.FindAsync(teacherId);
        if (teacher == null || photoFile.Length == 0)
        {
            return;
        }

        await using var ms = new MemoryStream();
        await photoFile.CopyToAsync(ms);
        teacher.PhotoBlob = ms.ToArray();
        teacher.PhotoMimeType = photoFile.ContentType;
        await _context.SaveChangesAsync();
    }

    public async Task SaveLeaveAttachmentAsync(int leaveId, IFormFile file)
    {
        var leave = await _context.LeaveRequests.FindAsync(leaveId);
        if (leave == null || file.Length == 0)
        {
            return;
        }

        await using var ms = new MemoryStream();
        await file.CopyToAsync(ms);
        leave.AttachmentBlob = ms.ToArray();
        leave.AttachmentName = file.FileName;
        await _context.SaveChangesAsync();
    }
}