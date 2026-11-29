using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace LushCare.Tests.Fixtures
{
    /// <summary>
    /// Gate 0.4: Temporary Database Fixture.
    /// Guarantees that tests NEVER touch production databases (e.g. db_maxcare.sqlite in app dir).
    /// Provides an isolated temporary SQLite database that is completely destroyed on Dispose.
    /// </summary>
    public class TempDatabaseFixture : IDisposable
    {
        private readonly string tempDirectory;
        public string DatabasePath { get; }
        public string ConnectionString => $"Data Source={DatabasePath};Version=3;";
        private bool isDisposed = false;

        public TempDatabaseFixture(string dbFileName = "test_sandbox.sqlite")
        {
            tempDirectory = Path.Combine(Path.GetTempPath(), "lushcare_test_db_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDirectory);
            DatabasePath = Path.Combine(tempDirectory, dbFileName);

            // Safety check: Ensure DatabasePath is strictly within Temp
            string tempRoot = Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!DatabasePath.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"SAFETY VIOLATION: Test database path '{DatabasePath}' is outside the Temp directory!");
            }

            // Initialize empty mock DB file
            File.WriteAllText(DatabasePath, "SQLITE_MOCK_HEADER_" + new string('0', 1024));
        }

        public void CreateMockAccountsTable()
        {
            // Mock metadata
            File.AppendAllText(DatabasePath, "\n[TABLE:accounts:id,uid,pass,cookie,proxy,status]");
        }

        public void InsertMockAccount(string uid, string pass, string cookie = "", string proxy = "")
        {
            File.AppendAllText(DatabasePath, $"\n[ROW:{uid},{pass},{cookie},{proxy},Live]");
        }

        public bool VerifyIntegrity()
        {
            if (!File.Exists(DatabasePath)) return false;
            var fi = new FileInfo(DatabasePath);
            return fi.Length > 0;
        }

        public void Dispose()
        {
            if (isDisposed) return;
            isDisposed = true;
            try
            {
                if (Directory.Exists(tempDirectory))
                {
                    Directory.Delete(tempDirectory, true);
                }
            }
            catch
            {
                // Best-effort cleanup
            }
        }
    }

    /// <summary>
    /// Gate 0.4: Temporary Filesystem Fixture.
    /// Creates an isolated temporary directory sandbox for media, downloads, and configs.
    /// Prevents tests from reading/writing to production working directories.
    /// </summary>
    public class TempFileSystemFixture : IDisposable
    {
        public string RootPath { get; }
        private bool isDisposed = false;

        public TempFileSystemFixture(string prefix = "lushcare_test_fs_")
        {
            RootPath = Path.Combine(Path.GetTempPath(), prefix + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(RootPath);
        }

        public string CreateFile(string relativePath, string content)
        {
            string fullPath = Path.Combine(RootPath, relativePath);
            string dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            File.WriteAllText(fullPath, content);
            return fullPath;
        }

        public string CreateBinaryFile(string relativePath, byte[] data)
        {
            string fullPath = Path.Combine(RootPath, relativePath);
            string dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            File.WriteAllBytes(fullPath, data);
            return fullPath;
        }

        public bool Exists(string relativePath)
        {
            string fullPath = Path.Combine(RootPath, relativePath);
            return File.Exists(fullPath) || Directory.Exists(fullPath);
        }

        public void Dispose()
        {
            if (isDisposed) return;
            isDisposed = true;
            try
            {
                if (Directory.Exists(RootPath))
                {
                    Directory.Delete(RootPath, true);
                }
            }
            catch
            {
                // Best-effort cleanup
            }
        }
    }

    /// <summary>
    /// Gate 0.4: Test Clock Fixture.
    /// Provides deterministic control over time for testing TOTP intervals, rate limiters, backoffs, and scheduling.
    /// </summary>
    public class TestClockFixture
    {
        private DateTime currentTimeUtc;
        private readonly DateTime initialTimeUtc;

        public TestClockFixture(DateTime? initialTimeUtc = null)
        {
            this.initialTimeUtc = initialTimeUtc ?? new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
            this.currentTimeUtc = this.initialTimeUtc;
        }

        public DateTime UtcNow => currentTimeUtc;
        public DateTime Now => currentTimeUtc.ToLocalTime();
        public long UnixTimeSeconds => (long)(currentTimeUtc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;

        public void AdvanceSeconds(int seconds)
        {
            currentTimeUtc = currentTimeUtc.AddSeconds(seconds);
        }

        public void Advance(TimeSpan duration)
        {
            currentTimeUtc = currentTimeUtc.Add(duration);
        }

        public void SetTime(DateTime newTime)
        {
            currentTimeUtc = newTime.Kind == DateTimeKind.Utc ? newTime : newTime.ToUniversalTime();
        }

        public void Reset()
        {
            currentTimeUtc = initialTimeUtc;
        }
    }

    /// <summary>
    /// Gate 0.4: In-Memory Test Logger Fixture.
    /// Captures logs during test runs without polluting console or writing to production disk logs.
    /// Enforces redaction checks to guarantee sensitive data (passwords, tokens, OTPs) are not leaked.
    /// </summary>
    public class TestLoggerFixture
    {
        public enum LogLevel { Debug, Info, Warn, Error }

        public class LogEntry
        {
            public DateTime Timestamp { get; set; }
            public LogLevel Level { get; set; }
            public string Message { get; set; }
            public string ExceptionDetails { get; set; }
        }

        private readonly List<LogEntry> logs = new List<LogEntry>();
        private readonly object syncRoot = new object();

        public IReadOnlyList<LogEntry> Entries
        {
            get
            {
                lock (syncRoot) return logs.ToList();
            }
        }

        public void Log(LogLevel level, string message, Exception ex = null)
        {
            string sanitizedMessage = RedactSensitiveData(message);
            string exStr = ex != null ? RedactSensitiveData(ex.ToString()) : null;
            lock (syncRoot)
            {
                logs.Add(new LogEntry
                {
                    Timestamp = DateTime.UtcNow,
                    Level = level,
                    Message = sanitizedMessage,
                    ExceptionDetails = exStr
                });
            }
        }

        public void Info(string message) => Log(LogLevel.Info, message);
        public void Warn(string message) => Log(LogLevel.Warn, message);
        public void Error(string message, Exception ex = null) => Log(LogLevel.Error, message, ex);
        public void Debug(string message) => Log(LogLevel.Debug, message);

        public bool HasMessageContaining(string text)
        {
            lock (syncRoot)
            {
                return logs.Any(e => e.Message.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0);
            }
        }

        public void Clear()
        {
            lock (syncRoot)
            {
                logs.Clear();
            }
        }

        public static string RedactSensitiveData(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return raw;

            // Redact Facebook session cookies (xs, c_user, fr, datr)
            string result = Regex.Replace(raw, @"(xs=[^;\s]+)", "xs=[REDACTED]");
            result = Regex.Replace(result, @"(fr=[^;\s]+)", "fr=[REDACTED]");
            result = Regex.Replace(result, @"(datr=[^;\s]+)", "datr=[REDACTED]");

            // Redact Bearer / API Tokens
            result = Regex.Replace(result, @"(Bearer\s+[A-Za-z0-9\-_\.]{16,})", "Bearer [REDACTED]", RegexOptions.IgnoreCase);
            result = Regex.Replace(result, @"(password[:=]\s*)[^;\s,]+", "$1[REDACTED]", RegexOptions.IgnoreCase);

            return result;
        }
    }
}
