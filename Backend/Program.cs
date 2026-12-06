using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using System.Text.RegularExpressions;

using Backend.Models;

var builder = WebApplication.CreateBuilder(args);

// Connect to the database PostgreSQL using Entity Framework Core
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

// Configure cookie authentication
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "AuthCookie";
        options.ExpireTimeSpan = TimeSpan.FromDays(7);
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = 401;
            return Task.CompletedTask;
        };
    });

builder.Services.AddAuthorization();

var app = builder.Build();

app.UseHttpsRedirection();

// Specify the path to the frontend folder on default
var frontendPath = Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, "../frontend"));
var fileProvider = new PhysicalFileProvider(frontendPath);

// Making index.html the default home page
app.UseDefaultFiles(new DefaultFilesOptions
{
    FileProvider = fileProvider
});

// Allow the browser to load all files (HTML, CSS, JS, images) from the frontend folder
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = fileProvider
});

// Turn on to using authentication and authorization middleware
app.UseAuthentication();
app.UseAuthorization();

// --- API FOR AUTHENTICATION AND REGISTRATION ---

// User login
app.MapPost("/api/login", async (LoginRequest request, AppDbContext db, HttpContext httpContext) =>
{
    var user = await db.Users.FirstOrDefaultAsync(u => u.Username == request.Username);

    if (user == null || !user.IsActive || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
    {
        return Results.Unauthorized();
    }

    var claims = new List<Claim>
    {
        new Claim(ClaimTypes.NameIdentifier, user.UserId.ToString()),
        new Claim(ClaimTypes.Name, user.Username),
        new Claim(ClaimTypes.GivenName, user.Name),
        new Claim(ClaimTypes.Email, user.Email),
        new Claim(ClaimTypes.Role, user.RoleId.ToString())
    };

    var claimsIdentity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);

    await httpContext.SignInAsync(
        CookieAuthenticationDefaults.AuthenticationScheme,
        new ClaimsPrincipal(claimsIdentity));

    return Results.Ok(new
    {
        username = user.Username,
        name = user.Name,
        roleId = user.RoleId
    });
});

// Register a new user
app.MapPost("/api/register", async (RegisterRequest request, AppDbContext db) =>
{
    if (await db.Users.AnyAsync(u => u.Username == request.Username))
    {
        return Results.BadRequest(new { message = "Username is already taken!" });
    }

    var newUser = new User
    {
        Name = request.Name,
        Email = request.Email,
        Username = request.Username,
        PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
        RoleId = 1, // enter needed role id for new users
        IsActive = true
    };

    db.Users.Add(newUser);
    await db.SaveChangesAsync();

    return Results.Ok(new { message = "User registered successfully!" });
});

// Check the current logged-in user
app.MapGet("/api/me", (HttpContext httpContext) =>
{
    if (httpContext.User.Identity?.IsAuthenticated == true)
    {
        return Results.Ok(new
        {
            username = httpContext.User.Identity.Name,
            name = httpContext.User.FindFirst(ClaimTypes.GivenName)?.Value,
            roleId = httpContext.User.FindFirst(ClaimTypes.Role)?.Value
        });
    }
    return Results.Unauthorized();
});

// Logout
app.MapPost("/api/logout", async (HttpContext httpContext) =>
{
    await httpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Ok(new { message = "You have been logged out." });
});

// =========================================================================
// --- API FOR USERS TABLE MANAGEMENT ---
// =========================================================================
app.MapGet("/api/tables/users", async (AppDbContext db) =>
{
    var list = await db.Users
        .OrderBy(u => u.UserId)
        .Select(u => new
        {
            u.UserId,
            u.Name,
            u.Email,
            u.PhoneNumber,
            u.BirthDate,
            u.Username,
            u.RoleId,
            u.IsActive,
            u.CreatedAt,
            u.UpdatedAt
        })
        .ToListAsync();
    return Results.Ok(list);
}).RequireAuthorization();

app.MapPost("/api/tables/users", async (UserDto dto, AppDbContext db) =>
{
    var passwordError = ValidatePassword(dto.Password);
    if (passwordError != null)
    {   
        return Results.BadRequest(new { message = passwordError });
    }
    if (dto.RoleId < 1 || dto.RoleId > 4)
    {
        return Results.BadRequest(new { message = "Incorrect system role!" });
    }

    var user = new User
    {
        Name = dto.Name,
        Email = dto.Email,
        PhoneNumber = dto.PhoneNumber,
        BirthDate = dto.BirthDate,
        Username = dto.Username,
        PasswordHash = BCrypt.Net.BCrypt.HashPassword(string.IsNullOrWhiteSpace(dto.Password) ? "User12345" : dto.Password),        
        RoleId = dto.RoleId,
        IsActive = dto.IsActive,
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    };
    db.Users.Add(user);
    await db.SaveChangesAsync();
    return Results.Ok();
}).RequireAuthorization();

app.MapPut("/api/tables/users/{id:long}", async (long id, UserDto dto, AppDbContext db) =>
{        
    var user = await db.Users.FindAsync(id);
    if (user == null) return Results.NotFound();

    if (!string.IsNullOrWhiteSpace(dto.Password))
    {
        var passwordError = ValidatePassword(dto.Password);
        if (passwordError != null)
        {
            return Results.BadRequest(new { message = passwordError });
        }
        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(dto.Password);
    }

    user.Name = dto.Name;
    user.Email = dto.Email;
    user.PhoneNumber = dto.PhoneNumber;
    user.BirthDate = dto.BirthDate;
    user.Username = dto.Username;
    user.RoleId = dto.RoleId;
    user.IsActive = dto.IsActive;
    user.UpdatedAt = DateTime.UtcNow;

    await db.SaveChangesAsync();
    return Results.Ok();
}).RequireAuthorization();

app.MapDelete("/api/tables/users/{id:long}", async (long id, AppDbContext db) =>
{
    var user = await db.Users.FindAsync(id);
    if (user == null) return Results.NotFound();

    db.Users.Remove(user);
    await db.SaveChangesAsync();
    return Results.Ok();
}).RequireAuthorization();

static string? ValidatePassword(string? password)
{
    if (string.IsNullOrWhiteSpace(password) || password.Length < 8)
        return "Password must contain at least 8 characters.";
    if (!Regex.IsMatch(password, "[A-Z]"))
        return "Password must contain at least one uppercase letter (A-Z).";
    if (!Regex.IsMatch(password, "[a-z]"))
        return "Password must contain at least one lowercase letter (a-z).";
    if (!Regex.IsMatch(password, "[0-9]"))
        return "Password must contain at least one digit (0-9).";
    if (!Regex.IsMatch(password, "[^a-zA-Z0-9]"))
        return "Password must contain at least one special character (!@#$%^&*).";

    return null; // No errors, password is strong
}
// =========================================================================

// =========================================================================
// --- API FOR ORGANIZATIONS TABLE MANAGEMENT ---
// =========================================================================
app.MapGet("/api/tables/organizations", async (AppDbContext db) =>
{
    var list = await db.Organizations
        .OrderBy(o => o.OrganizationId)
        .Select(o => new
        {
            o.OrganizationId,
            o.OrganizationName,
            o.Email,
            o.RepresenterName,
            o.AdminId,
            AdminName = o.Admin != null ? o.Admin.Name : null            
        })
        .ToListAsync();
    return Results.Ok(list);
}).RequireAuthorization();

app.MapPost("/api/tables/organizations", async (OrganizationDto dto, AppDbContext db) =>
{
    var org = new Organization
    {
        OrganizationName = dto.OrganizationName,
        Email = dto.Email,
        RepresenterName = dto.RepresenterName,
        AdminId = dto.AdminId
    };
    db.Organizations.Add(org);
    await db.SaveChangesAsync();
    return Results.Ok();
}).RequireAuthorization();

app.MapPut("/api/tables/organizations/{id:long}", async (long id, OrganizationDto dto, AppDbContext db) =>
{
    var org = await db.Organizations.FindAsync(id);
    if (org == null) return Results.NotFound();

    org.OrganizationName = dto.OrganizationName;
    org.Email = dto.Email;
    org.RepresenterName = dto.RepresenterName;
    org.AdminId = dto.AdminId;

    await db.SaveChangesAsync();
    return Results.Ok();
}).RequireAuthorization();

app.MapDelete("/api/tables/organizations/{id:long}", async (long id, AppDbContext db) =>
{
    var org = await db.Organizations.FindAsync(id);
    if (org == null) return Results.NotFound();

    db.Organizations.Remove(org);
    await db.SaveChangesAsync();
    return Results.Ok();
}).RequireAuthorization();
// =========================================================================

// =========================================================================
// --- API FOR PROJECTS TABLE MANAGEMENT ---
// =========================================================================
app.MapGet("/api/tables/projects", async (AppDbContext db) =>
{
    var list = await db.Projects
        .OrderBy(p => p.ProjectId)
        .Select(p => new
        {
            p.ProjectId,
            p.ProjectName,
            p.OrganizationId,
            p.ManagerId,
            OrganizationName = p.Organization != null ? p.Organization.OrganizationName : null,
            ManagerName = p.Manager != null ? p.Manager.Name : null,
            p.Status,
            p.CreatedAt,
            p.UpdatedAt
        })
        .ToListAsync();
    return Results.Ok(list);
}).RequireAuthorization();

app.MapPost("/api/tables/projects", async (ProjectDto dto, AppDbContext db) =>
{
    var project = new Project
    {
        ProjectName = dto.ProjectName,
        OrganizationId = dto.OrganizationId,
        ManagerId = dto.ManagerId,
        Status = dto.Status,
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    };
    db.Projects.Add(project);
    await db.SaveChangesAsync();
    return Results.Ok();
}).RequireAuthorization();

app.MapPut("/api/tables/projects/{id:long}", async (long id, ProjectDto dto, AppDbContext db) =>
{
    var project = await db.Projects.FindAsync(id);
    if (project == null) return Results.NotFound();

    project.ProjectName = dto.ProjectName;
    project.OrganizationId = dto.OrganizationId;
    project.ManagerId = dto.ManagerId;
    project.Status = dto.Status;
    project.UpdatedAt = DateTime.UtcNow;

    await db.SaveChangesAsync();
    return Results.Ok();
}).RequireAuthorization();

app.MapDelete("/api/tables/projects/{id:long}", async (long id, AppDbContext db) =>
{
    var project = await db.Projects.FindAsync(id);
    if (project == null) return Results.NotFound();

    db.Projects.Remove(project);
    await db.SaveChangesAsync();
    return Results.Ok();
}).RequireAuthorization();
// =========================================================================

// =========================================================================
// --- API FOR TESTS TABLE MANAGEMENT ---
// =========================================================================
app.MapGet("/api/tables/tests", async (AppDbContext db) =>
{
    var list = await db.Tests
        .OrderBy(t => t.TestingId)
        .Select(t => new
        {
            t.TestingId,
            t.TestingName,
            t.ProjectId,
            t.TesterId,
            ProjectName = t.Project != null ? t.Project.ProjectName : null,
            TesterName = t.Tester != null ? t.Tester.Name : null,
            t.Description,
            t.Status,
            t.CreatedAt,
            t.UpdatedAt
        })
        .ToListAsync();
    return Results.Ok(list);
}).RequireAuthorization();

app.MapPost("/api/tables/tests", async (TestDto dto, AppDbContext db) =>
{
    var test = new Test
    {
        TestingName = dto.TestingName,
        ProjectId = dto.ProjectId,
        TesterId = dto.TesterId,
        Description = dto.Description,
        Status = dto.Status,
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    };
    db.Tests.Add(test);
    await db.SaveChangesAsync();
    return Results.Ok();
}).RequireAuthorization();

app.MapPut("/api/tables/tests/{id:long}", async (long id, TestDto dto, AppDbContext db) =>
{
    var test = await db.Tests.FindAsync(id);
    if (test == null) return Results.NotFound();

    test.TestingName = dto.TestingName;
    test.ProjectId = dto.ProjectId;
    test.TesterId = dto.TesterId;
    test.Description = dto.Description;
    test.Status = dto.Status;
    test.UpdatedAt = DateTime.UtcNow;

    await db.SaveChangesAsync();
    return Results.Ok();
}).RequireAuthorization();

app.MapDelete("/api/tables/tests/{id:long}", async (long id, AppDbContext db) =>
{
    var test = await db.Tests.FindAsync(id);
    if (test == null) return Results.NotFound();

    db.Tests.Remove(test);
    await db.SaveChangesAsync();
    return Results.Ok();
}).RequireAuthorization();
// =========================================================================

// =========================================================================
// --- API FOR SOLUTIONS TABLE MANAGEMENT ---
// =========================================================================
app.MapGet("/api/tables/solutions", async (AppDbContext db) =>
{
    var list = await db.Solutions
        .OrderBy(s => s.SolutionId)
        .Select(s => new
        {
            s.SolutionId,
            s.SolutionName,
            s.TestingId,
            s.DeveloperId,
            TestingName = s.Testing != null ? s.Testing.TestingName : null,
            DeveloperName = s.Developer != null ? s.Developer.Name : null,
            s.Solution1,
            s.Status,
            s.CreatedAt,
            s.UpdatedAt
        })
        .ToListAsync();
    return Results.Ok(list);
}).RequireAuthorization();

app.MapPost("/api/tables/solutions", async (SolutionDto dto, AppDbContext db) =>
{
    var solution = new Solution
    {
        SolutionName = dto.SolutionName,
        TestingId = dto.TestingId,
        DeveloperId = dto.DeveloperId,
        Solution1 = dto.Solution1,
        Status = dto.Status,
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    };
    db.Solutions.Add(solution);
    await db.SaveChangesAsync();
    return Results.Ok();
}).RequireAuthorization();

app.MapPut("/api/tables/solutions/{id:long}", async (long id, SolutionDto dto, AppDbContext db) =>
{
    var solution = await db.Solutions.FindAsync(id);
    if (solution == null) return Results.NotFound();

    solution.SolutionName = dto.SolutionName;
    solution.TestingId = dto.TestingId;
    solution.DeveloperId = dto.DeveloperId;
    solution.Solution1 = dto.Solution1;
    solution.Status = dto.Status;
    solution.UpdatedAt = DateTime.UtcNow;

    await db.SaveChangesAsync();
    return Results.Ok();
}).RequireAuthorization();

app.MapDelete("/api/tables/solutions/{id:long}", async (long id, AppDbContext db) =>
{
    var solution = await db.Solutions.FindAsync(id);
    if (solution == null) return Results.NotFound();
        db.Solutions.Remove(solution);
        await db.SaveChangesAsync();
        return Results.Ok();
    }).RequireAuthorization();
// =========================================================================

app.Run();

record UserDto(
    string Name,
    string Email,
    string? PhoneNumber,
    DateOnly? BirthDate,
    string Username,
    string? Password,
    int RoleId,
    bool IsActive
);

record OrganizationDto(
    string OrganizationName,
    string? Email,
    string? RepresenterName,
    long? AdminId
);

record ProjectDto(
    string ProjectName,
    long OrganizationId,
    long? ManagerId,
    string? Status
);

record TestDto(
    string TestingName,
    long ProjectId,
    long? TesterId,
    string? Description,
    string? Status
);

record SolutionDto(
    string SolutionName,
    long? TestingId,
    long? DeveloperId,
    string? Solution1,
    string? Status
);

// Data models for incoming requests
record LoginRequest(string Username, string Password);
record RegisterRequest(string Name, string Email, string Username, string Password);