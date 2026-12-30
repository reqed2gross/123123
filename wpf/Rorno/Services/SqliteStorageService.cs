using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.IO;
using Rorno.Models;

namespace Rorno.Services
{
    public class SqliteStorageService : IDisposable
    {
        private readonly string _connectionString;
        private readonly object _syncLock = new object();

        public string DatabasePath { get; private set; }

        public SqliteStorageService(string databasePath)
        {
            DatabasePath = databasePath;
            string dir = Path.GetDirectoryName(databasePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            _connectionString = "Data Source=" + databasePath + ";Version=3;Journal Mode=WAL;";
        }

        private const int CurrentSchemaVersion = 3;

        public void Initialize()
        {
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    EnsureBaselineTables(conn);
                    // Always ensure extended tables exist even if an older DB already had user_version >= 2
                    EnsureExtendedTables(conn);

                    int version = GetUserVersion(conn);
                    if (version < CurrentSchemaVersion)
                    {
                        using (SQLiteTransaction tx = conn.BeginTransaction())
                        {
                            if (version < 3)
                            {
                                ExecuteNonQuery(conn, tx,
                                    "INSERT OR IGNORE INTO post_views (PostId, ViewedAt, ViewCount, WatchSeconds) " +
                                    "SELECT Id, ViewedUtc, 1, 0 FROM ViewedIds;");
                                ExecuteNonQuery(conn, tx,
                                    "INSERT OR IGNORE INTO watch_progress (PostId, PositionSeconds, DurationSeconds, UpdatedAt) " +
                                    "SELECT Id, PositionSeconds, 0, UpdatedUtc FROM VideoPositions;");
                                SeedDefaultTagAliases(conn, tx);
                            }

                            SetUserVersion(conn, tx, CurrentSchemaVersion);
                            tx.Commit();
                        }
                    }
                }
            }
        }

        private static void ExecuteNonQuery(SQLiteConnection conn, SQLiteTransaction tx, string sql)
        {
            using (SQLiteCommand cmd = new SQLiteCommand(sql, conn, tx))
            {
                cmd.ExecuteNonQuery();
            }
        }

        private static void EnsureExtendedTables(SQLiteConnection conn)
        {
            using (SQLiteTransaction tx = conn.BeginTransaction())
            {
                ExecuteNonQuery(conn, tx, @"
CREATE TABLE IF NOT EXISTS PinnedPosts (
    Id INTEGER PRIMARY KEY,
    Owner TEXT NOT NULL,
    Tags TEXT NOT NULL,
    PreviewUrl TEXT NOT NULL,
    FileUrl TEXT NOT NULL,
    LocalPath TEXT NOT NULL,
    Rating TEXT NOT NULL,
    Width INTEGER NOT NULL,
    Height INTEGER NOT NULL,
    Score INTEGER NOT NULL,
    IsVideo INTEGER NOT NULL,
    CreatedAtText TEXT NOT NULL,
    FileSizeBytes INTEGER NOT NULL,
    IsPinned INTEGER NOT NULL DEFAULT 1,
    PinnedUtc TEXT NOT NULL
);");
                ExecuteNonQuery(conn, tx,
                    "CREATE INDEX IF NOT EXISTS IX_PinnedPosts_PinnedUtc ON PinnedPosts (PinnedUtc DESC);");

                ExecuteNonQuery(conn, tx, @"
CREATE TABLE IF NOT EXISTS post_views (
    PostId INTEGER PRIMARY KEY,
    ViewedAt TEXT NOT NULL,
    ViewCount INTEGER NOT NULL DEFAULT 1,
    WatchSeconds REAL NOT NULL DEFAULT 0
);");

                ExecuteNonQuery(conn, tx, @"
CREATE TABLE IF NOT EXISTS watch_progress (
    PostId INTEGER PRIMARY KEY,
    PositionSeconds REAL NOT NULL DEFAULT 0,
    DurationSeconds REAL NOT NULL DEFAULT 0,
    UpdatedAt TEXT NOT NULL
);");

                ExecuteNonQuery(conn, tx, @"
CREATE TABLE IF NOT EXISTS watch_queue (
    PostId INTEGER PRIMARY KEY,
    Position INTEGER NOT NULL,
    Owner TEXT NOT NULL,
    Tags TEXT NOT NULL,
    PreviewUrl TEXT NOT NULL,
    FileUrl TEXT NOT NULL,
    LocalPath TEXT NOT NULL,
    Rating TEXT NOT NULL,
    Width INTEGER NOT NULL,
    Height INTEGER NOT NULL,
    Score INTEGER NOT NULL,
    IsVideo INTEGER NOT NULL,
    CreatedAtText TEXT NOT NULL,
    FileSizeBytes INTEGER NOT NULL,
    AddedUtc TEXT NOT NULL
);");
                ExecuteNonQuery(conn, tx,
                    "CREATE INDEX IF NOT EXISTS IX_watch_queue_Position ON watch_queue (Position ASC);");

                ExecuteNonQuery(conn, tx, @"
CREATE TABLE IF NOT EXISTS tag_aliases (
    Alias TEXT PRIMARY KEY,
    Canonical TEXT NOT NULL
);");

                ExecuteNonQuery(conn, tx, @"
CREATE TABLE IF NOT EXISTS post_notes (
    PostId INTEGER PRIMARY KEY,
    Text TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL
);");

                ExecuteNonQuery(conn, tx, @"
CREATE TABLE IF NOT EXISTS tag_usage (
    Tag TEXT PRIMARY KEY,
    UseCount INTEGER NOT NULL DEFAULT 1,
    LastUsedUtc TEXT NOT NULL
);");
                ExecuteNonQuery(conn, tx,
                    "CREATE INDEX IF NOT EXISTS IX_tag_usage_Count ON tag_usage (UseCount DESC);");

                tx.Commit();
            }
        }

        private static void SeedDefaultTagAliases(SQLiteConnection conn, SQLiteTransaction tx)
        {
            string[] defaults = new[]
            {
                "INSERT OR IGNORE INTO tag_aliases (Alias, Canonical) VALUES ('кот', 'cat');",
                "INSERT OR IGNORE INTO tag_aliases (Alias, Canonical) VALUES ('кошка', 'cat');",
                "INSERT OR IGNORE INTO tag_aliases (Alias, Canonical) VALUES ('девушка', '1girl');",
                "INSERT OR IGNORE INTO tag_aliases (Alias, Canonical) VALUES ('анимация', 'animated');",
                "INSERT OR IGNORE INTO tag_aliases (Alias, Canonical) VALUES ('видео', 'video');",
                "INSERT OR IGNORE INTO tag_aliases (Alias, Canonical) VALUES ('обои', 'wallpaper');",
                "INSERT OR IGNORE INTO tag_aliases (Alias, Canonical) VALUES ('собака', 'dog');",
                "INSERT OR IGNORE INTO tag_aliases (Alias, Canonical) VALUES ('лиса', 'fox');",
                "INSERT OR IGNORE INTO tag_aliases (Alias, Canonical) VALUES ('дракон', 'dragon');"
            };
            for (int i = 0; i < defaults.Length; i++)
            {
                ExecuteNonQuery(conn, tx, defaults[i]);
            }
        }

        private static bool IsMissingTableError(SQLiteException ex)
        {
            return ex != null &&
                   !string.IsNullOrEmpty(ex.Message) &&
                   ex.Message.IndexOf("no such table", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void EnsureBaselineTables(SQLiteConnection conn)
        {
            using (SQLiteCommand cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
CREATE TABLE IF NOT EXISTS LikedPosts (
    Id INTEGER PRIMARY KEY,
    Owner TEXT NOT NULL,
    Tags TEXT NOT NULL,
    PreviewUrl TEXT NOT NULL,
    FileUrl TEXT NOT NULL,
    Rating TEXT NOT NULL,
    Width INTEGER NOT NULL,
    Height INTEGER NOT NULL,
    Score INTEGER NOT NULL,
    IsVideo INTEGER NOT NULL,
    CreatedAtText TEXT NOT NULL,
    FileSizeBytes INTEGER NOT NULL,
    LikedUtc TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS HistoryIds (
    Id INTEGER PRIMARY KEY,
    SeenUtc TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS DownloadedPosts (
    Id INTEGER PRIMARY KEY,
    Owner TEXT NOT NULL,
    Tags TEXT NOT NULL,
    PreviewUrl TEXT NOT NULL,
    FileUrl TEXT NOT NULL,
    LocalPath TEXT NOT NULL,
    Rating TEXT NOT NULL,
    Width INTEGER NOT NULL,
    Height INTEGER NOT NULL,
    Score INTEGER NOT NULL,
    IsVideo INTEGER NOT NULL,
    CreatedAtText TEXT NOT NULL,
    FileSizeBytes INTEGER NOT NULL,
    DownloadedUtc TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS ViewedIds (
    Id INTEGER PRIMARY KEY,
    ViewedUtc TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS PostRatings (
    Id INTEGER PRIMARY KEY,
    Stars INTEGER NOT NULL,
    UpdatedUtc TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS VideoPositions (
    Id INTEGER PRIMARY KEY,
    PositionSeconds REAL NOT NULL,
    UpdatedUtc TEXT NOT NULL
);";
                cmd.ExecuteNonQuery();
            }
        }

        private static int GetUserVersion(SQLiteConnection conn)
        {
            using (SQLiteCommand cmd = new SQLiteCommand("PRAGMA user_version;", conn))
            {
                object raw = cmd.ExecuteScalar();
                if (raw == null || raw == DBNull.Value)
                {
                    return 0;
                }
                return Convert.ToInt32(raw);
            }
        }

        private static void SetUserVersion(SQLiteConnection conn, SQLiteTransaction tx, int version)
        {
            using (SQLiteCommand cmd = new SQLiteCommand("PRAGMA user_version = " + version + ";", conn, tx))
            {
                cmd.ExecuteNonQuery();
            }
        }

        public List<PostItem> GetLikedPosts()
        {
            List<PostItem> result = new List<PostItem>();
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteCommand cmd = new SQLiteCommand(
                        "SELECT Id, Owner, Tags, PreviewUrl, FileUrl, Rating, Width, Height, Score, IsVideo, CreatedAtText, FileSizeBytes FROM LikedPosts ORDER BY LikedUtc DESC;",
                        conn))
                    using (SQLiteDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            PostItem item = new PostItem
                            {
                                Id = reader.GetInt64(0),
                                Owner = reader.GetString(1),
                                Tags = reader.GetString(2),
                                PreviewUrl = reader.GetString(3),
                                FileUrl = reader.GetString(4),
                                Rating = reader.GetString(5),
                                Width = reader.GetInt32(6),
                                Height = reader.GetInt32(7),
                                Score = reader.GetInt32(8),
                                IsVideo = reader.GetInt32(9) == 1,
                                CreatedAtText = reader.GetString(10),
                                FileSizeBytes = reader.GetInt64(11),
                                IsLiked = true,
                                StatusText = "В избранном"
                            };
                            result.Add(item);
                        }
                    }
                }
            }
            return result;
        }

        public void SetLiked(PostItem post, bool isLiked)
        {
            if (post == null)
            {
                return;
            }
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteCommand cmd = conn.CreateCommand())
                    {
                        if (isLiked)
                        {
                            cmd.CommandText = @"
INSERT OR REPLACE INTO LikedPosts
(Id, Owner, Tags, PreviewUrl, FileUrl, Rating, Width, Height, Score, IsVideo, CreatedAtText, FileSizeBytes, LikedUtc)
VALUES
(@Id, @Owner, @Tags, @PreviewUrl, @FileUrl, @Rating, @Width, @Height, @Score, @IsVideo, @CreatedAtText, @FileSizeBytes, @LikedUtc);";
                            cmd.Parameters.AddWithValue("@Id", post.Id);
                            cmd.Parameters.AddWithValue("@Owner", post.Owner ?? string.Empty);
                            cmd.Parameters.AddWithValue("@Tags", post.Tags ?? string.Empty);
                            cmd.Parameters.AddWithValue("@PreviewUrl", post.PreviewUrl ?? string.Empty);
                            cmd.Parameters.AddWithValue("@FileUrl", post.FileUrl ?? string.Empty);
                            cmd.Parameters.AddWithValue("@Rating", post.Rating ?? "general");
                            cmd.Parameters.AddWithValue("@Width", post.Width);
                            cmd.Parameters.AddWithValue("@Height", post.Height);
                            cmd.Parameters.AddWithValue("@Score", post.Score);
                            cmd.Parameters.AddWithValue("@IsVideo", post.IsVideo ? 1 : 0);
                            cmd.Parameters.AddWithValue("@CreatedAtText", post.CreatedAtText ?? string.Empty);
                            cmd.Parameters.AddWithValue("@FileSizeBytes", post.FileSizeBytes);
                            cmd.Parameters.AddWithValue("@LikedUtc", DateTime.UtcNow.ToString("o"));
                        }
                        else
                        {
                            cmd.CommandText = "DELETE FROM LikedPosts WHERE Id = @Id;";
                            cmd.Parameters.AddWithValue("@Id", post.Id);
                        }
                        cmd.ExecuteNonQuery();
                    }
                }
            }
        }

        public HashSet<long> GetHistoryIds()
        {
            HashSet<long> ids = new HashSet<long>();
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteCommand cmd = new SQLiteCommand("SELECT Id FROM HistoryIds;", conn))
                    using (SQLiteDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            ids.Add(reader.GetInt64(0));
                        }
                    }
                }
            }
            return ids;
        }

        public void AddHistoryIds(IEnumerable<long> postIds)
        {
            if (postIds == null)
            {
                return;
            }
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteTransaction tx = conn.BeginTransaction())
                    using (SQLiteCommand cmd = conn.CreateCommand())
                    {
                        cmd.Transaction = tx;
                        cmd.CommandText = "INSERT OR IGNORE INTO HistoryIds (Id, SeenUtc) VALUES (@Id, @SeenUtc);";
                        SQLiteParameter idParam = cmd.Parameters.Add("@Id", System.Data.DbType.Int64);
                        SQLiteParameter utcParam = cmd.Parameters.Add("@SeenUtc", System.Data.DbType.String);
                        string now = DateTime.UtcNow.ToString("o");
                        foreach (long id in postIds)
                        {
                            idParam.Value = id;
                            utcParam.Value = now;
                            cmd.ExecuteNonQuery();
                        }
                        tx.Commit();
                    }
                }
            }
        }

        public void ClearHistoryIds()
        {
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteCommand cmd = new SQLiteCommand("DELETE FROM HistoryIds;", conn))
                    {
                        cmd.ExecuteNonQuery();
                    }
                }
            }
        }

        public HashSet<long> GetViewedIds()
        {
            HashSet<long> ids = new HashSet<long>();
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteCommand cmd = new SQLiteCommand("SELECT Id FROM ViewedIds;", conn))
                    using (SQLiteDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            ids.Add(reader.GetInt64(0));
                        }
                    }
                }
            }
            return ids;
        }

        public void MarkViewed(long postId)
        {
            if (postId <= 0)
            {
                return;
            }
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteCommand cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = "INSERT OR REPLACE INTO ViewedIds (Id, ViewedUtc) VALUES (@Id, @ViewedUtc);";
                        cmd.Parameters.AddWithValue("@Id", postId);
                        cmd.Parameters.AddWithValue("@ViewedUtc", DateTime.UtcNow.ToString("o"));
                        cmd.ExecuteNonQuery();
                    }
                }
            }
        }

        public List<PostItem> GetDownloadedPosts()
        {
            List<PostItem> result = new List<PostItem>();
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteCommand cmd = new SQLiteCommand(
                        "SELECT Id, Owner, Tags, PreviewUrl, FileUrl, LocalPath, Rating, Width, Height, Score, IsVideo, CreatedAtText, FileSizeBytes FROM DownloadedPosts ORDER BY DownloadedUtc DESC;",
                        conn))
                    using (SQLiteDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            PostItem item = new PostItem
                            {
                                Id = reader.GetInt64(0),
                                Owner = reader.GetString(1),
                                Tags = reader.GetString(2),
                                PreviewUrl = reader.GetString(3),
                                FileUrl = reader.GetString(4),
                                LocalPath = reader.GetString(5),
                                Rating = reader.GetString(6),
                                Width = reader.GetInt32(7),
                                Height = reader.GetInt32(8),
                                Score = reader.GetInt32(9),
                                IsVideo = reader.GetInt32(10) == 1,
                                CreatedAtText = reader.GetString(11),
                                FileSizeBytes = reader.GetInt64(12),
                                IsDownloaded = true,
                                StatusText = "Скачано"
                            };
                            result.Add(item);
                        }
                    }
                }
            }
            return result;
        }

        public void SaveDownloadedPost(PostItem post)
        {
            if (post == null)
            {
                return;
            }
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteCommand cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = @"
INSERT OR REPLACE INTO DownloadedPosts
(Id, Owner, Tags, PreviewUrl, FileUrl, LocalPath, Rating, Width, Height, Score, IsVideo, CreatedAtText, FileSizeBytes, DownloadedUtc)
VALUES
(@Id, @Owner, @Tags, @PreviewUrl, @FileUrl, @LocalPath, @Rating, @Width, @Height, @Score, @IsVideo, @CreatedAtText, @FileSizeBytes, @DownloadedUtc);";
                        cmd.Parameters.AddWithValue("@Id", post.Id);
                        cmd.Parameters.AddWithValue("@Owner", post.Owner ?? string.Empty);
                        cmd.Parameters.AddWithValue("@Tags", post.Tags ?? string.Empty);
                        cmd.Parameters.AddWithValue("@PreviewUrl", post.PreviewUrl ?? string.Empty);
                        cmd.Parameters.AddWithValue("@FileUrl", post.FileUrl ?? string.Empty);
                        cmd.Parameters.AddWithValue("@LocalPath", post.LocalPath ?? string.Empty);
                        cmd.Parameters.AddWithValue("@Rating", post.Rating ?? "general");
                        cmd.Parameters.AddWithValue("@Width", post.Width);
                        cmd.Parameters.AddWithValue("@Height", post.Height);
                        cmd.Parameters.AddWithValue("@Score", post.Score);
                        cmd.Parameters.AddWithValue("@IsVideo", post.IsVideo ? 1 : 0);
                        cmd.Parameters.AddWithValue("@CreatedAtText", post.CreatedAtText ?? string.Empty);
                        cmd.Parameters.AddWithValue("@FileSizeBytes", post.FileSizeBytes);
                        cmd.Parameters.AddWithValue("@DownloadedUtc", DateTime.UtcNow.ToString("o"));
                        cmd.ExecuteNonQuery();
                    }
                }
            }
        }

        public void DeleteDownloadedPost(long postId)
        {
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteCommand cmd = new SQLiteCommand("DELETE FROM DownloadedPosts WHERE Id = @Id;", conn))
                    {
                        cmd.Parameters.AddWithValue("@Id", postId);
                        cmd.ExecuteNonQuery();
                    }
                }
            }
        }

        public int DeleteMissingDownloadedPosts()
        {
            List<PostItem> all = GetDownloadedPosts();
            List<long> missingIds = new List<long>();
            foreach (PostItem item in all)
            {
                if (string.IsNullOrWhiteSpace(item.LocalPath) || !File.Exists(item.LocalPath))
                {
                    missingIds.Add(item.Id);
                }
            }
            if (missingIds.Count == 0)
            {
                return 0;
            }
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteTransaction tx = conn.BeginTransaction())
                    using (SQLiteCommand cmd = new SQLiteCommand("DELETE FROM DownloadedPosts WHERE Id = @Id;", conn, tx))
                    {
                        SQLiteParameter p = cmd.Parameters.Add("@Id", System.Data.DbType.Int64);
                        foreach (long id in missingIds)
                        {
                            p.Value = id;
                            cmd.ExecuteNonQuery();
                        }
                        tx.Commit();
                    }
                }
            }
            return missingIds.Count;
        }

        public Dictionary<long, int> GetAllPostRatings()
        {
            Dictionary<long, int> map = new Dictionary<long, int>();
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteCommand cmd = new SQLiteCommand("SELECT Id, Stars FROM PostRatings;", conn))
                    using (SQLiteDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            map[reader.GetInt64(0)] = reader.GetInt32(1);
                        }
                    }
                }
            }
            return map;
        }

        public void SetPostRating(long postId, int stars)
        {
            if (postId <= 0)
            {
                return;
            }
            int clamped = Math.Max(0, Math.Min(5, stars));
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteCommand cmd = conn.CreateCommand())
                    {
                        if (clamped <= 0)
                        {
                            cmd.CommandText = "DELETE FROM PostRatings WHERE Id = @Id;";
                            cmd.Parameters.AddWithValue("@Id", postId);
                        }
                        else
                        {
                            cmd.CommandText = "INSERT OR REPLACE INTO PostRatings (Id, Stars, UpdatedUtc) VALUES (@Id, @Stars, @UpdatedUtc);";
                            cmd.Parameters.AddWithValue("@Id", postId);
                            cmd.Parameters.AddWithValue("@Stars", clamped);
                            cmd.Parameters.AddWithValue("@UpdatedUtc", DateTime.UtcNow.ToString("o"));
                        }
                        cmd.ExecuteNonQuery();
                    }
                }
            }
        }

        public double GetVideoPosition(long postId)
        {
            if (postId <= 0)
            {
                return 0.0;
            }
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteCommand cmd = new SQLiteCommand("SELECT PositionSeconds FROM VideoPositions WHERE Id = @Id;", conn))
                    {
                        cmd.Parameters.AddWithValue("@Id", postId);
                        object raw = cmd.ExecuteScalar();
                        if (raw != null && raw != DBNull.Value)
                        {
                            return Convert.ToDouble(raw);
                        }
                    }
                }
            }
            return 0.0;
        }

        public void SaveVideoPosition(long postId, double seconds)
        {
            if (postId <= 0)
            {
                return;
            }
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteCommand cmd = conn.CreateCommand())
                    {
                        if (seconds < 1.0)
                        {
                            cmd.CommandText = "DELETE FROM VideoPositions WHERE Id = @Id;";
                            cmd.Parameters.AddWithValue("@Id", postId);
                        }
                        else
                        {
                            cmd.CommandText = "INSERT OR REPLACE INTO VideoPositions (Id, PositionSeconds, UpdatedUtc) VALUES (@Id, @Pos, @UpdatedUtc);";
                            cmd.Parameters.AddWithValue("@Id", postId);
                            cmd.Parameters.AddWithValue("@Pos", seconds);
                            cmd.Parameters.AddWithValue("@UpdatedUtc", DateTime.UtcNow.ToString("o"));
                        }
                        cmd.ExecuteNonQuery();
                    }
                }
            }
        }

        public void RestoreHistoryIds(IEnumerable<long> postIds)
        {
            AddHistoryIds(postIds);
        }

        public string BuildLibraryStatsSummary()
        {
            List<PostItem> liked = GetLikedPosts();
            List<PostItem> saved = GetDownloadedPosts();
            HashSet<long> viewed = GetViewedIds();
            Dictionary<long, int> ratings = GetAllPostRatings();

            int savedPhotos = 0;
            int savedVideos = 0;
            long totalBytes = 0;
            foreach (PostItem p in saved)
            {
                if (p.IsVideo)
                {
                    savedVideos++;
                }
                else
                {
                    savedPhotos++;
                }
                totalBytes += p.FileSizeBytes;
            }

            Dictionary<string, int> owners = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> tags = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (PostItem p in liked)
            {
                if (!string.IsNullOrWhiteSpace(p.Owner))
                {
                    int c;
                    owners.TryGetValue(p.Owner, out c);
                    owners[p.Owner] = c + 1;
                }
                foreach (string t in p.TagList)
                {
                    if (t.Length < 2)
                    {
                        continue;
                    }
                    int c;
                    tags.TryGetValue(t, out c);
                    tags[t] = c + 1;
                }
            }

            string topOwner = "—";
            int topOwnerCount = 0;
            foreach (KeyValuePair<string, int> kv in owners)
            {
                if (kv.Value > topOwnerCount)
                {
                    topOwner = kv.Key;
                    topOwnerCount = kv.Value;
                }
            }

            string topTag = "—";
            int topTagCount = 0;
            foreach (KeyValuePair<string, int> kv in tags)
            {
                if (kv.Value > topTagCount)
                {
                    topTag = kv.Key;
                    topTagCount = kv.Value;
                }
            }

            double avgStars = 0.0;
            if (ratings.Count > 0)
            {
                double sum = 0.0;
                foreach (int s in ratings.Values)
                {
                    sum += s;
                }
                avgStars = sum / ratings.Count;
            }

            return "Лайков: " + liked.Count +
                   " · Скачано: " + saved.Count + " (" + savedPhotos + " фото / " + savedVideos + " видео, " + MediaCacheService.FormatBytes(totalBytes) + ")" +
                   " · Просмотрено: " + viewed.Count +
                   "\nТоп автор: " + topOwner +
                   " · Любимый тег: " + topTag +
                   " · Средняя оценка: " + (ratings.Count > 0 ? avgStars.ToString("0.0") + "★" : "—");
        }

        public List<PostItem> GetPinnedPosts()
        {
            List<PostItem> result = new List<PostItem>();
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteCommand cmd = new SQLiteCommand(
                        "SELECT Id, Owner, Tags, PreviewUrl, FileUrl, LocalPath, Rating, Width, Height, Score, IsVideo, CreatedAtText, FileSizeBytes, IsPinned, PinnedUtc FROM PinnedPosts WHERE IsPinned = 1 ORDER BY PinnedUtc DESC;",
                        conn))
                    using (SQLiteDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            PostItem item = new PostItem
                            {
                                Id = reader.GetInt64(0),
                                Owner = reader.GetString(1),
                                Tags = reader.GetString(2),
                                PreviewUrl = reader.GetString(3),
                                FileUrl = reader.GetString(4),
                                LocalPath = reader.GetString(5),
                                Rating = reader.GetString(6),
                                Width = reader.GetInt32(7),
                                Height = reader.GetInt32(8),
                                Score = reader.GetInt32(9),
                                IsVideo = reader.GetInt32(10) == 1,
                                CreatedAtText = reader.GetString(11),
                                FileSizeBytes = reader.GetInt64(12),
                                IsPinned = reader.GetInt32(13) == 1,
                                PinnedUtc = reader.GetString(14),
                                StatusText = "Закреплено"
                            };
                            result.Add(item);
                        }
                    }
                }
            }
            return result;
        }

        public Dictionary<long, string> GetPinnedDates()
        {
            Dictionary<long, string> result = new Dictionary<long, string>();
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteCommand cmd = new SQLiteCommand(
                        "SELECT Id, PinnedUtc FROM PinnedPosts WHERE IsPinned = 1;",
                        conn))
                    using (SQLiteDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            result[reader.GetInt64(0)] = reader.GetString(1);
                        }
                    }
                }
            }
            return result;
        }

        public void SetPinned(PostItem post, bool isPinned)
        {
            if (post == null)
            {
                return;
            }
            string pinnedUtc = isPinned ? DateTime.UtcNow.ToString("o") : string.Empty;
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteCommand cmd = conn.CreateCommand())
                    {
                        if (isPinned)
                        {
                            cmd.CommandText = @"
INSERT OR REPLACE INTO PinnedPosts
(Id, Owner, Tags, PreviewUrl, FileUrl, LocalPath, Rating, Width, Height, Score, IsVideo, CreatedAtText, FileSizeBytes, IsPinned, PinnedUtc)
VALUES
(@Id, @Owner, @Tags, @PreviewUrl, @FileUrl, @LocalPath, @Rating, @Width, @Height, @Score, @IsVideo, @CreatedAtText, @FileSizeBytes, 1, @PinnedUtc);";
                            cmd.Parameters.AddWithValue("@Id", post.Id);
                            cmd.Parameters.AddWithValue("@Owner", post.Owner ?? string.Empty);
                            cmd.Parameters.AddWithValue("@Tags", post.Tags ?? string.Empty);
                            cmd.Parameters.AddWithValue("@PreviewUrl", post.PreviewUrl ?? string.Empty);
                            cmd.Parameters.AddWithValue("@FileUrl", post.FileUrl ?? string.Empty);
                            cmd.Parameters.AddWithValue("@LocalPath", post.LocalPath ?? string.Empty);
                            cmd.Parameters.AddWithValue("@Rating", post.Rating ?? "general");
                            cmd.Parameters.AddWithValue("@Width", post.Width);
                            cmd.Parameters.AddWithValue("@Height", post.Height);
                            cmd.Parameters.AddWithValue("@Score", post.Score);
                            cmd.Parameters.AddWithValue("@IsVideo", post.IsVideo ? 1 : 0);
                            cmd.Parameters.AddWithValue("@CreatedAtText", post.CreatedAtText ?? string.Empty);
                            cmd.Parameters.AddWithValue("@FileSizeBytes", post.FileSizeBytes);
                            cmd.Parameters.AddWithValue("@PinnedUtc", pinnedUtc);
                        }
                        else
                        {
                            cmd.CommandText = "DELETE FROM PinnedPosts WHERE Id = @Id;";
                            cmd.Parameters.AddWithValue("@Id", post.Id);
                        }
                        cmd.ExecuteNonQuery();
                    }
                }
            }
            post.IsPinned = isPinned;
            post.PinnedUtc = pinnedUtc;
        }

        public void RecordPostView(long postId, double addWatchSeconds = 0.0)
        {
            if (postId <= 0)
            {
                return;
            }
            string now = DateTime.UtcNow.ToString("o");
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteTransaction tx = conn.BeginTransaction())
                    using (SQLiteCommand cmd = conn.CreateCommand())
                    {
                        cmd.Transaction = tx;
                        cmd.CommandText = "INSERT OR REPLACE INTO ViewedIds (Id, ViewedUtc) VALUES (@Id, @Now);";
                        cmd.Parameters.AddWithValue("@Id", postId);
                        cmd.Parameters.AddWithValue("@Now", now);
                        cmd.ExecuteNonQuery();

                        cmd.Parameters.Clear();
                        cmd.CommandText = @"
INSERT INTO post_views (PostId, ViewedAt, ViewCount, WatchSeconds)
VALUES (@Id, @Now, 1, @Sec)
ON CONFLICT(PostId) DO UPDATE SET
    ViewedAt = @Now,
    ViewCount = ViewCount + 1,
    WatchSeconds = WatchSeconds + @Sec;";
                        cmd.Parameters.AddWithValue("@Id", postId);
                        cmd.Parameters.AddWithValue("@Now", now);
                        cmd.Parameters.AddWithValue("@Sec", Math.Max(0.0, addWatchSeconds));
                        try
                        {
                            cmd.ExecuteNonQuery();
                        }
                        catch (SQLiteException)
                        {
                            cmd.CommandText = @"
INSERT OR REPLACE INTO post_views (PostId, ViewedAt, ViewCount, WatchSeconds)
VALUES (
    @Id,
    @Now,
    COALESCE((SELECT ViewCount FROM post_views WHERE PostId = @Id), 0) + 1,
    COALESCE((SELECT WatchSeconds FROM post_views WHERE PostId = @Id), 0) + @Sec
);";
                            cmd.ExecuteNonQuery();
                        }
                        tx.Commit();
                    }
                }
            }
        }

        public void MarkPostsViewed(IEnumerable<long> postIds)
        {
            if (postIds == null)
            {
                return;
            }
            string now = DateTime.UtcNow.ToString("o");
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteTransaction tx = conn.BeginTransaction())
                    using (SQLiteCommand cmd = conn.CreateCommand())
                    {
                        cmd.Transaction = tx;
                        foreach (long id in postIds)
                        {
                            if (id <= 0)
                            {
                                continue;
                            }
                            cmd.Parameters.Clear();
                            cmd.CommandText = "INSERT OR REPLACE INTO ViewedIds (Id, ViewedUtc) VALUES (@Id, @Now);";
                            cmd.Parameters.AddWithValue("@Id", id);
                            cmd.Parameters.AddWithValue("@Now", now);
                            cmd.ExecuteNonQuery();

                            cmd.CommandText = @"
INSERT OR REPLACE INTO post_views (PostId, ViewedAt, ViewCount, WatchSeconds)
VALUES (
    @Id,
    @Now,
    COALESCE((SELECT ViewCount FROM post_views WHERE PostId = @Id), 0) + 1,
    COALESCE((SELECT WatchSeconds FROM post_views WHERE PostId = @Id), 0)
);";
                            cmd.ExecuteNonQuery();
                        }
                        tx.Commit();
                    }
                }
            }
        }

        public Dictionary<long, PostViewInfo> GetAllPostViews()
        {
            Dictionary<long, PostViewInfo> map = new Dictionary<long, PostViewInfo>();
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteCommand cmd = new SQLiteCommand(
                        "SELECT PostId, ViewedAt, ViewCount, WatchSeconds FROM post_views;",
                        conn))
                    using (SQLiteDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            PostViewInfo info = new PostViewInfo
                            {
                                PostId = reader.GetInt64(0),
                                ViewedAt = reader.GetString(1),
                                ViewCount = reader.GetInt32(2),
                                WatchSeconds = reader.GetDouble(3)
                            };
                            map[info.PostId] = info;
                        }
                    }
                }
            }
            return map;
        }

        public void SaveWatchProgress(long postId, double positionSeconds, double durationSeconds)
        {
            if (postId <= 0)
            {
                return;
            }
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteCommand cmd = conn.CreateCommand())
                    {
                        if (positionSeconds < 1.0)
                        {
                            cmd.CommandText = "DELETE FROM watch_progress WHERE PostId = @Id;";
                            cmd.Parameters.AddWithValue("@Id", postId);
                        }
                        else
                        {
                            cmd.CommandText = @"
INSERT OR REPLACE INTO watch_progress (PostId, PositionSeconds, DurationSeconds, UpdatedAt)
VALUES (@Id, @Pos, @Dur, @Now);";
                            cmd.Parameters.AddWithValue("@Id", postId);
                            cmd.Parameters.AddWithValue("@Pos", positionSeconds);
                            cmd.Parameters.AddWithValue("@Dur", Math.Max(0.0, durationSeconds));
                            cmd.Parameters.AddWithValue("@Now", DateTime.UtcNow.ToString("o"));
                        }
                        cmd.ExecuteNonQuery();
                    }
                }
            }
        }

        public Dictionary<long, WatchProgressInfo> GetAllWatchProgress()
        {
            Dictionary<long, WatchProgressInfo> map = new Dictionary<long, WatchProgressInfo>();
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteCommand cmd = new SQLiteCommand(
                        "SELECT PostId, PositionSeconds, DurationSeconds, UpdatedAt FROM watch_progress;",
                        conn))
                    using (SQLiteDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            WatchProgressInfo info = new WatchProgressInfo
                            {
                                PostId = reader.GetInt64(0),
                                PositionSeconds = reader.GetDouble(1),
                                DurationSeconds = reader.GetDouble(2),
                                UpdatedAt = reader.GetString(3)
                            };
                            map[info.PostId] = info;
                        }
                    }
                }
            }
            return map;
        }

        public List<PostItem> GetWatchQueue()
        {
            List<PostItem> list = new List<PostItem>();
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteCommand cmd = new SQLiteCommand(
                        "SELECT PostId, Owner, Tags, PreviewUrl, FileUrl, LocalPath, Rating, Width, Height, Score, IsVideo, CreatedAtText, FileSizeBytes FROM watch_queue ORDER BY Position ASC;",
                        conn))
                    using (SQLiteDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            list.Add(new PostItem
                            {
                                Id = reader.GetInt64(0),
                                Owner = reader.GetString(1),
                                Tags = reader.GetString(2),
                                PreviewUrl = reader.GetString(3),
                                FileUrl = reader.GetString(4),
                                LocalPath = reader.GetString(5),
                                Rating = reader.GetString(6),
                                Width = reader.GetInt32(7),
                                Height = reader.GetInt32(8),
                                Score = reader.GetInt32(9),
                                IsVideo = reader.GetInt32(10) == 1,
                                CreatedAtText = reader.GetString(11),
                                FileSizeBytes = reader.GetInt64(12),
                                IsInQueue = true
                            });
                        }
                    }
                }
            }
            return list;
        }

        public void SaveWatchQueue(IEnumerable<PostItem> items)
        {
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteTransaction tx = conn.BeginTransaction())
                    using (SQLiteCommand cmd = conn.CreateCommand())
                    {
                        cmd.Transaction = tx;
                        cmd.CommandText = "DELETE FROM watch_queue;";
                        cmd.ExecuteNonQuery();

                        if (items != null)
                        {
                            int pos = 0;
                            string now = DateTime.UtcNow.ToString("o");
                            foreach (PostItem post in items)
                            {
                                if (post == null || post.Id <= 0)
                                {
                                    continue;
                                }
                                cmd.Parameters.Clear();
                                cmd.CommandText = @"
INSERT OR REPLACE INTO watch_queue
(PostId, Position, Owner, Tags, PreviewUrl, FileUrl, LocalPath, Rating, Width, Height, Score, IsVideo, CreatedAtText, FileSizeBytes, AddedUtc)
VALUES
(@Id, @Pos, @Owner, @Tags, @PreviewUrl, @FileUrl, @LocalPath, @Rating, @Width, @Height, @Score, @IsVideo, @CreatedAtText, @FileSizeBytes, @Now);";
                                cmd.Parameters.AddWithValue("@Id", post.Id);
                                cmd.Parameters.AddWithValue("@Pos", pos++);
                                cmd.Parameters.AddWithValue("@Owner", post.Owner ?? string.Empty);
                                cmd.Parameters.AddWithValue("@Tags", post.Tags ?? string.Empty);
                                cmd.Parameters.AddWithValue("@PreviewUrl", post.PreviewUrl ?? string.Empty);
                                cmd.Parameters.AddWithValue("@FileUrl", post.FileUrl ?? string.Empty);
                                cmd.Parameters.AddWithValue("@LocalPath", post.LocalPath ?? string.Empty);
                                cmd.Parameters.AddWithValue("@Rating", post.Rating ?? "general");
                                cmd.Parameters.AddWithValue("@Width", post.Width);
                                cmd.Parameters.AddWithValue("@Height", post.Height);
                                cmd.Parameters.AddWithValue("@Score", post.Score);
                                cmd.Parameters.AddWithValue("@IsVideo", post.IsVideo ? 1 : 0);
                                cmd.Parameters.AddWithValue("@CreatedAtText", post.CreatedAtText ?? string.Empty);
                                cmd.Parameters.AddWithValue("@FileSizeBytes", post.FileSizeBytes);
                                cmd.Parameters.AddWithValue("@Now", now);
                                cmd.ExecuteNonQuery();
                            }
                        }
                        tx.Commit();
                    }
                }
            }
        }

        public void ClearWatchQueue()
        {
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteCommand cmd = new SQLiteCommand("DELETE FROM watch_queue;", conn))
                    {
                        cmd.ExecuteNonQuery();
                    }
                }
            }
        }

        public List<TagAliasItem> GetTagAliases()
        {
            List<TagAliasItem> result = new List<TagAliasItem>();
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteCommand cmd = new SQLiteCommand("SELECT Alias, Canonical FROM tag_aliases ORDER BY Alias ASC;", conn))
                    using (SQLiteDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            result.Add(new TagAliasItem(reader.GetString(0), reader.GetString(1)));
                        }
                    }
                }
            }
            return result;
        }

        public Dictionary<string, string> GetTagAliasMap()
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (TagAliasItem item in GetTagAliases())
            {
                if (!string.IsNullOrWhiteSpace(item.Alias) && !string.IsNullOrWhiteSpace(item.Canonical))
                {
                    map[item.Alias.Trim()] = item.Canonical.Trim().ToLowerInvariant();
                }
            }
            return map;
        }

        public void UpsertTagAlias(string alias, string canonical)
        {
            string cleanAlias = (alias ?? string.Empty).Trim().ToLowerInvariant();
            string cleanCanon = (canonical ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(cleanAlias) || string.IsNullOrEmpty(cleanCanon) || cleanAlias == cleanCanon)
            {
                return;
            }
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteCommand cmd = new SQLiteCommand(
                        "INSERT OR REPLACE INTO tag_aliases (Alias, Canonical) VALUES (@Alias, @Canonical);",
                        conn))
                    {
                        cmd.Parameters.AddWithValue("@Alias", cleanAlias);
                        cmd.Parameters.AddWithValue("@Canonical", cleanCanon);
                        cmd.ExecuteNonQuery();
                    }
                }
            }
        }

        public void DeleteTagAlias(string alias)
        {
            string cleanAlias = (alias ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(cleanAlias))
            {
                return;
            }
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteCommand cmd = new SQLiteCommand("DELETE FROM tag_aliases WHERE Alias = @Alias;", conn))
                    {
                        cmd.Parameters.AddWithValue("@Alias", cleanAlias);
                        cmd.ExecuteNonQuery();
                    }
                }
            }
        }

        public void MergeTagAlias(string sourceCanonical, string targetCanonical)
        {
            string src = (sourceCanonical ?? string.Empty).Trim().ToLowerInvariant();
            string dst = (targetCanonical ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(src) || string.IsNullOrEmpty(dst) || src == dst)
            {
                return;
            }
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteTransaction tx = conn.BeginTransaction())
                    using (SQLiteCommand cmd = conn.CreateCommand())
                    {
                        cmd.Transaction = tx;
                        cmd.CommandText = "UPDATE tag_aliases SET Canonical = @Dst WHERE Canonical = @Src;";
                        cmd.Parameters.AddWithValue("@Dst", dst);
                        cmd.Parameters.AddWithValue("@Src", src);
                        cmd.ExecuteNonQuery();

                        cmd.Parameters.Clear();
                        cmd.CommandText = "INSERT OR REPLACE INTO tag_aliases (Alias, Canonical) VALUES (@Src, @Dst);";
                        cmd.Parameters.AddWithValue("@Src", src);
                        cmd.Parameters.AddWithValue("@Dst", dst);
                        cmd.ExecuteNonQuery();
                        tx.Commit();
                    }
                }
            }
        }

        public Dictionary<long, string> GetAllPostNotes()
        {
            Dictionary<long, string> map = new Dictionary<long, string>();
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteCommand cmd = new SQLiteCommand("SELECT PostId, Text FROM post_notes;", conn))
                    using (SQLiteDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            map[reader.GetInt64(0)] = reader.GetString(1);
                        }
                    }
                }
            }
            return map;
        }

        public void SavePostNote(long postId, string text)
        {
            if (postId <= 0)
            {
                return;
            }
            string clean = (text ?? string.Empty).Trim();
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    using (SQLiteCommand cmd = conn.CreateCommand())
                    {
                        if (string.IsNullOrEmpty(clean))
                        {
                            cmd.CommandText = "DELETE FROM post_notes WHERE PostId = @Id;";
                            cmd.Parameters.AddWithValue("@Id", postId);
                        }
                        else
                        {
                            cmd.CommandText = "INSERT OR REPLACE INTO post_notes (PostId, Text, UpdatedAt) VALUES (@Id, @Text, @Now);";
                            cmd.Parameters.AddWithValue("@Id", postId);
                            cmd.Parameters.AddWithValue("@Text", clean);
                            cmd.Parameters.AddWithValue("@Now", DateTime.UtcNow.ToString("o"));
                        }
                        cmd.ExecuteNonQuery();
                    }
                }
            }
        }

        public void RecordTagUsage(IEnumerable<string> tags)
        {
            if (tags == null)
            {
                return;
            }
            string now = DateTime.UtcNow.ToString("o");
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    try
                    {
                        WriteTagUsageCore(conn, tags, now);
                    }
                    catch (SQLiteException ex)
                    {
                        if (!IsMissingTableError(ex))
                        {
                            throw;
                        }
                        EnsureExtendedTables(conn);
                        WriteTagUsageCore(conn, tags, now);
                    }
                }
            }
        }

        private static void WriteTagUsageCore(SQLiteConnection conn, IEnumerable<string> tags, string now)
        {
            using (SQLiteTransaction tx = conn.BeginTransaction())
            using (SQLiteCommand cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                foreach (string raw in tags)
                {
                    string tag = (raw ?? string.Empty).Trim().ToLowerInvariant();
                    if (tag.Length < 2 || tag.StartsWith("-", StringComparison.Ordinal) || tag.StartsWith("sort:", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    cmd.Parameters.Clear();
                    cmd.CommandText = @"
INSERT OR REPLACE INTO tag_usage (Tag, UseCount, LastUsedUtc)
VALUES (@Tag, COALESCE((SELECT UseCount FROM tag_usage WHERE Tag = @Tag), 0) + 1, @Now);";
                    cmd.Parameters.AddWithValue("@Tag", tag);
                    cmd.Parameters.AddWithValue("@Now", now);
                    cmd.ExecuteNonQuery();
                }
                tx.Commit();
            }
        }

        public List<string> GetTopTagUsage(int limit = 20)
        {
            lock (_syncLock)
            {
                using (SQLiteConnection conn = new SQLiteConnection(_connectionString))
                {
                    conn.Open();
                    try
                    {
                        return ReadTopTagUsageCore(conn, limit);
                    }
                    catch (SQLiteException ex)
                    {
                        if (!IsMissingTableError(ex))
                        {
                            throw;
                        }
                        EnsureExtendedTables(conn);
                        return ReadTopTagUsageCore(conn, limit);
                    }
                }
            }
        }

        private static List<string> ReadTopTagUsageCore(SQLiteConnection conn, int limit)
        {
            List<string> result = new List<string>();
            using (SQLiteCommand cmd = new SQLiteCommand(
                "SELECT Tag FROM tag_usage ORDER BY UseCount DESC, LastUsedUtc DESC LIMIT @Lim;",
                conn))
            {
                cmd.Parameters.AddWithValue("@Lim", Math.Max(1, limit));
                using (SQLiteDataReader reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        result.Add(reader.GetString(0));
                    }
                }
            }
            return result;
        }

        public List<SmartCollectionBlock> BuildSmartCollectionBlocks(IEnumerable<PostItem> feedPosts)
        {
            List<SmartCollectionBlock> blocks = new List<SmartCollectionBlock>();
            List<PostItem> liked = GetLikedPosts();
            Dictionary<string, int> likedTags = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> knownAuthors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (PostItem p in liked)
            {
                if (!string.IsNullOrWhiteSpace(p.Owner))
                {
                    knownAuthors.Add(p.Owner);
                }
                foreach (string t in p.TagList)
                {
                    if (t.Length < 2)
                    {
                        continue;
                    }
                    int c;
                    likedTags.TryGetValue(t, out c);
                    likedTags[t] = c + 1;
                }
            }

            string favTag = string.Empty;
            int favTagCount = 0;
            foreach (KeyValuePair<string, int> kv in likedTags)
            {
                if (kv.Value > favTagCount)
                {
                    favTag = kv.Key;
                    favTagCount = kv.Value;
                }
            }
            if (!string.IsNullOrEmpty(favTag))
            {
                blocks.Add(new SmartCollectionBlock(
                    "similar-liked",
                    "Похожие на избранное",
                    "Тег: " + favTag + " (" + favTagCount + ")",
                    favTag,
                    favTagCount));
            }

            List<string> weeklyTop = GetTopTagUsage(1);
            if (weeklyTop.Count > 0)
            {
                blocks.Add(new SmartCollectionBlock(
                    "weekly-popular",
                    "Популярные теги за неделю",
                    "Лидер: " + weeklyTop[0],
                    weeklyTop[0],
                    1));
            }

            if (feedPosts != null)
            {
                string newAuthor = string.Empty;
                int newAuthorsCount = 0;
                HashSet<string> seenNew = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (PostItem p in feedPosts)
                {
                    if (p == null || string.IsNullOrWhiteSpace(p.Owner) || string.Equals(p.Owner, "unknown", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    if (!knownAuthors.Contains(p.Owner) && seenNew.Add(p.Owner))
                    {
                        if (string.IsNullOrEmpty(newAuthor))
                        {
                            newAuthor = p.Owner;
                        }
                        newAuthorsCount++;
                    }
                }
                if (newAuthorsCount > 0)
                {
                    blocks.Add(new SmartCollectionBlock(
                        "new-authors",
                        "Новые авторы",
                        newAuthor + " (+" + (newAuthorsCount - 1) + ")",
                        "user:" + newAuthor,
                        newAuthorsCount));
                }
            }
            return blocks;
        }

        public CollectionStatsModel BuildCollectionStats()
        {
            CollectionStatsModel stats = new CollectionStatsModel();
            Dictionary<long, PostItem> unique = new Dictionary<long, PostItem>();
            foreach (PostItem p in GetLikedPosts())
            {
                unique[p.Id] = p;
            }
            foreach (PostItem p in GetDownloadedPosts())
            {
                unique[p.Id] = p;
            }

            Dictionary<string, int> tagCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> authorCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            int photos = 0;
            int videos = 0;
            long totalBytes = 0;

            foreach (PostItem p in unique.Values)
            {
                if (p.IsVideo)
                {
                    videos++;
                }
                else
                {
                    photos++;
                }
                totalBytes += p.FileSizeBytes;

                if (!string.IsNullOrWhiteSpace(p.Owner) && !string.Equals(p.Owner, "unknown", StringComparison.OrdinalIgnoreCase))
                {
                    int ac;
                    authorCounts.TryGetValue(p.Owner, out ac);
                    authorCounts[p.Owner] = ac + 1;
                }
                foreach (string t in p.TagList)
                {
                    if (t.Length < 2)
                    {
                        continue;
                    }
                    int tc;
                    tagCounts.TryGetValue(t, out tc);
                    tagCounts[t] = tc + 1;
                }
            }

            Dictionary<long, int> ratings = GetAllPostRatings();
            double avgRating = 0.0;
            if (ratings.Count > 0)
            {
                double sum = 0.0;
                foreach (int s in ratings.Values)
                {
                    sum += s;
                }
                avgRating = sum / ratings.Count;
            }

            int total = unique.Count;
            stats.TotalPosts = total;
            stats.PhotoCount = photos;
            stats.VideoCount = videos;
            stats.TotalSizeBytes = totalBytes;
            stats.TotalSizeText = MediaCacheService.FormatBytes(totalBytes);
            stats.AverageRating = avgRating;
            stats.AverageRatingText = ratings.Count > 0 ? (avgRating.ToString("0.0") + "★") : "—";

            const double maxBarWidth = 180.0;
            stats.PhotoBarWidthPx = total > 0 ? Math.Max(photos > 0 ? 6.0 : 0.0, (photos / (double)total) * maxBarWidth) : 0.0;
            stats.VideoBarWidthPx = total > 0 ? Math.Max(videos > 0 ? 6.0 : 0.0, (videos / (double)total) * maxBarWidth) : 0.0;

            int maxTagCount = 1;
            foreach (int v in tagCounts.Values)
            {
                if (v > maxTagCount) maxTagCount = v;
            }
            List<KeyValuePair<string, int>> topTags = new List<KeyValuePair<string, int>>(tagCounts);
            topTags.Sort((a, b) => b.Value.CompareTo(a.Value));
            for (int i = 0; i < Math.Min(6, topTags.Count); i++)
            {
                double ratio = topTags[i].Value / (double)maxTagCount;
                stats.TopTags.Add(new StatBarItem(topTags[i].Key, topTags[i].Value, ratio * maxBarWidth, topTags[i].Value.ToString()));
            }

            int maxAuthorCount = 1;
            foreach (int v in authorCounts.Values)
            {
                if (v > maxAuthorCount) maxAuthorCount = v;
            }
            List<KeyValuePair<string, int>> topAuthors = new List<KeyValuePair<string, int>>(authorCounts);
            topAuthors.Sort((a, b) => b.Value.CompareTo(a.Value));
            for (int i = 0; i < Math.Min(6, topAuthors.Count); i++)
            {
                double ratio = topAuthors[i].Value / (double)maxAuthorCount;
                stats.TopAuthors.Add(new StatBarItem(topAuthors[i].Key, topAuthors[i].Value, ratio * maxBarWidth, topAuthors[i].Value.ToString()));
            }

            return stats;
        }

        public void Dispose()
        {
        }
    }
}

