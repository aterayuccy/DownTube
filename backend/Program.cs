using CaptionExtracter;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.RateLimiting;
using System.Data.Common;
using Microsoft.Extensions.Caching.Memory;
using System.Security.Claims;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
if (int.TryParse(Environment.GetEnvironmentVariable("PORT"), out var port))
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
// Authorization codes must not appear in request URL logs.
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
if (builder.Environment.IsDevelopment())
{
    var keyDirectory = Path.Combine(builder.Environment.ContentRootPath, ".data", "keys");
    Directory.CreateDirectory(keyDirectory);
    builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keyDirectory));
}
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 256_000);
builder.Services.AddSingleton<Store>();
builder.Services.AddMemoryCache(o => o.SizeLimit = 100);
builder.Services.AddSingleton<VideoService>();
builder.Services.AddSingleton<IPasswordHasher<Account>, PasswordHasher<Account>>();
builder.Services.Configure<PasswordHasherOptions>(o => o.IterationCount = 210_000);
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
{
    o.Cookie.Name = "caption.session";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    o.ExpireTimeSpan = TimeSpan.FromHours(8);
    o.SlidingExpiration = false;
    o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; };
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.OnRejected = async (context, ct) =>
    {
        var wait = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
            ? Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)) : 60;
        context.HttpContext.Response.Headers.RetryAfter = wait.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var path = context.HttpContext.Request.Path;
        var action = path.StartsWithSegments("/api/auth") ? "登入或註冊"
            : path.StartsWithSegments("/api/videos") ? "讀取影片字幕" : "操作";
        await context.HttpContext.Response.WriteAsJsonAsync(new {
            error = $"{action}次數已達本站短時間限制，請於 {wait} 秒後再試。",
            code = "local_rate_limit",
            retryAfterSeconds = wait
        }, ct);
    };
    o.AddPolicy("auth", ctx => RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    o.AddPolicy("inspect", ctx => RateLimitPartition.GetFixedWindowLimiter(ctx.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "anonymous",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

var app = builder.Build();
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["X-Frame-Options"] = "DENY";
    ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
    if (!app.Environment.IsDevelopment())
        ctx.Response.Headers["Content-Security-Policy"] = "default-src 'self'; script-src 'self'; style-src 'self' https://fonts.googleapis.com; font-src 'self' https://fonts.gstatic.com; img-src 'self' data:; connect-src 'self'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
    if (ctx.Request.Path.StartsWithSegments("/api")) ctx.Response.Headers.CacheControl = "no-store";
    // A custom header plus no CORS prevents cross-origin form/fetch CSRF, including login CSRF.
    if (ctx.Request.Path.StartsWithSegments("/api") && ctx.Request.Method is not ("GET" or "HEAD") &&
        ctx.Request.Headers["X-Caption-Request"] != "1")
    { ctx.Response.StatusCode = 403; await ctx.Response.WriteAsJsonAsync(new { error = "請從網站介面提交要求。" }); return; }
    try { await next(); }
    catch (AppError e) { ctx.Response.StatusCode = e.Status; await ctx.Response.WriteAsJsonAsync(new { error = e.Message, code = e.Code }); }
    catch (OperationCanceledException) when (ctx.RequestAborted.IsCancellationRequested) { }
    catch (OperationCanceledException) { ctx.Response.StatusCode = 504; await ctx.Response.WriteAsJsonAsync(new { error = "服務處理逾時，請稍後重試或縮短字幕。" }); }
    catch (DbException e)
    {
        app.Logger.LogWarning("Database operation failed with code {Code}", e.ErrorCode);
        ctx.Response.StatusCode = 503;
        await ctx.Response.WriteAsJsonAsync(new { error = "資料庫暫時無法連線，請稍後再試。" });
    }
    catch (BadHttpRequestException)
    { ctx.Response.StatusCode = 400; await ctx.Response.WriteAsJsonAsync(new { error = "提交內容格式不正確或過大。" }); }
    catch (Exception e)
    {
        app.Logger.LogError("Request failed: {Type}", e.GetType().Name);
        ctx.Response.StatusCode = 500; await ctx.Response.WriteAsJsonAsync(new { error = "處理失敗，請稍後重試。" });
    }
});
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/health", () => new { status = "ok", features = new[] { "captions", "timeline", "search" } });
app.MapGet("/api/ready", async (Store store, CancellationToken ct) =>
{
    try { await store.CheckReady(ct); return Results.Ok(new { status = "ready" }); }
    catch (Exception e) when (e is DbException or AppError) { return Results.Json(new { status = "database_unavailable" }, statusCode: 503); }
});
app.MapPost("/api/auth/register", async (Credentials input, Store store, IPasswordHasher<Account> hasher, HttpContext ctx, CancellationToken ct) =>
{
    var name = ValidateUsername(input.Username);
    if (string.IsNullOrEmpty(input.Password) || input.Password.Length is < 12 or > 128)
        throw new AppError(400, "密碼需為 12–128 個字元。");
    var user = new Account(Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("N") + "@local.invalid", name, "");
    user = user with { PasswordHash = hasher.HashPassword(user, input.Password) };
    await store.Add(user, ct);
    await SignIn(ctx, user);
    return Results.Ok(new { user.Id, user.Name, username = user.Name });
}).RequireRateLimiting("auth");
app.MapPost("/api/auth/login", async (Credentials input, Store store, IPasswordHasher<Account> hasher, HttpContext ctx, CancellationToken ct) =>
{
    var name = ValidateUsername(input.Username);
    if (string.IsNullOrEmpty(input.Password) || input.Password.Length > 128) throw new AppError(400, "請輸入有效密碼。");
    var user = await store.Find(name, ct);
    // Perform password hashing even for missing accounts to reduce timing differences.
    var check = user ?? new Account("", "", "", DummyPassword.Hash);
    if (hasher.VerifyHashedPassword(check, check.PasswordHash, input.Password) == PasswordVerificationResult.Failed || user is null)
        throw new AppError(401, "使用者名稱或密碼不正確。");
    await SignIn(ctx, user);
    return Results.Ok(new { user.Id, user.Name, username = user.Name });
}).RequireRateLimiting("auth");
app.MapPost("/api/auth/logout", async (HttpContext ctx) => { await ctx.SignOutAsync(); return Results.NoContent(); });
app.MapGet("/api/auth/me", (HttpContext ctx) => new { id = Owner(ctx), name = ctx.User.Identity!.Name, username = ctx.User.Identity!.Name }).RequireAuthorization();

app.MapPost("/api/videos/inspect", async (InspectRequest request, VideoService videos, CancellationToken ct) =>
    await videos.Inspect(request.Url, ct)).RequireAuthorization().RequireRateLimiting("inspect");
app.MapPost("/api/videos/captions", async (CaptionRequest request, VideoService videos, HttpContext ctx, IMemoryCache cache, CancellationToken ct) =>
{
    var id = VideoService.ParseId(request.Url);
    if (string.IsNullOrWhiteSpace(request.SourceLanguage) || request.SourceLanguage.Length > 30)
        throw new AppError(400, "請選擇原始字幕語言。");
    var result = await videos.Captions(id, request.SourceLanguage, ct);
    var subtitle = new SavedSubtitle(Guid.NewGuid().ToString("N"), id, result.Title, request.SourceLanguage, result.Captions, DateTime.UtcNow);
    cache.Set(subtitle.Id, new SubtitleDraft(Owner(ctx), subtitle), new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1) });
    return Results.Ok(new { draftId = subtitle.Id, videoId = id, title = result.Title, sourceLanguage = request.SourceLanguage, captions = result.Captions });
}).RequireAuthorization().RequireRateLimiting("inspect");
app.MapPost("/api/subtitles", async (SaveSubtitleRequest input, HttpContext ctx, IMemoryCache cache, Store store, CancellationToken ct) =>
{
    if (string.IsNullOrEmpty(input.DraftId) || !cache.TryGetValue<SubtitleDraft>(input.DraftId, out var draft) || draft!.Owner != Owner(ctx))
        throw new AppError(404, "字幕暫存不存在或已過期，請重新讀取字幕後儲存。");
    return Results.Ok(new { id = await store.SaveSubtitle(Owner(ctx), draft.Subtitle, ct) });
}).RequireAuthorization();
app.MapGet("/api/subtitles", async (HttpContext ctx, Store store, CancellationToken ct) => await store.ListSubtitles(Owner(ctx), ct)).RequireAuthorization();
app.MapGet("/api/subtitles/{id}", async (string id, HttpContext ctx, Store store, CancellationToken ct) =>
    await store.GetSubtitle(Owner(ctx), id, ct) is {} subtitle ? Results.Ok(subtitle) : Results.NotFound()).RequireAuthorization();
app.MapGet("/api/categories", async (HttpContext ctx, Store store, CancellationToken ct) => await store.ListCategories(Owner(ctx), ct)).RequireAuthorization();
app.MapPost("/api/categories", async (CategoryRequest input, HttpContext ctx, Store store, CancellationToken ct) =>
    await store.PutCategory(Owner(ctx), null, input.Name, ct)).RequireAuthorization().RequireRateLimiting("inspect");
app.MapPut("/api/categories/{id}", async (string id, CategoryRequest input, HttpContext ctx, Store store, CancellationToken ct) =>
    await store.PutCategory(Owner(ctx), id, input.Name, ct)).RequireAuthorization();
app.MapDelete("/api/categories/{id}", async (string id, HttpContext ctx, Store store, CancellationToken ct) => {
    await store.DeleteCategory(Owner(ctx), id, ct); return Results.NoContent();
}).RequireAuthorization();
app.MapPut("/api/subtitles/{id}/category", async (string id, AssignCategoryRequest input, HttpContext ctx, Store store, CancellationToken ct) => {
    await store.AssignCategory(Owner(ctx), id, input.CategoryId, ct); return Results.NoContent();
}).RequireAuthorization();
if (app.Configuration.GetValue("Database:Initialize", true))
{
    try { await app.Services.GetRequiredService<Store>().Init(CancellationToken.None); }
    catch (Exception e) { app.Logger.LogWarning("Database initialization unavailable ({Type}); configure the database and restart.", e.GetType().Name); if (!app.Environment.IsDevelopment()) throw new InvalidOperationException("Database initialization failed; check deployment database settings."); }
}
// Unknown API routes must keep returning 404 instead of the SPA HTML.
app.MapFallback((HttpContext ctx) =>
{
    if (ctx.Request.Path.StartsWithSegments("/api") || !HttpMethods.IsGet(ctx.Request.Method))
        return Results.NotFound();
    var index = Path.Combine(app.Environment.ContentRootPath, "wwwroot", "index.html");
    return File.Exists(index) ? Results.File(index, "text/html") : Results.NotFound();
});
app.Run();

static string Owner(HttpContext ctx) => ctx.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new AppError(401, "請先登入。");
static string ValidateUsername(string? username)
{
    username = username?.Trim();
    if (string.IsNullOrWhiteSpace(username) || username.Length > 60 || username.Any(char.IsControl))
        throw new AppError(400, "使用者名稱需為 1–60 個字元，不可包含控制字元。");
    return username;
}
static Task SignIn(HttpContext ctx, Account user) {
    return ctx.SignInAsync(
    CookieAuthenticationDefaults.AuthenticationScheme,
    new ClaimsPrincipal(new ClaimsIdentity(new[] {
        new Claim(ClaimTypes.NameIdentifier, user.Id), new Claim(ClaimTypes.Name, user.Name)
    }, CookieAuthenticationDefaults.AuthenticationScheme)));
}

public record InspectRequest(string Url);
public record CaptionRequest(string Url, string SourceLanguage);
public partial class Program;
internal static class DummyPassword
{
    public static readonly string Hash = new PasswordHasher<Account>(
        Microsoft.Extensions.Options.Options.Create(new PasswordHasherOptions { IterationCount = 210_000 }))
        .HashPassword(new Account("", "", "", ""), Guid.NewGuid().ToString());
}







