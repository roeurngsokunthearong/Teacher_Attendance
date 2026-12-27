using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Teacher_Attendance.Models;
using Teacher_Attendance.Models.Entities;
using Teacher_Attendance.Services;

namespace Teacher_Attendance.Controllers;

[Authorize]
public class AccountsController(
    AttendanceDbContext context,
    IWebHostEnvironment environment,
    IAuditLogger? auditLogger = null) : Controller
{
    private static readonly PasswordHasher<UserAccount> PasswordHasher = new();

    private static readonly HashSet<string> BlockedUsernames = new(StringComparer.OrdinalIgnoreCase)
    {
        "admin", "@admin", "administrator", "root", "system"
    };

    private static readonly HashSet<string> AllowedImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".gif"
    };

    [AllowAnonymous]
    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction("Index", "Attendance");
        }

        ViewBag.ReturnUrl = returnUrl;
        return View();
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(
        string username,
        string password,
        string? role = null,
        bool rememberMe = false,
        string? returnUrl = null)
    {
        var cleanInput = (username ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(cleanInput) || string.IsNullOrWhiteSpace(password))
        {
            ViewBag.Error = "Username and password are required.";
            return View();
        }

        var lowerInput = cleanInput.ToLowerInvariant();
        var altUsername = cleanInput.StartsWith('@') ? cleanInput[1..] : $"@{cleanInput}";
        var lowerAlt = altUsername.ToLowerInvariant();

        var user = await context.Users
            .Include(u => u.Teacher)
            .FirstOrDefaultAsync(u =>
                u.Username.ToLower() == lowerInput ||
                u.Username.ToLower() == lowerAlt ||
                (u.Teacher != null && u.Teacher.Gmail != null && u.Teacher.Gmail.ToLower() == lowerInput) ||
                (u.Teacher != null && u.Teacher.TeacherCode.ToLower() == lowerInput));

        if (user is null || !VerifyPassword(user, password, user.PasswordHash))
        {
            ViewBag.Error = "Invalid username or password.";
            return View();
        }

        var actualRole = NormalizeRole(user.Role);
        if (!string.IsNullOrWhiteSpace(role))
        {
            var selectedRole = NormalizeRole(role);
            if (selectedRole != actualRole)
            {
                ViewBag.Error = $"This account is registered as {actualRole}, not {selectedRole}.";
                return View();
            }
        }

        if (user.IsActive != 1)
        {
            ViewBag.Error = "This account is inactive.";
            return View();
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.UserId.ToString()),
            new(ClaimTypes.Name, user.Username),
            new("FullName", user.FullName),
            new(ClaimTypes.Role, actualRole)
        };

        if (user.TeacherId is not null)
        {
            claims.Add(new Claim("TeacherId", user.TeacherId.Value.ToString()));
        }

        if (user.Teacher is not null)
        {
            if (!string.IsNullOrWhiteSpace(user.Teacher.TeacherCode))
            {
                claims.Add(new Claim("TeacherCode", user.Teacher.TeacherCode.Trim()));
            }

            if (!string.IsNullOrWhiteSpace(user.Teacher.Gmail))
            {
                claims.Add(new Claim(ClaimTypes.Email, user.Teacher.Gmail.Trim()));
            }
        }

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        var authProperties = new AuthenticationProperties
        {
            IsPersistent = rememberMe,
            ExpiresUtc = DateTimeOffset.UtcNow.AddHours(rememberMe ? 24 * 7 : 8)
        };

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity),
            authProperties);

        if (auditLogger is not null)
        {
            await auditLogger.LogAsync(
                entityName: "Accounts",
                entityId: user.UserId.ToString(),
                actionType: "LOGIN",
                newValue: $"Role={actualRole}",
                actorName: user.Username);
        }

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }

        return RedirectToAction("Index", "Attendance");
    }

    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> Register()
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction("Index", "Attendance");
        }

        var linkedTeacherIds = await context.Users
            .Where(u => u.TeacherId != null)
            .Select(u => u.TeacherId!.Value)
            .ToListAsync();

        ViewBag.AvailableTeachers = await context.Teachers
            .Where(t => t.Status != "STOPPED" && !linkedTeacherIds.Contains(t.TeacherId))
            .OrderBy(t => t.TeacherCode)
            .ToListAsync();

        return View();
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(
        string username,
        string password,
        string confirmPassword,
        string? gmail,
        string? fullName,
        IFormFile? photo)
    {
        var cleanUsername = (username ?? string.Empty).Trim();
        var cleanGmail = NormalizeGmail(gmail);

        if (string.IsNullOrWhiteSpace(cleanUsername) || string.IsNullOrWhiteSpace(password) || password.Length < 6)
        {
            ViewBag.Error = "Username and password (min 6 chars) are required.";
            return View();
        }

        if (BlockedUsernames.Contains(cleanUsername) || BlockedUsernames.Contains(cleanUsername.TrimStart('@')))
        {
            ViewBag.Error = "This username is reserved and cannot be registered.";
            return View();
        }

        if (!string.Equals(password, confirmPassword, StringComparison.Ordinal))
        {
            ViewBag.Error = "Password and Confirm Password do not match.";
            return View();
        }

        if (string.IsNullOrWhiteSpace(cleanGmail))
        {
            ViewBag.Error = "Teacher Gmail is required for registration.";
            return View();
        }

        var usernameExists = await context.Users
            .AnyAsync(u => u.Username.ToLower() == cleanUsername.ToLowerInvariant());
        if (usernameExists)
        {
            ViewBag.Error = $"Username '{cleanUsername}' is already taken.";
            return View();
        }

        var teachers = await context.Teachers
            .Where(t => t.Status != "STOPPED" && t.Gmail != null)
            .ToListAsync();

        var teacher = teachers.FirstOrDefault(t =>
            string.Equals(NormalizeGmail(t.Gmail), cleanGmail, StringComparison.OrdinalIgnoreCase));

        if (teacher is null)
        {
            ViewBag.Error = $"Gmail '{cleanGmail}' is not found in Teachers Directory.";
            return View();
        }

        var alreadyLinked = await context.Users.AnyAsync(u => u.TeacherId == teacher.TeacherId);
        if (alreadyLinked)
        {
            ViewBag.Error = $"This teacher Gmail '{cleanGmail}' is already linked to another account.";
            return View();
        }

        string? photoPath = null;
        if (photo is { Length: > 0 })
        {
            photoPath = await SavePhotoAsync(photo);
        }

        var account = new UserAccount
        {
            Username = cleanUsername,
            FullName = string.IsNullOrWhiteSpace(fullName) ? teacher.FullName : fullName.Trim(),
            Role = "TEACHER",
            IsActive = 1,
            TeacherId = teacher.TeacherId,
            PhotoPath = photoPath
        };
        account.PasswordHash = PasswordHasher.HashPassword(account, password);

        context.Users.Add(account);
        await context.SaveChangesAsync();

        if (auditLogger is not null)
        {
            await auditLogger.LogAsync(
                entityName: "Accounts",
                entityId: account.UserId.ToString(),
                actionType: "REGISTER",
                newValue: $"Role=TEACHER, TeacherId={teacher.TeacherId}",
                actorName: account.Username);
        }

        TempData["Success"] = "Registration successful. Please sign in.";
        return RedirectToAction(nameof(Login));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        var actor = User.Identity?.Name;
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

        if (auditLogger is not null)
        {
            await auditLogger.LogAsync(
                entityName: "Accounts",
                entityId: userId,
                actionType: "LOGOUT",
                actorName: actor);
        }

        return RedirectToAction(nameof(Login));
    }

    public async Task<IActionResult> Index(int? editUserId = null)
    {
        var isAdmin = User.IsInRole("ADMIN");
        var usersQuery = context.Users
            .Include(u => u.Teacher)
            .AsQueryable();

        if (!isAdmin)
        {
            var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var teacherIdClaim = User.FindFirstValue("TeacherId");

            if (int.TryParse(userIdClaim, out var currentUserId))
            {
                if (int.TryParse(teacherIdClaim, out var currentTeacherId))
                {
                    usersQuery = usersQuery.Where(u =>
                        u.UserId == currentUserId || u.TeacherId == currentTeacherId);
                }
                else
                {
                    usersQuery = usersQuery.Where(u => u.UserId == currentUserId);
                }
            }
            else
            {
                usersQuery = usersQuery.Where(_ => false);
            }
        }

        var users = await usersQuery
            .OrderBy(u => u.UserId)
            .ToListAsync();

        var allTeachers = isAdmin
            ? await context.Teachers
                .Where(t => t.Status != "STOPPED")
                .OrderBy(t => t.TeacherCode)
                .ToListAsync()
            : [];

        var linkedTeacherIds = isAdmin
            ? await context.Users
                .Where(u => u.TeacherId != null)
                .Select(u => u.TeacherId!.Value)
                .ToListAsync()
            : [];

        var availableTeachers = isAdmin
            ? allTeachers.Where(t => !linkedTeacherIds.Contains(t.TeacherId)).ToList()
            : [];

        ViewBag.EditUserId = editUserId;
        ViewBag.AllTeachers = allTeachers;
        ViewBag.AvailableTeachers = availableTeachers;

        return View(users);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "ADMIN")]
    public async Task<IActionResult> CreateUser(
        string username,
        string? fullName,
        string password,
        string role,
        int isActive,
        int? teacherId,
        IFormFile? photo)
    {
        var cleanUsername = username.Trim();
        var normalizedRole = NormalizeRole(role);

        if (string.IsNullOrWhiteSpace(cleanUsername) || string.IsNullOrWhiteSpace(password) || password.Length < 6)
        {
            TempData["Error"] = "Username and password (min 6 chars) are required.";
            return RedirectToAction(nameof(Index));
        }

        var usernameExists = await context.Users
            .AnyAsync(u => u.Username.ToLower() == cleanUsername.ToLowerInvariant());
        if (usernameExists)
        {
            TempData["Error"] = $"Username '{cleanUsername}' is already taken.";
            return RedirectToAction(nameof(Index));
        }

        int? linkedTeacherId = null;
        var cleanFullName = (fullName ?? string.Empty).Trim();

        if (normalizedRole == "TEACHER")
        {
            if (teacherId is null)
            {
                TempData["Error"] = "TEACHER account must be linked to a teacher.";
                return RedirectToAction(nameof(Index));
            }

            var teacher = await context.Teachers.FindAsync(teacherId.Value);
            if (teacher is null)
            {
                TempData["Error"] = "Selected teacher does not exist.";
                return RedirectToAction(nameof(Index));
            }

            var alreadyLinked = await context.Users.AnyAsync(u => u.TeacherId == teacher.TeacherId);
            if (alreadyLinked)
            {
                TempData["Error"] = $"Teacher '{teacher.FullName}' is already linked to another account.";
                return RedirectToAction(nameof(Index));
            }

            linkedTeacherId = teacher.TeacherId;
            if (string.IsNullOrWhiteSpace(cleanFullName))
            {
                cleanFullName = teacher.FullName;
            }
        }
        else if (string.IsNullOrWhiteSpace(cleanFullName))
        {
            cleanFullName = cleanUsername;
        }

        string? photoPath = null;
        if (photo is { Length: > 0 })
        {
            photoPath = await SavePhotoAsync(photo);
        }

        var newUser = new UserAccount
        {
            Username = cleanUsername,
            FullName = cleanFullName,
            Role = normalizedRole,
            IsActive = isActive == 1 ? 1 : 0,
            TeacherId = linkedTeacherId,
            PhotoPath = photoPath
        };
        newUser.PasswordHash = PasswordHasher.HashPassword(newUser, password);

        context.Users.Add(newUser);
        await context.SaveChangesAsync();

        if (auditLogger is not null)
        {
            await auditLogger.LogAsync(
                entityName: "Accounts",
                entityId: newUser.UserId.ToString(),
                actionType: "CREATE_USER",
                newValue: $"Username={newUser.Username}, Role={normalizedRole}, Active={newUser.IsActive}");
        }

        TempData["Success"] = $"Created account '{newUser.Username}' successfully.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "ADMIN")]
    public async Task<IActionResult> UpdateUser(
        int userId,
        string username,
        string fullName,
        string? password,
        string role,
        int isActive,
        int? teacherId,
        string? teacherGmail,
        IFormFile? photo)
    {
        var user = await context.Users.FirstOrDefaultAsync(u => u.UserId == userId);
        if (user is null)
        {
            TempData["Error"] = "User account not found.";
            return RedirectToAction(nameof(Index));
        }

        var cleanUsername = username.Trim();
        var cleanFullName = fullName.Trim();
        var normalizedRole = NormalizeRole(role);

        if (string.IsNullOrWhiteSpace(cleanUsername) || string.IsNullOrWhiteSpace(cleanFullName))
        {
            TempData["Error"] = "Username and Full Name are required.";
            return RedirectToAction(nameof(Index), new { editUserId = userId });
        }

        var usernameExists = await context.Users
            .AnyAsync(u => u.UserId != userId && u.Username.ToLower() == cleanUsername.ToLowerInvariant());
        if (usernameExists)
        {
            TempData["Error"] = $"Username '{cleanUsername}' is already taken.";
            return RedirectToAction(nameof(Index), new { editUserId = userId });
        }

        if (normalizedRole == "TEACHER")
        {
            Teacher? matchedTeacher = null;
            var cleanGmail = NormalizeGmail(teacherGmail);

            if (!string.IsNullOrWhiteSpace(cleanGmail))
            {
                var teachers = await context.Teachers.ToListAsync();
                matchedTeacher = teachers.FirstOrDefault(t =>
                    !string.IsNullOrWhiteSpace(t.Gmail) &&
                    string.Equals(NormalizeGmail(t.Gmail), cleanGmail, StringComparison.OrdinalIgnoreCase));

                if (matchedTeacher is null)
                {
                    TempData["Error"] = $"Gmail '{cleanGmail}' does not match any registered teacher.";
                    return RedirectToAction(nameof(Index), new { editUserId = userId });
                }
            }
            else if (teacherId is not null)
            {
                matchedTeacher = await context.Teachers.FindAsync(teacherId.Value);
            }
            else if (user.TeacherId is not null)
            {
                matchedTeacher = await context.Teachers.FindAsync(user.TeacherId.Value);
            }

            if (matchedTeacher is null)
            {
                TempData["Error"] = "TEACHER account must be linked to a valid teacher Gmail.";
                return RedirectToAction(nameof(Index), new { editUserId = userId });
            }

            var duplicateLink = await context.Users
                .AnyAsync(u => u.UserId != userId && u.TeacherId == matchedTeacher.TeacherId);
            if (duplicateLink)
            {
                TempData["Error"] = $"Teacher '{matchedTeacher.FullName}' is already linked to another account.";
                return RedirectToAction(nameof(Index), new { editUserId = userId });
            }

            user.TeacherId = matchedTeacher.TeacherId;
        }
        else
        {
            user.TeacherId = null;
        }

        var oldRole = user.Role;
        var oldActive = user.IsActive;

        user.Username = cleanUsername;
        user.FullName = cleanFullName;
        user.Role = normalizedRole;
        user.IsActive = isActive == 1 ? 1 : 0;

        if (!string.IsNullOrWhiteSpace(password))
        {
            if (password.Length < 6)
            {
                TempData["Error"] = "Password must be at least 6 characters.";
                return RedirectToAction(nameof(Index), new { editUserId = userId });
            }
            user.PasswordHash = PasswordHasher.HashPassword(user, password);
        }

        if (photo is { Length: > 0 })
        {
            user.PhotoPath = await SavePhotoAsync(photo);
        }

        await context.SaveChangesAsync();

        if (auditLogger is not null)
        {
            await auditLogger.LogAsync(
                entityName: "Accounts",
                entityId: user.UserId.ToString(),
                actionType: "UPDATE_USER",
                oldValue: $"Role={oldRole}, Active={oldActive}",
                newValue: $"Role={user.Role}, Active={user.IsActive}");
        }

        TempData["Success"] = $"Updated account '{user.Username}' successfully.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "ADMIN")]
    public async Task<IActionResult> ToggleStatus(int userId)
    {
        var user = await context.Users.FindAsync(userId);
        if (user is null)
        {
            TempData["Error"] = "User account not found.";
            return RedirectToAction(nameof(Index));
        }

        var currentUserIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (int.TryParse(currentUserIdClaim, out var currentUserId) && currentUserId == user.UserId)
        {
            TempData["Error"] = "You cannot deactivate your own account while logged in.";
            return RedirectToAction(nameof(Index));
        }

        var oldActive = user.IsActive;
        user.IsActive = user.IsActive == 1 ? 0 : 1;
        await context.SaveChangesAsync();

        if (auditLogger is not null)
        {
            await auditLogger.LogAsync(
                entityName: "Accounts",
                entityId: user.UserId.ToString(),
                actionType: "TOGGLE_STATUS",
                oldValue: $"IsActive={oldActive}",
                newValue: $"IsActive={user.IsActive}");
        }

        TempData["Success"] = $"Account '{user.Username}' is now {(user.IsActive == 1 ? "ACTIVE" : "INACTIVE")}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "ADMIN")]
    public async Task<IActionResult> DeleteUser(int userId)
    {
        var user = await context.Users.FindAsync(userId);
        if (user is null)
        {
            TempData["Error"] = "User account not found.";
            return RedirectToAction(nameof(Index));
        }

        if (NormalizeRole(user.Role) == "ADMIN")
        {
            TempData["Error"] = "មិនអាចលុបគណនី ADMIN បានទេ។";
            return RedirectToAction(nameof(Index));
        }

        context.Users.Remove(user);
        await context.SaveChangesAsync();

        if (auditLogger is not null)
        {
            await auditLogger.LogAsync(
                entityName: "Accounts",
                entityId: user.UserId.ToString(),
                actionType: "DELETE_USER",
                oldValue: $"Username={user.Username}, Role={user.Role}");
        }

        TempData["Success"] = $"Deleted account '{user.Username}'.";
        return RedirectToAction(nameof(Index));
    }

    private static string NormalizeRole(string? role) =>
        string.Equals(role?.Trim(), "ADMIN", StringComparison.OrdinalIgnoreCase)
            ? "ADMIN"
            : "TEACHER";

    private static string NormalizeGmail(string? gmail) =>
        (gmail ?? string.Empty).Trim().ToLowerInvariant();

    private static bool VerifyPassword(UserAccount user, string plainPassword, string storedHash)
    {
        if (string.IsNullOrWhiteSpace(storedHash)) return false;

        var cleanHash = storedHash.Trim();

        if (cleanHash.StartsWith("AQAAAA", StringComparison.Ordinal))
        {
            var result = PasswordHasher.VerifyHashedPassword(user, cleanHash, plainPassword);
            return result is PasswordVerificationResult.Success or PasswordVerificationResult.SuccessRehashNeeded;
        }

        var shaBytes = SHA256.HashData(Encoding.UTF8.GetBytes(plainPassword));
        var shaHex = Convert.ToHexString(shaBytes);
        if (string.Equals(cleanHash, shaHex, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var shaBase64 = Convert.ToBase64String(shaBytes);
        if (string.Equals(cleanHash, shaBase64, StringComparison.Ordinal))
        {
            return true;
        }

        return string.Equals(cleanHash, plainPassword, StringComparison.Ordinal);
    }

    private async Task<string> SavePhotoAsync(IFormFile photo)
    {
        var uploadsDir = Path.Combine(environment.WebRootPath, "uploads", "avatars");
        Directory.CreateDirectory(uploadsDir);

        var ext = Path.GetExtension(photo.FileName).ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(ext) || !AllowedImageExtensions.Contains(ext))
        {
            ext = ".jpg";
        }

        var fileName = $"{Guid.NewGuid():N}{ext}";
        var fullPath = Path.Combine(uploadsDir, fileName);

        await using var stream = new FileStream(fullPath, FileMode.Create);
        await photo.CopyToAsync(stream);

        return $"/uploads/avatars/{fileName}";
    }
}
