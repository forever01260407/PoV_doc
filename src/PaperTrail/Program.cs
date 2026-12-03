using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PaperTrail.Data;
using PaperTrail.Models;
using PaperTrail.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(o=>o.SingleLine=true);
Directory.CreateDirectory(Path.Combine(builder.Environment.ContentRootPath, "App_Data"));
builder.Services.AddDbContext<TrackingDb>(o => o.UseSqlite(builder.Configuration.GetConnectionString("PaperTrail")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<DocumentService>();
builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(builder.Environment.ContentRootPath,"App_Data","keys"))).SetApplicationName("PaperTrail");
builder.Services.AddControllersWithViews(o => o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o => {
    o.LoginPath="/Account/Login"; o.AccessDeniedPath="/Account/Denied";
    o.ExpireTimeSpan=TimeSpan.FromHours(8); o.SlidingExpiration=false;
    o.Cookie.Name="PaperTrail.Session"; o.Cookie.HttpOnly=true; o.Cookie.SameSite=SameSiteMode.Lax;
    o.Cookie.SecurePolicy=CookieSecurePolicy.SameAsRequest;
    o.Events.OnValidatePrincipal = async ctx => {
        var db = ctx.HttpContext.RequestServices.GetRequiredService<TrackingDb>();
        var u = await db.Users.Include(x => x.Unit).SingleOrDefaultAsync(x => x.EmpNo == ctx.Principal!.FindFirstValue(ClaimTypes.NameIdentifier));
        if (u == null || !u.IsActive || u.SecurityStamp != ctx.Principal!.FindFirstValue("stamp") || u.Role != ctx.Principal!.FindFirstValue(ClaimTypes.Role)) {
            ctx.RejectPrincipal(); await ctx.HttpContext.SignOutAsync();
        } else ctx.HttpContext.Items["Actor"] = u;
    };
});
builder.Services.AddAuthorization();
builder.Services.Configure<ForwardedHeadersOptions>(o => {
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    // Default loopback trusted proxies cover a local cloudflared process. Do not trust arbitrary remote proxies.
});

var app = builder.Build();
using (var scope=app.Services.CreateScope())
{
    var db=scope.ServiceProvider.GetRequiredService<TrackingDb>();
    await DemoSeed.Initialize(db, app.Environment.ContentRootPath, app.Configuration.GetValue<bool>("Demo:Enabled"), app.Configuration["Demo:CredentialsDirectory"]);
    if(app.Configuration.GetValue<bool>("Demo:ResetPasswords")) {
        if(!app.Configuration.GetValue<bool>("Demo:Enabled")) throw new InvalidOperationException("密碼重設指令僅適用於展示模式。");
        await DemoSeed.ResetPasswords(db, app.Configuration["Demo:CredentialsDirectory"] ?? Path.Combine(app.Environment.ContentRootPath,"App_Data"));
        return;
    }
}
app.UseForwardedHeaders();
if (!app.Environment.IsDevelopment()) { app.UseExceptionHandler("/Home/Error"); app.UseHsts(); }
app.Use(async (context, next) => {
    context.Response.Headers["X-Content-Type-Options"]="nosniff";
    context.Response.Headers["Referrer-Policy"]="same-origin";
    context.Response.Headers["X-Frame-Options"]="DENY";
    if (!context.Request.Path.StartsWithSegments("/css") && !context.Request.Path.StartsWithSegments("/js") && !context.Request.Path.StartsWithSegments("/lib")) context.Response.Headers["Cache-Control"]="no-store";
    context.Response.Headers["Permissions-Policy"]="camera=(self), microphone=(), geolocation=()";
    context.Response.Headers["Content-Security-Policy"]="default-src 'self'; script-src 'self' 'wasm-unsafe-eval'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; media-src 'self' blob:; connect-src 'self'; object-src 'none'; base-uri 'self'; frame-ancestors 'none'; form-action 'self'";
    await next();
});
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
app.Run();

public partial class Program { }
