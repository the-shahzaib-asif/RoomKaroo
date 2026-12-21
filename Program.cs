using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RoomIQ.Data;
using RoomIQ.Hubs;
using RoomIQ.Models;
using RoomIQ.Repositories;
using RoomIQ.Repositories.Interfaces;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews(options =>
    options.Filters.Add(new Microsoft.AspNetCore.Mvc.AutoValidateAntiforgeryTokenAttribute()));
builder.Services.AddRazorPages();
builder.Services.AddSignalR();
builder.Services.AddScoped<RoomUpdates>();
builder.Services.AddScoped<ActivityRepository>();
builder.Services.AddScoped<ReviewRepository>();

// Identity stores use EF Core. Application queries use Dapper.
var sqlServer = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Missing DefaultConnection.");
builder.Services.AddDbContext<ApplicationDbContext>(options => options.UseSqlServer(sqlServer, sql =>
    sql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(2), errorNumbersToAdd: new[] { 1205 })));
builder.Services.AddSingleton(new SqlConnectionFactory(sqlServer));

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.User.RequireUniqueEmail = true;
    options.Password.RequireDigit = false;
    options.Password.RequiredLength = 6;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequireUppercase = false;
    options.Password.RequireLowercase = false;
})
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "RoomKaroo.Identity.v2";
    options.LoginPath = "/Identity/Account/Login";
    options.AccessDeniedPath = "/Identity/Account/AccessDenied";
    options.Events.OnRedirectToLogin = context => RedirectOrStatus(context, 401);
    options.Events.OnRedirectToAccessDenied = context => RedirectOrStatus(context, 403);
});

builder.Services.AddAuthorization(options =>
    options.AddPolicy("PublishHostel", policy => policy.RequireClaim("permission", "hostel.publish")));

builder.Services.AddScoped<IHostelRepository, HostelRepository>();
builder.Services.AddScoped<IRoommateRepository, RoommateRepository>();
builder.Services.AddScoped<ISavedHostelRepository, SavedHostelRepository>();
builder.Services.AddScoped<IInquiryRepository, InquiryRepository>();

var app = builder.Build();

// Creates the Identity schema and the app tables if they are missing
await DbInitializer.InitializeAsync(app.Services);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/Home/Error", "?statusCode={0}");
app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();

app.UseAuthentication(); // Identity Authentication
app.UseAuthorization();

// WebSocket upgrades do not use CORS preflights. This UI and its hub share an origin.
app.UseWhen(context => context.Request.Path.StartsWithSegments("/hubs/room"), branch =>
    branch.Use(async (context, next) =>
    {
        var request = context.Request;
        if (request.Headers.TryGetValue("Origin", out var origin) &&
            !string.Equals(origin, $"{request.Scheme}://{request.Host}", StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }
        await next();
    }));

app.MapHub<RoomHub>("/hubs/room", options => options.CloseOnAuthenticationExpiration = true);

app.MapRazorPages();

// Bookmarks from the previous MVC pages still lead to the Identity area.
app.MapGet("/Account/Login", (HttpRequest request) =>
    Results.LocalRedirect($"{request.PathBase}/Identity/Account/Login{request.QueryString}"));
app.MapGet("/Account/Signup", (HttpRequest request) =>
    Results.LocalRedirect($"{request.PathBase}/Identity/Account/Register{request.QueryString}"));

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();

static Task RedirectOrStatus(Microsoft.AspNetCore.Authentication.RedirectContext<Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions> context, int status)
{
    if (context.Request.Path.Value?.EndsWith("Ajax", StringComparison.OrdinalIgnoreCase) == true ||
        context.Request.Headers.XRequestedWith == "XMLHttpRequest")
    {
        context.Response.StatusCode = status;
        return context.Response.WriteAsJsonAsync(new { message = status == 401
            ? "Please sign in again." : "Your account cannot perform this action." });
    }

    context.Response.Redirect(context.RedirectUri);
    return Task.CompletedTask;
}
