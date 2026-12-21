using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using System.Security.Claims;

namespace RoomIQ.Data
{
    public static class DbInitializer
    {
        private const string Schema = @"
IF OBJECT_ID(N'dbo.Hostels', N'U') IS NULL
CREATE TABLE dbo.Hostels (
    Id int IDENTITY(1,1) PRIMARY KEY,
    Name nvarchar(150) NOT NULL,
    Area nvarchar(100) NOT NULL,
    Gender nvarchar(20) NOT NULL,
    Price int NOT NULL,
    Facilities nvarchar(300) NOT NULL,
    OwnerName nvarchar(100) NOT NULL,
    WhatsApp nvarchar(30) NOT NULL,
    ImageUrl nvarchar(500) NOT NULL,
    Address nvarchar(250) NOT NULL,
    Description nvarchar(600) NOT NULL,
    AvailableBeds int NOT NULL,
    OwnerEmail nvarchar(150) NOT NULL
);

IF COL_LENGTH(N'dbo.Hostels', N'Address') IS NULL ALTER TABLE dbo.Hostels ADD Address nvarchar(250) NOT NULL CONSTRAINT DF_Hostels_Address DEFAULT N'';
IF COL_LENGTH(N'dbo.Hostels', N'Description') IS NULL ALTER TABLE dbo.Hostels ADD Description nvarchar(600) NOT NULL CONSTRAINT DF_Hostels_Description DEFAULT N'';
IF COL_LENGTH(N'dbo.Hostels', N'AvailableBeds') IS NULL ALTER TABLE dbo.Hostels ADD AvailableBeds int NOT NULL CONSTRAINT DF_Hostels_AvailableBeds DEFAULT 0;
IF COL_LENGTH(N'dbo.Hostels', N'OwnerEmail') IS NULL ALTER TABLE dbo.Hostels ADD OwnerEmail nvarchar(150) NOT NULL CONSTRAINT DF_Hostels_OwnerEmail DEFAULT N'';

IF OBJECT_ID(N'dbo.Inquiries', N'U') IS NULL
CREATE TABLE dbo.Inquiries (
    Id int IDENTITY(1,1) PRIMARY KEY,
    HostelId int NOT NULL,
    StudentName nvarchar(100) NOT NULL,
    Phone nvarchar(30) NOT NULL,
    Message nvarchar(500) NOT NULL,
    CreatedAt datetime NOT NULL CONSTRAINT DF_Inquiries_CreatedAt DEFAULT GETDATE()
);

IF OBJECT_ID(N'dbo.Roommates', N'U') IS NULL
CREATE TABLE dbo.Roommates (
    Id int IDENTITY(1,1) PRIMARY KEY,
    StudentName nvarchar(100) NOT NULL,
    University nvarchar(120) NOT NULL,
    Area nvarchar(100) NOT NULL,
    Gender nvarchar(20) NOT NULL,
    Budget int NOT NULL,
    Preferences nvarchar(400) NOT NULL,
    WhatsApp nvarchar(30) NOT NULL
);

IF OBJECT_ID(N'dbo.SavedHostels', N'U') IS NULL
CREATE TABLE dbo.SavedHostels (
    Id int IDENTITY(1,1) PRIMARY KEY,
    UserEmail nvarchar(150) NOT NULL,
    HostelId int NOT NULL,
    SavedAt datetime NOT NULL CONSTRAINT DF_SavedHostels_SavedAt DEFAULT GETDATE()
);
";

        public static async Task InitializeAsync(IServiceProvider services)
        {
            using var scope = services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.MigrateAsync();

            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            foreach (var name in new[] { "Finder", "Lister" })
            {
                var role = await roles.FindByNameAsync(name);
                if (role == null)
                {
                    role = new IdentityRole(name);
                    EnsureSuccess(await roles.CreateAsync(role));
                }
                if (name == "Lister" && !(await roles.GetClaimsAsync(role))
                    .Any(c => c.Type == "permission" && c.Value == "hostel.publish"))
                {
                    EnsureSuccess(await roles.AddClaimAsync(role, new Claim("permission", "hostel.publish")));
                }
            }

            using var conn = new SqlConnection(db.Database.GetConnectionString());
            await conn.ExecuteAsync(Schema);
            // Only migrate users who have no role assignment. Identity is authoritative afterwards.
            await conn.ExecuteAsync("""
                INSERT INTO AspNetUserRoles (UserId, RoleId)
                SELECT u.Id, r.Id FROM AspNetUsers u
                JOIN AspNetRoles r ON r.Name = u.UserRole AND r.Name IN ('Finder','Lister')
                WHERE NOT EXISTS (SELECT 1 FROM AspNetUserRoles ur WHERE ur.UserId = u.Id)
                """);
        }

        private static void EnsureSuccess(IdentityResult result)
        {
            if (!result.Succeeded)
                throw new InvalidOperationException(string.Join(" ", result.Errors.Select(e => e.Description)));
        }
    }
}
