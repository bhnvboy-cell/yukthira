using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Serilog;
using YuktiraERP.AIEngine;
using YuktiraERP.Infrastructure;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Hubs;
using YuktiraERP.Infrastructure.MultiTenant;
using YuktiraERP.Web.Middleware;
using YuktiraERP.Infrastructure.Security;
using YuktiraERP.Core.Interfaces;

var builder = WebApplication.CreateBuilder(args);

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft", Serilog.Events.LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext} {Message:lj}{NewLine}{Exception}")
    .WriteTo.File(
        path: Path.Combine(AppContext.BaseDirectory, "logs", "web-.log"),
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 14,
        outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext} {Message:lj}{NewLine}{Exception}")
    .CreateLogger();
builder.Host.UseSerilog();

builder.Services.AddRazorPages();
builder.Services.AddHealthChecks()
    .AddDbContextCheck<YuktiraDbContext>("database", Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Unhealthy);
builder.Services.AddLocalization();
builder.Services.Configure<Microsoft.AspNetCore.Builder.RequestLocalizationOptions>(options =>
{
    var supported = new[] { "en", "hi", "ta", "te", "fr", "es", "ar" };
    options.SetDefaultCulture("en")
        .AddSupportedCultures(supported)
        .AddSupportedUICultures(supported);
});
builder.Services.AddControllersWithViews()
    .AddViewLocalization(Microsoft.AspNetCore.Mvc.Razor.LanguageViewLocationExpanderFormat.Suffix)
    .AddDataAnnotationsLocalization(options =>
    {
        options.DataAnnotationLocalizerProvider = (type, factory) =>
            factory.Create(typeof(YuktiraERP.Web.Resources.SharedResources));
    })
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
builder.Services.AddSignalR();
builder.Services.AddYuktiraInfrastructure(builder.Configuration);
builder.Services.AddYuktiraAIEngine();

var portalOpts = builder.Configuration.GetSection(YuktiraERP.Core.MultiPortal.PortalOptions.SectionName)
    .Get<YuktiraERP.Core.MultiPortal.PortalOptions>() ?? new YuktiraERP.Core.MultiPortal.PortalOptions();
var dpKeyDir = Path.IsPathRooted(portalOpts.DataProtectionKeyPath)
    ? portalOpts.DataProtectionKeyPath
    : Path.Combine(AppContext.BaseDirectory, portalOpts.DataProtectionKeyPath);
Directory.CreateDirectory(dpKeyDir);
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(dpKeyDir))
    .SetApplicationName("YuktiraERP.Suite");

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Auth/Login";
        options.LogoutPath = "/Auth/Logout";
        options.AccessDeniedPath = "/Auth/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        options.Cookie.Name = ".YuktiraERP.SSO";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        if (!string.IsNullOrWhiteSpace(portalOpts.CookieDomain))
        {
            options.Cookie.Domain = portalOpts.CookieDomain;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        }
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("SuperUser", p => p.RequireClaim("IsSuperUser", "true"));
    options.AddPolicy("AdminOrAbove", p => p.RequireRole("SUPER_USER", "ADMIN"));
    options.AddPolicy("PowerUserOrAbove", p => p.RequireRole("SUPER_USER", "ADMIN", "POWER_USER"));
    options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
});

builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromHours(8);
    options.Cookie.HttpOnly = true;
});

builder.WebHost.UseUrls("http://0.0.0.0:5001");

var app = builder.Build();

// Seed database on startup
using (var scope = app.Services.CreateScope())
{
    var seeder = scope.ServiceProvider.GetRequiredService<DataSeeder>();
    await seeder.SeedAsync();

    // Load plugins from the plugins/ folder (logs & activates IYuktiraPlugin assemblies)
    var loader = scope.ServiceProvider.GetRequiredService<YuktiraERP.PluginSdk.PluginLoader>();
    try { loader.LoadAll(); }
    catch (Exception ex) { System.Console.WriteLine($"[PluginLoader] failed to load plugins: {ex.Message}"); }
}

app.UseSecurityHeaders();
app.UseMiddleware<YuktiraERP.Infrastructure.Observability.CorrelationIdMiddleware>();
app.UseSerilogRequestLogging();
app.UseRequestLocalization();
app.UseStaticFiles();
app.UseRouting();
app.UseSession();
app.UseAuthentication();

// Tenant resolution runs AFTER authentication so the tenant comes from the
// validated JWT "TenantId" claim only, never from a client-controlled header
// or URL segment. Fail closed: no tenant → no data.
app.UseMiddleware<TenantMiddleware>();
app.UseMiddleware<YuktiraERP.Infrastructure.MultiPortal.PortalHostMiddleware>();
app.UseMiddleware<TenantCultureMiddleware>();
app.UseMiddleware<SecurityGuardMiddleware>();
app.UseAuthorization();
app.UseMiddleware<ApiReverseProxyMiddleware>();

app.MapRazorPages();
app.MapControllers();
app.MapGet("/ui-lookups/{kind}", async (string kind, IValueHelpService valueHelp, HttpContext http, CancellationToken ct) =>
{
    // One implementation (E2): the page lookups delegate to the shared value-help service.
    var tenantClaim = http.User.FindFirst("TenantId")?.Value;
    // Development seed fallback: unauthenticated/tenant-less localhost sessions see the demo tenant.
    var tenantId = Guid.TryParse(tenantClaim, out var tid) ? tid : Guid.Parse("00000000-0000-0000-0000-000000000001");
    return Results.Ok(await valueHelp.SearchAsync(tenantId, kind, null, 100, ct));
}).RequireAuthorization();

app.MapGet("/ui-command-palette", async (string? q, ICommandPaletteService palette, HttpContext http, CancellationToken ct) =>
{
    var tenantClaim = http.User.FindFirst("TenantId")?.Value;
    var tenantId = Guid.TryParse(tenantClaim, out var tid) ? tid : Guid.Empty;
    return Results.Ok(await palette.SearchAsync(tenantId, q, 20, ct));
}).RequireAuthorization();
app.MapHub<NotificationHub>("/hubs/notifications");
app.MapHub<YuktiraNotificationHub>("/hubs/mobile");
app.MapHub<DashboardHub>("/hubs/dashboard");
app.MapPost("/set-language", async (HttpContext http) =>
{
    var form = await http.Request.ReadFormAsync();
    var culture = form["culture"].ToString();
    var returnUrl = form["returnUrl"].ToString();
    if (!string.IsNullOrWhiteSpace(culture))
    {
        http.Response.Cookies.Append(
            Microsoft.AspNetCore.Localization.CookieRequestCultureProvider.DefaultCookieName,
            Microsoft.AspNetCore.Localization.CookieRequestCultureProvider.MakeCookieValue(new Microsoft.AspNetCore.Localization.RequestCulture(culture)),
            new CookieOptions { Expires = DateTimeOffset.UtcNow.AddYears(1), IsEssential = true, SameSite = SameSiteMode.Lax });
    }
    var safeUrl = !string.IsNullOrWhiteSpace(returnUrl) && returnUrl.StartsWith("/") && !returnUrl.StartsWith("//") ? returnUrl : "/Dashboard";
    return Results.LocalRedirect(safeUrl);
}).AllowAnonymous();
app.MapHealthChecks("/health").AllowAnonymous();

app.Run();
