using KanbanStudio.Api.Auth;
using KanbanStudio.Api.Data;
using KanbanStudio.Api.Limits;
using KanbanStudio.Api.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using KanbanStudio.Api.Services;
using KanbanStudio.Api.Tenancy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.FileProviders;

var builder = WebApplication.CreateBuilder(args);

// Add services
builder.Services.Configure<AiLimitsOptions>(builder.Configuration.GetSection(AiLimitsOptions.SectionName));
builder.Services.Configure<BoardLimitsOptions>(builder.Configuration.GetSection(BoardLimitsOptions.SectionName));
builder.Services.AddHttpClient<IAIChatService, GeminiChatService>();
builder.Services.AddScoped<IAiUsageService, AiUsageService>();
builder.Services.AddKanbanDatabase(builder.Configuration);

// Multi-tenancy: each request's tenant comes from its JWT; KanbanDbContext filters every query by it.
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ITenantContext, HttpTenantContext>();

// JWT bearer authentication: /api/auth issues tokens, [Authorize] endpoints require one.
var jwtSettings = JwtSettings.FromConfiguration(builder.Configuration, builder.Environment);
builder.Services.AddSingleton(jwtSettings);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddSingleton<GuestAllowance>();
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = jwtSettings.ValidationParameters();
    });
builder.Services.AddAuthorization();
builder.Services.AddKanbanRateLimits(builder.Configuration);

builder.Services.AddControllers();
builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    options.SuppressModelStateInvalidFilter = true;
});

// Configure CORS for development
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});

var app = builder.Build();

app.UseForwardedHeaders();
app.UseSecurityHeaders(app.Environment);

// Apply migrations; Development also seeds the default user
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<KanbanDbContext>();
    var seedPassword = DbInitializer.ResolveSeedPassword(app.Configuration, app.Environment);
    await DbInitializer.InitializeAsync(db, seedPassword);
}

// Frontend and API share one origin in production; CORS is only for the Vite dev server
if (app.Environment.IsDevelopment())
{
    app.UseCors();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapControllers();

// Serve frontend static files
var staticDir = ResolveStaticDirectory();
if (Directory.Exists(staticDir))
{
    var fileProvider = new PhysicalFileProvider(staticDir);
    app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = fileProvider });
    app.UseStaticFiles(new StaticFileOptions { FileProvider = fileProvider });

    // Fallback for SPA routing, avoiding /api routes
    app.MapFallback(async context =>
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = 404;
            return;
        }

        var indexPath = Path.Combine(staticDir, "index.html");
        if (File.Exists(indexPath))
        {
            context.Response.ContentType = "text/html; charset=utf-8";
            await context.Response.SendFileAsync(indexPath);
        }
        else
        {
            context.Response.StatusCode = 404;
        }
    });
}

app.Run();

static string ResolveStaticDirectory()
{
    var envStatic = Environment.GetEnvironmentVariable("STATIC_DIR");
    if (!string.IsNullOrWhiteSpace(envStatic) && Directory.Exists(envStatic))
    {
        return envStatic;
    }

    var inAppDir = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
    if (Directory.Exists(inAppDir))
    {
        return inAppDir;
    }

    var baseDir = Path.Combine(AppContext.BaseDirectory, "wwwroot");
    if (Directory.Exists(baseDir))
    {
        return baseDir;
    }

    foreach (var startDir in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
    {
        var current = new DirectoryInfo(startDir);
        while (current != null)
        {
            var candidate = Path.Combine(current.FullName, "frontend", "dist");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
            current = current.Parent;
        }
    }

    return inAppDir;
}

public partial class Program { }
