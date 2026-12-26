using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace AkilliDurusAnalizi.Services;

public sealed record UserAccount(
    int Id,
    string FullName,
    string Email,
    string Role,
    string CreatedAt);

public sealed record TestRecord(
    int Id,
    int UserId,
    string FullName,
    string CreatedAt,
    int DurationSec,
    int OverallScore,
    string StatusLabel,
    int NeckScore,
    int ShoulderScore,
    int PostureScore,
    int HandScore,
    double AvgNeckAngle,
    double AvgShoulderAngle,
    double AvgSpineAngle,
    bool Calibrated,
    string Notes,
    string SnapshotPath = "");

public sealed class DatabaseService
{
    private readonly string _connectionString;

    public DatabaseService(string? dbPath = null)
    {
        if (string.IsNullOrWhiteSpace(dbPath))
        {
            var dataDir = Path.Combine(AppContext.BaseDirectory, "Data");
            Directory.CreateDirectory(dataDir);
            dbPath = Path.Combine(dataDir, "posture_app.db");
        }

        _connectionString = $"Data Source={dbPath};Foreign Keys=True;";
        Initialize();
    }

    private SqliteConnection OpenConnection()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }

    private void Initialize()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS users (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                full_name TEXT NOT NULL,
                email TEXT NOT NULL UNIQUE,
                password_hash TEXT NOT NULL,
                role TEXT NOT NULL DEFAULT 'Kullanıcı',
                created_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS test_records (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                user_id INTEGER NOT NULL,
                full_name TEXT NOT NULL,
                created_at TEXT NOT NULL,
                duration_sec INTEGER NOT NULL,
                overall_score INTEGER NOT NULL,
                status_label TEXT NOT NULL,
                neck_score INTEGER NOT NULL,
                shoulder_score INTEGER NOT NULL,
                posture_score INTEGER NOT NULL,
                hand_score INTEGER NOT NULL,
                avg_neck_angle REAL NOT NULL,
                avg_shoulder_angle REAL NOT NULL,
                avg_spine_angle REAL NOT NULL,
                calibrated INTEGER NOT NULL DEFAULT 0,
                notes TEXT NOT NULL DEFAULT '',
                snapshot_path TEXT NOT NULL DEFAULT '',
                FOREIGN KEY (user_id) REFERENCES users (id) ON DELETE CASCADE
            );
            """;
        cmd.ExecuteNonQuery();

        EnsureSnapshotColumn(conn);
        SeedDefaultAdmin(conn);
    }

    private static void EnsureSnapshotColumn(SqliteConnection conn)
    {
        using var check = conn.CreateCommand();
        check.CommandText = "PRAGMA table_info(test_records);";
        using var reader = check.ExecuteReader();
        while (reader.Read())
        {
            if (string.Equals(reader.GetString(1), "snapshot_path", StringComparison.OrdinalIgnoreCase))
                return;
        }
        using var alter = conn.CreateCommand();
        alter.CommandText = "ALTER TABLE test_records ADD COLUMN snapshot_path TEXT NOT NULL DEFAULT '';";
        alter.ExecuteNonQuery();
    }

    private static void SeedDefaultAdmin(SqliteConnection conn)
    {
        using var checkEmail = conn.CreateCommand();
        checkEmail.CommandText = "SELECT id FROM users WHERE LOWER(email) = 'admin@gmail.com' LIMIT 1;";
        var emailId = checkEmail.ExecuteScalar();

        if (emailId is not null && emailId != DBNull.Value)
        {
            using var update = conn.CreateCommand();
            update.CommandText = """
                UPDATE users
                SET full_name = 'Admin', email = 'admin@gmail.com', password_hash = $hash, role = 'Admin'
                WHERE id = $id;
                """;
            update.Parameters.AddWithValue("$hash", HashPassword("Admin"));
            update.Parameters.AddWithValue("$id", Convert.ToInt32(emailId, CultureInfo.InvariantCulture));
            update.ExecuteNonQuery();
            return;
        }

        using var checkLegacy = conn.CreateCommand();
        checkLegacy.CommandText = "SELECT id FROM users WHERE LOWER(full_name) = 'admin' AND role = 'Admin' LIMIT 1;";
        var legacyId = checkLegacy.ExecuteScalar();

        if (legacyId is not null && legacyId != DBNull.Value)
        {
            using var update = conn.CreateCommand();
            update.CommandText = """
                UPDATE users
                SET full_name = 'Admin', email = 'admin@gmail.com', password_hash = $hash, role = 'Admin'
                WHERE id = $id;
                """;
            update.Parameters.AddWithValue("$hash", HashPassword("Admin"));
            update.Parameters.AddWithValue("$id", Convert.ToInt32(legacyId, CultureInfo.InvariantCulture));
            update.ExecuteNonQuery();
            return;
        }

        using var insert = conn.CreateCommand();
        insert.CommandText = """
            INSERT INTO users (full_name, email, password_hash, role, created_at)
            VALUES ($name, $email, $hash, 'Admin', $created);
            """;
        insert.Parameters.AddWithValue("$name", "Admin");
        insert.Parameters.AddWithValue("$email", "admin@gmail.com");
        insert.Parameters.AddWithValue("$hash", HashPassword("Admin"));
        insert.Parameters.AddWithValue("$created", DateTime.Now.ToString("dd.MM.yyyy HH:mm"));
        insert.ExecuteNonQuery();
    }

    private static string HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password),
            salt,
            120_000,
            HashAlgorithmName.SHA256,
            32);
        return $"{Convert.ToHexString(salt)}:{Convert.ToHexString(hash)}";
    }

    private static bool VerifyPassword(string password, string stored)
    {
        var parts = stored.Split(':', 2);
        if (parts.Length != 2) return false;
        try
        {
            var salt = Convert.FromHexString(parts[0]);
            var expected = Convert.FromHexString(parts[1]);
            var candidate = Rfc2898DeriveBytes.Pbkdf2(
                Encoding.UTF8.GetBytes(password),
                salt,
                120_000,
                HashAlgorithmName.SHA256,
                32);
            return CryptographicOperations.FixedTimeEquals(candidate, expected);
        }
        catch
        {
            return false;
        }
    }

    public (bool Ok, string Message, UserAccount? User) RegisterUser(string fullName, string email, string password)
    {
        fullName = fullName.Trim();
        email = email.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(fullName))
            return (false, "Lütfen Ad Soyad alanını doldurun.", null);
        if (!email.Contains('@') || !email.Split('@')[^1].Contains('.'))
            return (false, "Lütfen geçerli bir e-posta adresi girin.", null);
        if (password.Length < 4)
            return (false, "Şifre en az 4 karakter olmalıdır.", null);

        var createdAt = DateTime.Now.ToString("dd.MM.yyyy HH:mm");
        var hash = HashPassword(password);

        try
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO users (full_name, email, password_hash, role, created_at)
                VALUES ($name, $email, $hash, 'Kullanıcı', $created);
                SELECT last_insert_rowid();
                """;
            cmd.Parameters.AddWithValue("$name", fullName);
            cmd.Parameters.AddWithValue("$email", email);
            cmd.Parameters.AddWithValue("$hash", hash);
            cmd.Parameters.AddWithValue("$created", createdAt);
            var id = Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);

            return (true, "Hesap başarıyla oluşturuldu.", new UserAccount(id, fullName, email, "Kullanıcı", createdAt));
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
        {
            return (false, "Bu e-posta adresi zaten kayıtlı.", null);
        }
    }

    public (bool Ok, string Message, UserAccount? User) Authenticate(string identifier, string password)
    {
        identifier = identifier.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(identifier) || string.IsNullOrEmpty(password))
            return (false, "E-posta ve şifre alanları zorunludur.", null);

        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, full_name, email, password_hash, role, created_at
            FROM users
            WHERE LOWER(email) = $id OR LOWER(full_name) = $id
            LIMIT 1;
            """;
        cmd.Parameters.AddWithValue("$id", identifier);

        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
            return (false, "E-posta/kullanıcı adı veya şifre hatalı.", null);

        var storedHash = reader.GetString(3);
        if (!VerifyPassword(password, storedHash))
            return (false, "E-posta/kullanıcı adı veya şifre hatalı.", null);

        var user = new UserAccount(
            reader.GetInt32(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(4),
            reader.GetString(5));
        return (true, "Giriş başarılı.", user);
    }

    public TestRecord SaveRecord(
        UserAccount user,
        int durationSec,
        int overallScore,
        string statusLabel,
        int neckScore,
        int shoulderScore,
        int postureScore,
        int handScore,
        double avgNeckAngle,
        double avgShoulderAngle,
        double avgSpineAngle,
        bool calibrated,
        string notes,
        string snapshotPath = "")
    {
        var createdAt = DateTime.Now.ToString("dd.MM.yyyy HH:mm");
        var rNeck = Math.Round(avgNeckAngle, 1);
        var rShoulder = Math.Round(avgShoulderAngle, 1);
        var rSpine = Math.Round(avgSpineAngle, 1);

        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO test_records (
                user_id, full_name, created_at, duration_sec, overall_score,
                status_label, neck_score, shoulder_score, posture_score, hand_score,
                avg_neck_angle, avg_shoulder_angle, avg_spine_angle, calibrated, notes, snapshot_path
            )
            VALUES (
                $uid, $name, $created, $dur, $overall,
                $status, $neckS, $shS, $posS, $handS,
                $neckA, $shA, $spA, $cal, $notes, $snap
            );
            SELECT last_insert_rowid();
            """;
        cmd.Parameters.AddWithValue("$uid", user.Id);
        cmd.Parameters.AddWithValue("$name", user.FullName);
        cmd.Parameters.AddWithValue("$created", createdAt);
        cmd.Parameters.AddWithValue("$dur", durationSec);
        cmd.Parameters.AddWithValue("$overall", overallScore);
        cmd.Parameters.AddWithValue("$status", statusLabel);
        cmd.Parameters.AddWithValue("$neckS", neckScore);
        cmd.Parameters.AddWithValue("$shS", shoulderScore);
        cmd.Parameters.AddWithValue("$posS", postureScore);
        cmd.Parameters.AddWithValue("$handS", handScore);
        cmd.Parameters.AddWithValue("$neckA", rNeck);
        cmd.Parameters.AddWithValue("$shA", rShoulder);
        cmd.Parameters.AddWithValue("$spA", rSpine);
        cmd.Parameters.AddWithValue("$cal", calibrated ? 1 : 0);
        cmd.Parameters.AddWithValue("$notes", notes);
        cmd.Parameters.AddWithValue("$snap", snapshotPath);

        var id = Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
        return new TestRecord(
            id, user.Id, user.FullName, createdAt, durationSec, overallScore,
            statusLabel, neckScore, shoulderScore, postureScore, handScore,
            rNeck, rShoulder, rSpine, calibrated, notes, snapshotPath);
    }

    public List<TestRecord> GetRecords(UserAccount? user = null)
    {
        var list = new List<TestRecord>();
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        if (user is not null && !string.Equals(user.Role, "Admin", StringComparison.OrdinalIgnoreCase))
        {
            cmd.CommandText = "SELECT * FROM test_records WHERE user_id = $uid ORDER BY id DESC;";
            cmd.Parameters.AddWithValue("$uid", user.Id);
        }
        else
        {
            cmd.CommandText = "SELECT * FROM test_records ORDER BY id DESC;";
        }

        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new TestRecord(
                r.GetInt32(0),
                r.GetInt32(1),
                r.GetString(2),
                r.GetString(3),
                r.GetInt32(4),
                r.GetInt32(5),
                r.GetString(6),
                r.GetInt32(7),
                r.GetInt32(8),
                r.GetInt32(9),
                r.GetInt32(10),
                r.GetDouble(11),
                r.GetDouble(12),
                r.GetDouble(13),
                r.GetInt32(14) != 0,
                r.GetString(15),
                r.FieldCount > 16 ? r.GetString(16) : ""));
        }

        return list;
    }

    public List<UserAccount> GetAllUsers()
    {
        var users = new List<UserAccount>();
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, full_name, email, role, created_at FROM users ORDER BY id ASC;";
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            users.Add(new UserAccount(
                r.GetInt32(0),
                r.GetString(1),
                r.GetString(2),
                r.GetString(3),
                r.GetString(4)));
        }
        return users;
    }

    public void UpdateUserRole(int userId, string newRole)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE users SET role = $role WHERE id = $id;";
        cmd.Parameters.AddWithValue("$role", newRole);
        cmd.Parameters.AddWithValue("$id", userId);
        cmd.ExecuteNonQuery();
    }

    public void ResetUserPassword(int userId, string newPassword)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE users SET password_hash = $hash WHERE id = $id;";
        cmd.Parameters.AddWithValue("$hash", HashPassword(newPassword));
        cmd.Parameters.AddWithValue("$id", userId);
        cmd.ExecuteNonQuery();
    }

    public void DeleteUser(int userId)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM users WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", userId);
        cmd.ExecuteNonQuery();
    }

    public void DeleteRecord(int recordId)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM test_records WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", recordId);
        cmd.ExecuteNonQuery();
    }

    public int ClearRecords(UserAccount? user = null)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        if (user is not null && !string.Equals(user.Role, "Admin", StringComparison.OrdinalIgnoreCase))
        {
            cmd.CommandText = "DELETE FROM test_records WHERE user_id = $uid;";
            cmd.Parameters.AddWithValue("$uid", user.Id);
        }
        else
        {
            cmd.CommandText = "DELETE FROM test_records;";
        }
        return cmd.ExecuteNonQuery();
    }

    public int ExportCsv(string filePath, UserAccount? user = null)
    {
        var records = GetRecords(user);
        var sb = new StringBuilder();
        sb.AppendLine("ID;Ad Soyad;Tarih / Saat;Süre (sn);Genel Puan;Durum;Boyun Puanı;Omuz Puanı;Duruş Puanı;El Seviyesi Puanı;Ort. Boyun Açısı (°);Ort. Omuz Açısı (°);Ort. Gövde Açısı (°);Kalibreli;Notlar");
        foreach (var rec in records)
        {
            var safeNotes = rec.Notes.Replace("\r", " ").Replace("\n", " ").Replace(";", ",");
            sb.AppendLine(string.Join(";",
                rec.Id,
                rec.FullName,
                rec.CreatedAt,
                rec.DurationSec,
                rec.OverallScore,
                rec.StatusLabel,
                rec.NeckScore,
                rec.ShoulderScore,
                rec.PostureScore,
                rec.HandScore,
                rec.AvgNeckAngle.ToString("0.0", CultureInfo.InvariantCulture),
                rec.AvgShoulderAngle.ToString("0.0", CultureInfo.InvariantCulture),
                rec.AvgSpineAngle.ToString("0.0", CultureInfo.InvariantCulture),
                rec.Calibrated ? "Evet" : "Hayır",
                safeNotes));
        }

        File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return records.Count;
    }

    public int ExportJson(string filePath, UserAccount? user = null)
    {
        var records = GetRecords(user);
        var payload = new
        {
            exportedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            exportedBy = user?.FullName ?? "Sistem",
            totalRecords = records.Count,
            records
        };
        var json = System.Text.Json.JsonSerializer.Serialize(payload, new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true
        });
        File.WriteAllText(filePath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return records.Count;
    }

    public int ExportHtmlReport(string filePath, UserAccount? user = null)
    {
        var records = GetRecords(user);
        double avg = records.Count > 0 ? records.Average(r => r.OverallScore) : 0;
        int best = records.Count > 0 ? records.Max(r => r.OverallScore) : 0;

        var rows = new StringBuilder();
        foreach (var r in records)
        {
            string badgeClass = r.OverallScore >= 80 ? "good" : r.OverallScore >= 55 ? "warn" : "bad";
            rows.AppendLine($"""
                <tr>
                    <td>#{r.Id}</td>
                    <td>{System.Net.WebUtility.HtmlEncode(r.FullName)}</td>
                    <td>{System.Net.WebUtility.HtmlEncode(r.CreatedAt)}</td>
                    <td>{r.DurationSec} sn</td>
                    <td><strong>{r.OverallScore}</strong></td>
                    <td><span class="badge {badgeClass}">{System.Net.WebUtility.HtmlEncode(r.StatusLabel)}</span></td>
                    <td>{r.AvgNeckAngle:0.0}°</td>
                    <td>{r.AvgShoulderAngle:0.0}°</td>
                    <td>{r.AvgSpineAngle:0.0}°</td>
                </tr>
                """);
        }

        string html = $$"""
            <!DOCTYPE html>
            <html lang="tr">
            <head>
              <meta charset="utf-8" />
              <title>Akıllı Duruş Analizi — Test Raporu</title>
              <style>
                body { font-family: 'Segoe UI', sans-serif; background: #0b1120; color: #e2e8f0; margin: 32px; }
                h1 { color: #38bdf8; margin-bottom: 4px; }
                .sub { color: #94a3b8; margin-bottom: 24px; font-size: 14px; }
                .stats { display: flex; gap: 16px; margin-bottom: 24px; }
                .stat { background: #0f172a; border: 1px solid #1e293b; border-radius: 10px; padding: 14px 20px; min-width: 150px; }
                .stat .k { color: #94a3b8; font-size: 12px; }
                .stat .v { font-size: 22px; font-weight: 700; margin-top: 4px; }
                table { width: 100%; border-collapse: collapse; background: #0f172a; border-radius: 10px; overflow: hidden; }
                th, td { padding: 10px 12px; border-bottom: 1px solid #1e293b; text-align: left; font-size: 13px; }
                th { background: #131e33; color: #94a3b8; }
                .badge { padding: 3px 8px; border-radius: 6px; font-weight: 600; font-size: 12px; }
                .good { background: #064e3b; color: #34d399; }
                .warn { background: #78350f; color: #fbbf24; }
                .bad { background: #7f1d1d; color: #f87171; }
                @media print { body { background: #fff; color: #111; } .stat, table, th { background: #f8fafc; color: #111; } }
              </style>
            </head>
            <body>
              <h1>Akıllı Duruş Analizi — Test Raporu</h1>
              <div class="sub">Oluşturan: {{System.Net.WebUtility.HtmlEncode(user?.FullName ?? "Sistem")}} | Tarih: {{DateTime.Now:dd.MM.yyyy HH:mm}}</div>
              <div class="stats">
                <div class="stat"><div class="k">Toplam Test</div><div class="v">{{records.Count}}</div></div>
                <div class="stat"><div class="k">Ortalama Puan</div><div class="v">{{avg:0.0}}</div></div>
                <div class="stat"><div class="k">En Yüksek Puan</div><div class="v">{{best}}</div></div>
              </div>
              <table>
                <thead>
                  <tr><th>ID</th><th>Ad Soyad</th><th>Tarih / Saat</th><th>Süre</th><th>Puan</th><th>Durum</th><th>Boyun°</th><th>Omuz°</th><th>Gövde°</th></tr>
                </thead>
                <tbody>
                  {{rows}}
                </tbody>
              </table>
            </body>
            </html>
            """;

        File.WriteAllText(filePath, html, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return records.Count;
    }
}
