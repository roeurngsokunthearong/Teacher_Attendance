using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Teacher_Attendance.Models.Entities;

[Table("TEACHERS")]
public class Teacher
{
    [Key]
    [Column("TEACHER_ID")]
    public int TeacherId { get; set; }

    [Required]
    [StringLength(20)]
    [Column("TEACHER_CODE")]
    public string TeacherCode { get; set; } = string.Empty;

    [Required]
    [StringLength(120)]
    [Column("FULL_NAME")]
    public string FullName { get; set; } = string.Empty;

    [Required]
    [StringLength(100)]
    [Column("DEPARTMENT")]
    public string Department { get; set; } = string.Empty;

    [Required]
    [StringLength(30)]
    [Column("SHIFT_NAME")]
    public string ShiftName { get; set; } = "Evening";

    [StringLength(30)]
    [Column("PHONE")]
    public string? Phone { get; set; }

    [Column("PHOTO_BLOB")]
    public byte[]? PhotoBlob { get; set; }

    [StringLength(100)]
    [Column("PHOTO_MIME_TYPE")]
    public string? PhotoMimeType { get; set; }

    [Column("HIRE_YEAR")]
    public int HireYear { get; set; } = DateTime.Today.Year;

    [Column("STATUS")]
    public string Status { get; set; } = "ACTIVE";

    public ICollection<AttendanceRecord> AttendanceRecords { get; set; } = new List<AttendanceRecord>();
    public ICollection<LeaveRequest> LeaveRequests { get; set; } = new List<LeaveRequest>();
}