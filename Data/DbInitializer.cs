using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using System.Security.Claims;
using RoomIQ.Models;

namespace RoomIQ.Data
{
    public static class DbInitializer
    {
        public const string AdminEmail = "admin@roomkaroo.local";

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
    Preferences nvarchar(400) NOT NULL
);

IF OBJECT_ID(N'dbo.SavedHostels', N'U') IS NULL
CREATE TABLE dbo.SavedHostels (
    Id int IDENTITY(1,1) PRIMARY KEY,
    UserEmail nvarchar(150) NOT NULL,
    HostelId int NOT NULL,
    SavedAt datetime NOT NULL CONSTRAINT DF_SavedHostels_SavedAt DEFAULT GETDATE()
);
-- Keep existing data and make obsolete contact fields optional on older databases.
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.Hostels') AND name = 'WhatsApp' AND is_nullable = 0)
    ALTER TABLE dbo.Hostels ALTER COLUMN WhatsApp nvarchar(30) NULL;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.Roommates') AND name = 'WhatsApp' AND is_nullable = 0)
    ALTER TABLE dbo.Roommates ALTER COLUMN WhatsApp nvarchar(30) NULL;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.Inquiries') AND name = 'Phone' AND is_nullable = 0)
    ALTER TABLE dbo.Inquiries ALTER COLUMN Phone nvarchar(30) NULL;

-- Bind old listings and saves once. Never guess who wrote an inquiry or ad from a phone number.
IF COL_LENGTH('dbo.Hostels', 'OwnerId') IS NULL
BEGIN
    ALTER TABLE dbo.Hostels ADD OwnerId nvarchar(450) NULL REFERENCES dbo.AspNetUsers(Id);
    EXEC(N'UPDATE h SET OwnerId=u.Id FROM Hostels h JOIN AspNetUsers u ON u.NormalizedEmail=UPPER(h.OwnerEmail)
           JOIN AspNetUserRoles ur ON ur.UserId=u.Id JOIN AspNetRoles r ON ur.RoleId=r.Id
           WHERE r.Name=N''Lister'' AND h.OwnerEmail<>N''''');
END;
IF COL_LENGTH('dbo.SavedHostels', 'UserId') IS NULL
BEGIN
    ALTER TABLE dbo.SavedHostels ADD UserId nvarchar(450) NULL REFERENCES dbo.AspNetUsers(Id);
    EXEC(N'UPDATE s SET UserId=u.Id FROM SavedHostels s JOIN AspNetUsers u ON u.NormalizedEmail=UPPER(s.UserEmail)
           JOIN AspNetUserRoles ur ON ur.UserId=u.Id JOIN AspNetRoles r ON ur.RoleId=r.Id
           WHERE r.Name=N''Finder'' AND s.UserEmail<>N''''');
END;
IF COL_LENGTH('dbo.Inquiries', 'StudentId') IS NULL
    ALTER TABLE dbo.Inquiries ADD StudentId nvarchar(450) NULL REFERENCES dbo.AspNetUsers(Id);
IF COL_LENGTH('dbo.Roommates', 'StudentId') IS NULL
    ALTER TABLE dbo.Roommates ADD StudentId nvarchar(450) NULL REFERENCES dbo.AspNetUsers(Id);
";

        public static async Task InitializeAsync(IServiceProvider services)
        {
            using var scope = services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.MigrateAsync();

            await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                db.ChangeTracker.Clear();
                // Only import legacy role names on the first upgrade to Identity roles.
                // Subsequent starts must respect removals made through UserManager.
                await using var roleTransaction = await db.Database.BeginTransactionAsync();
                bool importLegacyRoles = !await db.Roles.AnyAsync();
                var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
                foreach (var name in new[] { "Finder", "Lister", "Admin" })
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

                if (importLegacyRoles)
                {
                    await db.Database.ExecuteSqlRawAsync("""
                        INSERT INTO AspNetUserRoles (UserId, RoleId)
                        SELECT u.Id, r.Id FROM AspNetUsers u
                        JOIN AspNetRoles r ON r.Name = u.UserRole AND r.Name IN ('Finder','Lister')
                        """);
                }
                // Provision one administrator from local configuration. Never elevate a pre-existing signup.
                var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                var password = scope.ServiceProvider.GetRequiredService<IConfiguration>()["Admin:Password"];
                if (!string.IsNullOrEmpty(password) && (await users.GetUsersInRoleAsync("Admin")).Count == 0)
                {
                    if (await users.FindByEmailAsync(AdminEmail) != null)
                        throw new InvalidOperationException("The reserved admin address belongs to a non-admin account.");
                    var admin = new ApplicationUser { UserName = AdminEmail, Email = AdminEmail, FullName = "RoomKaroo" };
                    EnsureSuccess(await users.CreateAsync(admin, password));
                    EnsureSuccess(await users.AddToRoleAsync(admin, "Admin"));
                }
                await roleTransaction.CommitAsync();
            });

            using var conn = new SqlConnection(db.Database.GetConnectionString());
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync();
            await conn.ExecuteAsync(Schema, transaction: tx);
            await conn.ExecuteAsync("""
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.SavedHostels') AND name='IX_SavedHostels_User')
                    CREATE INDEX IX_SavedHostels_User ON dbo.SavedHostels(UserId,HostelId);
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.Inquiries') AND name='IX_Inquiries_Student')
                    CREATE INDEX IX_Inquiries_Student ON dbo.Inquiries(StudentId,HostelId);
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.Hostels') AND name='IX_Hostels_Owner')
                    CREATE INDEX IX_Hostels_Owner ON dbo.Hostels(OwnerId);
                """, transaction: tx);
            await conn.ExecuteAsync("""
                IF COL_LENGTH('dbo.Hostels','IsArchived') IS NULL
                    ALTER TABLE dbo.Hostels ADD IsArchived bit NOT NULL CONSTRAINT DF_Hostels_Archived DEFAULT 0;

                IF OBJECT_ID('dbo.ChatMessages', 'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.ChatMessages (
                        Id int IDENTITY PRIMARY KEY,
                        InquiryId int NOT NULL REFERENCES dbo.Inquiries(Id),
                        SenderId nvarchar(450) NOT NULL REFERENCES dbo.AspNetUsers(Id),
                        RecipientId nvarchar(450) NOT NULL REFERENCES dbo.AspNetUsers(Id),
                        Body nvarchar(2000) NOT NULL,
                        CreatedAt datetime2 NOT NULL DEFAULT SYSDATETIME(),
                        IsRead bit NOT NULL DEFAULT 0,
                        ClientId uniqueidentifier NULL,
                        CHECK (SenderId <> RecipientId)
                    );
                    CREATE INDEX IX_Chat_Thread ON dbo.ChatMessages(InquiryId, Id);
                    CREATE INDEX IX_Chat_Unread ON dbo.ChatMessages(RecipientId, InquiryId, Id) WHERE IsRead=0;
                    CREATE UNIQUE INDEX UX_Chat_Retry ON dbo.ChatMessages(SenderId, ClientId) WHERE ClientId IS NOT NULL;

                    -- The original inquiry is the first message. Never infer a missing participant.
                    INSERT INTO dbo.ChatMessages(InquiryId, SenderId, RecipientId, Body, CreatedAt)
                    SELECT i.Id, i.StudentId, h.OwnerId, i.Message, i.CreatedAt
                    FROM dbo.Inquiries i JOIN dbo.Hostels h ON h.Id=i.HostelId
                    WHERE i.StudentId IS NOT NULL AND h.OwnerId IS NOT NULL AND i.StudentId<>h.OwnerId;
                END;

                IF OBJECT_ID('dbo.Notifications', 'U') IS NULL
                BEGIN
                    CREATE TABLE dbo.Notifications (
                        Id int IDENTITY PRIMARY KEY,
                        UserId nvarchar(450) NOT NULL REFERENCES dbo.AspNetUsers(Id),
                        Title nvarchar(240) NOT NULL,
                        InquiryId int NULL REFERENCES dbo.Inquiries(Id),
                        CreatedAt datetime2 NOT NULL DEFAULT SYSDATETIME(),
                        IsRead bit NOT NULL DEFAULT 0
                    );
                    CREATE INDEX IX_Notifications_User ON dbo.Notifications(UserId, Id) INCLUDE (IsRead);
                END;
                """, transaction: tx);
            await conn.ExecuteAsync("""
                IF OBJECT_ID('dbo.HostelPhotos','U') IS NULL
                BEGIN
                    CREATE TABLE dbo.HostelPhotos (
                        HostelId int NOT NULL REFERENCES dbo.Hostels(Id),
                        Position int NOT NULL CHECK (Position BETWEEN 0 AND 5),
                        Content varbinary(max) NOT NULL,
                        PRIMARY KEY (HostelId, Position)
                    );
                END;

                -- Clear legacy success receipts, preserving incoming alerts and notification history.
                UPDATE dbo.Notifications SET IsRead=1
                WHERE IsRead=0 AND (Title IN (N'Account created successfully',N'Inquiry sent successfully')
                  OR Title LIKE N'Hostel listed successfully · %');
                """, transaction: tx);
            // Grandfather already published rows exactly once. All subsequent submissions start pending.
            await conn.ExecuteAsync("""
                IF COL_LENGTH('dbo.Hostels','ReviewStatus') IS NULL
                BEGIN
                    ALTER TABLE dbo.Hostels ADD
                        ReviewStatus varchar(10) NOT NULL DEFAULT 'Pending' CHECK (ReviewStatus IN ('Pending','Approved','Denied')),
                        ReviewVersion int NOT NULL DEFAULT 1, ReviewNote nvarchar(160) NULL;
                    EXEC(N'UPDATE dbo.Hostels SET ReviewStatus=''Approved''');
                END;
                IF COL_LENGTH('dbo.Roommates','ReviewStatus') IS NULL
                BEGIN
                    ALTER TABLE dbo.Roommates ADD
                        ReviewStatus varchar(10) NOT NULL DEFAULT 'Pending' CHECK (ReviewStatus IN ('Pending','Approved','Denied')),
                        ReviewVersion int NOT NULL DEFAULT 1, ReviewNote nvarchar(160) NULL,
                        IsArchived bit NOT NULL DEFAULT 0;
                    EXEC(N'UPDATE dbo.Roommates SET ReviewStatus=''Approved''');
                END;
                IF COL_LENGTH('dbo.Inquiries','RoommateId') IS NULL
                BEGIN
                    ALTER TABLE dbo.Inquiries ALTER COLUMN HostelId int NULL;
                    ALTER TABLE dbo.Inquiries ADD RoommateId int NULL REFERENCES dbo.Roommates(Id);
                    EXEC(N'ALTER TABLE dbo.Inquiries ADD CONSTRAINT CK_InquirySubject
                        CHECK ((HostelId IS NULL AND RoommateId IS NOT NULL) OR (HostelId IS NOT NULL AND RoommateId IS NULL))');
                    EXEC(N'CREATE UNIQUE INDEX UX_RoommateThread ON dbo.Inquiries(RoommateId,StudentId) WHERE RoommateId IS NOT NULL');
                END;
                IF COL_LENGTH('dbo.Notifications','ReviewKind') IS NULL
                    ALTER TABLE dbo.Notifications ADD ReviewKind varchar(10) NULL;
                IF COL_LENGTH('dbo.Notifications','ReviewId') IS NULL
                    ALTER TABLE dbo.Notifications ADD ReviewId int NULL;
                """, transaction: tx);

            // Also notify a newly provisioned administrator about requests already in the queue.
            await conn.ExecuteAsync("""
                INSERT INTO Notifications(UserId, Title, ReviewKind, ReviewId)
                SELECT ur.UserId, p.Title, p.Kind, p.Id
                FROM AspNetUserRoles ur JOIN AspNetRoles r ON r.Id=ur.RoleId
                CROSS JOIN (
                    SELECT Id, 'Hostel' AS Kind, N'Hostel awaiting review · ' + Name AS Title
                    FROM Hostels WHERE IsArchived=0 AND ReviewStatus='Pending'
                    UNION ALL
                    SELECT Id, 'Roommate', N'Roommate ad awaiting review · ' + StudentName
                    FROM Roommates WHERE IsArchived=0 AND StudentId IS NOT NULL AND ReviewStatus='Pending'
                ) p
                WHERE r.NormalizedName='ADMIN' AND NOT EXISTS (
                    SELECT 1 FROM Notifications n WHERE n.UserId=ur.UserId AND n.ReviewKind=p.Kind AND n.ReviewId=p.Id
                );
                """, transaction: tx);
            await tx.CommitAsync();
        }

        private static void EnsureSuccess(IdentityResult result)
        {
            if (!result.Succeeded)
                throw new InvalidOperationException(string.Join(" ", result.Errors.Select(e => e.Description)));
        }
    }
}
