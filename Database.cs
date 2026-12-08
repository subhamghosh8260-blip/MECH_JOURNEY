using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace MechJourney
{
    public class AdminAccount
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Email { get; set; }
        public string Username { get; set; }
        public string PasswordHash { get; set; }
        public string UpdatedAt { get; set; }
    }

    public class UserRecord
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Email { get; set; }
        public string PasswordHash { get; set; }
        public string CreatedAt { get; set; }
        public string LastLoginAt { get; set; }
    }

    public class SemesterRecord
    {
        public int Id { get; set; }
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public string Status { get; set; } // Completed | Current | Upcoming
        public string Description { get; set; }
        public long ViewCount { get; set; }
    }

    public class SubjectRecord
    {
        public string Id { get; set; }
        public int SemesterId { get; set; }
        public string Code { get; set; }
        public string Name { get; set; }
        public string Credits { get; set; }
        public string Description { get; set; }
        public long ViewCount { get; set; }
        public string CreatedAt { get; set; }
        public string UpdatedAt { get; set; }
    }

    public class MaterialRecord
    {
        public string Id { get; set; }
        public int SemesterId { get; set; }
        public string SubjectId { get; set; }
        // mid_sem | end_sem | lab_record | class_notes | youtube | project
        public string Category { get; set; }
        public string Title { get; set; }
        public string Description { get; set; }
        public string Tag { get; set; } // e.g., Exam Year / Unit / Topic
        public string FileName { get; set; }
        public string StoredRelativePath { get; set; }
        public long FileSizeBytes { get; set; }
        public string YoutubeUrl { get; set; }
        public string YoutubeVideoId { get; set; }
        public long ViewCount { get; set; }
        public string CreatedAt { get; set; }
        public string UpdatedAt { get; set; }
    }

    public class SessionRecord
    {
        public string TokenId { get; set; }
        public string Role { get; set; } // "user" or "admin"
        public string AccountId { get; set; }
        public string AccountName { get; set; }
        public string AccountEmail { get; set; }
        public string CreatedAt { get; set; }
        public string LastSeenAt { get; set; }
        public string ExpiresAt { get; set; }
    }

    public class AnalyticsData
    {
        public long TotalVisits { get; set; }
        public List<string> UniqueVisitorIds { get; set; }
        public Dictionary<string, long> DailyVisits { get; set; }

        public AnalyticsData()
        {
            UniqueVisitorIds = new List<string>();
            DailyVisits = new Dictionary<string, long>();
        }
    }

    public class MotivationNote
    {
        public string Title { get; set; }
        public string Message { get; set; }
        public string Author { get; set; }
        public string UpdatedAt { get; set; }
    }

    public class ChatMessageRecord
    {
        public string Id { get; set; }
        public string UserId { get; set; }
        public string UserName { get; set; }
        public string UserEmail { get; set; }
        public string SenderRole { get; set; } // "user" or "admin"
        public string MessageType { get; set; } // "text" or "voice"
        public string Text { get; set; }
        public string AudioRelativePath { get; set; }
        public string AudioMimeType { get; set; }
        public int DurationSeconds { get; set; }
        public bool ReadByAdmin { get; set; }
        public bool ReadByUser { get; set; }
        public string CreatedAt { get; set; }
    }

    public class PasswordResetRecord
    {
        public string Email { get; set; }
        public string Code { get; set; }
        public string ExpiresAt { get; set; }
        public int Attempts { get; set; }
    }

    public class SmtpConfig
    {
        public string Host { get; set; }
        public int Port { get; set; }
        public string Username { get; set; }
        public string Password { get; set; }
        public string FromEmail { get; set; }
        public bool Enabled { get; set; }
    }

    public class NotificationRecord
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Message { get; set; }
        public int SemesterId { get; set; }
        public string SubjectId { get; set; }
        public string Category { get; set; }
        public string CreatedAt { get; set; }
    }

    public class CommunityGroupRecord
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public bool IsLocked { get; set; }
        public List<string> MemberUserIds { get; set; }
        public string CreatedAt { get; set; }

        public CommunityGroupRecord()
        {
            MemberUserIds = new List<string>();
        }
    }

    public class CommunityMessageRecord
    {
        public string Id { get; set; }
        public string GroupId { get; set; }
        public string SenderId { get; set; }
        public string SenderName { get; set; }
        public string SenderRole { get; set; } // "user" or "admin"
        public string Text { get; set; }
        public string CreatedAt { get; set; }
    }

    public class DatabaseState
    {
        public string SessionSecret { get; set; }
        public AdminAccount Admin { get; set; }
        public List<UserRecord> Users { get; set; }
        public List<SemesterRecord> Semesters { get; set; }
        public List<SubjectRecord> Subjects { get; set; }
        public List<MaterialRecord> Materials { get; set; }
        public List<SessionRecord> Sessions { get; set; }
        public AnalyticsData Analytics { get; set; }
        public MotivationNote MotivationNote { get; set; }
        public List<ChatMessageRecord> ChatMessages { get; set; }
        public List<PasswordResetRecord> PasswordResets { get; set; }
        public SmtpConfig Smtp { get; set; }
        public List<NotificationRecord> Notifications { get; set; }
        public List<CommunityGroupRecord> CommunityGroups { get; set; }
        public List<CommunityMessageRecord> CommunityMessages { get; set; }

        public DatabaseState()
        {
            Users = new List<UserRecord>();
            Semesters = new List<SemesterRecord>();
            Subjects = new List<SubjectRecord>();
            Materials = new List<MaterialRecord>();
            Sessions = new List<SessionRecord>();
            Analytics = new AnalyticsData();
            ChatMessages = new List<ChatMessageRecord>();
            PasswordResets = new List<PasswordResetRecord>();
            Smtp = new SmtpConfig { Host = "smtp.gmail.com", Port = 587, Enabled = false };
            Notifications = new List<NotificationRecord>();
            CommunityGroups = new List<CommunityGroupRecord>();
            CommunityMessages = new List<CommunityMessageRecord>();
        }
    }

    public class Database
    {
        private readonly string _dbPath;
        private readonly string _uploadsRoot;
        private readonly ReaderWriterLockSlim _lock = new ReaderWriterLockSlim(LockRecursionPolicy.SupportsRecursion);
        private readonly JavaScriptSerializer _json;
        private DatabaseState _state;

        public static readonly string[] ValidCategories = new[]
        {
            "mid_sem", "end_sem", "lab_record", "class_notes", "youtube", "project"
        };

        public Database(string dataDir, string uploadsRoot)
        {
            Directory.CreateDirectory(dataDir);
            Directory.CreateDirectory(uploadsRoot);
            _dbPath = Path.Combine(dataDir, "mechjourney_db.json");
            _uploadsRoot = uploadsRoot;
            _json = new JavaScriptSerializer { MaxJsonLength = 64 * 1024 * 1024 };

            LoadOrInitialize();
        }

        public string UploadsRoot { get { return _uploadsRoot; } }

        private void LoadOrInitialize()
        {
            _lock.EnterWriteLock();
            try
            {
                if (File.Exists(_dbPath))
                {
                    string raw = File.ReadAllText(_dbPath, Encoding.UTF8);
                    if (!string.IsNullOrWhiteSpace(raw))
                    {
                        _state = _json.Deserialize<DatabaseState>(raw);
                    }
                }

                if (_state == null)
                {
                    _state = new DatabaseState();
                }

                bool dirty = EnsureSeedDefaults(_state);
                if (dirty || !File.Exists(_dbPath))
                {
                    SaveInternal();
                }
            }
            finally
            {
                _lock.ExitWriteLock();
            }
        }

        private bool EnsureSeedDefaults(DatabaseState state)
        {
            bool changed = false;

            if (string.IsNullOrWhiteSpace(state.SessionSecret))
            {
                state.SessionSecret = Security.GenerateSecureToken(48);
                changed = true;
            }

            if (state.Admin == null)
            {
                string initialPass = Environment.GetEnvironmentVariable("MECHJOURNEY_ADMIN_PASSWORD");
                if (string.IsNullOrWhiteSpace(initialPass))
                    initialPass = "Subham@123";

                state.Admin = new AdminAccount
                {
                    Id = "admin-subham",
                    Name = "Subham Ghosh",
                    Email = "subhamghosh8260@gmail.com",
                    Username = "admin",
                    PasswordHash = Security.HashPassword(initialPass),
                    UpdatedAt = NowIso()
                };
                changed = true;
            }
            else if (string.Equals(state.Admin.Email, "subham@mechjourney.edu", StringComparison.OrdinalIgnoreCase))
            {
                state.Admin.Email = "subhamghosh8260@gmail.com";
                state.Admin.PasswordHash = Security.HashPassword("Subham@123");
                state.Admin.UpdatedAt = NowIso();
                if (state.Sessions != null)
                {
                    state.Sessions.RemoveAll(s => s.Role == "admin");
                }
                changed = true;
            }

            if (state.MotivationNote == null)
            {
                state.MotivationNote = new MotivationNote
                {
                    Title = "Quick Note",
                    Message = "Every equation solved and every lab completed brings you one step closer to becoming a great Mechanical Engineer. Keep going!",
                    Author = "Subham Ghosh",
                    UpdatedAt = NowIso()
                };
                changed = true;
            }

            if (state.Users == null) { state.Users = new List<UserRecord>(); changed = true; }
            if (state.Subjects == null) { state.Subjects = new List<SubjectRecord>(); changed = true; }
            if (state.Materials == null) { state.Materials = new List<MaterialRecord>(); changed = true; }
            if (state.Sessions == null) { state.Sessions = new List<SessionRecord>(); changed = true; }
            if (state.ChatMessages == null) { state.ChatMessages = new List<ChatMessageRecord>(); changed = true; }
            if (state.PasswordResets == null) { state.PasswordResets = new List<PasswordResetRecord>(); changed = true; }
            if (state.Smtp == null) { state.Smtp = new SmtpConfig { Host = "smtp.gmail.com", Port = 587, Enabled = false }; changed = true; }
            if (state.Notifications == null) { state.Notifications = new List<NotificationRecord>(); changed = true; }
            if (state.CommunityGroups == null) { state.CommunityGroups = new List<CommunityGroupRecord>(); changed = true; }
            if (state.CommunityMessages == null) { state.CommunityMessages = new List<CommunityMessageRecord>(); changed = true; }
            if (state.Analytics == null) { state.Analytics = new AnalyticsData(); changed = true; }
            if (state.Analytics.UniqueVisitorIds == null) { state.Analytics.UniqueVisitorIds = new List<string>(); changed = true; }
            if (state.Analytics.DailyVisits == null) { state.Analytics.DailyVisits = new Dictionary<string, long>(); changed = true; }

            if (state.Semesters == null)
            {
                state.Semesters = new List<SemesterRecord>();
                changed = true;
            }

            // Ensure all 8 semesters always exist cleanly without adding dummy subjects/materials
            var defaults = new[]
            {
                new { Id = 1, Title = "Semester 1", Subtitle = "Year 1 • Engineering Foundations", Status = "Completed", Desc = "First semester academic archive covering foundational engineering courses, notes, question papers, and labs." },
                new { Id = 2, Title = "Semester 2", Subtitle = "Year 1 • Core Engineering Basics", Status = "Completed", Desc = "Second semester academic archive with core science, workshop, and mechanical fundamentals." },
                new { Id = 3, Title = "Semester 3", Subtitle = "Year 2 • Mechanical Core I", Status = "Completed", Desc = "Third semester mechanical engineering core subjects, laboratory records, and exam archives." },
                new { Id = 4, Title = "Semester 4", Subtitle = "Year 2 • Active Semester", Status = "Current", Desc = "Currently pursuing Semester 4 — live study notes, question papers, lab manuals, and project documents." },
                new { Id = 5, Title = "Semester 5", Subtitle = "Year 3 • Mechanical Core II", Status = "Upcoming", Desc = "Fifth semester workspace prepared for upcoming advanced mechanical engineering coursework." },
                new { Id = 6, Title = "Semester 6", Subtitle = "Year 3 • Applied Engineering", Status = "Upcoming", Desc = "Sixth semester workspace prepared for design, thermal, and manufacturing specializations." },
                new { Id = 7, Title = "Semester 7", Subtitle = "Year 4 • Specialization & Labs", Status = "Upcoming", Desc = "Seventh semester workspace prepared for electives, seminars, and project phase I." },
                new { Id = 8, Title = "Semester 8", Subtitle = "Year 4 • Capstone & Thesis", Status = "Upcoming", Desc = "Final semester workspace prepared for B.Tech capstone project, viva resources, and final papers." }
            };

            foreach (var d in defaults)
            {
                if (!state.Semesters.Any(s => s.Id == d.Id))
                {
                    state.Semesters.Add(new SemesterRecord
                    {
                        Id = d.Id,
                        Title = d.Title,
                        Subtitle = d.Subtitle,
                        Status = d.Status,
                        Description = d.Desc,
                        ViewCount = 0
                    });
                    changed = true;
                }
            }

            state.Semesters = state.Semesters.OrderBy(s => s.Id).ToList();
            return changed;
        }

        private void SaveInternal()
        {
            string json = _json.Serialize(_state);
            string tmpPath = _dbPath + ".tmp";
            File.WriteAllText(tmpPath, json, Encoding.UTF8);
            if (File.Exists(_dbPath))
            {
                File.Replace(tmpPath, _dbPath, null);
            }
            else
            {
                File.Move(tmpPath, _dbPath);
            }
        }

        public T Read<T>(Func<DatabaseState, T> fn)
        {
            _lock.EnterReadLock();
            try
            {
                return fn(_state);
            }
            finally
            {
                _lock.ExitReadLock();
            }
        }

        public T Write<T>(Func<DatabaseState, T> fn)
        {
            _lock.EnterWriteLock();
            try
            {
                T result = fn(_state);
                SaveInternal();
                return result;
            }
            finally
            {
                _lock.ExitWriteLock();
            }
        }

        public void WriteAction(Action<DatabaseState> fn)
        {
            _lock.EnterWriteLock();
            try
            {
                fn(_state);
                SaveInternal();
            }
            finally
            {
                _lock.ExitWriteLock();
            }
        }

        public static string NowIso()
        {
            return DateTime.UtcNow.ToString("o");
        }

        public static string TodayKey()
        {
            return DateTime.UtcNow.ToString("yyyy-MM-dd");
        }
    }
}
