using AkilliDurusAnalizi.Services;
using Microsoft.Data.Sqlite;
using OpenCvSharp;
using Xunit;

namespace AkilliDurusAnalizi.Tests;

public sealed class CoreTests
{
    private static string CreateTempDbPath() =>
        Path.Combine(Path.GetTempPath(), $"akilli_test_{Guid.NewGuid():N}.db");

    private static void CleanupDb(string path)
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(path))
            File.Delete(path);
    }

    [Fact]
    public void DefaultAdmin_CanAuthenticate_AndWrongPasswordFails()
    {
        var dbPath = CreateTempDbPath();
        try
        {
            var db = new DatabaseService(dbPath);
            var (ok, _, admin) = db.Authenticate("Admin@gmail.com", "Admin");
            Assert.True(ok);
            Assert.NotNull(admin);
            Assert.Equal("Admin", admin.Role);

            var (badOk, _, badUser) = db.Authenticate("Admin@gmail.com", "YanlisSifre");
            Assert.False(badOk);
            Assert.Null(badUser);
        }
        finally
        {
            CleanupDb(dbPath);
        }
    }

    [Fact]
    public void RegisterUser_ValidatesInputs_AndRejectsDuplicates()
    {
        var dbPath = CreateTempDbPath();
        try
        {
            var db = new DatabaseService(dbPath);
            Assert.False(db.RegisterUser("", "a@b.com", "1234").Ok);
            Assert.False(db.RegisterUser("Ali", "gecersiz-mail", "1234").Ok);
            Assert.False(db.RegisterUser("Ali", "ali@mail.com", "12").Ok);

            var (ok, _, user) = db.RegisterUser("Mehmet Demir", "mehmet@mail.com", "123456");
            Assert.True(ok);
            Assert.NotNull(user);
            Assert.Equal("Kullanıcı", user.Role);

            var (dupOk, _, _) = db.RegisterUser("Mehmet 2", "MEHMET@mail.com", "123456");
            Assert.False(dupOk);
        }
        finally
        {
            CleanupDb(dbPath);
        }
    }

    [Fact]
    public void TestRecords_Crud_RoleFiltering_AndExports_Work()
    {
        var dbPath = CreateTempDbPath();
        var tmpDir = Path.Combine(Path.GetTempPath(), $"akilli_exp_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmpDir);
        try
        {
            var db = new DatabaseService(dbPath);
            var (_, _, admin) = db.Authenticate("Admin@gmail.com", "Admin");
            var (_, _, user1) = db.RegisterUser("Ayşe", "ayse@mail.com", "123456");
            var (_, _, user2) = db.RegisterUser("Emre", "emre@mail.com", "123456");

            var rec1 = db.SaveRecord(user1!, 20, 92, "İyi, Dik Duruş", 94, 90, 92, 100, 4.5, 2.0, 3.0, true, "İyi duruş.");
            db.SaveRecord(user2!, 20, 54, "Kötü Duruş", 45, 60, 52, 80, 26.0, 9.5, 18.0, false, "Eğik.");

            Assert.Equal(2, db.GetRecords(admin!).Count);
            Assert.Single(db.GetRecords(user1!));

            var csvPath = Path.Combine(tmpDir, "rapor.csv");
            var jsonPath = Path.Combine(tmpDir, "rapor.json");
            var htmlPath = Path.Combine(tmpDir, "rapor.html");

            Assert.Equal(2, db.ExportCsv(csvPath, admin!));
            Assert.Equal(2, db.ExportJson(jsonPath, admin!));
            Assert.Equal(2, db.ExportHtmlReport(htmlPath, admin!));
            Assert.True(File.Exists(csvPath) && new FileInfo(csvPath).Length > 0);
            Assert.True(File.Exists(jsonPath) && new FileInfo(jsonPath).Length > 0);
            Assert.True(File.Exists(htmlPath) && new FileInfo(htmlPath).Length > 0);

            db.DeleteRecord(rec1.Id);
            Assert.Single(db.GetRecords(admin!));
            Assert.Equal(1, db.ClearRecords(admin!));
            Assert.Empty(db.GetRecords(admin!));
        }
        finally
        {
            CleanupDb(dbPath);
            if (Directory.Exists(tmpDir))
                Directory.Delete(tmpDir, true);
        }
    }

    [Fact]
    public void AngleFromVertical_ReturnsExpectedDegrees()
    {
        Assert.Equal(0.0, YoloPoseEngine.AngleFromVertical(new Point2d(100, 200), new Point2d(100, 100)), 2);
        Assert.Equal(45.0, YoloPoseEngine.AngleFromVertical(new Point2d(100, 200), new Point2d(200, 100)), 2);
    }

    [Fact]
    public void HorizontalTilt_ReturnsExpectedDegrees()
    {
        Assert.Equal(0.0, YoloPoseEngine.HorizontalTilt(new Point2d(50, 100), new Point2d(150, 100)), 2);
        Assert.Equal(45.0, YoloPoseEngine.HorizontalTilt(new Point2d(100, 100), new Point2d(200, 200)), 2);
    }

    [Fact]
    public void SelectPrimaryCandidate_PrefersForegroundCenteredPerson_OverBackground()
    {
        var candidates = new[]
        {
            new PersonCandidate(10, 120, 220, 130, 220, 0.96f),
            new PersonCandidate(25, 320, 280, 280, 340, 0.78f)
        };
        Assert.Equal(25, YoloPoseEngine.SelectPrimaryCandidate(candidates, 640, 480, null, 0f));
    }

    [Fact]
    public void SelectPrimaryCandidate_KeepsLockOnSeatedUser_WhenPasserbyAppears()
    {
        var candidates = new[]
        {
            new PersonCandidate(3, 140, 260, 250, 320, 0.92f),
            new PersonCandidate(8, 360, 270, 230, 300, 0.80f)
        };
        Assert.Equal(8, YoloPoseEngine.SelectPrimaryCandidate(candidates, 640, 480, new Point2f(350, 270), 235f));
    }

    [Fact]
    public void SelectPrimaryCandidate_IgnoresTinyBackgroundPerson()
    {
        var candidates = new[]
        {
            new PersonCandidate(5, 320, 200, 80, 90, 0.95f)
        };
        Assert.Equal(-1, YoloPoseEngine.SelectPrimaryCandidate(candidates, 640, 480, null, 0f));
    }
}
