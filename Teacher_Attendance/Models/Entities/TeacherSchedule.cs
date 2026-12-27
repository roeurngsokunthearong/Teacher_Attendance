using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Teacher_Attendance.Models.Entities;

[Table("TEACHER_SCHEDULES")]
public class TeacherSchedule
{
    [Key]
    [Column("SCHEDULE_ID")]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int ScheduleId { get; set; }

    [Column("TEACHER_ID")]
    public int TeacherId { get; set; }

    [Column("SHIFT_NAME")]
    [StringLength(50)]
    public string ShiftName { get; set; } = "Morning";

    [Column("DAY_OF_WEEK")]
    [StringLength(100)]
    public string DayOfWeek { get; set; } = "Mon-Fri";

    [Column("START_TIME")]
    [StringLength(20)]
    public string StartTime { get; set; } = "07:30";

    [Column("END_TIME")]
    [StringLength(20)]
    public string EndTime { get; set; } = "11:30";

    [Column("TEACHING_DAYS")]
    [StringLength(200)]
    public string? TeachingDays { get; set; }

    [Column("BUILDING")]
    [StringLength(100)]
    public string? Building { get; set; }

    [Column("ROOM")]
    [StringLength(50)]
    public string? Room { get; set; }

    [Column("NOTES")]
    [StringLength(500)]
    public string? Notes { get; set; }

    [Column("UPDATED_AT")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}