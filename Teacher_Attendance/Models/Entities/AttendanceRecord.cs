using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Teacher_Attendance.Models.Entities;

[Table("ATTENDANCE_RECORDS")]
public class AttendanceRecord
{
    [Key]
    [Column("ATTENDANCE_ID")]
    public int AttendanceId { get; set; }

    [Column("TEACHER_ID")]
    public int TeacherId { get; set; }

    [ForeignKey(nameof(TeacherId))]
    public Teacher? Teacher { get; set; }

    [Column("WORK_DATE", TypeName = "DATE")]
    public DateTime WorkDate { get; set; }

    [Column("CHECK_IN_TIME")]
    public DateTime? CheckInTime { get; set; }

    [Column("CHECK_OUT_TIME")]
    public DateTime? CheckOutTime { get; set; }

    [Required]
    [StringLength(20)]
    [Column("STATUS")]
    public string Status { get; set; } = "PRESENT";

    [StringLength(255)]
    [Column("REMARKS")]
    public string? Remarks { get; set; }
}