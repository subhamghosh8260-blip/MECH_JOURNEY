using System;
using System.Collections.Generic;
using System.Linq;

namespace MechJourney
{
    public class ActiveVoiceCall
    {
        public string CallId { get; set; }
        public string UserId { get; set; }
        public string UserName { get; set; }
        public string InitiatorRole { get; set; } // "user" or "admin"
        public string Status { get; set; }        // ringing | active | ended | declined
        public string OfferSdp { get; set; }
        public string AnswerSdp { get; set; }
        public List<string> CallerCandidates { get; set; }
        public List<string> CalleeCandidates { get; set; }
        public DateTime UpdatedUtc { get; set; }

        public ActiveVoiceCall()
        {
            CallerCandidates = new List<string>();
            CalleeCandidates = new List<string>();
            UpdatedUtc = DateTime.UtcNow;
        }
    }

    public static class CallManager
    {
        private static readonly object _sync = new object();
        private static readonly Dictionary<string, ActiveVoiceCall> _callsByUser = new Dictionary<string, ActiveVoiceCall>();

        public static ActiveVoiceCall StartCall(string userId, string userName, string initiatorRole, string offerSdp)
        {
            lock (_sync)
            {
                CleanupStale();
                var call = new ActiveVoiceCall
                {
                    CallId = "call_" + Guid.NewGuid().ToString("N").Substring(0, 10),
                    UserId = userId,
                    UserName = userName,
                    InitiatorRole = initiatorRole,
                    Status = "ringing",
                    OfferSdp = offerSdp,
                    UpdatedUtc = DateTime.UtcNow
                };
                _callsByUser[userId] = call;
                return Clone(call);
            }
        }

        public static ActiveVoiceCall GetCallForUser(string userId)
        {
            lock (_sync)
            {
                CleanupStale();
                ActiveVoiceCall call;
                return _callsByUser.TryGetValue(userId, out call) ? Clone(call) : null;
            }
        }

        public static ActiveVoiceCall GetIncomingForAdmin()
        {
            lock (_sync)
            {
                CleanupStale();
                var call = _callsByUser.Values
                    .Where(c => c.InitiatorRole == "user" && (c.Status == "ringing" || c.Status == "active"))
                    .OrderByDescending(c => c.UpdatedUtc)
                    .FirstOrDefault();
                return call != null ? Clone(call) : null;
            }
        }

        public static ActiveVoiceCall AnswerCall(string callId, string answerSdp)
        {
            lock (_sync)
            {
                var call = _callsByUser.Values.FirstOrDefault(c => c.CallId == callId);
                if (call == null || call.Status == "ended" || call.Status == "declined")
                    return null;
                call.AnswerSdp = answerSdp;
                call.Status = "active";
                call.UpdatedUtc = DateTime.UtcNow;
                return Clone(call);
            }
        }

        public static bool AddIceCandidate(string callId, string senderRole, string candidateJson)
        {
            lock (_sync)
            {
                var call = _callsByUser.Values.FirstOrDefault(c => c.CallId == callId);
                if (call == null || string.IsNullOrWhiteSpace(candidateJson))
                    return false;

                // Whoever initiated is "caller"; the other party is "callee"
                bool isCaller = string.Equals(call.InitiatorRole, senderRole, StringComparison.Ordinal);
                if (isCaller)
                {
                    if (!call.CallerCandidates.Contains(candidateJson))
                        call.CallerCandidates.Add(candidateJson);
                }
                else
                {
                    if (!call.CalleeCandidates.Contains(candidateJson))
                        call.CalleeCandidates.Add(candidateJson);
                }
                call.UpdatedUtc = DateTime.UtcNow;
                return true;
            }
        }

        public static ActiveVoiceCall EndCall(string callId, string endStatus)
        {
            lock (_sync)
            {
                var call = _callsByUser.Values.FirstOrDefault(c => c.CallId == callId);
                if (call == null) return null;
                call.Status = string.IsNullOrEmpty(endStatus) ? "ended" : endStatus;
                call.UpdatedUtc = DateTime.UtcNow;
                return Clone(call);
            }
        }

        private static void CleanupStale()
        {
            DateTime cutoffEnded = DateTime.UtcNow.AddSeconds(-20);
            DateTime cutoffRinging = DateTime.UtcNow.AddMinutes(-2);
            var deadKeys = _callsByUser
                .Where(kv => ((kv.Value.Status == "ended" || kv.Value.Status == "declined") && kv.Value.UpdatedUtc < cutoffEnded) ||
                             (kv.Value.Status == "ringing" && kv.Value.UpdatedUtc < cutoffRinging))
                .Select(kv => kv.Key)
                .ToList();
            foreach (var k in deadKeys) _callsByUser.Remove(k);
        }

        private static ActiveVoiceCall Clone(ActiveVoiceCall c)
        {
            return new ActiveVoiceCall
            {
                CallId = c.CallId,
                UserId = c.UserId,
                UserName = c.UserName,
                InitiatorRole = c.InitiatorRole,
                Status = c.Status,
                OfferSdp = c.OfferSdp,
                AnswerSdp = c.AnswerSdp,
                CallerCandidates = new List<string>(c.CallerCandidates),
                CalleeCandidates = new List<string>(c.CalleeCandidates),
                UpdatedUtc = c.UpdatedUtc
            };
        }
    }
}
