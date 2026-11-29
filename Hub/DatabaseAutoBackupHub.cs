using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// Trung tâm Tự động Sao lưu xoay vòng 7 ngày & Khôi phục SQLite DB an toàn (DatabaseAutoBackupHub).
/// Quản lý snapshot database db_lushcare.sqlite / db_maxcare.sqlite với cơ chế WAL checkpoint,
/// stream copy an toàn chống lock file, xoay vòng lưu trữ tối đa 7 bản và rollback an toàn.
/// </summary>
public static class DatabaseAutoBackupHub
{
    private static readonly object _syncLock = new object();
    private static readonly byte[] SqliteHeaderMagic = System.Text.Encoding.ASCII.GetBytes("SQLite format 3\0");

    /// <summary>
    /// Cho phép test cô lập đường dẫn gốc (thư mục chứa database/ và database/backup/)
    /// mà không chạm vào thư mục ứng dụng hay DB sản xuất. Mặc định null (dùng Base.DE249839).
    /// </summary>
    public static string BaseDirectoryOverride { get; set; }

    private static string ResolveBaseDirectory()
    {
        if (!string.IsNullOrWhiteSpace(BaseDirectoryOverride))
        {
            return BaseDirectoryOverride.TrimEnd('\\', '/');
        }

        return !string.IsNullOrEmpty(Base.DE249839)
            ? Base.DE249839.TrimEnd('\\', '/')
            : AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
    }

    /// <summary>
    /// Xác định đường dẫn file database SQLite chính đang được ứng dụng sử dụng.
    /// Ưu tiên Base.DE249839 + "\\database\\db_lushcare.sqlite", sau đó đến "db_maxcare.sqlite".
    /// </summary>
    public static string GetDatabasePath()
    {
        try
        {
            string baseDir = ResolveBaseDirectory();
            string dbLushcare = Path.Combine(baseDir, "database", "db_lushcare.sqlite");
            string dbMaxcare = Path.Combine(baseDir, "database", "db_maxcare.sqlite");

            if (File.Exists(dbLushcare)) return dbLushcare;
            if (File.Exists(dbMaxcare)) return dbMaxcare;

            if (!string.IsNullOrWhiteSpace(BaseDirectoryOverride))
            {
                return dbLushcare;
            }

            // Fallback sang thư mục ứng dụng nếu baseDir không thấy
            string startupDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
            string dbLushStartup = Path.Combine(startupDir, "database", "db_lushcare.sqlite");
            string dbMaxStartup = Path.Combine(startupDir, "database", "db_maxcare.sqlite");

            if (File.Exists(dbLushStartup)) return dbLushStartup;
            if (File.Exists(dbMaxStartup)) return dbMaxStartup;

            // Mặc định trả về đường dẫn lushcare chuẩn
            return dbLushcare;
        }
        catch
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "database", "db_lushcare.sqlite");
        }
    }

    /// <summary>
    /// Lấy hoặc tự động khởi tạo thư mục lưu trữ backup: Base.DE249839 + "\\database\\backup".
    /// </summary>
    public static string GetBackupDirectory()
    {
        try
        {
            string baseDir = ResolveBaseDirectory();
            string backupDir = Path.Combine(baseDir, "database", "backup");
            if (!Directory.Exists(backupDir))
            {
                Directory.CreateDirectory(backupDir);
            }
            return backupDir;
        }
        catch
        {
            string fallback = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "database", "backup");
            if (!Directory.Exists(fallback))
            {
                Directory.CreateDirectory(fallback);
            }
            return fallback;
        }
    }

    /// <summary>
    /// Xác minh tệp SQLite hoàn chỉnh bằng cách kiểm tra header chuẩn, mở lại với Pooling=False,
    /// chạy PRAGMA integrity_check == "ok" và truy vấn được sqlite_master.
    /// </summary>
    public static bool VerifySqliteIntegrity(string dbFilePath, out string failureReason)
    {
        return VerifySqliteIntegrityInternal(dbFilePath, allowReadWriteFallback: false, out failureReason);
    }

    private static bool VerifySqliteIntegrityInternal(string dbFilePath, bool allowReadWriteFallback, out string failureReason)
    {
        failureReason = null;
        if (string.IsNullOrWhiteSpace(dbFilePath) || !File.Exists(dbFilePath))
        {
            failureReason = "Tệp database không tồn tại.";
            return false;
        }

        try
        {
            FileInfo fi = new FileInfo(dbFilePath);
            if (fi.Length < 100)
            {
                failureReason = "Tệp SQLite rỗng hoặc bị cắt cụt (kích thước < 100 bytes).";
                return false;
            }

            byte[] header = new byte[SqliteHeaderMagic.Length];
            using (var fs = new FileStream(dbFilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                int read = fs.Read(header, 0, header.Length);
                if (read < SqliteHeaderMagic.Length)
                {
                    failureReason = "Không đọc đủ header SQLite.";
                    return false;
                }
            }

            for (int i = 0; i < SqliteHeaderMagic.Length; i++)
            {
                if (header[i] != SqliteHeaderMagic[i])
                {
                    failureReason = "Header tệp không phải định dạng SQLite 3 hợp lệ.";
                    return false;
                }
            }

            try
            {
                return CheckIntegrityWithConnectionString(
                    $"Data Source={dbFilePath};Version=3;Read Only=True;Pooling=False;BusyTimeout=5000;",
                    out failureReason);
            }
            catch (Exception readOnlyEx)
            {
                if (!allowReadWriteFallback)
                {
                    failureReason = "Không thể mở tệp SQLite để kiểm tra toàn vẹn: " + readOnlyEx.Message;
                    return false;
                }

                return CheckIntegrityWithConnectionString(
                    $"Data Source={dbFilePath};Version=3;Pooling=False;BusyTimeout=5000;",
                    out failureReason);
            }
        }
        catch (Exception ex)
        {
            failureReason = "Kiểm tra toàn vẹn SQLite thất bại: " + ex.Message;
            return false;
        }
    }

    private static bool CheckIntegrityWithConnectionString(string connStr, out string failureReason)
    {
        failureReason = null;
        using (var conn = new SQLiteConnection(connStr))
        {
            conn.Open();

            var rows = new List<string>();
            using (var cmd = new SQLiteCommand("PRAGMA integrity_check;", conn))
            using (var reader = cmd.ExecuteReader())
            {
                while (reader.Read())
                {
                    rows.Add(reader[0]?.ToString() ?? "");
                }
            }

            if (rows.Count != 1 || !rows[0].Equals("ok", StringComparison.OrdinalIgnoreCase))
            {
                failureReason = "PRAGMA integrity_check trả về: " + (rows.Count > 0 ? string.Join("; ", rows) : "<empty>");
                return false;
            }

            using (var schemaCmd = new SQLiteCommand("SELECT count(*) FROM sqlite_master;", conn))
            {
                object schemaCount = schemaCmd.ExecuteScalar();
                if (schemaCount == null || schemaCount == DBNull.Value || Convert.ToInt64(schemaCount) < 0)
                {
                    failureReason = "Không thể truy vấn bảng hệ thống sqlite_master.";
                    return false;
                }
            }

            return true;
        }
    }

    private static void TryDeleteFileQuiet(string path)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
        }
    }

    private static void CleanupStagingArtifacts(string stagingPath)
    {
        TryDeleteFileQuiet(stagingPath);
        TryDeleteFileQuiet(stagingPath + "-wal");
        TryDeleteFileQuiet(stagingPath + "-shm");
    }

    private static bool TryOnlineBackupApi(string sourcePath, string destPath, int srcBusyTimeoutMs = 15000, int dstBusyTimeoutMs = 5000)
    {
        string srcConnStr = $"Data Source={sourcePath};Version=3;Pooling=False;BusyTimeout={srcBusyTimeoutMs};";
        string dstConnStr = $"Data Source={destPath};Version=3;Pooling=False;BusyTimeout={dstBusyTimeoutMs};";
        using (var srcConn = new SQLiteConnection(srcConnStr))
        using (var dstConn = new SQLiteConnection(dstConnStr))
        {
            srcConn.Open();
            dstConn.Open();
            srcConn.BackupDatabase(dstConn, "main", "main", -1, null, 0);
            return true;
        }
    }

    private static bool TryCreateStandaloneBackupToStaging(string dbPath, string stagingFilePath)
    {
        // Ưu tiên 1: SQLite Online Backup API (ACID snapshot trực tiếp thành bản độc lập)
        try
        {
            CleanupStagingArtifacts(stagingFilePath);
            if (TryOnlineBackupApi(dbPath, stagingFilePath, 15000, 5000))
            {
                return true;
            }
        }
        catch
        {
            CleanupStagingArtifacts(stagingFilePath);
        }

        // Ưu tiên 2 (Fallback): Checkpoint WAL + SafeCopy + Merge WAL trên bản staging để tự đứng độc lập
        try
        {
            CleanupStagingArtifacts(stagingFilePath);
            CheckpointWalPassive(dbPath);
            SafeCopyFile(dbPath, stagingFilePath);

            string srcWal = dbPath + "-wal";
            string dstWal = stagingFilePath + "-wal";
            if (File.Exists(srcWal))
            {
                SafeCopyFile(srcWal, dstWal);
            }

            string mergeConnStr = $"Data Source={stagingFilePath};Version=3;Pooling=False;BusyTimeout=5000;";
            using (var mergeConn = new SQLiteConnection(mergeConnStr))
            {
                mergeConn.Open();
                using (var cmd = new SQLiteCommand("PRAGMA wal_checkpoint(TRUNCATE); PRAGMA journal_mode=DELETE;", mergeConn))
                {
                    cmd.ExecuteNonQuery();
                }
            }

            TryDeleteFileQuiet(stagingFilePath + "-wal");
            TryDeleteFileQuiet(stagingFilePath + "-shm");
            return true;
        }
        catch
        {
            CleanupStagingArtifacts(stagingFilePath);
            return false;
        }
    }

    /// <summary>
    /// Thực hiện sao lưu database SQLite:
    /// 1. Ghi vào file staging tạm (.tmp) ngoài danh sách *.sqlite.
    /// 2. Mở lại bản staging với Pooling=False để xác minh PRAGMA integrity_check == "ok" và truy vấn hợp lệ.
    /// 3. Chỉ khi đạt mới move nguyên tử thành file .sqlite đích rồi mới PruneOldBackups(7).
    /// </summary>
    /// <param name="trigger">Nguồn kích hoạt ("auto", "manual", "startup_auto")</param>
    /// <returns>Đường dẫn file backup vừa tạo đã xác minh, hoặc null nếu thất bại.</returns>
    public static string CreateBackup(string trigger = "auto")
    {
        lock (_syncLock)
        {
            string stagingFilePath = null;
            bool published = false;

            try
            {
                string dbPath = GetDatabasePath();
                if (!File.Exists(dbPath))
                {
                    return null;
                }

                string backupDir = GetBackupDirectory();
                string dbNameWithoutExt = Path.GetFileNameWithoutExtension(dbPath);
                string timeStamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                string backupFileName = $"{dbNameWithoutExt}_backup_{timeStamp}.sqlite";
                string destFilePath = Path.Combine(backupDir, backupFileName);

                if (File.Exists(destFilePath))
                {
                    destFilePath = Path.Combine(backupDir, $"{dbNameWithoutExt}_backup_{timeStamp}_{Guid.NewGuid().ToString("N").Substring(0, 4)}.sqlite");
                }

                stagingFilePath = Path.Combine(backupDir, $".staging_{dbNameWithoutExt}_backup_{timeStamp}_{Guid.NewGuid():N}.tmp");

                if (!TryCreateStandaloneBackupToStaging(dbPath, stagingFilePath))
                {
                    return null;
                }

                // Bắt buộc mở lại bản staging với Pooling=False để xác minh integrity_check == "ok" trước khi công bố
                if (!VerifySqliteIntegrity(stagingFilePath, out string verifyError))
                {
                    try
                    {
                        Commom.smethod_57(null, new InvalidDataException("Staging backup failed integrity check: " + verifyError), "DatabaseAutoBackupHub.CreateBackup (" + trigger + ")");
                    }
                    catch { }
                    return null;
                }

                TryDeleteFileQuiet(stagingFilePath + "-wal");
                TryDeleteFileQuiet(stagingFilePath + "-shm");

                if (File.Exists(destFilePath))
                {
                    destFilePath = Path.Combine(backupDir, $"{dbNameWithoutExt}_backup_{timeStamp}_{Guid.NewGuid().ToString("N").Substring(0, 6)}.sqlite");
                }

                File.Move(stagingFilePath, destFilePath);
                published = true;

                // Tự động dọn dẹp các bản backup cũ quá 7 bản sau khi đã công bố thành công
                PruneOldBackups(keepCount: 7);

                return destFilePath;
            }
            catch (Exception ex)
            {
                try
                {
                    Commom.smethod_57(null, ex, "DatabaseAutoBackupHub.CreateBackup (" + trigger + ")");
                }
                catch { }
                return null;
            }
            finally
            {
                if (!published && !string.IsNullOrEmpty(stagingFilePath))
                {
                    CleanupStagingArtifacts(stagingFilePath);
                }
            }
        }
    }

    private static bool IsPublishedBackupFile(FileInfo f)
    {
        if (f == null) return false;
        string name = f.Name;
        return !name.EndsWith(".bak", StringComparison.OrdinalIgnoreCase)
            && !name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
            && !name.StartsWith(".staging_", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Quét thư mục database/backup, sắp xếp theo thời gian mới nhất, xóa các file vượt quá keepCount (mặc định 7).
    /// </summary>
    public static void PruneOldBackups(int keepCount = 7)
    {
        try
        {
            string backupDir = GetBackupDirectory();
            if (!Directory.Exists(backupDir)) return;

            DirectoryInfo dir = new DirectoryInfo(backupDir);
            var backupFiles = dir.GetFiles("*.sqlite")
                                 .Where(IsPublishedBackupFile)
                                 .OrderByDescending(f => f.LastWriteTime)
                                 .ToList();

            if (backupFiles.Count > keepCount)
            {
                for (int i = keepCount; i < backupFiles.Count; i++)
                {
                    try
                    {
                        backupFiles[i].Delete();
                    }
                    catch
                    {
                        // Bỏ qua nếu có file đang bị tiến trình khác tạm khóa
                    }
                }
            }
        }
        catch
        {
        }
    }

    /// <summary>
    /// Lấy danh sách toàn bộ các bản sao lưu SQLite có trong thư mục database/backup, sắp xếp mới nhất lên đầu.
    /// </summary>
    public static List<FileInfo> GetBackupList()
    {
        try
        {
            string backupDir = GetBackupDirectory();
            if (!Directory.Exists(backupDir)) return new List<FileInfo>();

            DirectoryInfo dir = new DirectoryInfo(backupDir);
            return dir.GetFiles("*.sqlite")
                      .Where(IsPublishedBackupFile)
                      .OrderByDescending(f => f.LastWriteTime)
                      .ToList();
        }
        catch
        {
            return new List<FileInfo>();
        }
    }

    private static void CloseActiveConnectionsAndClearPools()
    {
        try
        {
            if (ConnectorAccounts.connectorAccounts_0 != null && ConnectorAccounts.connectorAccounts_0.sqliteConnection_0 != null)
            {
                if (ConnectorAccounts.connectorAccounts_0.sqliteConnection_0.State == ConnectionState.Open)
                {
                    ConnectorAccounts.connectorAccounts_0.sqliteConnection_0.Close();
                }
                ConnectorAccounts.connectorAccounts_0.sqliteConnection_0.Dispose();
                ConnectorAccounts.connectorAccounts_0.sqliteConnection_0 = null;
            }
        }
        catch { }

        try
        {
            SQLiteConnection.ClearAllPools();
        }
        catch { }

        try
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        catch { }
    }

    private static bool TryReplaceDatabaseFileExclusive(string sourceFilePath, string targetDbPath, out string failureReason)
    {
        failureReason = null;
        string walPath = targetDbPath + "-wal";
        string shmPath = targetDbPath + "-shm";
        const int maxAttempts = 5;

        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            CloseActiveConnectionsAndClearPools();

            try
            {
                if (File.Exists(walPath)) File.Delete(walPath);
                if (File.Exists(shmPath)) File.Delete(shmPath);

                using (var src = new FileStream(sourceFilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var dst = new FileStream(targetDbPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    src.CopyTo(dst);
                    dst.Flush(true);
                }

                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                failureReason = ex.Message;
                if (attempt < maxAttempts)
                {
                    Thread.Sleep(150 * attempt);
                }
            }
        }

        return false;
    }

    private static bool TryRollbackFromBak(string preRestoreBak, string currentDbPath)
    {
        if (string.IsNullOrWhiteSpace(preRestoreBak) || !File.Exists(preRestoreBak))
        {
            return false;
        }

        if (TryReplaceDatabaseFileExclusive(preRestoreBak, currentDbPath, out _))
        {
            return true;
        }

        try
        {
            CloseActiveConnectionsAndClearPools();
            return TryOnlineBackupApi(preRestoreBak, currentDbPath, 5000, 5000);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Khôi phục database từ một file sao lưu an toàn:
    /// - Kiểm tra PRAGMA integrity_check == "ok" trên backupFilePath TRƯỚC khi chạm vào DB hiện tại.
    /// - Tạo bản backup khẩn cấp của file hiện tại: db_before_restore_yyyyMMdd_HHmmss.sqlite.bak
    /// - Đóng kết nối SQLite đang mở & giải phóng hoàn toàn connection pool (ClearAllPools).
    /// - Ghi đè nguyên tử/có retry an toàn trước ghi đồng thời và rollback về .bak nếu thất bại.
    /// </summary>
    public static bool RestoreBackup(string backupFilePath, out string error)
    {
        lock (_syncLock)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(backupFilePath) || !File.Exists(backupFilePath))
            {
                error = "Tệp sao lưu không tồn tại hoặc đường dẫn không hợp lệ: " + backupFilePath;
                return false;
            }

            // 0. Xác minh toàn vẹn tệp sao lưu TRƯỚC khi chạm vào DB hiện tại
            if (!VerifySqliteIntegrity(backupFilePath, out string backupVerifyError))
            {
                error = "Tệp sao lưu không hợp lệ hoặc bị hỏng trước khi khôi phục: " + backupVerifyError;
                return false;
            }

            string currentDbPath = GetDatabasePath();
            string dbDir = Path.GetDirectoryName(currentDbPath);
            if (!string.IsNullOrEmpty(dbDir) && !Directory.Exists(dbDir))
            {
                Directory.CreateDirectory(dbDir);
            }

            string backupDir = GetBackupDirectory();
            string preRestoreBak = Path.Combine(backupDir, $"db_before_restore_{DateTime.Now:yyyyMMdd_HHmmss}.sqlite.bak");
            if (File.Exists(preRestoreBak))
            {
                preRestoreBak = Path.Combine(backupDir, $"db_before_restore_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N").Substring(0, 4)}.sqlite.bak");
            }

            bool preRestoreBakCreated = false;
            try
            {
                // 1. Tạo bản snapshot dự phòng an toàn trước khi khôi phục
                if (File.Exists(currentDbPath))
                {
                    try
                    {
                        bool snapshotOk = false;
                        try
                        {
                            snapshotOk = TryOnlineBackupApi(currentDbPath, preRestoreBak, 5000, 5000);
                        }
                        catch
                        {
                            snapshotOk = false;
                        }

                        if (!snapshotOk)
                        {
                            TryDeleteFileQuiet(preRestoreBak);
                            SafeCopyFile(currentDbPath, preRestoreBak);
                        }

                        preRestoreBakCreated = File.Exists(preRestoreBak);
                    }
                    catch (Exception ex)
                    {
                        error = "Không thể tạo bản sao an toàn trước khi khôi phục: " + ex.Message;
                        return false;
                    }
                }

                // 2. Đóng kết nối đang hoạt động và giải phóng hoàn toàn Connection Pool của SQLite
                CloseActiveConnectionsAndClearPools();
                Thread.Sleep(100);

                // 3. Ghi đè file database chính an toàn trước ghi đồng thời
                bool replaced = TryReplaceDatabaseFileExclusive(backupFilePath, currentDbPath, out string replaceError);
                if (!replaced)
                {
                    // Fallback ACID qua SQLite Online Backup API nếu file đang bị writer giữ handle nhưng có thể chiếm khóa giao dịch
                    try
                    {
                        replaced = TryOnlineBackupApi(backupFilePath, currentDbPath, 5000, 5000);
                    }
                    catch (Exception onlineEx)
                    {
                        replaceError = onlineEx.Message;
                        replaced = false;
                    }
                }

                if (!replaced)
                {
                    if (preRestoreBakCreated)
                    {
                        TryRollbackFromBak(preRestoreBak, currentDbPath);
                    }
                    error = "Không thể chiếm quyền ghi để khôi phục database an toàn (có thể đang bị ghi đồng thời): " + replaceError;
                    return false;
                }

                // 4. Kiểm tra tính toàn vẹn (PRAGMA integrity_check == "ok") của file vừa khôi phục
                CloseActiveConnectionsAndClearPools();
                if (!VerifySqliteIntegrityInternal(currentDbPath, allowReadWriteFallback: true, out string postRestoreError))
                {
                    if (preRestoreBakCreated)
                    {
                        TryRollbackFromBak(preRestoreBak, currentDbPath);
                    }
                    error = "Cơ sở dữ liệu sau khôi phục không vượt qua kiểm tra toàn vẹn SQLite: " + postRestoreError;
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                if (preRestoreBakCreated)
                {
                    TryRollbackFromBak(preRestoreBak, currentDbPath);
                }

                error = "Lỗi trong quá trình khôi phục database: " + ex.Message;
                return false;
            }
        }
    }

    /// <summary>
    /// Kiểm tra bản backup gần nhất trong database/backup.
    /// Nếu chưa có bản nào hoặc bản gần nhất đã tạo cách đây hơn 12 tiếng -> tự động tạo 1 bản backup nền trong Task.Run.
    /// </summary>
    public static void AutoBackupOnStartup()
    {
        try
        {
            Task.Run(() =>
            {
                try
                {
                    // Chờ 3 giây sau khi ứng dụng khởi động để giao diện và kết nối sẵn sàng
                    Thread.Sleep(3000);

                    var backups = GetBackupList();
                    bool shouldBackup = false;

                    if (backups == null || backups.Count == 0)
                    {
                        shouldBackup = true;
                    }
                    else
                    {
                        var newest = backups[0];
                        if (DateTime.Now - newest.LastWriteTime > TimeSpan.FromHours(12))
                        {
                            shouldBackup = true;
                        }
                    }

                    if (shouldBackup)
                    {
                        CreateBackup("startup_auto");
                    }
                }
                catch
                {
                    // Lỗi ngầm trong luồng không làm ảnh hưởng giao diện chính
                }
            });
        }
        catch
        {
        }
    }

    /// <summary>
    /// Gửi lệnh PRAGMA wal_checkpoint(TRUNCATE) để flush toàn bộ các trang WAL về file chính và thu gọn WAL file.
    /// </summary>
    private static void CheckpointWalPassive(string dbPath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(BaseDirectoryOverride) &&
                ConnectorAccounts.connectorAccounts_0 != null &&
                ConnectorAccounts.connectorAccounts_0.sqliteConnection_0 != null &&
                ConnectorAccounts.connectorAccounts_0.sqliteConnection_0.State == ConnectionState.Open)
            {
                ConnectorAccounts.ConnectorAccounts_0.method_2("PRAGMA wal_checkpoint(PASSIVE);");
                return;
            }

            string connStr = $"Data Source={dbPath};Version=3;Journal Mode=WAL;Pooling=False;BusyTimeout=15000;";
            using (var conn = new SQLiteConnection(connStr))
            {
                conn.Open();
                using (var cmd = new SQLiteCommand("PRAGMA wal_checkpoint(PASSIVE);", conn))
                {
                    cmd.ExecuteNonQuery();
                }
            }
        }
        catch
        {
            // Bỏ qua lỗi checkpoint, tiếp tục sao chép file
        }
    }

    /// <summary>
    /// Sao chép file an toàn sử dụng FileStream với cờ FileShare.ReadWrite khi đọc, FileShare.None khi ghi và vòng lặp retry.
    /// </summary>
    private static void SafeCopyFile(string sourcePath, string destPath)
    {
        const int maxRetries = 5;
        for (int attempt = 1; attempt <= maxRetries; attempt++)
        {
            try
            {
                using (var src = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var dst = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    src.CopyTo(dst);
                    dst.Flush(true);
                }
                return;
            }
            catch (IOException) when (attempt < maxRetries)
            {
                Thread.Sleep(250 * attempt);
            }
        }
    }
}
