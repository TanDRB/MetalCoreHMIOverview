using MetalCoreHMIOverview.Data;
using MetalCoreHMIOverview.Hubs;
using MetalCoreHMIOverview.Models.Options;
using MetalCoreHMIOverview.Repositories;
using MetalCoreHMIOverview.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;

if (args.Length == 2 && args[0] == "--hash")
{
    Console.WriteLine(PasswordHasher.Hash(args[1]));
    return;
}
var builder = WebApplication.CreateBuilder(args);
var contentRoot = new PhysicalFileProvider(builder.Environment.ContentRootPath);
builder.Configuration.AddJsonFile(contentRoot, "opcua.json", optional: false, reloadOnChange: true);
builder.Configuration.AddJsonFile(contentRoot, "appsettings.Local.json", optional: true, reloadOnChange: true);
builder.Configuration.AddEnvironmentVariables();
builder.Configuration.AddCommandLine(args);
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddControllersWithViews();
builder.Services.AddResponseCompression(o =>
{
    o.EnableForHttps = true;
    o.Providers.Add<BrotliCompressionProvider>();
    o.Providers.Add<GzipCompressionProvider>();
});
builder.Services.Configure<BrotliCompressionProviderOptions>(o => o.Level = System.IO.Compression.CompressionLevel.Fastest);
builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection"), sql => sql.UseCompatibilityLevel(120)));
builder.Services.Configure<OpcUaOptions>(builder.Configuration.GetSection("OpcUa"));
builder.Services.Configure<SettingsOptions>(builder.Configuration.GetSection("Settings"));
builder.Services.AddScoped<ISettingsRepository, SettingsRepository>();
builder.Services.AddSingleton<IOpcUaClientPool, OpcUaClientPool>();
builder.Services.AddSingleton<IMachineCatalog, MachineCatalog>();
builder.Services.AddSingleton<ITagReloadSignal, TagReloadSignal>();
builder.Services.AddSingleton<ITagCache, TagCache>();
builder.Services.AddScoped<ITagService, TagService>();
builder.Services.AddScoped<ISettingsService, SettingsService>();
builder.Services.AddAuthorization();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = "hmi.auth";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Strict;
        o.ExpireTimeSpan = TimeSpan.FromHours(3);
        o.SlidingExpiration = true;
        o.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        o.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });
builder.Services.AddHostedService<TagCollectorWorker>();
builder.Services.AddSignalR();
builder.Services.AddSingleton<ScreenRegistry>();
builder.Services.AddHostedService<RealtimeBroadcaster>();
var app = builder.Build();
var crashLog = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Unhandled");
AppDomain.CurrentDomain.UnhandledException += (_, e) => crashLog.LogCritical(e.ExceptionObject as Exception, "Lỗi không được xử lý, ứng dụng dừng: {Terminating}", e.IsTerminating);
TaskScheduler.UnobservedTaskException += (_, e) => crashLog.LogError(e.Exception, "Task bị lỗi không được xử lý");
_ = Task.Run(async () =>
{
    using var scope = app.Services.CreateScope();
    var log = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    try
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();
        await DbSeeder.SeedAsync(db, scope.ServiceProvider.GetRequiredService<IOptions<OpcUaOptions>>().Value);
        await scope.ServiceProvider.GetRequiredService<IMachineCatalog>().RefreshAsync();
        scope.ServiceProvider.GetRequiredService<ITagReloadSignal>().Request();
    }
    catch (Exception ex)
    {
        log.LogError(ex, "Không thể khởi tạo database MetaCoreHMI");
    }
});
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
}
app.UseResponseCompression();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        var versioned = ctx.Context.Request.Query.ContainsKey("v");
        ctx.Context.Response.Headers.CacheControl = versioned ? "public,max-age=31536000,immutable" : "public,max-age=86400";
    }
});
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHub<HmiRealtimeHub>(HmiRealtimeHub.Path);
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");
app.Run();
