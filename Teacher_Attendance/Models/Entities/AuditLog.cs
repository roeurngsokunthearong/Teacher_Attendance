using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Teacher_Attendance.Models.Entities;

[Table("AUDIT_LOGS")]
public class AuditLog
{
    [Key]
    [Column("AUDIT_ID")]
    public long AuditId { get; set; }

    [Required, MaxLength(50)]
    [Column("ENTITY_NAME")]
    public string EntityName { get; set; } = string.Empty;

    [MaxLength(50)]
    [Column("ENTITY_ID")]
    public string? EntityId { get; set; }

    [Required, MaxLength(30)]
    [Column("ACTION_TYPE")]
    public string ActionType { get; set; } = string.Empty;

    [MaxLength(500)]
    [Column("OLD_VALUE")]
    public string? OldValue { get; set; }

    [MaxLength(500)]
    [Column("NEW_VALUE")]
    public string? NewValue { get; set; }

    [MaxLength(100)]
    [Column("ACTOR_NAME")]
    public string? ActorName { get; set; }

    [Column("CREATED_AT")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}