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
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    
    public DbSet<TeacherSchedule> TeacherSchedules => Set<TeacherSchedule>();


    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Teacher>(entity =>
        {
            entity.ToTable("TEACHERS");
            entity.HasKey(e => e.TeacherId);

            entity.Property(e => e.Gmail)
                .HasColumnName("GMAIL");

            entity.Property(e => e.PhotoBlob)
                .HasColumnName("PHOTO_BLOB")
                .HasColumnType("BLOB");

            entity.Property(e => e.PhotoMimeType)
                .HasColumnName("PHOTO_MIME_TYPE");

            entity.Property(e => e.HireYear)
                .HasColumnName("HIRE_YEAR");
        });

        modelBuilder.Entity<LeaveRequest>(entity =>
        {
            entity.Property(e => e.AttachmentBlob)
                .HasColumnName("ATTACHMENT_BLOB")
                .HasColumnType("BLOB");
        });

        modelBuilder.Entity<UserAccount>(entity =>
        {
            entity.ToTable("USERS");
            entity.HasKey(e => e.UserId);

            entity.Property(e => e.TeacherId)
                .HasColumnName("TEACHER_ID");

            entity.HasOne(e => e.Teacher)
                .WithMany()
                .HasForeignKey(e => e.TeacherId)
                .OnDelete(DeleteBehavior.SetNull);
        });
    }
}