using Microsoft.EntityFrameworkCore;
using Teacher_Attendance.Models;
using Teacher_Attendance.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddHttpContextAccessor();

var oracleConnectionString = builder.Configuration.GetConnectionString("OracleConnection")
                             ?? builder.Configuration.GetConnectionString("OracleDb");

if (string.IsNullOrWhiteSpace(oracleConnectionString))
{
    throw new InvalidOperationException("Connection string 'OracleConnection' is missing or empty in appsettings.json.");
}

builder.Services.AddDbContext<AttendanceDbContext>(options =>
    options.UseOracle(oracleConnectionString));

builder.Services.AddScoped<IOracleAttendanceService, OracleAttendanceService>();
builder.Services.AddScoped<IAuditLogger, AuditLogger>();

builder.Services.AddAuthentication()
    .AddCookie(options =>
    {
        options.LoginPath = "/Accounts/Login";
        options.LogoutPath = "/Accounts/Logout";
        options.AccessDeniedPath = "/Accounts/Login";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
    });

builder.Services.AddAuthorization();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Attendance/Index");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Accounts}/{action=Login}/{id?}");

app.Run();