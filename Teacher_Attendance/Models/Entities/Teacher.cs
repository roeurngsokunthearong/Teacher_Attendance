using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Teacher_Attendance.Models.Entities;

[Table("TEACHERS")]
public class Teacher
{
    [Key]
    [Column("TEACHER_ID")]
    public int TeacherId { get; set; }

    [Column("TEACHER_CODE")]
    public string TeacherCode { get; set; } = string.Empty;

    [Column("FULL_NAME")]
    public string FullName { get; set; } = string.Empty;

    [Column("GMAIL")]
    public string? Gmail { get; set; }

    [Column("DEPARTMENT")]
    public string? Department { get; set; }

    [Column("SHIFT_NAME")]
    public string? ShiftName { get; set; }

    [Column("PHONE")]
    public string? Phone { get; set; }

    [Column("PHOTO_BLOB")]
    public byte[]? PhotoBlob { get; set; }

    [Column("PHOTO_MIME_TYPE")]
    public string? PhotoMimeType { get; set; }

    [Column("HIRE_YEAR")]
    public int? HireYear { get; set; }

    [Column("STATUS")]
    public string? Status { get; set; }
}