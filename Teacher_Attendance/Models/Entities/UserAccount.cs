using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Teacher_Attendance.Models.Entities;

[Table("USERS")]
public class UserAccount
{
    [Key]
    [Column("USER_ID")]
    public int UserId { get; set; }

    [Required]
    [StringLength(80)]
    [Column("USERNAME")]
    public string Username { get; set; } = string.Empty;

    [Required]
    [StringLength(120)]
    [Column("FULL_NAME")]
    public string FullName { get; set; } = string.Empty;

    [Required]
    [StringLength(300)]
    [Column("PASSWORD_HASH")]
    public string PasswordHash { get; set; } = string.Empty;

    [Required]
    [StringLength(30)]
    [Column("ROLE")]
    public string Role { get; set; } = "ADMIN";

    [StringLength(255)]
    [Column("PHOTO_PATH")]
    public string? PhotoPath { get; set; }

    [Column("IS_ACTIVE")]
    public int IsActive { get; set; } = 1;
}