using System;
using System.IO;
using LushCare.Tests.Fixtures;

namespace LushCare.Tests
{
    public class TestFixturesVerification
    {
        static int passed = 0;
        static int failed = 0;

        static void Assert(bool condition, string testName, string detail = "")
        {
            if (condition)
            {
                Console.ForegroundColor = ConsoleColor.Green;
                Console.Write("  [PASS] ");
                Console.ResetColor();
                Console.WriteLine($"{testName} {detail}");
                passed++;
            }
            else
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.Write("  [FAIL] ");
                Console.ResetColor();
                Console.WriteLine($"{testName} {detail}");
                failed++;
            }
        }

        public static int Main(string[] args)
        {
            Console.WriteLine("==========================================================");
            Console.WriteLine("   GATE 0.4 TEST FIXTURES VERIFICATION (ISOLATION CHECK)  ");
            Console.WriteLine("==========================================================\n");

            TestDatabaseFixture();
            TestFileSystemFixture();
            TestClockFixture();
            TestLoggerFixture();

            Console.WriteLine($"\n--- SUMMARY: {passed} PASSED | {failed} FAILED ---");
            return failed == 0 ? 0 : 1;
        }

        static void TestDatabaseFixture()
        {
            Console.WriteLine("--- 1. VERIFY TEMP DATABASE FIXTURE ---");
            string createdDbPath = null;
            using (var dbFixture = new TempDatabaseFixture("test_run.sqlite"))
            {
                createdDbPath = dbFixture.DatabasePath;
                Assert(File.Exists(createdDbPath), "Database file created inside Temp directory");
                Assert(!createdDbPath.Contains("toolsFB\\db_maxcare.sqlite"), "Database is strictly isolated from production DB");
                Assert(dbFixture.VerifyIntegrity(), "Database passes integrity verification");

                dbFixture.CreateMockAccountsTable();
                dbFixture.InsertMockAccount("10008899", "secretPass");
                Assert(File.ReadAllText(createdDbPath).Contains("10008899"), "Mock record successfully inserted");
            }

            // Check cleanup on dispose
            Assert(!File.Exists(createdDbPath), "Database file cleaned up automatically upon Dispose()");
            Console.WriteLine();
        }

        static void TestFileSystemFixture()
        {
            Console.WriteLine("--- 2. VERIFY TEMP FILESYSTEM FIXTURE ---");
            string createdRoot = null;
            using (var fs = new TempFileSystemFixture())
            {
                createdRoot = fs.RootPath;
                Assert(Directory.Exists(createdRoot), "Temp filesystem root created");
                Assert(!createdRoot.StartsWith(AppDomain.CurrentDomain.BaseDirectory), "Sandbox is strictly outside repository root");

                string filePath = fs.CreateFile("sub\\test.txt", "Hello Gate 0");
                Assert(File.Exists(filePath), "Nested file created successfully");
                Assert(fs.Exists("sub\\test.txt"), "Exists helper resolves correctly");
            }

            Assert(!Directory.Exists(createdRoot), "Filesystem sandbox cleanly deleted upon Dispose()");
            Console.WriteLine();
        }

        static void TestClockFixture()
        {
            Console.WriteLine("--- 3. VERIFY TEST CLOCK FIXTURE ---");
            var initial = new DateTime(2026, 11, 29, 9, 0, 0, DateTimeKind.Utc);
            var clock = new TestClockFixture(initial);

            Assert(clock.UtcNow == initial, "Clock initialized to specified deterministic time");
            clock.AdvanceSeconds(30);
            Assert((clock.UtcNow - initial).TotalSeconds == 30, "Clock advances accurately by 30 seconds (TOTP step)");

            clock.Advance(TimeSpan.FromMinutes(10));
            Assert((clock.UtcNow - initial).TotalMinutes == 10.5, "Clock advances accurately by TimeSpan");

            clock.Reset();
            Assert(clock.UtcNow == initial, "Clock resets back to initial baseline");
            Console.WriteLine();
        }

        static void TestLoggerFixture()
        {
            Console.WriteLine("--- 4. VERIFY TEST LOGGER FIXTURE (REDACTION & IN-MEMORY) ---");
            var logger = new TestLoggerFixture();

            logger.Info("User logged in successfully");
            Assert(logger.HasMessageContaining("User logged in"), "In-memory logger records info message");

            // Test redaction of Facebook session token
            logger.Warn("Session dump: c_user=10001; xs=2:sample_secret_token:123; fr=0abc;");
            var entries = logger.Entries;
            var warnEntry = entries[entries.Count - 1];
            Assert(warnEntry.Message.Contains("xs=[REDACTED]"), "Session cookie 'xs' is automatically redacted");
            Assert(!warnEntry.Message.Contains("sample_secret_token"), "Sensitive token secret never appears in logs");

            // Test redaction of password
            logger.Error("Failed request with password: mySecretPassword123");
            var errEntry = logger.Entries[logger.Entries.Count - 1];
            Assert(errEntry.Message.Contains("password: [REDACTED]"), "Password parameter is automatically redacted");
            Assert(!errEntry.Message.Contains("mySecretPassword123"), "Plaintext password never leaked to logs");

            Console.WriteLine();
        }
    }
}
