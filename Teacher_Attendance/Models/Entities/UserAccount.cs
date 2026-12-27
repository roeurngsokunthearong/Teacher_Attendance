using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Teacher_Attendance.Models.Entities;

[Table("USERS")]
public class UserAccount
{
    [Key]
    [Column("USER_ID")]
    public int UserId { get; set; }

    [Column("USERNAME")]
    public string Username { get; set; } = string.Empty;

    [Column("FULL_NAME")]
    public string FullName { get; set; } = string.Empty;

    [Column("PASSWORD_HASH")]
    public string PasswordHash { get; set; } = string.Empty;

    [Column("ROLE")]
    public string Role { get; set; } = "TEACHER";

    [Column("IS_ACTIVE")]
    public int IsActive { get; set; } = 1;

    [Column("PHOTO_PATH")]
    public string? PhotoPath { get; set; }

    [Column("TEACHER_ID")]
    public int? TeacherId { get; set; }

    public Teacher? Teacher { get; set; }
}