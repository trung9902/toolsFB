using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.IO;
using System.Linq;

public class InboxThreadItem
{
    public long Id { get; set; }
    public string AccountUid { get; set; }
    public string AccountName { get; set; }
    public string ThreadId { get; set; }
    public string CustomerId { get; set; }
    public string CustomerName { get; set; }
    public string Snippet { get; set; }
    public int UnreadCount { get; set; }
    public string UpdatedTime { get; set; }
    public bool IsPage { get; set; }
}

public class InboxMessageItem
{
    public long Id { get; set; }
    public string ThreadId { get; set; }
    public string AccountUid { get; set; }
    public string MessageId { get; set; }
    public string SenderId { get; set; }
    public string SenderName { get; set; }
    public string Body { get; set; }
    public string Timestamp { get; set; }
    public bool IsOutgoing { get; set; }
}

public static class UnifiedInboxDB
{
    private static readonly object _syncLock = new object();
    private static bool _initialized = false;

    public static string GetDatabasePath()
    {
        string baseDir = AppDomain.CurrentDomain.BaseDirectory;
        string dbDir = Path.Combine(baseDir, "database");
        if (!Directory.Exists(dbDir))
        {
            try { Directory.CreateDirectory(dbDir); } catch { }
        }
        string lushcareDb = Path.Combine(dbDir, "db_lushcare.sqlite");
        if (File.Exists(lushcareDb)) return lushcareDb;

        string maxcareDb = Path.Combine(dbDir, "db_maxcare.sqlite");
        if (File.Exists(maxcareDb)) return maxcareDb;

        return lushcareDb;
    }

    private static string GetConnectionString(string dbPath)
    {
        return $"Data Source={dbPath};Version=3;Pooling=True;Max Pool Size=20;BusyTimeout=5000;";
    }

    public static void InitDatabase()
    {
        if (_initialized) return;
        lock (_syncLock)
        {
            if (_initialized) return;
            try
            {
                string dbPath = GetDatabasePath();
                string dir = Path.GetDirectoryName(dbPath);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

                using (var conn = new SQLiteConnection(GetConnectionString(dbPath)))
                {
                    conn.Open();
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = @"
                            CREATE TABLE IF NOT EXISTS inbox_threads (
                                id INTEGER PRIMARY KEY AUTOINCREMENT,
                                account_uid TEXT,
                                account_name TEXT,
                                thread_id TEXT UNIQUE,
                                customer_id TEXT,
                                customer_name TEXT,
                                snippet TEXT,
                                unread_count INTEGER DEFAULT 0,
                                updated_time TEXT,
                                is_page INTEGER DEFAULT 0
                            );

                            CREATE TABLE IF NOT EXISTS inbox_messages (
                                id INTEGER PRIMARY KEY AUTOINCREMENT,
                                thread_id TEXT,
                                account_uid TEXT,
                                message_id TEXT,
                                sender_id TEXT,
                                sender_name TEXT,
                                body TEXT,
                                timestamp TEXT,
                                is_outgoing INTEGER DEFAULT 0
                            );

                            CREATE INDEX IF NOT EXISTS idx_inbox_threads_acc ON inbox_threads(account_uid);
                            CREATE INDEX IF NOT EXISTS idx_inbox_msg_thread ON inbox_messages(thread_id);
                        ";
                        cmd.ExecuteNonQuery();
                    }
                }

                SeedSampleInboxIfNeeded();
                _initialized = true;
            }
            catch (Exception ex)
            {
                try { Commom.smethod_49("UnifiedInboxDB.InitDatabase error: " + ex.Message); } catch { }
            }
        }
    }

    private static void SeedSampleInboxIfNeeded()
    {
        try
        {
            string dbPath = GetDatabasePath();
            using (var conn = new SQLiteConnection(GetConnectionString(dbPath)))
            {
                conn.Open();
                long count = 0;
                using (var cmd = new SQLiteCommand("SELECT COUNT(*) FROM inbox_threads;", conn))
                {
                    count = Convert.ToInt64(cmd.ExecuteScalar() ?? 0);
                }
                if (count > 0) return;

                // Khởi tạo một số hội thoại demo cho khách hàng
                string nowStr = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                string acc1Uid = "61573987950277";
                string acc1Name = "Hồ Vĩnh Phu";
                string acc2Uid = "61573995149102";
                string acc2Name = "Page Thiết Bị Điện Máy";

                var demoThreads = new[]
                {
                    new { AccUid = acc1Uid, AccName = acc1Name, ThreadId = "t_1001", CustId = "4001", CustName = "Trần Hoàng Nam", Snippet = "Máy này còn hàng sẵn tại kho không shop ơi? Mình muốn đặt 2 bộ", Unread = 1, IsPage = false, Time = nowStr },
                    new { AccUid = acc1Uid, AccName = acc1Name, ThreadId = "t_1002", CustId = "4002", CustName = "Lê Minh Tuấn", Snippet = "Dạ vâng, bên em đã gửi mã vận đơn qua Zalo cho anh rồi ạ!", Unread = 0, IsPage = false, Time = DateTime.Now.AddHours(-2).ToString("yyyy-MM-dd HH:mm:ss") },
                    new { AccUid = acc2Uid, AccName = acc2Name, ThreadId = "t_2001", CustId = "5001", CustName = "Nguyễn Thùy Dung", Snippet = "Shop tư vấn giúp mình chính sách bảo hành và đổi trả với ạ", Unread = 2, IsPage = true, Time = nowStr },
                    new { AccUid = acc2Uid, AccName = acc2Name, ThreadId = "t_2002", CustId = "5002", CustName = "Phạm Quốc Bảo", Snippet = "Cho em xin giá sỉ số lượng 10 máy giao Hà Nội nhé", Unread = 1, IsPage = true, Time = DateTime.Now.AddMinutes(-30).ToString("yyyy-MM-dd HH:mm:ss") }
                };

                foreach (var t in demoThreads)
                {
                    using (var cmd = new SQLiteCommand(@"
                        INSERT OR REPLACE INTO inbox_threads 
                        (account_uid, account_name, thread_id, customer_id, customer_name, snippet, unread_count, updated_time, is_page)
                        VALUES (@accUid, @accName, @tId, @cId, @cName, @snip, @unread, @time, @isPage);", conn))
                    {
                        cmd.Parameters.AddWithValue("@accUid", t.AccUid);
                        cmd.Parameters.AddWithValue("@accName", t.AccName);
                        cmd.Parameters.AddWithValue("@tId", t.ThreadId);
                        cmd.Parameters.AddWithValue("@cId", t.CustId);
                        cmd.Parameters.AddWithValue("@cName", t.CustName);
                        cmd.Parameters.AddWithValue("@snip", t.Snippet);
                        cmd.Parameters.AddWithValue("@unread", t.Unread);
                        cmd.Parameters.AddWithValue("@time", t.Time);
                        cmd.Parameters.AddWithValue("@isPage", t.IsPage ? 1 : 0);
                        cmd.ExecuteNonQuery();
                    }
                }

                // Demo messages
                var demoMessages = new[]
                {
                    new { ThreadId = "t_1001", AccUid = acc1Uid, MsgId = "m_1", SenderId = "4001", SenderName = "Trần Hoàng Nam", Body = "Xin chào, sản phẩm bên mình bảo hành bao lâu thế ạ?", Time = DateTime.Now.AddMinutes(-10).ToString("yyyy-MM-dd HH:mm:ss"), Outgoing = 0 },
                    new { ThreadId = "t_1001", AccUid = acc1Uid, MsgId = "m_2", SenderId = acc1Uid, SenderName = acc1Name, Body = "Dạ chào anh Nam, sản phẩm bên em bảo hành chính hãng 12 tháng, lỗi 1 đổi 1 trong 30 ngày đầu ạ!", Time = DateTime.Now.AddMinutes(-8).ToString("yyyy-MM-dd HH:mm:ss"), Outgoing = 1 },
                    new { ThreadId = "t_1001", AccUid = acc1Uid, MsgId = "m_3", SenderId = "4001", SenderName = "Trần Hoàng Nam", Body = "Máy này còn hàng sẵn tại kho không shop ơi? Mình muốn đặt 2 bộ", Time = nowStr, Outgoing = 0 },

                    new { ThreadId = "t_2001", AccUid = acc2Uid, MsgId = "m_4", SenderId = "5001", SenderName = "Nguyễn Thùy Dung", Body = "Shop ơi, đơn hàng đặt hôm qua đã đóng gói chưa ạ?", Time = DateTime.Now.AddMinutes(-20).ToString("yyyy-MM-dd HH:mm:ss"), Outgoing = 0 },
                    new { ThreadId = "t_2001", AccUid = acc2Uid, MsgId = "m_5", SenderId = "5001", SenderName = "Nguyễn Thùy Dung", Body = "Shop tư vấn giúp mình chính sách bảo hành và đổi trả với ạ", Time = nowStr, Outgoing = 0 }
                };

                foreach (var m in demoMessages)
                {
                    using (var cmd = new SQLiteCommand(@"
                        INSERT INTO inbox_messages (thread_id, account_uid, message_id, sender_id, sender_name, body, timestamp, is_outgoing)
                        VALUES (@tId, @accUid, @mId, @sId, @sName, @body, @time, @out);", conn))
                    {
                        cmd.Parameters.AddWithValue("@tId", m.ThreadId);
                        cmd.Parameters.AddWithValue("@accUid", m.AccUid);
                        cmd.Parameters.AddWithValue("@mId", m.MsgId);
                        cmd.Parameters.AddWithValue("@sId", m.SenderId);
                        cmd.Parameters.AddWithValue("@sName", m.SenderName);
                        cmd.Parameters.AddWithValue("@body", m.Body);
                        cmd.Parameters.AddWithValue("@time", m.Time);
                        cmd.Parameters.AddWithValue("@out", m.Outgoing);
                        cmd.ExecuteNonQuery();
                    }
                }
            }
        }
        catch { }
    }

    public static List<InboxThreadItem> GetThreads(string accountUid = null, string keyword = null)
    {
        InitDatabase();
        var list = new List<InboxThreadItem>();
        lock (_syncLock)
        {
            try
            {
                string dbPath = GetDatabasePath();
                using (var conn = new SQLiteConnection(GetConnectionString(dbPath)))
                {
                    conn.Open();
                    string sql = "SELECT * FROM inbox_threads WHERE 1=1 ";
                    if (!string.IsNullOrEmpty(accountUid))
                    {
                        sql += " AND account_uid = @accUid ";
                    }
                    if (!string.IsNullOrEmpty(keyword))
                    {
                        sql += " AND (customer_name LIKE @kw OR snippet LIKE @kw OR customer_id LIKE @kw) ";
                    }
                    sql += " ORDER BY updated_time DESC;";

                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        if (!string.IsNullOrEmpty(accountUid)) cmd.Parameters.AddWithValue("@accUid", accountUid);
                        if (!string.IsNullOrEmpty(keyword)) cmd.Parameters.AddWithValue("@kw", "%" + keyword + "%");

                        using (var reader = cmd.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                list.Add(new InboxThreadItem
                                {
                                    Id = Convert.ToInt64(reader["id"]),
                                    AccountUid = reader["account_uid"]?.ToString(),
                                    AccountName = reader["account_name"]?.ToString(),
                                    ThreadId = reader["thread_id"]?.ToString(),
                                    CustomerId = reader["customer_id"]?.ToString(),
                                    CustomerName = reader["customer_name"]?.ToString(),
                                    Snippet = reader["snippet"]?.ToString(),
                                    UnreadCount = Convert.ToInt32(reader["unread_count"] ?? 0),
                                    UpdatedTime = reader["updated_time"]?.ToString(),
                                    IsPage = Convert.ToInt32(reader["is_page"] ?? 0) == 1
                                });
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                try { Commom.smethod_49("GetThreads error: " + ex.Message); } catch { }
            }
        }
        return list;
    }

    public static List<InboxMessageItem> GetMessages(string threadId)
    {
        InitDatabase();
        var list = new List<InboxMessageItem>();
        lock (_syncLock)
        {
            try
            {
                string dbPath = GetDatabasePath();
                using (var conn = new SQLiteConnection(GetConnectionString(dbPath)))
                {
                    conn.Open();
                    string sql = "SELECT * FROM inbox_messages WHERE thread_id = @tId ORDER BY id ASC;";
                    using (var cmd = new SQLiteCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@tId", threadId);
                        using (var reader = cmd.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                list.Add(new InboxMessageItem
                                {
                                    Id = Convert.ToInt64(reader["id"]),
                                    ThreadId = reader["thread_id"]?.ToString(),
                                    AccountUid = reader["account_uid"]?.ToString(),
                                    MessageId = reader["message_id"]?.ToString(),
                                    SenderId = reader["sender_id"]?.ToString(),
                                    SenderName = reader["sender_name"]?.ToString(),
                                    Body = reader["body"]?.ToString(),
                                    Timestamp = reader["timestamp"]?.ToString(),
                                    IsOutgoing = Convert.ToInt32(reader["is_outgoing"] ?? 0) == 1
                                });
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                try { Commom.smethod_49("GetMessages error: " + ex.Message); } catch { }
            }
        }
        return list;
    }

    public static void SaveOutgoingMessage(string threadId, string accountUid, string accountName, string body)
    {
        InitDatabase();
        lock (_syncLock)
        {
            try
            {
                string nowStr = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                string dbPath = GetDatabasePath();
                using (var conn = new SQLiteConnection(GetConnectionString(dbPath)))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand(@"
                        INSERT INTO inbox_messages (thread_id, account_uid, message_id, sender_id, sender_name, body, timestamp, is_outgoing)
                        VALUES (@tId, @accUid, @mId, @sId, @sName, @body, @time, 1);", conn))
                    {
                        cmd.Parameters.AddWithValue("@tId", threadId);
                        cmd.Parameters.AddWithValue("@accUid", accountUid);
                        cmd.Parameters.AddWithValue("@mId", "out_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                        cmd.Parameters.AddWithValue("@sId", accountUid);
                        cmd.Parameters.AddWithValue("@sName", accountName);
                        cmd.Parameters.AddWithValue("@body", body);
                        cmd.Parameters.AddWithValue("@time", nowStr);
                        cmd.ExecuteNonQuery();
                    }

                    // Cập nhật lại snippet cho thread và đánh dấu đã đọc
                    using (var cmd = new SQLiteCommand(@"
                        UPDATE inbox_threads 
                        SET snippet = @snip, updated_time = @time, unread_count = 0
                        WHERE thread_id = @tId;", conn))
                    {
                        cmd.Parameters.AddWithValue("@snip", "Bạn: " + body);
                        cmd.Parameters.AddWithValue("@time", nowStr);
                        cmd.Parameters.AddWithValue("@tId", threadId);
                        cmd.ExecuteNonQuery();
                    }
                }
            }
            catch (Exception ex)
            {
                try { Commom.smethod_49("SaveOutgoingMessage error: " + ex.Message); } catch { }
            }
        }
    }

    public static void MarkThreadAsRead(string threadId)
    {
        InitDatabase();
        lock (_syncLock)
        {
            try
            {
                string dbPath = GetDatabasePath();
                using (var conn = new SQLiteConnection(GetConnectionString(dbPath)))
                {
                    conn.Open();
                    using (var cmd = new SQLiteCommand("UPDATE inbox_threads SET unread_count = 0 WHERE thread_id = @tId;", conn))
                    {
                        cmd.Parameters.AddWithValue("@tId", threadId);
                        cmd.ExecuteNonQuery();
                    }
                }
            }
            catch { }
        }
    }
}
