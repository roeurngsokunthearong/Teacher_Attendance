using Microsoft.EntityFrameworkCore;
using Teacher_Attendance.Models.Entities;

namespace Teacher_Attendance.Models;

public class AttendanceDbContext(DbContextOptions<AttendanceDbContext> options) : DbContext(options)
{
    public DbSet<Teacher> Teachers => Set<Teacher>();
    public DbSet<AttendanceRecord> AttendanceRecords => Set<AttendanceRecord>();
    public DbSet<LeaveRequest> LeaveRequests => Set<LeaveRequest>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<UserAccount> Users => Set<UserAccount>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Teacher>(entity =>
        {
            entity.Property(e => e.PhotoBlob)
                .HasColumnName("PHOTO_BLOB")
                .HasColumnType("BLOB");
        });

        modelBuilder.Entity<LeaveRequest>(entity =>
        {
            entity.Property(e => e.AttachmentBlob)
                .HasColumnName("ATTACHMENT_BLOB")
                .HasColumnType("BLOB");
        });
    }
}