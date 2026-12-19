using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Teacher_Attendance.Models.Entities;

[Table("DEPARTMENTS")]
public class Department
{
    [Key]
    [Column("DEPT_ID")]
    public int DeptId { get; set; }

    [Required]
    [MaxLength(100)]
    [Column("DEPT_NAME")]
    public string DeptName { get; set; } = string.Empty;

    [MaxLength(100)]
    [Column("BUILDING")]
    public string Building { get; set; } = "Academic Campus";
}