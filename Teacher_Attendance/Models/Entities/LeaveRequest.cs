using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Teacher_Attendance.Models.Entities;

[Table("LEAVE_REQUESTS")]
public class LeaveRequest
{
    [Key]
    [Column("LEAVE_ID")]
    public int LeaveId { get; set; }

    [Column("TEACHER_ID")]
    public int TeacherId { get; set; }

    [ForeignKey(nameof(TeacherId))]
    public Teacher? Teacher { get; set; }

    [Column("START_DATE", TypeName = "DATE")]
    public DateTime StartDate { get; set; }

    [Column("END_DATE", TypeName = "DATE")]
    public DateTime EndDate { get; set; }

    [Required]
    [StringLength(400)]
    [Column("REASON")]
    public string Reason { get; set; } = string.Empty;

    [Required]
    [StringLength(20)]
    [Column("APPROVAL_STATUS")]
    public string ApprovalStatus { get; set; } = "PENDING";

    [Column("ATTACHMENT_BLOB")]
    public byte[]? AttachmentBlob { get; set; }

    [StringLength(255)]
    [Column("ATTACHMENT_NAME")]
    public string? AttachmentName { get; set; }
}