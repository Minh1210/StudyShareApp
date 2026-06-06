using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StudyShare.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace StudyShare.Desktop.Services;

public sealed class DesktopBackend
{
    private readonly IServiceProvider _serviceProvider;

    public DesktopUserSession? CurrentUser { get; private set; }

    public DesktopBackend(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public async Task InitializeAsync()
    {
        using var scope = _serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        await context.Database.MigrateAsync();
        await DataSeeder.SeedAllAsync(_serviceProvider);
    }

    public async Task<DesktopAuthResult> LoginAsync(string email, string password)
    {
        using var scope = _serviceProvider.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

        var normalizedEmail = email.Trim();
        var user = await userManager.FindByEmailAsync(normalizedEmail);
        if (user == null)
        {
            return DesktopAuthResult.Fail("Email hoặc mật khẩu không đúng.");
        }

        if (user.IsBanned || user.WarningCount >= 3)
        {
            return DesktopAuthResult.Fail("Tài khoản đã bị khóa do vi phạm quy định.");
        }

        var passwordOk = await userManager.CheckPasswordAsync(user, password);
        if (!passwordOk)
        {
            return DesktopAuthResult.Fail("Email hoặc mật khẩu không đúng.");
        }

        var roles = await userManager.GetRolesAsync(user);
        CurrentUser = new DesktopUserSession(
            user.Id,
            user.FullName,
            user.Email ?? normalizedEmail,
            user.Points,
            roles.ToArray());

        return DesktopAuthResult.Ok(CurrentUser);
    }

    public async Task<IdentityResult> RegisterAsync(string fullName, string email, string password)
    {
        using var scope = _serviceProvider.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

        var user = new AppUser
        {
            UserName = email.Trim(),
            Email = email.Trim(),
            FullName = fullName.Trim(),
            Avatar = "/images/default-avatar.jpg",
            EmailConfirmed = true,
            Points = 0,
            CreatedAt = DateTime.Now
        };

        var result = await userManager.CreateAsync(user, password);
        if (result.Succeeded)
        {
            await userManager.AddToRoleAsync(user, "User");
        }

        return result;
    }

    public void Logout()
    {
        CurrentUser = null;
    }

    public async Task<DesktopDashboardSnapshot> GetDashboardAsync()
    {
        using var scope = _serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

        var users = await context.Users.AsNoTracking().ToListAsync();
        var documents = await context.Documents
            .Include(d => d.User)
            .Include(d => d.Category)
            .AsNoTracking()
            .ToListAsync();

        var questionsCount = await context.Questions.AsNoTracking().CountAsync();
        var answersCount = await context.Answers.AsNoTracking().CountAsync();
        var categoriesCount = await context.Categories.AsNoTracking().CountAsync();

        var topUsers = users
            .OrderByDescending(u => u.Points)
            .Take(5)
            .Select(u => new DesktopUserRow(
                u.Id,
                u.FullName,
                u.Email ?? string.Empty,
                u.Points,
                u.WarningCount,
                u.IsBanned,
                string.Empty))
            .ToList();

        foreach (var user in topUsers)
        {
            var entity = users.First(u => u.Id == user.Id);
            var roles = await userManager.GetRolesAsync(entity);
            user.Role = roles.FirstOrDefault() ?? "User";
        }

        var pendingDocuments = documents
            .Where(d => !d.IsApproved)
            .OrderByDescending(d => d.UploadDate)
            .Take(20)
            .Select(ToDocumentRow)
            .ToList();

        return new DesktopDashboardSnapshot(
            TotalUsers: users.Count,
            BannedUsers: users.Count(u => u.IsBanned || u.WarningCount >= 3),
            TotalDocuments: documents.Count,
            ApprovedDocuments: documents.Count(d => d.IsApproved),
            PendingDocuments: documents.Count(d => !d.IsApproved),
            TotalQuestions: questionsCount,
            TotalAnswers: answersCount,
            TotalCategories: categoriesCount,
            TopUsers: topUsers,
            PendingDocumentRows: pendingDocuments);
    }

    public async Task<IReadOnlyList<DesktopDocumentRow>> GetApprovedDocumentsAsync(string search = "")
    {
        using var scope = _serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var query = context.Documents
            .Include(d => d.User)
            .Include(d => d.Category)
            .Where(d => d.IsApproved)
            .AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            query = query.Where(d => d.Title.Contains(search) || d.Description.Contains(search));
        }

        return await query
            .OrderByDescending(d => d.UploadDate)
            .Take(100)
            .Select(d => new DesktopDocumentRow(
                d.Id,
                d.Title,
                d.User.FullName,
                d.Category != null ? d.Category.Name : "",
                d.UploadDate,
                d.IsApproved,
                d.DownloadCount,
                d.FileName))
            .ToListAsync();
    }

    public async Task<IReadOnlyList<DesktopUserRow>> GetUsersAsync(string search = "")
    {
        using var scope = _serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

        var query = context.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            query = query.Where(u => u.FullName.Contains(search) || (u.Email != null && u.Email.Contains(search)));
        }

        var users = await query
            .OrderBy(u => u.FullName)
            .Take(100)
            .ToListAsync();

        var rows = new List<DesktopUserRow>();
        foreach (var user in users)
        {
            var trackedUser = await userManager.FindByIdAsync(user.Id);
            var roles = trackedUser == null
                ? Array.Empty<string>()
                : (await userManager.GetRolesAsync(trackedUser)).ToArray();

            rows.Add(new DesktopUserRow(
                user.Id,
                user.FullName,
                user.Email ?? string.Empty,
                user.Points,
                user.WarningCount,
                user.IsBanned,
                roles.FirstOrDefault() ?? "User"));
        }

        return rows;
    }

    public async Task<bool> ApproveDocumentAsync(int documentId)
    {
        using var scope = _serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var document = await context.Documents.FirstOrDefaultAsync(d => d.Id == documentId);
        if (document == null)
        {
            return false;
        }

        if (!document.IsApproved)
        {
            document.IsApproved = true;

            var author = await context.Users.FirstOrDefaultAsync(u => u.Id == document.UserId);
            if (author != null)
            {
                author.Points += 10;
            }
        }

        await context.SaveChangesAsync();
        return true;
    }

    public async Task<bool> ToggleBanAsync(string userId)
    {
        using var scope = _serviceProvider.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

        var user = await userManager.FindByIdAsync(userId);
        if (user == null)
        {
            return false;
        }

        user.IsBanned = !user.IsBanned;
        if (user.IsBanned)
        {
            user.LockoutEnabled = true;
            await userManager.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue);
        }
        else
        {
            user.WarningCount = 0;
            await userManager.SetLockoutEndDateAsync(user, null);
        }

        var result = await userManager.UpdateAsync(user);
        return result.Succeeded;
    }

    private static DesktopDocumentRow ToDocumentRow(Document document)
    {
        return new DesktopDocumentRow(
            document.Id,
            document.Title,
            document.User?.FullName ?? "",
            document.Category?.Name ?? "",
            document.UploadDate,
            document.IsApproved,
            document.DownloadCount,
            document.FileName);
    }

    private string GetWebRootPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var wwwroot = Path.Combine(dir.FullName, "wwwroot");
            if (Directory.Exists(wwwroot))
            {
                return wwwroot;
            }
            wwwroot = Path.Combine(dir.FullName, "StudyShare-main", "wwwroot");
            if (Directory.Exists(wwwroot))
            {
                return wwwroot;
            }
            dir = dir.Parent;
        }
        return Path.Combine(AppContext.BaseDirectory, "wwwroot");
    }

    public async Task<IReadOnlyList<DesktopCategoryRow>> GetCategoriesAsync()
    {
        using var scope = _serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await context.Categories
            .AsNoTracking()
            .Select(c => new DesktopCategoryRow(c.Id, c.Name, c.Description ?? "", c.Documents.Count))
            .ToListAsync();
    }

    public async Task<bool> CreateCategoryAsync(string name, string description)
    {
        using var scope = _serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var category = new Category
        {
            Name = name.Trim(),
            Description = description?.Trim()
        };

        context.Categories.Add(category);
        await context.SaveChangesAsync();
        return true;
    }

    public async Task<bool> UpdateCategoryAsync(int id, string name, string description)
    {
        using var scope = _serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var category = await context.Categories.FirstOrDefaultAsync(c => c.Id == id);
        if (category == null) return false;

        category.Name = name.Trim();
        category.Description = description?.Trim();

        await context.SaveChangesAsync();
        return true;
    }

    public async Task<bool> DeleteCategoryAsync(int id)
    {
        using var scope = _serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var category = await context.Categories.FirstOrDefaultAsync(c => c.Id == id);
        if (category == null) return false;

        context.Categories.Remove(category);
        await context.SaveChangesAsync();
        return true;
    }

    public async Task<IReadOnlyList<DesktopQuestionRow>> GetQuestionsAsync(string search = "")
    {
        using var scope = _serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var query = context.Questions
            .Include(q => q.User)
            .Include(q => q.Answers)
            .AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            query = query.Where(q => q.Content.Contains(search));
        }

        return await query
            .OrderByDescending(q => q.CreatedAt)
            .Select(q => new DesktopQuestionRow(
                q.Id,
                q.Content,
                q.User != null ? q.User.FullName : "Ẩn danh",
                q.CreatedAt,
                q.Answers.Count,
                q.UserId))
            .ToListAsync();
    }

    public async Task<IReadOnlyList<DesktopAnswerRow>> GetAnswersForQuestionAsync(int questionId)
    {
        using var scope = _serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await context.Answers
            .Include(a => a.User)
            .Where(a => a.QuestionId == questionId)
            .OrderBy(a => a.CreatedAt)
            .AsNoTracking()
            .Select(a => new DesktopAnswerRow(
                a.Id,
                a.Content,
                a.User != null ? a.User.FullName : "Ẩn danh",
                a.CreatedAt,
                a.UserId,
                a.QuestionId))
            .ToListAsync();
    }

    public async Task<bool> CreateQuestionAsync(string content)
    {
        if (CurrentUser == null) return false;

        using var scope = _serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var question = new Question
        {
            Content = content.Trim(),
            UserId = CurrentUser.Id,
            CreatedAt = DateTime.Now
        };

        context.Questions.Add(question);
        await context.SaveChangesAsync();
        return true;
    }

    public async Task<bool> CreateAnswerAsync(int questionId, string content)
    {
        if (CurrentUser == null) return false;

        using var scope = _serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var answer = new Answer
        {
            QuestionId = questionId,
            Content = content.Trim(),
            UserId = CurrentUser.Id,
            CreatedAt = DateTime.Now
        };

        context.Answers.Add(answer);
        await context.SaveChangesAsync();
        return true;
    }

    public async Task<bool> DeleteQuestionAsync(int questionId)
    {
        using var scope = _serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var question = await context.Questions
            .Include(q => q.Answers)
            .FirstOrDefaultAsync(q => q.Id == questionId);

        if (question == null) return false;

        context.Answers.RemoveRange(question.Answers);
        context.Questions.Remove(question);
        await context.SaveChangesAsync();
        return true;
    }

    public async Task<bool> DeleteAnswerAsync(int answerId)
    {
        using var scope = _serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var answer = await context.Answers.FirstOrDefaultAsync(a => a.Id == answerId);
        if (answer == null) return false;

        context.Answers.Remove(answer);
        await context.SaveChangesAsync();
        return true;
    }

    public async Task<IReadOnlyList<DesktopRankingRow>> GetRankingsAsync()
    {
        using var scope = _serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var users = await context.Users
            .AsNoTracking()
            .OrderByDescending(u => u.Points)
            .ToListAsync();

        return users
            .Select((u, index) => new DesktopRankingRow(
                index + 1,
                u.FullName,
                u.Email ?? "",
                u.Points))
            .ToList();
    }

    public async Task<bool> UploadDocumentAsync(string title, string description, int categoryId, string localFilePath)
    {
        if (CurrentUser == null) return false;

        using var scope = _serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        if (!File.Exists(localFilePath)) return false;

        try
        {
            var fileName = Path.GetFileName(localFilePath);
            var extension = Path.GetExtension(localFilePath);
            var fileSize = new FileInfo(localFilePath).Length;
            var uniqueFileName = Guid.NewGuid().ToString() + extension;

            var webRoot = GetWebRootPath();
            var uploadsFolder = Path.Combine(webRoot, "uploads");
            if (!Directory.Exists(uploadsFolder))
            {
                Directory.CreateDirectory(uploadsFolder);
            }

            var destinationPath = Path.Combine(uploadsFolder, uniqueFileName);
            File.Copy(localFilePath, destinationPath, true);

            var document = new Document
            {
                Title = title.Trim(),
                Description = description?.Trim() ?? "",
                CategoryId = categoryId,
                UserId = CurrentUser.Id,
                FileName = fileName,
                FilePath = "/uploads/" + uniqueFileName,
                FileType = GetContentType(extension),
                FileSize = fileSize,
                UploadDate = DateTime.Now,
                IsApproved = false
            };

            context.Documents.Add(document);
            await context.SaveChangesAsync();
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine("Lỗi upload tài liệu: " + ex.Message);
            return false;
        }
    }

    private static string GetContentType(string extension)
    {
        return extension.ToLower() switch
        {
            ".pdf" => "application/pdf",
            ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            ".doc" => "application/msword",
            ".xls" => "application/vnd.ms-excel",
            ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            ".ppt" => "application/vnd.ms-powerpoint",
            ".pptx" => "application/vnd.openxmlformats-officedocument.presentationml.presentation",
            ".png" => "image/png",
            ".jpg" => "image/jpeg",
            ".jpeg" => "image/jpeg",
            ".zip" => "application/zip",
            ".rar" => "application/x-rar-compressed",
            _ => "application/octet-stream"
        };
    }

    public async Task<DesktopDownloadResult> DownloadDocumentAsync(int documentId, string destinationFolder)
    {
        if (CurrentUser == null) return DesktopDownloadResult.Fail("Vui lòng đăng nhập.");

        using var scope = _serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

        var document = await context.Documents.FirstOrDefaultAsync(d => d.Id == documentId);
        if (document == null) return DesktopDownloadResult.Fail("Không tìm thấy tài liệu.");

        var user = await context.Users.FirstOrDefaultAsync(u => u.Id == CurrentUser.Id);
        if (user == null) return DesktopDownloadResult.Fail("Không tìm thấy người dùng.");

        bool isFree = CurrentUser.IsAdmin || document.UserId == CurrentUser.Id;
        int downloadCost = 10;

        if (!isFree)
        {
            if (user.Points < downloadCost)
            {
                return DesktopDownloadResult.Fail($"Bạn không đủ điểm để tải tài liệu này (Cần {downloadCost} điểm, bạn hiện có {user.Points} điểm).");
            }
        }

        try
        {
            var webRoot = GetWebRootPath();
            var sourcePath = Path.Combine(webRoot, document.FilePath.TrimStart('/'));

            if (!File.Exists(sourcePath))
            {
                return DesktopDownloadResult.Fail("Tệp tin không tồn tại trên hệ thống.");
            }

            var destinationPath = Path.Combine(destinationFolder, document.FileName);
            File.Copy(sourcePath, destinationPath, true);

            if (!isFree)
            {
                user.Points -= downloadCost;
                await userManager.UpdateAsync(user);

                CurrentUser = CurrentUser with { Points = user.Points };
            }

            document.DownloadCount++;
            await context.SaveChangesAsync();

            return DesktopDownloadResult.Ok(destinationPath, user.Points);
        }
        catch (Exception ex)
        {
            return DesktopDownloadResult.Fail("Lỗi khi tải xuống: " + ex.Message);
        }
    }

    public async Task<bool> DeleteDocumentAsync(int documentId)
    {
        if (CurrentUser == null) return false;

        using var scope = _serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var document = await context.Documents.FirstOrDefaultAsync(d => d.Id == documentId);
        if (document == null) return false;

        if (!CurrentUser.IsAdmin && document.UserId != CurrentUser.Id)
        {
            return false;
        }

        try
        {
            if (document.IsApproved)
            {
                var author = await context.Users.FirstOrDefaultAsync(u => u.Id == document.UserId);
                if (author != null)
                {
                    author.Points = Math.Max(0, author.Points - 10);
                }
            }

            var webRoot = GetWebRootPath();
            var physicalPath = Path.Combine(webRoot, document.FilePath.TrimStart('/'));
            if (File.Exists(physicalPath))
            {
                File.Delete(physicalPath);
            }

            context.Documents.Remove(document);
            await context.SaveChangesAsync();
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine("Lỗi khi xóa tài liệu: " + ex.Message);
            return false;
        }
    }
}

public sealed record DesktopUserSession(
    string Id,
    string FullName,
    string Email,
    int Points,
    IReadOnlyList<string> Roles)
{
    public bool IsAdmin => Roles.Contains("Admin") || Roles.Contains("SuperAdmin");
}

public sealed record DesktopAuthResult(bool Succeeded, string Message, DesktopUserSession? User)
{
    public static DesktopAuthResult Ok(DesktopUserSession user) => new(true, string.Empty, user);

    public static DesktopAuthResult Fail(string message) => new(false, message, null);
}

public sealed record DesktopDashboardSnapshot(
    int TotalUsers,
    int BannedUsers,
    int TotalDocuments,
    int ApprovedDocuments,
    int PendingDocuments,
    int TotalQuestions,
    int TotalAnswers,
    int TotalCategories,
    IReadOnlyList<DesktopUserRow> TopUsers,
    IReadOnlyList<DesktopDocumentRow> PendingDocumentRows);

public sealed record DesktopDocumentRow(
    int Id,
    string Title,
    string AuthorName,
    string CategoryName,
    DateTime UploadDate,
    bool IsApproved,
    int DownloadCount,
    string FileName);

public sealed record DesktopUserRow(
    string Id,
    string FullName,
    string Email,
    int Points,
    int WarningCount,
    bool IsBanned,
    string Role)
{
    public string Role { get; set; } = Role;
    public string Status => IsBanned || WarningCount >= 3 ? "Khóa" : "Hoạt động";
}

public sealed record DesktopCategoryRow(int Id, string Name, string Description, int DocumentCount);
public sealed record DesktopQuestionRow(int Id, string Content, string AuthorName, DateTime CreatedAt, int AnswerCount, string UserId);
public sealed record DesktopAnswerRow(int Id, string Content, string AuthorName, DateTime CreatedAt, string UserId, int QuestionId);
public sealed record DesktopRankingRow(int Index, string FullName, string Email, int Points);
public sealed record DesktopDownloadResult(bool Succeeded, string Message, string FilePath, int NewPoints)
{
    public static DesktopDownloadResult Ok(string filePath, int newPoints) => new(true, string.Empty, filePath, newPoints);
    public static DesktopDownloadResult Fail(string message) => new(false, message, string.Empty, 0);
}
