using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace MechJourney
{
    public class Handlers
    {
        private const string UserCookieName = "mj_user_session";
        private const string AdminCookieName = "mj_admin_session";
        private const string VisitorCookieName = "mj_visitor_id";
        private const int MaxPdfBytes = 80 * 1024 * 1024; // 80 MB
        private const int MaxPdfRequestBytes = 84 * 1024 * 1024; // 80 MB PDF + multipart overhead

        private readonly Database _db;
        private readonly JavaScriptSerializer _json;

        public Handlers(Database db)
        {
            _db = db;
            _json = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };
        }

        public bool TryHandleApi(AppContext ctx)
        {
            string path = ctx.Request.Path;
            string method = ctx.Request.HttpMethod.ToUpperInvariant();

            if (!path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
                return false;

            try
            {
                // User Authentication Endpoints
                if (path == "/api/auth/register" && method == "POST") { HandleUserRegister(ctx); return true; }
                if (path == "/api/auth/login" && method == "POST") { HandleUserLogin(ctx); return true; }
                if (path == "/api/auth/logout" && method == "POST") { HandleUserLogout(ctx); return true; }
                if (path == "/api/auth/me" && method == "GET") { HandleUserMe(ctx); return true; }
                if (path == "/api/auth/forgot-password" && method == "POST") { HandleUserForgotPassword(ctx); return true; }
                if (path == "/api/auth/reset-password" && method == "POST") { HandleUserResetPassword(ctx); return true; }

                // Admin Authentication Endpoints (Separated from User Login)
                if (path == "/api/admin/login" && method == "POST") { HandleAdminLogin(ctx); return true; }
                if (path == "/api/admin/logout" && method == "POST") { HandleAdminLogout(ctx); return true; }
                if (path == "/api/admin/me" && method == "GET") { HandleAdminMe(ctx); return true; }
                if (path == "/api/admin/change-password" && method == "POST") { HandleAdminChangePassword(ctx); return true; }

                // Public Catalog & Overview
                if (path == "/api/overview" && method == "GET") { HandleOverview(ctx); return true; }
                if (path == "/api/semesters" && method == "GET") { HandleGetSemesters(ctx); return true; }
                if (path == "/api/search" && method == "GET") { HandleSearch(ctx); return true; }

                // Analytics Visitor & Page View Tracking
                if (path == "/api/analytics/track" && method == "POST") { HandleTrackAnalytics(ctx); return true; }

                // Individual 1-to-1 Student <-> Admin Chat & Voice Endpoints
                if (path == "/api/chat/messages")
                {
                    if (method == "GET") { HandleUserChatGet(ctx); return true; }
                    if (method == "POST") { HandleUserChatSend(ctx); return true; }
                }
                if (path == "/api/chat/voice" && method == "POST") { HandleUserVoiceSend(ctx); return true; }
                if (path == "/api/chat/heartbeat" && method == "POST") { HandleUserHeartbeat(ctx); return true; }
                if (path == "/api/chat/call/start" && method == "POST") { HandleUserCallStart(ctx); return true; }
                if (path == "/api/chat/call/answer" && method == "POST") { HandleUserCallAnswer(ctx); return true; }
                if (path == "/api/chat/call/ice" && method == "POST") { HandleUserCallIce(ctx); return true; }
                if (path == "/api/chat/call/status" && method == "GET") { HandleUserCallStatus(ctx); return true; }
                if (path == "/api/chat/call/end" && method == "POST") { HandleUserCallEnd(ctx); return true; }

                Match voiceFileMatch = Regex.Match(path, @"^/api/chat/voice/([a-zA-Z0-9\-_]+)$");
                if (voiceFileMatch.Success && method == "GET")
                {
                    HandleGetVoiceMessage(ctx, voiceFileMatch.Groups[1].Value);
                    return true;
                }

                // Semester Detail: /api/semesters/{id}
                Match semMatch = Regex.Match(path, @"^/api/semesters/(\d+)$");
                if (semMatch.Success && method == "GET")
                {
                    HandleGetSemesterDetail(ctx, int.Parse(semMatch.Groups[1].Value));
                    return true;
                }

                // Subject Detail: /api/subjects/{id}
                Match subMatch = Regex.Match(path, @"^/api/subjects/([a-zA-Z0-9\-_]+)$");
                if (subMatch.Success && method == "GET")
                {
                    HandleGetSubjectDetail(ctx, subMatch.Groups[1].Value);
                    return true;
                }

                // Material PDF File Stream / Download (Authenticated User or Admin)
                Match matFileMatch = Regex.Match(path, @"^/api/materials/([a-zA-Z0-9\-_]+)/file$");
                if (matFileMatch.Success && method == "GET")
                {
                    HandleMaterialFile(ctx, matFileMatch.Groups[1].Value);
                    return true;
                }

                // Material View Track (YouTube / Material open)
                Match matViewMatch = Regex.Match(path, @"^/api/materials/([a-zA-Z0-9\-_]+)/view$");
                if (matViewMatch.Success && method == "POST")
                {
                    HandleMaterialViewTrack(ctx, matViewMatch.Groups[1].Value);
                    return true;
                }

                // Notifications
                if (path == "/api/notifications" && method == "GET") { HandleGetNotifications(ctx); return true; }

                // College Community Groups (Students join via click button; text-only inside joined groups)
                if (path == "/api/communities" && method == "GET") { HandleGetCommunities(ctx); return true; }
                Match commJoinMatch = Regex.Match(path, @"^/api/communities/([a-zA-Z0-9\-_]+)/join$");
                if (commJoinMatch.Success && method == "POST") { HandleCommunityJoin(ctx, commJoinMatch.Groups[1].Value, true); return true; }
                Match commLeaveMatch = Regex.Match(path, @"^/api/communities/([a-zA-Z0-9\-_]+)/leave$");
                if (commLeaveMatch.Success && method == "POST") { HandleCommunityJoin(ctx, commLeaveMatch.Groups[1].Value, false); return true; }
                Match commMsgsMatch = Regex.Match(path, @"^/api/communities/([a-zA-Z0-9\-_]+)/messages$");
                if (commMsgsMatch.Success)
                {
                    string gid = commMsgsMatch.Groups[1].Value;
                    if (method == "GET") { HandleCommunityMessagesGet(ctx, gid); return true; }
                    if (method == "POST") { HandleCommunityMessagesSend(ctx, gid); return true; }
                }

                // Admin-Only Endpoints
                if (path == "/api/admin/analytics" && method == "GET") { HandleAdminAnalytics(ctx); return true; }
                if (path == "/api/admin/motivation-note" && method == "PUT") { HandleAdminUpdateMotivationNote(ctx); return true; }
                if (path == "/api/admin/smtp")
                {
                    if (method == "GET") { HandleAdminGetSmtp(ctx); return true; }
                    if (method == "PUT") { HandleAdminSaveSmtp(ctx); return true; }
                }
                if (path == "/api/admin/smtp/test" && method == "POST") { HandleAdminTestSmtp(ctx); return true; }
                if (path == "/api/admin/communities" && method == "POST") { HandleAdminCreateCommunity(ctx); return true; }

                Match adminCommMemberDel = Regex.Match(path, @"^/api/admin/communities/([a-zA-Z0-9\-_]+)/members/([a-zA-Z0-9\-_]+)$");
                if (adminCommMemberDel.Success && method == "DELETE")
                {
                    HandleAdminRemoveCommunityMember(ctx, adminCommMemberDel.Groups[1].Value, adminCommMemberDel.Groups[2].Value);
                    return true;
                }
                Match adminCommMembers = Regex.Match(path, @"^/api/admin/communities/([a-zA-Z0-9\-_]+)/members$");
                if (adminCommMembers.Success && method == "GET")
                {
                    HandleAdminGetCommunityMembers(ctx, adminCommMembers.Groups[1].Value);
                    return true;
                }
                Match adminCommMsgDel = Regex.Match(path, @"^/api/admin/communities/([a-zA-Z0-9\-_]+)/messages/([a-zA-Z0-9\-_]+)$");
                if (adminCommMsgDel.Success && method == "DELETE")
                {
                    HandleAdminDeleteCommunityMessage(ctx, adminCommMsgDel.Groups[1].Value, adminCommMsgDel.Groups[2].Value);
                    return true;
                }
                Match adminCommMatch = Regex.Match(path, @"^/api/admin/communities/([a-zA-Z0-9\-_]+)$");
                if (adminCommMatch.Success)
                {
                    string gid = adminCommMatch.Groups[1].Value;
                    if (method == "PUT") { HandleAdminUpdateCommunity(ctx, gid); return true; }
                    if (method == "DELETE") { HandleAdminDeleteCommunity(ctx, gid); return true; }
                }
                if (path == "/api/admin/heartbeat" && method == "POST") { HandleAdminHeartbeat(ctx); return true; }
                if (path == "/api/admin/call/start" && method == "POST") { HandleAdminCallStart(ctx); return true; }
                if (path == "/api/admin/call/status" && method == "GET") { HandleAdminCallStatus(ctx); return true; }
                if (path == "/api/admin/call/answer" && method == "POST") { HandleAdminCallAnswer(ctx); return true; }
                if (path == "/api/admin/call/ice" && method == "POST") { HandleAdminCallIce(ctx); return true; }
                if (path == "/api/admin/call/end" && method == "POST") { HandleAdminCallEnd(ctx); return true; }
                if (path == "/api/admin/chats" && method == "GET") { HandleAdminChatsList(ctx); return true; }

                Match adminChatVoiceMatch = Regex.Match(path, @"^/api/admin/chats/([a-zA-Z0-9\-_]+)/voice$");
                if (adminChatVoiceMatch.Success && method == "POST")
                {
                    HandleAdminVoiceSend(ctx, adminChatVoiceMatch.Groups[1].Value);
                    return true;
                }

                Match adminChatUserMatch = Regex.Match(path, @"^/api/admin/chats/([a-zA-Z0-9\-_]+)$");
                if (adminChatUserMatch.Success)
                {
                    string targetUserId = adminChatUserMatch.Groups[1].Value;
                    if (method == "GET") { HandleAdminChatGetThread(ctx, targetUserId); return true; }
                    if (method == "POST") { HandleAdminChatSend(ctx, targetUserId); return true; }
                }

                Match adminSemMatch = Regex.Match(path, @"^/api/admin/semesters/(\d+)$");
                if (adminSemMatch.Success && method == "PUT")
                {
                    HandleAdminUpdateSemester(ctx, int.Parse(adminSemMatch.Groups[1].Value));
                    return true;
                }

                if (path == "/api/admin/subjects" && method == "POST") { HandleAdminCreateSubject(ctx); return true; }

                Match adminSubMatch = Regex.Match(path, @"^/api/admin/subjects/([a-zA-Z0-9\-_]+)$");
                if (adminSubMatch.Success)
                {
                    string subId = adminSubMatch.Groups[1].Value;
                    if (method == "PUT") { HandleAdminUpdateSubject(ctx, subId); return true; }
                    if (method == "DELETE") { HandleAdminDeleteSubject(ctx, subId); return true; }
                }

                if (path == "/api/admin/materials/pdf" && method == "POST") { HandleAdminUploadPdf(ctx); return true; }
                if (path == "/api/admin/materials/youtube" && method == "POST") { HandleAdminCreateYoutube(ctx); return true; }

                Match adminMatMatch = Regex.Match(path, @"^/api/admin/materials/([a-zA-Z0-9\-_]+)$");
                if (adminMatMatch.Success)
                {
                    string matId = adminMatMatch.Groups[1].Value;
                    if (method == "PUT") { HandleAdminUpdateMaterial(ctx, matId); return true; }
                    if (method == "DELETE") { HandleAdminDeleteMaterial(ctx, matId); return true; }
                }

                WriteJson(ctx, 404, new { error = "API endpoint not found." });
                return true;
            }
            catch (InvalidOperationException ex)
            {
                WriteJson(ctx, 400, new { error = ex.Message });
                return true;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("[API Error] " + ex);
                WriteJson(ctx, 500, new { error = "Internal server error." });
                return true;
            }
        }

        // ==================== AUTH HELPERS ====================

        private SessionRecord GetActiveSession(AppContext ctx, string cookieName, string expectedRole)
        {
            string cookieVal = ctx.Request.GetCookie(cookieName);
            if (string.IsNullOrWhiteSpace(cookieVal))
                return null;

            string secret = _db.Read(s => s.SessionSecret);
            string tokenId;
            if (!Security.VerifySignedToken(cookieVal, expectedRole, secret, out tokenId))
                return null;

            return _db.Write(state =>
            {
                CleanupExpiredSessions(state);
                var session = state.Sessions.FirstOrDefault(x => x.TokenId == tokenId && x.Role == expectedRole);
                if (session == null)
                    return null;

                DateTime exp;
                if (!DateTime.TryParse(session.ExpiresAt, out exp) || exp.ToUniversalTime() <= DateTime.UtcNow)
                {
                    state.Sessions.Remove(session);
                    return null;
                }

                session.LastSeenAt = Database.NowIso();
                return session;
            });
        }

        private SessionRecord RequireAdmin(AppContext ctx)
        {
            var adminSession = GetActiveSession(ctx, AdminCookieName, "admin");
            if (adminSession == null)
            {
                WriteJson(ctx, 401, new { error = "Administrator authentication required." });
                return null;
            }
            return adminSession;
        }

        private bool IsUserOrAdminAuthenticated(AppContext ctx, out SessionRecord userSession, out SessionRecord adminSession)
        {
            userSession = GetActiveSession(ctx, UserCookieName, "user");
            adminSession = GetActiveSession(ctx, AdminCookieName, "admin");
            return userSession != null || adminSession != null;
        }

        private void CleanupExpiredSessions(DatabaseState state)
        {
            DateTime now = DateTime.UtcNow;
            state.Sessions.RemoveAll(s =>
            {
                DateTime exp;
                return !DateTime.TryParse(s.ExpiresAt, out exp) || exp.ToUniversalTime() <= now;
            });
        }

        private void SetAuthCookie(AppContext ctx, string name, string value, int maxAgeSeconds)
        {
            string header = string.Format("{0}={1}; Path=/; HttpOnly; SameSite=Lax; Max-Age={2}",
                name, value, maxAgeSeconds);
            ctx.Response.AddHeader("Set-Cookie", header);
        }

        private void ClearAuthCookie(AppContext ctx, string name)
        {
            string header = string.Format("{0}=; Path=/; HttpOnly; SameSite=Lax; Max-Age=0", name);
            ctx.Response.AddHeader("Set-Cookie", header);
        }

        // ==================== USER AUTH ====================

        private void HandleUserRegister(AppContext ctx)
        {
            var body = ReadJsonBody(ctx);
            string name = GetStr(body, "name");
            string email = GetStr(body, "email").ToLowerInvariant();
            string password = GetStr(body, "password");

            if (string.IsNullOrWhiteSpace(name) || name.Length < 2)
            {
                WriteJson(ctx, 400, new { error = "Please enter your full name (at least 2 characters)." });
                return;
            }
            if (!IsValidEmail(email))
            {
                WriteJson(ctx, 400, new { error = "Please enter a valid email address." });
                return;
            }
            if (string.IsNullOrEmpty(password) || password.Length < 6)
            {
                WriteJson(ctx, 400, new { error = "Password must be at least 6 characters long." });
                return;
            }

            UserRecord created = null;
            SessionRecord session = null;
            string signedToken = null;
            string conflictError = null;

            _db.WriteAction(state =>
            {
                if (string.Equals(state.Admin.Email, email, StringComparison.OrdinalIgnoreCase))
                {
                    conflictError = "This email is reserved for the administrator account.";
                    return;
                }
                if (state.Users.Any(u => string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase)))
                {
                    conflictError = "An account with this email already exists. Please log in instead.";
                    return;
                }

                string now = Database.NowIso();
                created = new UserRecord
                {
                    Id = "usr_" + Guid.NewGuid().ToString("N").Substring(0, 12),
                    Name = name,
                    Email = email,
                    PasswordHash = Security.HashPassword(password),
                    CreatedAt = now,
                    LastLoginAt = now
                };
                state.Users.Add(created);

                string tokenId = Security.GenerateSecureToken(24);
                session = new SessionRecord
                {
                    TokenId = tokenId,
                    Role = "user",
                    AccountId = created.Id,
                    AccountName = created.Name,
                    AccountEmail = created.Email,
                    CreatedAt = now,
                    LastSeenAt = now,
                    ExpiresAt = DateTime.UtcNow.AddDays(7).ToString("o")
                };
                state.Sessions.Add(session);
                signedToken = Security.SignSessionToken(tokenId, "user", state.SessionSecret);
            });

            if (conflictError != null)
            {
                WriteJson(ctx, 409, new { error = conflictError });
                return;
            }

            SetAuthCookie(ctx, UserCookieName, signedToken, 7 * 24 * 3600);
            WriteJson(ctx, 201, new
            {
                user = new { id = created.Id, name = created.Name, email = created.Email, role = "user" }
            });
        }

        private void HandleUserLogin(AppContext ctx)
        {
            var body = ReadJsonBody(ctx);
            string email = GetStr(body, "email").ToLowerInvariant();
            string password = GetStr(body, "password");

            if (!IsValidEmail(email) || string.IsNullOrEmpty(password))
            {
                WriteJson(ctx, 400, new { error = "Email and password are required." });
                return;
            }

            UserRecord matched = null;
            string signedToken = null;

            _db.WriteAction(state =>
            {
                var user = state.Users.FirstOrDefault(u => string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase));
                if (user == null || !Security.VerifyPassword(password, user.PasswordHash))
                    return;

                matched = user;
                string now = Database.NowIso();
                user.LastLoginAt = now;

                string tokenId = Security.GenerateSecureToken(24);
                state.Sessions.Add(new SessionRecord
                {
                    TokenId = tokenId,
                    Role = "user",
                    AccountId = user.Id,
                    AccountName = user.Name,
                    AccountEmail = user.Email,
                    CreatedAt = now,
                    LastSeenAt = now,
                    ExpiresAt = DateTime.UtcNow.AddDays(7).ToString("o")
                });
                signedToken = Security.SignSessionToken(tokenId, "user", state.SessionSecret);
            });

            if (matched == null)
            {
                WriteJson(ctx, 401, new { error = "Invalid email or password." });
                return;
            }

            SetAuthCookie(ctx, UserCookieName, signedToken, 7 * 24 * 3600);
            WriteJson(ctx, 200, new
            {
                user = new { id = matched.Id, name = matched.Name, email = matched.Email, role = "user" }
            });
        }

        private void HandleUserLogout(AppContext ctx)
        {
            string cookieVal = ctx.Request.GetCookie(UserCookieName);
            if (!string.IsNullOrWhiteSpace(cookieVal))
            {
                string secret = _db.Read(s => s.SessionSecret);
                string tokenId;
                if (Security.VerifySignedToken(cookieVal, "user", secret, out tokenId))
                {
                    _db.WriteAction(state => state.Sessions.RemoveAll(s => s.TokenId == tokenId && s.Role == "user"));
                }
            }
            ClearAuthCookie(ctx, UserCookieName);
            WriteJson(ctx, 200, new { ok = true });
        }

        private void HandleUserMe(AppContext ctx)
        {
            var session = GetActiveSession(ctx, UserCookieName, "user");
            if (session == null)
            {
                WriteJson(ctx, 200, new { authenticated = false, user = (object)null });
                return;
            }
            WriteJson(ctx, 200, new
            {
                authenticated = true,
                user = new { id = session.AccountId, name = session.AccountName, email = session.AccountEmail, role = "user" }
            });
        }

        private void HandleUserForgotPassword(AppContext ctx)
        {
            var body = ReadJsonBody(ctx);
            string email = GetStr(body, "email").ToLowerInvariant();
            if (!IsValidEmail(email))
            {
                WriteJson(ctx, 400, new { error = "Please enter a valid registered email address." });
                return;
            }

            string userName = null;
            string code = null;
            bool found = _db.Write(state =>
            {
                var user = state.Users.FirstOrDefault(u => string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase));
                if (user == null) return false;

                userName = user.Name;
                byte[] rnd = new byte[4];
                using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create())
                {
                    rng.GetBytes(rnd);
                }
                int num = Math.Abs(BitConverter.ToInt32(rnd, 0)) % 900000 + 100000;
                code = num.ToString();

                state.PasswordResets.RemoveAll(r => string.Equals(r.Email, email, StringComparison.OrdinalIgnoreCase));
                state.PasswordResets.Add(new PasswordResetRecord
                {
                    Email = email,
                    Code = code,
                    ExpiresAt = DateTime.UtcNow.AddMinutes(15).ToString("o"),
                    Attempts = 0
                });
                return true;
            });

            if (!found)
            {
                WriteJson(ctx, 404, new { error = "No student account found with this email address." });
                return;
            }

            SmtpConfig smtp = GetEffectiveSmtpConfig();
            if (smtp != null && smtp.Enabled && !string.IsNullOrWhiteSpace(smtp.Host) && !string.IsNullOrWhiteSpace(smtp.Username) && !string.IsNullOrWhiteSpace(smtp.Password))
            {
                try
                {
                    string bodyText = string.Format(
                        "Hi {0},\n\nYour MechJourney password recovery code is: {1}\n\nThis code expires in 15 minutes.\n\n- MechJourney (Subham Ghosh)",
                        userName, code);
                    SendSmtpEmail(smtp, email, "MechJourney Password Recovery Code", bodyText);
                    WriteJson(ctx, 200, new
                    {
                        ok = true,
                        emailSent = true,
                        message = "A 6-digit recovery code has been sent to " + email + "."
                    });
                    return;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("[SMTP Error] " + ex.Message);
                    WriteJson(ctx, 500, new { error = "Failed to send recovery email. Please check Admin Email/SMTP settings." });
                    return;
                }
            }

            WriteJson(ctx, 200, new
            {
                ok = true,
                emailSent = false,
                devCode = code,
                message = "Recovery code generated for " + email + " (SMTP not configured yet — ask Admin to enable Email/SMTP)."
            });
        }

        private void HandleUserResetPassword(AppContext ctx)
        {
            var body = ReadJsonBody(ctx);
            string email = GetStr(body, "email").ToLowerInvariant();
            string code = GetStr(body, "code");
            string newPassword = GetStr(body, "newPassword");

            if (!IsValidEmail(email) || string.IsNullOrWhiteSpace(code) || string.IsNullOrEmpty(newPassword) || newPassword.Length < 6)
            {
                WriteJson(ctx, 400, new { error = "Valid email, 6-digit code, and new password (min 6 chars) are required." });
                return;
            }

            string err = null;
            _db.WriteAction(state =>
            {
                var reset = state.PasswordResets.FirstOrDefault(r => string.Equals(r.Email, email, StringComparison.OrdinalIgnoreCase));
                if (reset == null)
                {
                    err = "No active recovery request found. Please request a new code.";
                    return;
                }

                DateTime exp;
                if (!DateTime.TryParse(reset.ExpiresAt, out exp) || exp.ToUniversalTime() <= DateTime.UtcNow)
                {
                    state.PasswordResets.Remove(reset);
                    err = "Recovery code has expired. Please request a new code.";
                    return;
                }

                if (reset.Attempts >= 5)
                {
                    state.PasswordResets.Remove(reset);
                    err = "Too many invalid attempts. Please request a new code.";
                    return;
                }

                if (!string.Equals(reset.Code, code, StringComparison.Ordinal))
                {
                    reset.Attempts++;
                    err = "Invalid recovery code.";
                    return;
                }

                var user = state.Users.FirstOrDefault(u => string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase));
                if (user == null)
                {
                    err = "Student account not found.";
                    return;
                }

                user.PasswordHash = Security.HashPassword(newPassword);
                state.PasswordResets.Remove(reset);
                state.Sessions.RemoveAll(s => s.Role == "user" && s.AccountId == user.Id);
            });

            if (err != null)
            {
                WriteJson(ctx, 400, new { error = err });
                return;
            }

            WriteJson(ctx, 200, new { ok = true, message = "Password updated! You can now sign in with your new password." });
        }

        // ==================== ADMIN AUTH ====================

        private void HandleAdminLogin(AppContext ctx)
        {
            var body = ReadJsonBody(ctx);
            string identifier = GetStr(body, "identifier");
            if (string.IsNullOrWhiteSpace(identifier))
                identifier = GetStr(body, "email");
            string password = GetStr(body, "password");

            if (string.IsNullOrWhiteSpace(identifier) || string.IsNullOrEmpty(password))
            {
                WriteJson(ctx, 400, new { error = "Admin email/username and password are required." });
                return;
            }

            AdminAccount adminMatched = null;
            string signedToken = null;

            _db.WriteAction(state =>
            {
                var admin = state.Admin;
                bool idMatch = string.Equals(admin.Email, identifier, StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(admin.Username, identifier, StringComparison.OrdinalIgnoreCase);

                if (!idMatch || !Security.VerifyPassword(password, admin.PasswordHash))
                    return;

                adminMatched = admin;
                string now = Database.NowIso();
                string tokenId = Security.GenerateSecureToken(24);
                state.Sessions.Add(new SessionRecord
                {
                    TokenId = tokenId,
                    Role = "admin",
                    AccountId = admin.Id,
                    AccountName = admin.Name,
                    AccountEmail = admin.Email,
                    CreatedAt = now,
                    LastSeenAt = now,
                    ExpiresAt = DateTime.UtcNow.AddDays(3).ToString("o")
                });
                signedToken = Security.SignSessionToken(tokenId, "admin", state.SessionSecret);
            });

            if (adminMatched == null)
            {
                WriteJson(ctx, 401, new { error = "Invalid administrator credentials." });
                return;
            }

            SetAuthCookie(ctx, AdminCookieName, signedToken, 3 * 24 * 3600);
            WriteJson(ctx, 200, new
            {
                admin = new { id = adminMatched.Id, name = adminMatched.Name, email = adminMatched.Email, username = adminMatched.Username, role = "admin" }
            });
        }

        private void HandleAdminLogout(AppContext ctx)
        {
            string cookieVal = ctx.Request.GetCookie(AdminCookieName);
            if (!string.IsNullOrWhiteSpace(cookieVal))
            {
                string secret = _db.Read(s => s.SessionSecret);
                string tokenId;
                if (Security.VerifySignedToken(cookieVal, "admin", secret, out tokenId))
                {
                    _db.WriteAction(state => state.Sessions.RemoveAll(s => s.TokenId == tokenId && s.Role == "admin"));
                }
            }
            ClearAuthCookie(ctx, AdminCookieName);
            WriteJson(ctx, 200, new { ok = true });
        }

        private void HandleAdminMe(AppContext ctx)
        {
            var session = GetActiveSession(ctx, AdminCookieName, "admin");
            if (session == null)
            {
                WriteJson(ctx, 200, new { authenticated = false, admin = (object)null });
                return;
            }
            WriteJson(ctx, 200, new
            {
                authenticated = true,
                admin = new { id = session.AccountId, name = session.AccountName, email = session.AccountEmail, role = "admin" }
            });
        }

        private void HandleAdminChangePassword(AppContext ctx)
        {
            if (RequireAdmin(ctx) == null) return;

            var body = ReadJsonBody(ctx);
            string currentPassword = GetStr(body, "currentPassword");
            string newPassword = GetStr(body, "newPassword");

            if (string.IsNullOrEmpty(currentPassword) || string.IsNullOrEmpty(newPassword) || newPassword.Length < 8)
            {
                WriteJson(ctx, 400, new { error = "New password must be at least 8 characters long." });
                return;
            }

            bool ok = _db.Write(state =>
            {
                if (!Security.VerifyPassword(currentPassword, state.Admin.PasswordHash))
                    return false;

                state.Admin.PasswordHash = Security.HashPassword(newPassword);
                state.Admin.UpdatedAt = Database.NowIso();
                return true;
            });

            if (!ok)
            {
                WriteJson(ctx, 401, new { error = "Current administrator password is incorrect." });
                return;
            }

            WriteJson(ctx, 200, new { ok = true, message = "Administrator password updated successfully." });
        }

        // ==================== PUBLIC / CATALOG ====================

        private void HandleOverview(AppContext ctx)
        {
            SessionRecord userSession, adminSession;
            IsUserOrAdminAuthenticated(ctx, out userSession, out adminSession);

            var data = _db.Read(state =>
            {
                var orderedSemesters = state.Semesters.OrderBy(s => s.Id).ToList();
                var currentSemObj = orderedSemesters.FirstOrDefault(s => string.Equals(s.Status, "Current", StringComparison.OrdinalIgnoreCase));
                int completedCount = orderedSemesters.Count(s => string.Equals(s.Status, "Completed", StringComparison.OrdinalIgnoreCase));
                int currentSemId = currentSemObj != null
                    ? currentSemObj.Id
                    : (completedCount > 0 ? orderedSemesters.Where(s => s.Status == "Completed").Max(s => s.Id) : 1);
                int journeyPercent = currentSemObj != null
                    ? (int)Math.Round(currentSemObj.Id / 8.0 * 100.0)
                    : (int)Math.Round(completedCount / 8.0 * 100.0);

                var semesters = orderedSemesters.Select(s =>
                {
                    int subjectCount = state.Subjects.Count(sub => sub.SemesterId == s.Id);
                    int materialCount = state.Materials.Count(m => m.SemesterId == s.Id);
                    return new
                    {
                        id = s.Id,
                        title = s.Title,
                        subtitle = s.Subtitle,
                        status = s.Status,
                        description = s.Description,
                        subjectCount = subjectCount,
                        materialCount = materialCount
                    };
                }).ToList();

                int userUnreadChats = userSession == null
                    ? 0
                    : state.ChatMessages.Count(m => m.UserId == userSession.AccountId && m.SenderRole == "admin" && !m.ReadByUser);

                int adminUnreadChats = adminSession == null
                    ? 0
                    : state.ChatMessages.Count(m => m.SenderRole == "user" && !m.ReadByAdmin);

                return new
                {
                    site = new
                    {
                        name = "MechJourney",
                        owner = "Subham Ghosh",
                        branch = "B.Tech Mechanical Engineering",
                        duration = "4 Years (8 Semesters)",
                        currentSemester = currentSemId,
                        currentSemesterTitle = currentSemObj != null ? currentSemObj.Title : null,
                        completedSemesters = completedCount,
                        journeyPercent = journeyPercent
                    },
                    stats = new
                    {
                        totalSemesters = 8,
                        totalSubjects = state.Subjects.Count,
                        totalMaterials = state.Materials.Count
                    },
                    auth = new
                    {
                        user = userSession == null ? null : new { id = userSession.AccountId, name = userSession.AccountName, email = userSession.AccountEmail, unreadChats = userUnreadChats },
                        admin = adminSession == null ? null : new { id = adminSession.AccountId, name = adminSession.AccountName, email = adminSession.AccountEmail, unreadChats = adminUnreadChats, lanUrls = Program.LanUrls }
                    },
                    motivationNote = state.MotivationNote == null ? null : new
                    {
                        title = state.MotivationNote.Title,
                        message = state.MotivationNote.Message,
                        author = state.MotivationNote.Author,
                        updatedAt = state.MotivationNote.UpdatedAt
                    },
                    semesters = semesters
                };
            });

            WriteJson(ctx, 200, data);
        }

        private void HandleGetSemesters(AppContext ctx)
        {
            var semesters = _db.Read(state => state.Semesters.OrderBy(s => s.Id).Select(s => new
            {
                id = s.Id,
                title = s.Title,
                subtitle = s.Subtitle,
                status = s.Status,
                description = s.Description,
                subjectCount = state.Subjects.Count(sub => sub.SemesterId == s.Id),
                materialCount = state.Materials.Count(m => m.SemesterId == s.Id)
            }).ToList());

            WriteJson(ctx, 200, new { semesters = semesters });
        }

        private void HandleGetSemesterDetail(AppContext ctx, int semesterId)
        {
            var payload = _db.Read(state =>
            {
                var sem = state.Semesters.FirstOrDefault(s => s.Id == semesterId);
                if (sem == null) return null;

                var subjects = state.Subjects
                    .Where(sub => sub.SemesterId == semesterId)
                    .OrderBy(sub => sub.Code)
                    .ThenBy(sub => sub.Name)
                    .Select(sub =>
                    {
                        var mats = state.Materials.Where(m => m.SubjectId == sub.Id).ToList();
                        return new
                        {
                            id = sub.Id,
                            semesterId = sub.SemesterId,
                            code = sub.Code,
                            name = sub.Name,
                            credits = sub.Credits,
                            description = sub.Description,
                            materialCount = mats.Count,
                            counts = new
                            {
                                mid_sem = mats.Count(m => m.Category == "mid_sem"),
                                end_sem = mats.Count(m => m.Category == "end_sem"),
                                lab_record = mats.Count(m => m.Category == "lab_record"),
                                class_notes = mats.Count(m => m.Category == "class_notes"),
                                youtube = mats.Count(m => m.Category == "youtube"),
                                project = mats.Count(m => m.Category == "project")
                            }
                        };
                    }).ToList();

                return new
                {
                    semester = new
                    {
                        id = sem.Id,
                        title = sem.Title,
                        subtitle = sem.Subtitle,
                        status = sem.Status,
                        description = sem.Description
                    },
                    subjects = subjects
                };
            });

            if (payload == null)
            {
                WriteJson(ctx, 404, new { error = "Semester not found." });
                return;
            }

            WriteJson(ctx, 200, payload);
        }

        private void HandleGetSubjectDetail(AppContext ctx, string subjectId)
        {
            SessionRecord userSession, adminSession;
            bool canAccessMaterials = IsUserOrAdminAuthenticated(ctx, out userSession, out adminSession);

            var payload = _db.Read(state =>
            {
                var sub = state.Subjects.FirstOrDefault(x => x.Id == subjectId);
                if (sub == null) return null;

                var sem = state.Semesters.FirstOrDefault(s => s.Id == sub.SemesterId);
                var mats = state.Materials
                    .Where(m => m.SubjectId == sub.Id)
                    .OrderByDescending(m => m.CreatedAt)
                    .Select(m => FormatMaterialDto(m, canAccessMaterials))
                    .ToList();

                return new
                {
                    requiresLogin = !canAccessMaterials,
                    semester = sem == null ? null : new { id = sem.Id, title = sem.Title, subtitle = sem.Subtitle, status = sem.Status },
                    subject = new
                    {
                        id = sub.Id,
                        semesterId = sub.SemesterId,
                        code = sub.Code,
                        name = sub.Name,
                        credits = sub.Credits,
                        description = sub.Description
                    },
                    materials = mats
                };
            });

            if (payload == null)
            {
                WriteJson(ctx, 404, new { error = "Subject not found." });
                return;
            }

            WriteJson(ctx, 200, payload);
        }

        private void HandleSearch(AppContext ctx)
        {
            SessionRecord userSession, adminSession;
            bool canAccessMaterials = IsUserOrAdminAuthenticated(ctx, out userSession, out adminSession);

            string q = (ctx.Request.QueryString["q"] ?? "").Trim();
            string semParam = (ctx.Request.QueryString["semester"] ?? "").Trim();
            string catParam = (ctx.Request.QueryString["category"] ?? "").Trim();

            int filterSem = 0;
            int.TryParse(semParam, out filterSem);

            var results = _db.Read(state =>
            {
                var subjectsQuery = state.Subjects.AsEnumerable();
                var materialsQuery = state.Materials.AsEnumerable();

                if (filterSem > 0)
                {
                    subjectsQuery = subjectsQuery.Where(s => s.SemesterId == filterSem);
                    materialsQuery = materialsQuery.Where(m => m.SemesterId == filterSem);
                }
                if (!string.IsNullOrEmpty(catParam))
                {
                    materialsQuery = materialsQuery.Where(m => m.Category == catParam);
                }

                if (!string.IsNullOrEmpty(q))
                {
                    string ql = q.ToLowerInvariant();
                    subjectsQuery = subjectsQuery.Where(s =>
                        (s.Name ?? "").ToLowerInvariant().Contains(ql) ||
                        (s.Code ?? "").ToLowerInvariant().Contains(ql) ||
                        (s.Description ?? "").ToLowerInvariant().Contains(ql));

                    materialsQuery = materialsQuery.Where(m =>
                    {
                        var sub = state.Subjects.FirstOrDefault(s => s.Id == m.SubjectId);
                        return (m.Title ?? "").ToLowerInvariant().Contains(ql) ||
                               (m.Description ?? "").ToLowerInvariant().Contains(ql) ||
                               (m.Tag ?? "").ToLowerInvariant().Contains(ql) ||
                               (m.FileName ?? "").ToLowerInvariant().Contains(ql) ||
                               (sub != null && ((sub.Name ?? "").ToLowerInvariant().Contains(ql) || (sub.Code ?? "").ToLowerInvariant().Contains(ql)));
                    });
                }

                var subList = subjectsQuery.Select(s => new
                {
                    id = s.Id,
                    semesterId = s.SemesterId,
                    code = s.Code,
                    name = s.Name,
                    credits = s.Credits,
                    description = s.Description,
                    materialCount = state.Materials.Count(m => m.SubjectId == s.Id)
                }).Take(50).ToList();

                var matList = materialsQuery.OrderByDescending(m => m.CreatedAt).Select(m =>
                {
                    var sub = state.Subjects.FirstOrDefault(s => s.Id == m.SubjectId);
                    return new
                    {
                        id = m.Id,
                        semesterId = m.SemesterId,
                        subjectId = m.SubjectId,
                        subjectName = sub == null ? "" : sub.Name,
                        subjectCode = sub == null ? "" : sub.Code,
                        category = m.Category,
                        title = m.Title,
                        description = m.Description,
                        tag = m.Tag,
                        fileName = m.FileName,
                        fileSizeBytes = m.FileSizeBytes,
                        youtubeUrl = canAccessMaterials ? m.YoutubeUrl : null,
                        youtubeVideoId = canAccessMaterials ? m.YoutubeVideoId : null,
                        fileUrl = (canAccessMaterials && m.Category != "youtube") ? "/api/materials/" + m.Id + "/file" : null,
                        locked = !canAccessMaterials
                    };
                }).Take(adminSession != null ? 500 : 120).ToList();

                return new
                {
                    requiresLogin = !canAccessMaterials,
                    subjects = subList,
                    materials = matList
                };
            });

            WriteJson(ctx, 200, results);
        }

        private void HandleMaterialFile(AppContext ctx, string materialId)
        {
            SessionRecord userSession, adminSession;
            if (!IsUserOrAdminAuthenticated(ctx, out userSession, out adminSession))
            {
                WriteJson(ctx, 401, new { error = "Please log in to view or download study materials." });
                return;
            }

            var mat = _db.Write(state =>
            {
                var found = state.Materials.FirstOrDefault(m => m.Id == materialId);
                if (found != null) found.ViewCount++;
                return found;
            });

            if (mat == null || mat.Category == "youtube" || string.IsNullOrEmpty(mat.StoredRelativePath))
            {
                WriteJson(ctx, 404, new { error = "PDF file not found." });
                return;
            }

            string fullPath = Path.GetFullPath(Path.Combine(_db.UploadsRoot, mat.StoredRelativePath));
            string rootFull = Path.GetFullPath(_db.UploadsRoot);
            if (!fullPath.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase) || !File.Exists(fullPath))
            {
                WriteJson(ctx, 404, new { error = "Stored PDF file missing on disk." });
                return;
            }

            bool isDownload = string.Equals(ctx.Request.QueryString["download"], "1", StringComparison.Ordinal);
            string safeDownloadName = Security.SanitizeFileName(mat.FileName ?? (mat.Title + ".pdf"));

            byte[] fileBytes = File.ReadAllBytes(fullPath);
            ctx.Response.StatusCode = 200;
            ctx.Response.ContentType = "application/pdf";
            ctx.Response.AddHeader("Content-Disposition",
                (isDownload ? "attachment" : "inline") + "; filename=\"" + safeDownloadName + "\"");
            ctx.Response.AddHeader("X-Content-Type-Options", "nosniff");
            ctx.Response.WriteBytes(fileBytes);
        }

        private void HandleMaterialViewTrack(AppContext ctx, string materialId)
        {
            SessionRecord userSession, adminSession;
            if (!IsUserOrAdminAuthenticated(ctx, out userSession, out adminSession))
            {
                WriteJson(ctx, 401, new { error = "Login required." });
                return;
            }

            bool found = _db.Write(state =>
            {
                var mat = state.Materials.FirstOrDefault(m => m.Id == materialId);
                if (mat == null) return false;
                mat.ViewCount++;
                return true;
            });

            WriteJson(ctx, found ? 200 : 404, new { ok = found });
        }

        // ==================== ANALYTICS TRACKING ====================

        private void HandleTrackAnalytics(AppContext ctx)
        {
            var body = ReadJsonBody(ctx);
            string eventType = GetStr(body, "type"); // visit | semester | subject
            int semesterId = GetInt(body, "semesterId");
            string subjectId = GetStr(body, "subjectId");

            string visitorId = ctx.Request.GetCookie(VisitorCookieName);
            bool needSetCookie = false;
            if (string.IsNullOrWhiteSpace(visitorId) || visitorId.Length < 8)
            {
                visitorId = "vis_" + Security.GenerateSecureToken(12);
                needSetCookie = true;
            }

            _db.WriteAction(state =>
            {
                if (!state.Analytics.UniqueVisitorIds.Contains(visitorId))
                {
                    state.Analytics.UniqueVisitorIds.Add(visitorId);
                }

                if (eventType == "visit")
                {
                    state.Analytics.TotalVisits++;
                    string today = Database.TodayKey();
                    if (state.Analytics.DailyVisits.ContainsKey(today))
                        state.Analytics.DailyVisits[today]++;
                    else
                        state.Analytics.DailyVisits[today] = 1;
                }
                else if (eventType == "semester" && semesterId >= 1 && semesterId <= 8)
                {
                    var sem = state.Semesters.FirstOrDefault(s => s.Id == semesterId);
                    if (sem != null) sem.ViewCount++;
                }
                else if (eventType == "subject" && !string.IsNullOrEmpty(subjectId))
                {
                    var sub = state.Subjects.FirstOrDefault(s => s.Id == subjectId);
                    if (sub != null) sub.ViewCount++;
                }
            });

            if (needSetCookie)
            {
                SetAuthCookie(ctx, VisitorCookieName, visitorId, 365 * 24 * 3600);
            }
            WriteJson(ctx, 200, new { ok = true });
        }

        // ==================== ADMIN CRUD & ANALYTICS ====================

        private void HandleAdminAnalytics(AppContext ctx)
        {
            if (RequireAdmin(ctx) == null) return;

            var payload = _db.Read(state =>
            {
                DateTime now = DateTime.UtcNow;
                DateTime activeThreshold = now.AddMinutes(-15);

                // Distinct active logged-in users (user sessions active in last 15 mins or non-expired)
                var activeUserSessions = state.Sessions
                    .Where(s => s.Role == "user")
                    .Where(s =>
                    {
                        DateTime exp, lastSeen;
                        bool notExpired = DateTime.TryParse(s.ExpiresAt, out exp) && exp.ToUniversalTime() > now;
                        bool recentlyActive = DateTime.TryParse(s.LastSeenAt, out lastSeen) && lastSeen.ToUniversalTime() >= activeThreshold;
                        return notExpired && recentlyActive;
                    })
                    .Select(s => s.AccountId)
                    .Distinct()
                    .Count();

                var totalActiveUserSessions = state.Sessions
                    .Where(s => s.Role == "user")
                    .Where(s =>
                    {
                        DateTime exp;
                        return DateTime.TryParse(s.ExpiresAt, out exp) && exp.ToUniversalTime() > now;
                    })
                    .Select(s => s.AccountId)
                    .Distinct()
                    .Count();

                var semesterViews = state.Semesters
                    .OrderBy(s => s.Id)
                    .Select(s => new
                    {
                        semesterId = s.Id,
                        title = s.Title,
                        status = s.Status,
                        views = s.ViewCount,
                        subjectCount = state.Subjects.Count(sub => sub.SemesterId == s.Id),
                        materialCount = state.Materials.Count(m => m.SemesterId == s.Id)
                    }).ToList();

                var subjectViews = state.Subjects
                    .OrderByDescending(sub => sub.ViewCount)
                    .ThenBy(sub => sub.SemesterId)
                    .Select(sub => new
                    {
                        subjectId = sub.Id,
                        semesterId = sub.SemesterId,
                        code = sub.Code,
                        name = sub.Name,
                        views = sub.ViewCount,
                        materialCount = state.Materials.Count(m => m.SubjectId == sub.Id)
                    }).ToList();

                var recentUsers = state.Users
                    .OrderByDescending(u => u.LastLoginAt ?? u.CreatedAt)
                    .Take(10)
                    .Select(u => new
                    {
                        id = u.Id,
                        name = u.Name,
                        email = u.Email,
                        createdAt = u.CreatedAt,
                        lastLoginAt = u.LastLoginAt
                    }).ToList();

                return new
                {
                    summary = new
                    {
                        totalVisitors = state.Analytics.UniqueVisitorIds.Count,
                        totalVisits = state.Analytics.TotalVisits,
                        totalRegisteredUsers = state.Users.Count,
                        currentlyLoggedInUsers = activeUserSessions,
                        activeValidUserSessions = totalActiveUserSessions,
                        totalSubjects = state.Subjects.Count,
                        totalMaterials = state.Materials.Count
                    },
                    semesterViews = semesterViews,
                    subjectViews = subjectViews,
                    dailyVisits = state.Analytics.DailyVisits,
                    recentUsers = recentUsers
                };
            });

            WriteJson(ctx, 200, payload);
        }

        private void HandleAdminUpdateMotivationNote(AppContext ctx)
        {
            if (RequireAdmin(ctx) == null) return;

            var body = ReadJsonBody(ctx);
            string title = GetStr(body, "title");
            string message = GetStr(body, "message");
            string author = GetStr(body, "author");

            if (string.IsNullOrWhiteSpace(message))
            {
                WriteJson(ctx, 400, new { error = "Motivational quick note message cannot be empty." });
                return;
            }
            if (message.Length > 280)
            {
                WriteJson(ctx, 400, new { error = "Quick note message must be 280 characters or fewer." });
                return;
            }

            var updated = _db.Write(state =>
            {
                if (state.MotivationNote == null)
                    state.MotivationNote = new MotivationNote();

                state.MotivationNote.Title = string.IsNullOrWhiteSpace(title) ? "Quick Note" : title;
                state.MotivationNote.Message = message;
                state.MotivationNote.Author = string.IsNullOrWhiteSpace(author) ? state.Admin.Name : author;
                state.MotivationNote.UpdatedAt = Database.NowIso();
                return state.MotivationNote;
            });

            WriteJson(ctx, 200, new { motivationNote = updated });
        }

        private void HandleAdminUpdateSemester(AppContext ctx, int semesterId)
        {
            if (RequireAdmin(ctx) == null) return;

            var body = ReadJsonBody(ctx);
            string title = GetStr(body, "title");
            string subtitle = GetStr(body, "subtitle");
            string status = GetStr(body, "status");
            string description = GetStr(body, "description");

            var updated = _db.Write(state =>
            {
                var sem = state.Semesters.FirstOrDefault(s => s.Id == semesterId);
                if (sem == null) return null;

                if (!string.IsNullOrWhiteSpace(title)) sem.Title = title;
                if (!string.IsNullOrWhiteSpace(subtitle)) sem.Subtitle = subtitle;
                if (status == "Completed" || status == "Current" || status == "Upcoming") sem.Status = status;
                if (description != null) sem.Description = description;
                return sem;
            });

            if (updated == null)
            {
                WriteJson(ctx, 404, new { error = "Semester not found." });
                return;
            }
            WriteJson(ctx, 200, new { semester = updated });
        }

        private void HandleAdminCreateSubject(AppContext ctx)
        {
            if (RequireAdmin(ctx) == null) return;

            var body = ReadJsonBody(ctx);
            int semesterId = GetInt(body, "semesterId");
            string code = GetStr(body, "code").ToUpperInvariant();
            string name = GetStr(body, "name");
            string credits = GetStr(body, "credits");
            string description = GetStr(body, "description");

            if (semesterId < 1 || semesterId > 8)
            {
                WriteJson(ctx, 400, new { error = "Semester must be between 1 and 8." });
                return;
            }
            if (string.IsNullOrWhiteSpace(name))
            {
                WriteJson(ctx, 400, new { error = "Subject name is required." });
                return;
            }

            string now = Database.NowIso();
            var subject = new SubjectRecord
            {
                Id = "sub_" + Guid.NewGuid().ToString("N").Substring(0, 10),
                SemesterId = semesterId,
                Code = string.IsNullOrWhiteSpace(code) ? "ME-" + semesterId + "0" : code,
                Name = name,
                Credits = string.IsNullOrWhiteSpace(credits) ? "3" : credits,
                Description = description,
                ViewCount = 0,
                CreatedAt = now,
                UpdatedAt = now
            };

            _db.WriteAction(state => state.Subjects.Add(subject));
            WriteJson(ctx, 201, new { subject = subject });
        }

        private void HandleAdminUpdateSubject(AppContext ctx, string subjectId)
        {
            if (RequireAdmin(ctx) == null) return;

            var body = ReadJsonBody(ctx);
            int semesterId = GetInt(body, "semesterId");
            string code = GetStr(body, "code").ToUpperInvariant();
            string name = GetStr(body, "name");
            string credits = GetStr(body, "credits");
            string description = GetStr(body, "description");

            var updated = _db.Write(state =>
            {
                var sub = state.Subjects.FirstOrDefault(s => s.Id == subjectId);
                if (sub == null) return null;

                if (semesterId >= 1 && semesterId <= 8 && semesterId != sub.SemesterId)
                {
                    sub.SemesterId = semesterId;
                    foreach (var mat in state.Materials.Where(m => m.SubjectId == sub.Id))
                    {
                        mat.SemesterId = semesterId;
                    }
                }
                if (!string.IsNullOrWhiteSpace(code)) sub.Code = code;
                if (!string.IsNullOrWhiteSpace(name)) sub.Name = name;
                if (!string.IsNullOrWhiteSpace(credits)) sub.Credits = credits;
                if (description != null) sub.Description = description;
                sub.UpdatedAt = Database.NowIso();
                return sub;
            });

            if (updated == null)
            {
                WriteJson(ctx, 404, new { error = "Subject not found." });
                return;
            }

            WriteJson(ctx, 200, new { subject = updated });
        }

        private void HandleAdminDeleteSubject(AppContext ctx, string subjectId)
        {
            if (RequireAdmin(ctx) == null) return;

            List<string> pathsToDelete = new List<string>();
            bool deleted = _db.Write(state =>
            {
                var sub = state.Subjects.FirstOrDefault(s => s.Id == subjectId);
                if (sub == null) return false;

                var mats = state.Materials.Where(m => m.SubjectId == subjectId).ToList();
                foreach (var m in mats)
                {
                    if (!string.IsNullOrEmpty(m.StoredRelativePath))
                        pathsToDelete.Add(m.StoredRelativePath);
                }
                state.Materials.RemoveAll(m => m.SubjectId == subjectId);
                state.Subjects.Remove(sub);
                return true;
            });

            if (!deleted)
            {
                WriteJson(ctx, 404, new { error = "Subject not found." });
                return;
            }

            foreach (string rel in pathsToDelete)
            {
                TryDeleteUploadedFile(rel);
            }

            WriteJson(ctx, 200, new { ok = true });
        }

        private void HandleAdminUploadPdf(AppContext ctx)
        {
            if (RequireAdmin(ctx) == null) return;

            MultipartFormData form;
            using (var bodyStream = ctx.Request.OpenBodyStream())
            {
                form = MultipartParser.Parse(bodyStream, ctx.Request.ContentType, MaxPdfRequestBytes, 80);
            }

            string subjectId = form.Fields.ContainsKey("subjectId") ? form.Fields["subjectId"].Trim() : "";
            string category = form.Fields.ContainsKey("category") ? form.Fields["category"].Trim() : "";
            string title = form.Fields.ContainsKey("title") ? form.Fields["title"].Trim() : "";
            string description = form.Fields.ContainsKey("description") ? form.Fields["description"].Trim() : "";
            string tag = form.Fields.ContainsKey("tag") ? form.Fields["tag"].Trim() : "";

            if (category == "youtube" || !Database.ValidCategories.Contains(category))
            {
                WriteJson(ctx, 400, new { error = "Invalid PDF material category." });
                return;
            }
            if (string.IsNullOrWhiteSpace(title))
            {
                WriteJson(ctx, 400, new { error = "Material title is required." });
                return;
            }
            if (!form.Files.ContainsKey("file") || form.Files["file"].Data == null || form.Files["file"].Data.Length == 0)
            {
                WriteJson(ctx, 400, new { error = "Please select a PDF file to upload." });
                return;
            }

            MultipartFile uploaded = form.Files["file"];
            if (uploaded.Data.LongLength > MaxPdfBytes)
            {
                WriteJson(ctx, 400, new { error = "PDF file exceeds maximum allowed size (80 MB)." });
                return;
            }
            if (!Security.IsValidPdfHeader(uploaded.Data))
            {
                WriteJson(ctx, 400, new { error = "Invalid file format. Only valid PDF documents (%PDF-) are allowed." });
                return;
            }

            SubjectRecord sub = _db.Read(state => state.Subjects.FirstOrDefault(s => s.Id == subjectId));
            if (sub == null)
            {
                WriteJson(ctx, 404, new { error = "Target subject not found." });
                return;
            }

            string matId = "mat_" + Guid.NewGuid().ToString("N").Substring(0, 12);
            string safeFile = Security.SanitizeFileName(uploaded.FileName);
            string relDir = Path.Combine("sem-" + sub.SemesterId, sub.Id);
            string absDir = Path.Combine(_db.UploadsRoot, relDir);
            Directory.CreateDirectory(absDir);

            string storedName = matId + "_" + safeFile;
            string relPath = Path.Combine(relDir, storedName);
            string absPath = Path.Combine(_db.UploadsRoot, relPath);
            File.WriteAllBytes(absPath, uploaded.Data);

            string now = Database.NowIso();
            var material = new MaterialRecord
            {
                Id = matId,
                SemesterId = sub.SemesterId,
                SubjectId = sub.Id,
                Category = category,
                Title = title,
                Description = description,
                Tag = tag,
                FileName = safeFile,
                StoredRelativePath = relPath,
                FileSizeBytes = uploaded.Data.LongLength,
                ViewCount = 0,
                CreatedAt = now,
                UpdatedAt = now
            };

            _db.WriteAction(state => state.Materials.Add(material));
            BroadcastMaterialNotification(sub, material);
            WriteJson(ctx, 201, new { material = FormatMaterialDto(material, true) });
        }

        private void HandleAdminCreateYoutube(AppContext ctx)
        {
            if (RequireAdmin(ctx) == null) return;

            var body = ReadJsonBody(ctx);
            string subjectId = GetStr(body, "subjectId");
            string title = GetStr(body, "title");
            string description = GetStr(body, "description");
            string tag = GetStr(body, "tag");
            string youtubeUrl = GetStr(body, "youtubeUrl");

            if (string.IsNullOrWhiteSpace(title))
            {
                WriteJson(ctx, 400, new { error = "Video title is required." });
                return;
            }

            string videoId = ExtractYoutubeId(youtubeUrl);
            if (string.IsNullOrEmpty(videoId))
            {
                WriteJson(ctx, 400, new { error = "Please enter a valid YouTube video URL (youtube.com or youtu.be)." });
                return;
            }

            SubjectRecord sub = _db.Read(state => state.Subjects.FirstOrDefault(s => s.Id == subjectId));
            if (sub == null)
            {
                WriteJson(ctx, 404, new { error = "Target subject not found." });
                return;
            }

            string now = Database.NowIso();
            var material = new MaterialRecord
            {
                Id = "mat_" + Guid.NewGuid().ToString("N").Substring(0, 12),
                SemesterId = sub.SemesterId,
                SubjectId = sub.Id,
                Category = "youtube",
                Title = title,
                Description = description,
                Tag = tag,
                YoutubeUrl = "https://www.youtube.com/watch?v=" + videoId,
                YoutubeVideoId = videoId,
                ViewCount = 0,
                CreatedAt = now,
                UpdatedAt = now
            };

            _db.WriteAction(state => state.Materials.Add(material));
            BroadcastMaterialNotification(sub, material);
            WriteJson(ctx, 201, new { material = FormatMaterialDto(material, true) });
        }

        private void HandleAdminUpdateMaterial(AppContext ctx, string materialId)
        {
            if (RequireAdmin(ctx) == null) return;

            var body = ReadJsonBody(ctx);
            string title = GetStr(body, "title");
            string description = GetStr(body, "description");
            string tag = GetStr(body, "tag");
            string youtubeUrl = GetStr(body, "youtubeUrl");

            string validationErr = null;
            var updated = _db.Write(state =>
            {
                var mat = state.Materials.FirstOrDefault(m => m.Id == materialId);
                if (mat == null) return null;

                if (!string.IsNullOrWhiteSpace(title)) mat.Title = title;
                if (description != null) mat.Description = description;
                if (tag != null) mat.Tag = tag;

                if (mat.Category == "youtube" && !string.IsNullOrWhiteSpace(youtubeUrl))
                {
                    string vid = ExtractYoutubeId(youtubeUrl);
                    if (string.IsNullOrEmpty(vid))
                    {
                        validationErr = "Invalid YouTube URL.";
                        return null;
                    }
                    mat.YoutubeVideoId = vid;
                    mat.YoutubeUrl = "https://www.youtube.com/watch?v=" + vid;
                }

                mat.UpdatedAt = Database.NowIso();
                return mat;
            });

            if (validationErr != null)
            {
                WriteJson(ctx, 400, new { error = validationErr });
                return;
            }
            if (updated == null)
            {
                WriteJson(ctx, 404, new { error = "Material not found." });
                return;
            }

            WriteJson(ctx, 200, new { material = FormatMaterialDto(updated, true) });
        }

        private void HandleAdminDeleteMaterial(AppContext ctx, string materialId)
        {
            if (RequireAdmin(ctx) == null) return;

            string relPath = null;
            bool deleted = _db.Write(state =>
            {
                var mat = state.Materials.FirstOrDefault(m => m.Id == materialId);
                if (mat == null) return false;
                relPath = mat.StoredRelativePath;
                state.Materials.Remove(mat);
                return true;
            });

            if (!deleted)
            {
                WriteJson(ctx, 404, new { error = "Material not found." });
                return;
            }

            if (!string.IsNullOrEmpty(relPath))
            {
                TryDeleteUploadedFile(relPath);
            }

            WriteJson(ctx, 200, new { ok = true });
        }

        // ==================== 1-TO-1 STUDENT <-> ADMIN CHAT ====================

        private static bool IsAdminOnline(DatabaseState state)
        {
            DateTime now = DateTime.UtcNow;
            DateTime threshold = now.AddSeconds(-40);
            return state.Sessions.Any(s =>
            {
                if (s.Role != "admin") return false;
                DateTime exp, seen;
                return DateTime.TryParse(s.ExpiresAt, out exp) && exp.ToUniversalTime() > now &&
                       DateTime.TryParse(s.LastSeenAt, out seen) && seen.ToUniversalTime() >= threshold;
            });
        }

        private static object FormatChatMessageDto(ChatMessageRecord m, string adminName, string userName)
        {
            string mType = string.IsNullOrEmpty(m.MessageType) ? "text" : m.MessageType;
            return new
            {
                id = m.Id,
                senderRole = m.SenderRole,
                senderName = m.SenderRole == "admin" ? adminName : userName,
                messageType = mType,
                text = m.Text,
                audioUrl = mType == "voice" ? "/api/chat/voice/" + m.Id : null,
                durationSeconds = m.DurationSeconds,
                createdAt = m.CreatedAt
            };
        }

        private void HandleUserChatGet(AppContext ctx)
        {
            var userSession = GetActiveSession(ctx, UserCookieName, "user");
            if (userSession == null)
            {
                WriteJson(ctx, 401, new { error = "Please sign in as a student to chat with Subham Ghosh." });
                return;
            }

            bool adminOnline = false;
            string adminName = "Subham Ghosh";
            var messages = _db.Write(state =>
            {
                adminOnline = IsAdminOnline(state);
                adminName = state.Admin.Name;
                var list = state.ChatMessages
                    .Where(m => m.UserId == userSession.AccountId)
                    .OrderBy(m => m.CreatedAt)
                    .ToList();

                foreach (var msg in list)
                {
                    if (msg.SenderRole == "admin") msg.ReadByUser = true;
                }

                return list.Select(m => FormatChatMessageDto(m, state.Admin.Name, m.UserName)).ToList();
            });

            WriteJson(ctx, 200, new
            {
                adminName = adminName,
                adminOnline = adminOnline,
                messages = messages
            });
        }

        private void HandleUserChatSend(AppContext ctx)
        {
            var userSession = GetActiveSession(ctx, UserCookieName, "user");
            if (userSession == null)
            {
                WriteJson(ctx, 401, new { error = "Please sign in as a student to send a message." });
                return;
            }

            var body = ReadJsonBody(ctx);
            string text = GetStr(body, "text");
            if (string.IsNullOrWhiteSpace(text))
            {
                WriteJson(ctx, 400, new { error = "Message cannot be empty." });
                return;
            }
            if (text.Length > 1000)
            {
                WriteJson(ctx, 400, new { error = "Message must be 1000 characters or fewer." });
                return;
            }

            var msg = new ChatMessageRecord
            {
                Id = "msg_" + Guid.NewGuid().ToString("N").Substring(0, 12),
                UserId = userSession.AccountId,
                UserName = userSession.AccountName,
                UserEmail = userSession.AccountEmail,
                SenderRole = "user",
                Text = text,
                ReadByAdmin = false,
                ReadByUser = true,
                CreatedAt = Database.NowIso()
            };

            _db.WriteAction(state => state.ChatMessages.Add(msg));
            WriteJson(ctx, 201, new
            {
                message = new
                {
                    id = msg.Id,
                    senderRole = msg.SenderRole,
                    senderName = msg.UserName,
                    text = msg.Text,
                    createdAt = msg.CreatedAt
                }
            });
        }

        private void HandleAdminChatsList(AppContext ctx)
        {
            if (RequireAdmin(ctx) == null) return;

            var payload = _db.Read(state =>
            {
                var threads = state.Users.Select(u =>
                {
                    var msgs = state.ChatMessages
                        .Where(m => m.UserId == u.Id)
                        .OrderBy(m => m.CreatedAt)
                        .ToList();
                    var last = msgs.LastOrDefault();
                    int unread = msgs.Count(m => m.SenderRole == "user" && !m.ReadByAdmin);
                    return new
                    {
                        userId = u.Id,
                        name = u.Name,
                        email = u.Email,
                        isOnline = IsUserOnline(state, u.Id),
                        unreadCount = unread,
                        totalMessages = msgs.Count,
                        lastMessage = last != null ? last.Text : null,
                        lastSenderRole = last != null ? last.SenderRole : null,
                        lastMessageAt = last != null ? last.CreatedAt : u.CreatedAt
                    };
                })
                .OrderByDescending(t => t.unreadCount > 0)
                .ThenByDescending(t => t.totalMessages > 0)
                .ThenByDescending(t => t.lastMessageAt)
                .ToList();

                int totalUnread = state.ChatMessages.Count(m => m.SenderRole == "user" && !m.ReadByAdmin);
                return new { totalUnread = totalUnread, threads = threads };
            });

            WriteJson(ctx, 200, payload);
        }

        private void HandleAdminChatGetThread(AppContext ctx, string userId)
        {
            if (RequireAdmin(ctx) == null) return;

            var payload = _db.Write(state =>
            {
                var user = state.Users.FirstOrDefault(u => u.Id == userId);
                if (user == null) return null;

                var list = state.ChatMessages
                    .Where(m => m.UserId == userId)
                    .OrderBy(m => m.CreatedAt)
                    .ToList();

                foreach (var msg in list)
                {
                    if (msg.SenderRole == "user") msg.ReadByAdmin = true;
                }

                return new
                {
                    user = new { id = user.Id, name = user.Name, email = user.Email, isOnline = IsUserOnline(state, user.Id) },
                    messages = list.Select(m => FormatChatMessageDto(m, state.Admin.Name, user.Name)).ToList()
                };
            });

            if (payload == null)
            {
                WriteJson(ctx, 404, new { error = "Student account not found." });
                return;
            }

            WriteJson(ctx, 200, payload);
        }

        private void HandleAdminChatSend(AppContext ctx, string userId)
        {
            var adminSession = RequireAdmin(ctx);
            if (adminSession == null) return;

            var body = ReadJsonBody(ctx);
            string text = GetStr(body, "text");
            if (string.IsNullOrWhiteSpace(text))
            {
                WriteJson(ctx, 400, new { error = "Reply message cannot be empty." });
                return;
            }
            if (text.Length > 1000)
            {
                WriteJson(ctx, 400, new { error = "Reply must be 1000 characters or fewer." });
                return;
            }

            ChatMessageRecord created = null;
            string notFoundErr = null;

            _db.WriteAction(state =>
            {
                var user = state.Users.FirstOrDefault(u => u.Id == userId);
                if (user == null)
                {
                    notFoundErr = "Student account not found.";
                    return;
                }

                created = new ChatMessageRecord
                {
                    Id = "msg_" + Guid.NewGuid().ToString("N").Substring(0, 12),
                    UserId = user.Id,
                    UserName = user.Name,
                    UserEmail = user.Email,
                    SenderRole = "admin",
                    Text = text,
                    ReadByAdmin = true,
                    ReadByUser = false,
                    CreatedAt = Database.NowIso()
                };
                state.ChatMessages.Add(created);
            });

            if (notFoundErr != null)
            {
                WriteJson(ctx, 404, new { error = notFoundErr });
                return;
            }

            WriteJson(ctx, 201, new
            {
                message = new
                {
                    id = created.Id,
                    senderRole = created.SenderRole,
                    senderName = adminSession.AccountName,
                    messageType = "text",
                    text = created.Text,
                    audioUrl = (string)null,
                    durationSeconds = 0,
                    createdAt = created.CreatedAt
                }
            });
        }

        private void HandleUserVoiceSend(AppContext ctx)
        {
            var userSession = GetActiveSession(ctx, UserCookieName, "user");
            if (userSession == null)
            {
                WriteJson(ctx, 401, new { error = "Please sign in as a student to send a voice message." });
                return;
            }
            SaveVoiceMessage(ctx, userSession.AccountId, userSession.AccountName, userSession.AccountEmail, "user", userSession.AccountName);
        }

        private void HandleAdminVoiceSend(AppContext ctx, string userId)
        {
            var adminSession = RequireAdmin(ctx);
            if (adminSession == null) return;

            var targetUser = _db.Read(state => state.Users.FirstOrDefault(u => u.Id == userId));
            if (targetUser == null)
            {
                WriteJson(ctx, 404, new { error = "Student account not found." });
                return;
            }
            SaveVoiceMessage(ctx, targetUser.Id, targetUser.Name, targetUser.Email, "admin", adminSession.AccountName);
        }

        private void SaveVoiceMessage(AppContext ctx, string threadUserId, string userName, string userEmail, string senderRole, string senderDisplayName)
        {
            const int MaxAudioBytes = 5 * 1024 * 1024;
            MultipartFormData form;
            using (var stream = ctx.Request.OpenBodyStream())
            {
                form = MultipartParser.Parse(stream, ctx.Request.ContentType, MaxAudioBytes);
            }

            if (!form.Files.ContainsKey("audio") || form.Files["audio"].Data == null || form.Files["audio"].Data.Length == 0)
            {
                WriteJson(ctx, 400, new { error = "Missing voice recording data." });
                return;
            }

            MultipartFile audio = form.Files["audio"];
            string ct = (audio.ContentType ?? "audio/webm").Split(';')[0].Trim().ToLowerInvariant();
            string ext = ".webm";
            if (ct.Contains("ogg")) ext = ".ogg";
            else if (ct.Contains("mp4") || ct.Contains("m4a")) ext = ".m4a";
            else if (ct.Contains("wav")) ext = ".wav";
            else if (ct.Contains("mpeg") || ct.Contains("mp3")) ext = ".mp3";
            else ct = "audio/webm";

            int duration = 0;
            if (form.Fields.ContainsKey("duration"))
                int.TryParse(form.Fields["duration"], out duration);

            string msgId = "msg_" + Guid.NewGuid().ToString("N").Substring(0, 12);
            string relDir = Path.Combine("chat-voice", threadUserId);
            string absDir = Path.Combine(_db.UploadsRoot, relDir);
            Directory.CreateDirectory(absDir);

            string relPath = Path.Combine(relDir, msgId + ext);
            string absPath = Path.Combine(_db.UploadsRoot, relPath);
            File.WriteAllBytes(absPath, audio.Data);

            var msg = new ChatMessageRecord
            {
                Id = msgId,
                UserId = threadUserId,
                UserName = userName,
                UserEmail = userEmail,
                SenderRole = senderRole,
                MessageType = "voice",
                Text = "Voice message (" + duration + "s)",
                AudioRelativePath = relPath,
                AudioMimeType = ct,
                DurationSeconds = duration,
                ReadByAdmin = senderRole == "admin",
                ReadByUser = senderRole == "user",
                CreatedAt = Database.NowIso()
            };

            _db.WriteAction(state => state.ChatMessages.Add(msg));
            WriteJson(ctx, 201, new
            {
                message = FormatChatMessageDto(msg, senderRole == "admin" ? senderDisplayName : "Subham Ghosh", userName)
            });
        }

        private void HandleGetVoiceMessage(AppContext ctx, string msgId)
        {
            SessionRecord userSession, adminSession;
            if (!IsUserOrAdminAuthenticated(ctx, out userSession, out adminSession))
            {
                WriteJson(ctx, 401, new { error = "Authentication required." });
                return;
            }

            var msg = _db.Read(state => state.ChatMessages.FirstOrDefault(m => m.Id == msgId));
            if (msg == null || msg.MessageType != "voice" || string.IsNullOrEmpty(msg.AudioRelativePath))
            {
                WriteJson(ctx, 404, new { error = "Voice message not found." });
                return;
            }

            // Strict 1-to-1 privacy: only Admin OR the exact student owning this thread
            if (adminSession == null && (userSession == null || userSession.AccountId != msg.UserId))
            {
                WriteJson(ctx, 403, new { error = "Access denied." });
                return;
            }

            string fullPath = Path.GetFullPath(Path.Combine(_db.UploadsRoot, msg.AudioRelativePath));
            string rootFull = Path.GetFullPath(_db.UploadsRoot);
            if (!fullPath.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase) || !File.Exists(fullPath))
            {
                WriteJson(ctx, 404, new { error = "Audio file missing." });
                return;
            }

            byte[] bytes = File.ReadAllBytes(fullPath);
            long totalLen = bytes.LongLength;
            ctx.Response.ContentType = string.IsNullOrEmpty(msg.AudioMimeType) ? "audio/webm" : msg.AudioMimeType;
            ctx.Response.AddHeader("Accept-Ranges", "bytes");
            ctx.Response.AddHeader("Cache-Control", "private, max-age=3600");

            string rangeHeader;
            if (ctx.Request.Headers.TryGetValue("Range", out rangeHeader) &&
                !string.IsNullOrWhiteSpace(rangeHeader) &&
                rangeHeader.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
            {
                string spec = rangeHeader.Substring(6).Split(',')[0].Trim();
                string[] parts = spec.Split('-');
                long start = 0;
                long end = totalLen - 1;
                if (parts.Length == 2)
                {
                    if (!string.IsNullOrEmpty(parts[0])) long.TryParse(parts[0], out start);
                    if (!string.IsNullOrEmpty(parts[1])) long.TryParse(parts[1], out end);
                    else end = totalLen - 1;
                }
                if (start < 0) start = 0;
                if (end >= totalLen) end = totalLen - 1;

                if (start > end || start >= totalLen)
                {
                    ctx.Response.StatusCode = 416;
                    ctx.Response.AddHeader("Content-Range", "bytes */" + totalLen);
                    ctx.Response.WriteBytes(new byte[0]);
                    return;
                }

                int sliceLen = (int)(end - start + 1);
                byte[] slice = new byte[sliceLen];
                Buffer.BlockCopy(bytes, (int)start, slice, 0, sliceLen);
                ctx.Response.StatusCode = 206;
                ctx.Response.AddHeader("Content-Range", string.Format("bytes {0}-{1}/{2}", start, end, totalLen));
                ctx.Response.WriteBytes(slice);
                return;
            }

            ctx.Response.StatusCode = 200;
            ctx.Response.WriteBytes(bytes);
        }

        // ==================== WEBRTC VOICE CALL SIGNALING ====================

        private static bool IsUserOnline(DatabaseState state, string userId)
        {
            DateTime now = DateTime.UtcNow;
            DateTime threshold = now.AddSeconds(-40);
            return state.Sessions.Any(s =>
            {
                if (s.Role != "user" || s.AccountId != userId) return false;
                DateTime exp, seen;
                return DateTime.TryParse(s.ExpiresAt, out exp) && exp.ToUniversalTime() > now &&
                       DateTime.TryParse(s.LastSeenAt, out seen) && seen.ToUniversalTime() >= threshold;
            });
        }

        private void HandleUserHeartbeat(AppContext ctx)
        {
            var userSession = GetActiveSession(ctx, UserCookieName, "user");
            if (userSession == null) { WriteJson(ctx, 401, new { error = "Unauthorized." }); return; }

            var call = CallManager.GetCallForUser(userSession.AccountId);
            bool hasIncoming = call != null && call.InitiatorRole == "admin" && (call.Status == "ringing" || call.Status == "active");
            WriteJson(ctx, 200, new
            {
                ok = true,
                incomingCall = !hasIncoming ? null : new
                {
                    callId = call.CallId,
                    userId = call.UserId,
                    userName = call.UserName,
                    adminName = _db.Read(s => s.Admin.Name),
                    initiatorRole = call.InitiatorRole,
                    status = call.Status,
                    offerSdp = call.OfferSdp,
                    callerCandidates = call.CallerCandidates
                }
            });
        }

        private void HandleAdminHeartbeat(AppContext ctx)
        {
            var adminSession = RequireAdmin(ctx);
            if (adminSession == null) return;

            var call = CallManager.GetIncomingForAdmin();
            WriteJson(ctx, 200, new
            {
                ok = true,
                incomingCall = call == null ? null : new
                {
                    callId = call.CallId,
                    userId = call.UserId,
                    userName = call.UserName,
                    initiatorRole = call.InitiatorRole,
                    status = call.Status,
                    offerSdp = call.OfferSdp,
                    callerCandidates = call.CallerCandidates
                }
            });
        }

        private void HandleUserCallStart(AppContext ctx)
        {
            var userSession = GetActiveSession(ctx, UserCookieName, "user");
            if (userSession == null)
            {
                WriteJson(ctx, 401, new { error = "Please sign in as a student to call Admin." });
                return;
            }

            bool adminOnline = _db.Read(IsAdminOnline);
            if (!adminOnline)
            {
                WriteJson(ctx, 409, new { error = "Admin (Subham Ghosh) is currently offline. Please send a text or voice message instead." });
                return;
            }

            var body = ReadJsonBody(ctx);
            string offerSdp = GetStr(body, "offerSdp");
            if (string.IsNullOrWhiteSpace(offerSdp))
            {
                WriteJson(ctx, 400, new { error = "Missing call offer." });
                return;
            }

            var call = CallManager.StartCall(userSession.AccountId, userSession.AccountName, "user", offerSdp);
            WriteJson(ctx, 201, new { call = new { callId = call.CallId, status = call.Status } });
        }

        private void HandleAdminCallStart(AppContext ctx)
        {
            if (RequireAdmin(ctx) == null) return;

            var body = ReadJsonBody(ctx);
            string userId = GetStr(body, "userId");
            string offerSdp = GetStr(body, "offerSdp");
            if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(offerSdp))
            {
                WriteJson(ctx, 400, new { error = "Target student and call offer are required." });
                return;
            }

            UserRecord target = null;
            bool userOnline = false;
            _db.Read(state =>
            {
                target = state.Users.FirstOrDefault(u => u.Id == userId);
                if (target != null) userOnline = IsUserOnline(state, target.Id);
                return true;
            });

            if (target == null)
            {
                WriteJson(ctx, 404, new { error = "Student account not found." });
                return;
            }
            if (!userOnline)
            {
                WriteJson(ctx, 409, new { error = target.Name + " is currently offline. Leave a text or voice message instead." });
                return;
            }

            var call = CallManager.StartCall(target.Id, target.Name, "admin", offerSdp);
            WriteJson(ctx, 201, new { call = new { callId = call.CallId, userId = target.Id, userName = target.Name, status = call.Status } });
        }

        private void HandleUserCallAnswer(AppContext ctx)
        {
            var userSession = GetActiveSession(ctx, UserCookieName, "user");
            if (userSession == null) { WriteJson(ctx, 401, new { error = "Unauthorized." }); return; }

            var body = ReadJsonBody(ctx);
            string callId = GetStr(body, "callId");
            string answerSdp = GetStr(body, "answerSdp");
            var existing = CallManager.GetCallForUser(userSession.AccountId);
            if (existing == null || existing.CallId != callId || existing.InitiatorRole != "admin")
            {
                WriteJson(ctx, 404, new { error = "Incoming call is no longer active." });
                return;
            }
            var call = CallManager.AnswerCall(callId, answerSdp);
            if (call == null)
            {
                WriteJson(ctx, 404, new { error = "Call is no longer active." });
                return;
            }
            WriteJson(ctx, 200, new { call = new { callId = call.CallId, status = call.Status, callerCandidates = call.CallerCandidates } });
        }

        private void HandleUserCallIce(AppContext ctx)
        {
            var userSession = GetActiveSession(ctx, UserCookieName, "user");
            if (userSession == null) { WriteJson(ctx, 401, new { error = "Unauthorized." }); return; }

            var body = ReadJsonBody(ctx);
            string callId = GetStr(body, "callId");
            string candidate = GetStr(body, "candidate");
            bool ok = CallManager.AddIceCandidate(callId, "user", candidate);
            WriteJson(ctx, ok ? 200 : 404, new { ok = ok });
        }

        private void HandleUserCallStatus(AppContext ctx)
        {
            var userSession = GetActiveSession(ctx, UserCookieName, "user");
            if (userSession == null) { WriteJson(ctx, 401, new { error = "Unauthorized." }); return; }

            var call = CallManager.GetCallForUser(userSession.AccountId);
            if (call == null)
            {
                WriteJson(ctx, 200, new { call = (object)null });
                return;
            }

            WriteJson(ctx, 200, new
            {
                call = new
                {
                    callId = call.CallId,
                    initiatorRole = call.InitiatorRole,
                    status = call.Status,
                    answerSdp = call.AnswerSdp,
                    callerCandidates = call.CallerCandidates,
                    calleeCandidates = call.CalleeCandidates
                }
            });
        }

        private void HandleAdminCallStatus(AppContext ctx)
        {
            if (RequireAdmin(ctx) == null) return;
            string userId = (ctx.Request.QueryString["userId"] ?? "").Trim();
            if (string.IsNullOrEmpty(userId)) { WriteJson(ctx, 400, new { error = "userId required." }); return; }

            var call = CallManager.GetCallForUser(userId);
            if (call == null) { WriteJson(ctx, 200, new { call = (object)null }); return; }

            WriteJson(ctx, 200, new
            {
                call = new
                {
                    callId = call.CallId,
                    userId = call.UserId,
                    userName = call.UserName,
                    initiatorRole = call.InitiatorRole,
                    status = call.Status,
                    answerSdp = call.AnswerSdp,
                    callerCandidates = call.CallerCandidates,
                    calleeCandidates = call.CalleeCandidates
                }
            });
        }

        private void HandleUserCallEnd(AppContext ctx)
        {
            var userSession = GetActiveSession(ctx, UserCookieName, "user");
            if (userSession == null) { WriteJson(ctx, 401, new { error = "Unauthorized." }); return; }

            var body = ReadJsonBody(ctx);
            string callId = GetStr(body, "callId");
            string status = GetStr(body, "status");
            CallManager.EndCall(callId, status == "declined" ? "declined" : "ended");
            WriteJson(ctx, 200, new { ok = true });
        }

        private void HandleAdminCallAnswer(AppContext ctx)
        {
            if (RequireAdmin(ctx) == null) return;
            var body = ReadJsonBody(ctx);
            string callId = GetStr(body, "callId");
            string answerSdp = GetStr(body, "answerSdp");
            var call = CallManager.AnswerCall(callId, answerSdp);
            if (call == null)
            {
                WriteJson(ctx, 404, new { error = "Call is no longer active." });
                return;
            }
            WriteJson(ctx, 200, new { call = new { callId = call.CallId, status = call.Status, callerCandidates = call.CallerCandidates } });
        }

        private void HandleAdminCallIce(AppContext ctx)
        {
            if (RequireAdmin(ctx) == null) return;
            var body = ReadJsonBody(ctx);
            string callId = GetStr(body, "callId");
            string candidate = GetStr(body, "candidate");
            bool ok = CallManager.AddIceCandidate(callId, "admin", candidate);
            WriteJson(ctx, ok ? 200 : 404, new { ok = ok });
        }

        private void HandleAdminCallEnd(AppContext ctx)
        {
            if (RequireAdmin(ctx) == null) return;
            var body = ReadJsonBody(ctx);
            string callId = GetStr(body, "callId");
            string status = GetStr(body, "status"); // declined | ended
            CallManager.EndCall(callId, status == "declined" ? "declined" : "ended");
            WriteJson(ctx, 200, new { ok = true });
        }

        // ==================== NOTIFICATIONS & SMTP EMAIL ====================

        private SmtpConfig GetEffectiveSmtpConfig()
        {
            string envHost = Environment.GetEnvironmentVariable("MECHJOURNEY_SMTP_HOST");
            string envUser = Environment.GetEnvironmentVariable("MECHJOURNEY_SMTP_USER");
            string envPass = Environment.GetEnvironmentVariable("MECHJOURNEY_SMTP_PASS");
            if (!string.IsNullOrWhiteSpace(envHost) && !string.IsNullOrWhiteSpace(envUser) && !string.IsNullOrWhiteSpace(envPass))
            {
                int port = 587;
                int.TryParse(Environment.GetEnvironmentVariable("MECHJOURNEY_SMTP_PORT") ?? "587", out port);
                if (port <= 0) port = 587;
                string from = Environment.GetEnvironmentVariable("MECHJOURNEY_SMTP_FROM");
                return new SmtpConfig
                {
                    Host = envHost,
                    Port = port,
                    Username = envUser,
                    Password = envPass,
                    FromEmail = string.IsNullOrWhiteSpace(from) ? envUser : from,
                    Enabled = true
                };
            }

            return _db.Read(state =>
            {
                if (state.Smtp == null) return null;
                return new SmtpConfig
                {
                    Host = state.Smtp.Host,
                    Port = state.Smtp.Port > 0 ? state.Smtp.Port : 587,
                    Username = state.Smtp.Username,
                    Password = state.Smtp.Password,
                    FromEmail = string.IsNullOrWhiteSpace(state.Smtp.FromEmail) ? state.Smtp.Username : state.Smtp.FromEmail,
                    Enabled = state.Smtp.Enabled
                };
            });
        }

        private static void SendSmtpEmail(SmtpConfig cfg, string toEmail, string subject, string bodyText)
        {
            string from = string.IsNullOrWhiteSpace(cfg.FromEmail) ? cfg.Username : cfg.FromEmail;
            using (var msg = new System.Net.Mail.MailMessage(from, toEmail))
            {
                msg.Subject = subject;
                msg.Body = bodyText;
                using (var client = new System.Net.Mail.SmtpClient(cfg.Host, cfg.Port > 0 ? cfg.Port : 587))
                {
                    client.EnableSsl = true;
                    client.Credentials = new NetworkCredential(cfg.Username, cfg.Password);
                    client.Send(msg);
                }
            }
        }

        private void BroadcastMaterialNotification(SubjectRecord sub, MaterialRecord mat)
        {
            string catLabel = CategoryLabel(mat.Category);
            string title = string.Format("New {0} Uploaded", catLabel);
            string message = string.Format("Semester {0} • {1} ({2}): \"{3}\" is now available on MechJourney.",
                sub.SemesterId, sub.Name, sub.Code, mat.Title);

            List<UserRecord> recipients = new List<UserRecord>();
            _db.WriteAction(state =>
            {
                state.Notifications.Insert(0, new NotificationRecord
                {
                    Id = "notif_" + Guid.NewGuid().ToString("N").Substring(0, 10),
                    Title = title,
                    Message = message,
                    SemesterId = sub.SemesterId,
                    SubjectId = sub.Id,
                    Category = mat.Category,
                    CreatedAt = Database.NowIso()
                });
                if (state.Notifications.Count > 50)
                    state.Notifications = state.Notifications.Take(50).ToList();

                recipients = state.Users.Select(u => new UserRecord { Name = u.Name, Email = u.Email }).ToList();
            });

            SmtpConfig smtp = GetEffectiveSmtpConfig();
            if (smtp != null && smtp.Enabled && !string.IsNullOrWhiteSpace(smtp.Host) &&
                !string.IsNullOrWhiteSpace(smtp.Username) && !string.IsNullOrWhiteSpace(smtp.Password) &&
                recipients.Count > 0)
            {
                System.Threading.ThreadPool.QueueUserWorkItem(_ =>
                {
                    foreach (var u in recipients)
                    {
                        try
                        {
                            string emailBody = string.Format(
                                "Hi {0},\n\n{1}\n\nLog in to MechJourney to view or download this study material.\n\n- Subham Ghosh (MechJourney)",
                                u.Name, message);
                            SendSmtpEmail(smtp, u.Email, "MechJourney: " + title + " — " + sub.Name, emailBody);
                        }
                        catch (Exception ex)
                        {
                            Console.Error.WriteLine("[Notify Email Error] " + u.Email + ": " + ex.Message);
                        }
                    }
                });
            }
        }

        private static string CategoryLabel(string category)
        {
            switch (category)
            {
                case "mid_sem": return "Mid-Sem Question Paper";
                case "end_sem": return "End-Sem Question Paper";
                case "lab_record": return "Lab Record";
                case "class_notes": return "Class Notes";
                case "youtube": return "YouTube Study Video";
                case "project": return "Project PDF";
                default: return "Study Material";
            }
        }

        private void HandleGetNotifications(AppContext ctx)
        {
            var list = _db.Read(state => state.Notifications.Take(25).Select(n => new
            {
                id = n.Id,
                title = n.Title,
                message = n.Message,
                semesterId = n.SemesterId,
                subjectId = n.SubjectId,
                category = n.Category,
                createdAt = n.CreatedAt
            }).ToList());
            WriteJson(ctx, 200, new { notifications = list });
        }

        private void HandleAdminGetSmtp(AppContext ctx)
        {
            if (RequireAdmin(ctx) == null) return;
            var cfg = _db.Read(state => state.Smtp ?? new SmtpConfig { Host = "smtp.gmail.com", Port = 587, Enabled = false });
            WriteJson(ctx, 200, new
            {
                smtp = new
                {
                    host = cfg.Host ?? "smtp.gmail.com",
                    port = cfg.Port > 0 ? cfg.Port : 587,
                    username = cfg.Username ?? "",
                    fromEmail = cfg.FromEmail ?? "",
                    hasPassword = !string.IsNullOrWhiteSpace(cfg.Password),
                    enabled = cfg.Enabled
                }
            });
        }

        private void HandleAdminSaveSmtp(AppContext ctx)
        {
            if (RequireAdmin(ctx) == null) return;
            var body = ReadJsonBody(ctx);
            string host = GetStr(body, "host");
            int port = GetInt(body, "port");
            string username = GetStr(body, "username");
            string password = GetStr(body, "password");
            string fromEmail = GetStr(body, "fromEmail");
            bool enabled = body.ContainsKey("enabled") && Convert.ToBoolean(body["enabled"]);

            _db.WriteAction(state =>
            {
                if (state.Smtp == null) state.Smtp = new SmtpConfig();
                state.Smtp.Host = string.IsNullOrWhiteSpace(host) ? "smtp.gmail.com" : host;
                state.Smtp.Port = port > 0 ? port : 587;
                state.Smtp.Username = username;
                if (!string.IsNullOrEmpty(password)) state.Smtp.Password = password;
                state.Smtp.FromEmail = string.IsNullOrWhiteSpace(fromEmail) ? username : fromEmail;
                state.Smtp.Enabled = enabled;
            });

            WriteJson(ctx, 200, new { ok = true, message = "Email/SMTP notification settings saved." });
        }

        private void HandleAdminTestSmtp(AppContext ctx)
        {
            var adminSession = RequireAdmin(ctx);
            if (adminSession == null) return;

            SmtpConfig smtp = GetEffectiveSmtpConfig();
            if (smtp == null || string.IsNullOrWhiteSpace(smtp.Host) || string.IsNullOrWhiteSpace(smtp.Username) || string.IsNullOrWhiteSpace(smtp.Password))
            {
                WriteJson(ctx, 400, new { error = "Please fill in SMTP Host, Email, and App Password first." });
                return;
            }
            try
            {
                SendSmtpEmail(smtp, adminSession.AccountEmail, "MechJourney SMTP Test", "Your MechJourney email notification system is working!");
                WriteJson(ctx, 200, new { ok = true, message = "Test email sent to " + adminSession.AccountEmail + "!" });
            }
            catch (Exception ex)
            {
                WriteJson(ctx, 400, new { error = "SMTP test failed: " + ex.Message });
            }
        }

        // ==================== COLLEGE COMMUNITY GROUPS (TEXT-ONLY, ADMIN-CONTROLLED) ====================

        private void HandleGetCommunities(AppContext ctx)
        {
            SessionRecord userSession, adminSession;
            IsUserOrAdminAuthenticated(ctx, out userSession, out adminSession);

            var groups = _db.Read(state => state.CommunityGroups.OrderByDescending(g => g.CreatedAt).Select(g =>
            {
                bool isMember = adminSession != null || (userSession != null && g.MemberUserIds.Contains(userSession.AccountId));
                var lastMsg = state.CommunityMessages.Where(m => m.GroupId == g.Id).OrderBy(m => m.CreatedAt).LastOrDefault();
                return new
                {
                    id = g.Id,
                    name = g.Name,
                    description = g.Description,
                    isLocked = g.IsLocked,
                    memberCount = g.MemberUserIds.Count,
                    isMember = isMember,
                    messageCount = state.CommunityMessages.Count(m => m.GroupId == g.Id),
                    lastMessage = isMember && lastMsg != null ? (lastMsg.SenderName + ": " + lastMsg.Text) : null,
                    createdAt = g.CreatedAt
                };
            }).ToList());

            WriteJson(ctx, 200, new { groups = groups });
        }

        private void HandleCommunityJoin(AppContext ctx, string groupId, bool join)
        {
            var userSession = GetActiveSession(ctx, UserCookieName, "user");
            if (userSession == null)
            {
                WriteJson(ctx, 401, new { error = "Please sign in as a student to join community groups." });
                return;
            }

            bool found = _db.Write(state =>
            {
                var g = state.CommunityGroups.FirstOrDefault(x => x.Id == groupId);
                if (g == null) return false;
                if (join)
                {
                    if (!g.MemberUserIds.Contains(userSession.AccountId))
                        g.MemberUserIds.Add(userSession.AccountId);
                }
                else
                {
                    g.MemberUserIds.Remove(userSession.AccountId);
                }
                return true;
            });

            if (!found) { WriteJson(ctx, 404, new { error = "Community group not found." }); return; }
            WriteJson(ctx, 200, new { ok = true, joined = join });
        }

        private void HandleCommunityMessagesGet(AppContext ctx, string groupId)
        {
            SessionRecord userSession, adminSession;
            if (!IsUserOrAdminAuthenticated(ctx, out userSession, out adminSession))
            {
                WriteJson(ctx, 401, new { error = "Please sign in to access community chat." });
                return;
            }

            string errStatus = null;
            object payload = _db.Read(state =>
            {
                var g = state.CommunityGroups.FirstOrDefault(x => x.Id == groupId);
                if (g == null) { errStatus = "404"; return null; }

                bool isMember = adminSession != null || (userSession != null && g.MemberUserIds.Contains(userSession.AccountId));
                if (!isMember) { errStatus = "403"; return null; }

                var msgs = state.CommunityMessages
                    .Where(m => m.GroupId == groupId)
                    .OrderBy(m => m.CreatedAt)
                    .Select(m => new
                    {
                        id = m.Id,
                        senderId = m.SenderId,
                        senderName = m.SenderName,
                        senderRole = m.SenderRole,
                        text = m.Text,
                        createdAt = m.CreatedAt
                    }).ToList();

                return new
                {
                    group = new
                    {
                        id = g.Id,
                        name = g.Name,
                        description = g.Description,
                        isLocked = g.IsLocked,
                        memberCount = g.MemberUserIds.Count
                    },
                    messages = msgs
                };
            });

            if (errStatus == "404") { WriteJson(ctx, 404, new { error = "Community group not found." }); return; }
            if (errStatus == "403") { WriteJson(ctx, 403, new { error = "Click 'Join Group' first to view and chat in this community." }); return; }
            WriteJson(ctx, 200, payload);
        }

        private void HandleCommunityMessagesSend(AppContext ctx, string groupId)
        {
            SessionRecord userSession, adminSession;
            if (!IsUserOrAdminAuthenticated(ctx, out userSession, out adminSession))
            {
                WriteJson(ctx, 401, new { error = "Please sign in to send messages." });
                return;
            }

            var body = ReadJsonBody(ctx);
            string text = GetStr(body, "text");
            if (string.IsNullOrWhiteSpace(text))
            {
                WriteJson(ctx, 400, new { error = "Community message cannot be empty (text-only)." });
                return;
            }
            if (text.Length > 1000)
            {
                WriteJson(ctx, 400, new { error = "Message must be 1000 characters or fewer." });
                return;
            }

            int errCode = 0;
            string errMsg = null;
            CommunityMessageRecord created = null;

            _db.WriteAction(state =>
            {
                var g = state.CommunityGroups.FirstOrDefault(x => x.Id == groupId);
                if (g == null) { errCode = 404; errMsg = "Community group not found."; return; }

                bool isAdmin = adminSession != null;
                bool isMember = isAdmin || (userSession != null && g.MemberUserIds.Contains(userSession.AccountId));
                if (!isMember) { errCode = 403; errMsg = "Join this group first to chat."; return; }
                if (!isAdmin && g.IsLocked) { errCode = 403; errMsg = "This community group is currently locked by Admin."; return; }

                created = new CommunityMessageRecord
                {
                    Id = "cmsg_" + Guid.NewGuid().ToString("N").Substring(0, 12),
                    GroupId = g.Id,
                    SenderId = isAdmin ? adminSession.AccountId : userSession.AccountId,
                    SenderName = isAdmin ? adminSession.AccountName : userSession.AccountName,
                    SenderRole = isAdmin ? "admin" : "user",
                    Text = text,
                    CreatedAt = Database.NowIso()
                };
                state.CommunityMessages.Add(created);
            });

            if (errCode != 0) { WriteJson(ctx, errCode, new { error = errMsg }); return; }
            WriteJson(ctx, 201, new { message = created });
        }

        private void HandleAdminCreateCommunity(AppContext ctx)
        {
            if (RequireAdmin(ctx) == null) return;
            var body = ReadJsonBody(ctx);
            string name = GetStr(body, "name");
            string description = GetStr(body, "description");
            if (string.IsNullOrWhiteSpace(name))
            {
                WriteJson(ctx, 400, new { error = "Community group name is required." });
                return;
            }

            var group = new CommunityGroupRecord
            {
                Id = "grp_" + Guid.NewGuid().ToString("N").Substring(0, 10),
                Name = name,
                Description = description,
                IsLocked = false,
                CreatedAt = Database.NowIso()
            };
            _db.WriteAction(state => state.CommunityGroups.Add(group));
            WriteJson(ctx, 201, new { group = group });
        }

        private void HandleAdminUpdateCommunity(AppContext ctx, string groupId)
        {
            if (RequireAdmin(ctx) == null) return;
            var body = ReadJsonBody(ctx);
            string name = GetStr(body, "name");
            string description = GetStr(body, "description");
            bool hasLocked = body.ContainsKey("isLocked");
            bool isLocked = hasLocked && Convert.ToBoolean(body["isLocked"]);

            var updated = _db.Write(state =>
            {
                var g = state.CommunityGroups.FirstOrDefault(x => x.Id == groupId);
                if (g == null) return null;
                if (!string.IsNullOrWhiteSpace(name)) g.Name = name;
                if (description != null && body.ContainsKey("description")) g.Description = description;
                if (hasLocked) g.IsLocked = isLocked;
                return g;
            });

            if (updated == null) { WriteJson(ctx, 404, new { error = "Community group not found." }); return; }
            WriteJson(ctx, 200, new { group = updated });
        }

        private void HandleAdminDeleteCommunity(AppContext ctx, string groupId)
        {
            if (RequireAdmin(ctx) == null) return;
            bool deleted = _db.Write(state =>
            {
                var g = state.CommunityGroups.FirstOrDefault(x => x.Id == groupId);
                if (g == null) return false;
                state.CommunityMessages.RemoveAll(m => m.GroupId == groupId);
                state.CommunityGroups.Remove(g);
                return true;
            });
            if (!deleted) { WriteJson(ctx, 404, new { error = "Community group not found." }); return; }
            WriteJson(ctx, 200, new { ok = true });
        }

        private void HandleAdminGetCommunityMembers(AppContext ctx, string groupId)
        {
            if (RequireAdmin(ctx) == null) return;
            var payload = _db.Read(state =>
            {
                var g = state.CommunityGroups.FirstOrDefault(x => x.Id == groupId);
                if (g == null) return null;
                var members = g.MemberUserIds
                    .Select(uid => state.Users.FirstOrDefault(u => u.Id == uid))
                    .Where(u => u != null)
                    .Select(u => new { id = u.Id, name = u.Name, email = u.Email })
                    .ToList();
                return new { groupId = g.Id, name = g.Name, members = members };
            });
            if (payload == null) { WriteJson(ctx, 404, new { error = "Community group not found." }); return; }
            WriteJson(ctx, 200, payload);
        }

        private void HandleAdminRemoveCommunityMember(AppContext ctx, string groupId, string userId)
        {
            if (RequireAdmin(ctx) == null) return;
            bool ok = _db.Write(state =>
            {
                var g = state.CommunityGroups.FirstOrDefault(x => x.Id == groupId);
                if (g == null) return false;
                return g.MemberUserIds.Remove(userId);
            });
            WriteJson(ctx, ok ? 200 : 404, new { ok = ok });
        }

        private void HandleAdminDeleteCommunityMessage(AppContext ctx, string groupId, string msgId)
        {
            if (RequireAdmin(ctx) == null) return;
            bool ok = _db.Write(state => state.CommunityMessages.RemoveAll(m => m.GroupId == groupId && m.Id == msgId) > 0);
            WriteJson(ctx, ok ? 200 : 404, new { ok = ok });
        }

        // ==================== UTILITIES ====================

        private object FormatMaterialDto(MaterialRecord m, bool canAccessMaterials)
        {
            return new
            {
                id = m.Id,
                semesterId = m.SemesterId,
                subjectId = m.SubjectId,
                category = m.Category,
                title = m.Title,
                description = m.Description,
                tag = m.Tag,
                fileName = m.FileName,
                fileSizeBytes = m.FileSizeBytes,
                youtubeUrl = canAccessMaterials ? m.YoutubeUrl : null,
                youtubeVideoId = canAccessMaterials ? m.YoutubeVideoId : null,
                fileUrl = (canAccessMaterials && m.Category != "youtube") ? "/api/materials/" + m.Id + "/file" : null,
                locked = !canAccessMaterials,
                viewCount = m.ViewCount,
                createdAt = m.CreatedAt,
                updatedAt = m.UpdatedAt
            };
        }

        private void TryDeleteUploadedFile(string relPath)
        {
            try
            {
                string full = Path.GetFullPath(Path.Combine(_db.UploadsRoot, relPath));
                string root = Path.GetFullPath(_db.UploadsRoot);
                if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase) && File.Exists(full))
                {
                    File.Delete(full);
                }
            }
            catch
            {
                // Ignore disk cleanup failure on deleted item
            }
        }

        private static string ExtractYoutubeId(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;
            Match m = Regex.Match(url.Trim(),
                @"(?:youtube\.com/(?:watch\?v=|embed/|shorts/|live/)|youtu\.be/)([a-zA-Z0-9_-]{11})",
                RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : null;
        }

        private static bool IsValidEmail(string email)
        {
            if (string.IsNullOrWhiteSpace(email)) return false;
            return Regex.IsMatch(email, @"^[^@\s]+@[^@\s]+\.[^@\s]+$");
        }

        private Dictionary<string, object> ReadJsonBody(AppContext ctx)
        {
            using (var stream = ctx.Request.OpenBodyStream())
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                string raw = reader.ReadToEnd();
                if (string.IsNullOrWhiteSpace(raw))
                    return new Dictionary<string, object>();
                var dict = _json.Deserialize<Dictionary<string, object>>(raw);
                return dict ?? new Dictionary<string, object>();
            }
        }

        private static string GetStr(Dictionary<string, object> dict, string key)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null)
                return "";
            return Convert.ToString(dict[key]).Trim();
        }

        private static int GetInt(Dictionary<string, object> dict, string key)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null)
                return 0;
            int val;
            int.TryParse(Convert.ToString(dict[key]), out val);
            return val;
        }

        public void WriteJson(AppContext ctx, int statusCode, object payload)
        {
            string json = _json.Serialize(payload);
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            ctx.Response.StatusCode = statusCode;
            ctx.Response.ContentType = "application/json; charset=utf-8";
            ctx.Response.AddHeader("Cache-Control", "no-store");
            ctx.Response.WriteBytes(bytes);
        }
    }
}
