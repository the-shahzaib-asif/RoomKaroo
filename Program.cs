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
builder.Services.AddSignalR();
builder.Services.AddScoped<RoomUpdates>();

// 1. Database Context for Customized Identity
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// 2. Customized ASP.NET Core Identity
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
    // A fresh cookie issues Identity roles for accounts created before the upgrade.
    options.Cookie.Name = "RoomKaroo.Identity.v2";
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.Events.OnRedirectToLogin = context => RedirectOrStatus(context, 401);
    options.Events.OnRedirectToAccessDenied = context => RedirectOrStatus(context, 403);
});

builder.Services.AddAuthorization(options =>
    options.AddPolicy("PublishHostel", policy => policy.RequireRole("Lister")
        .RequireClaim("permission", "hostel.publish")));

// 3. Dependency Injection (D.I) for 4 Dapper Repositories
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

app.MapHub<RoomHub>("/hubs/room", options => options.CloseOnAuthenticationExpiration = true);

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
