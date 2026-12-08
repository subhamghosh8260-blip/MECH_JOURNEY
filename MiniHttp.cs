using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace MechJourney
{
    public class AppRequest
    {
        public string HttpMethod { get; set; }
        public string RawUrl { get; set; }
        public string Path { get; set; }
        public NameValueCollection QueryString { get; set; }
        public Dictionary<string, string> Headers { get; set; }
        public Dictionary<string, string> Cookies { get; set; }
        public byte[] BodyBytes { get; set; }
        public string ContentType
        {
            get
            {
                string v;
                return Headers.TryGetValue("Content-Type", out v) ? v : "";
            }
        }

        public Stream OpenBodyStream()
        {
            return new MemoryStream(BodyBytes ?? new byte[0], false);
        }

        public string GetCookie(string name)
        {
            string val;
            return Cookies.TryGetValue(name, out val) ? val : null;
        }
    }

    public class AppResponse
    {
        public int StatusCode { get; set; }
        public string ContentType { get; set; }
        public List<KeyValuePair<string, string>> Headers { get; private set; }
        public byte[] BodyBytes { get; set; }

        public AppResponse()
        {
            StatusCode = 200;
            ContentType = "text/plain; charset=utf-8";
            Headers = new List<KeyValuePair<string, string>>();
            BodyBytes = new byte[0];
        }

        public void AddHeader(string name, string value)
        {
            Headers.Add(new KeyValuePair<string, string>(name, value));
        }

        public void WriteBytes(byte[] bytes)
        {
            BodyBytes = bytes ?? new byte[0];
        }
    }

    public class AppContext
    {
        public AppRequest Request { get; set; }
        public AppResponse Response { get; set; }
    }

    public static class MiniHttp
    {
        public static AppContext ReadRequest(NetworkStream stream, int maxBodyBytes)
        {
            byte[] headerBuf = ReadUntilHeaderEnd(stream, 65536);
            if (headerBuf == null || headerBuf.Length == 0)
                return null;

            int delimLen;
            int headerEndIdx = FindHeaderEnd(headerBuf, out delimLen);
            if (headerEndIdx < 0)
                return null;

            string headerText = Encoding.ASCII.GetString(headerBuf, 0, headerEndIdx);
            string[] lines = headerText.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            if (lines.Length == 0)
                return null;

            string[] reqLine = lines[0].Split(' ');
            if (reqLine.Length < 2)
                return null;

            string method = reqLine[0].Trim().ToUpperInvariant();
            string rawUrl = reqLine[1].Trim();

            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i];
                int colon = line.IndexOf(':');
                if (colon > 0)
                {
                    string k = line.Substring(0, colon).Trim();
                    string v = line.Substring(colon + 1).Trim();
                    headers[k] = v;
                }
            }

            var cookies = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string cookieHeader;
            if (headers.TryGetValue("Cookie", out cookieHeader) && !string.IsNullOrWhiteSpace(cookieHeader))
            {
                foreach (string pair in cookieHeader.Split(';'))
                {
                    int eq = pair.IndexOf('=');
                    if (eq > 0)
                    {
                        string ck = pair.Substring(0, eq).Trim();
                        string cv = pair.Substring(eq + 1).Trim();
                        cookies[ck] = cv;
                    }
                }
            }

            long contentLength = 0;
            string clStr;
            if (headers.TryGetValue("Content-Length", out clStr))
                long.TryParse(clStr, out contentLength);

            if (contentLength < 0 || contentLength > maxBodyBytes)
                throw new InvalidOperationException("Request payload exceeds maximum allowed size (80 MB).");

            int lenInt = (int)contentLength;
            int alreadyReadStart = headerEndIdx + delimLen;
            int alreadyReadLen = headerBuf.Length - alreadyReadStart;
            byte[] bodyBytes = new byte[Math.Max(0, lenInt)];
            if (lenInt > 0)
            {
                int copied = Math.Min(alreadyReadLen, lenInt);
                if (copied > 0)
                    Buffer.BlockCopy(headerBuf, alreadyReadStart, bodyBytes, 0, copied);

                int offset = copied;
                while (offset < lenInt)
                {
                    int r = stream.Read(bodyBytes, offset, lenInt - offset);
                    if (r <= 0) break;
                    offset += r;
                }
            }

            string path = rawUrl;
            var qs = new NameValueCollection();
            int qIdx = rawUrl.IndexOf('?');
            if (qIdx >= 0)
            {
                path = rawUrl.Substring(0, qIdx);
                string query = rawUrl.Substring(qIdx + 1);
                ParseQueryString(query, qs);
            }

            return new AppContext
            {
                Request = new AppRequest
                {
                    HttpMethod = method,
                    RawUrl = rawUrl,
                    Path = Uri.UnescapeDataString(path),
                    QueryString = qs,
                    Headers = headers,
                    Cookies = cookies,
                    BodyBytes = bodyBytes
                },
                Response = new AppResponse()
            };
        }

        public static void WriteResponse(NetworkStream stream, AppResponse res)
        {
            byte[] body = res.BodyBytes ?? new byte[0];
            var sb = new StringBuilder();
            sb.Append("HTTP/1.1 ").Append(res.StatusCode).Append(' ').Append(StatusText(res.StatusCode)).Append("\r\n");
            sb.Append("Content-Type: ").Append(res.ContentType ?? "application/octet-stream").Append("\r\n");
            sb.Append("Content-Length: ").Append(body.Length).Append("\r\n");
            sb.Append("Connection: close\r\n");
            foreach (var h in res.Headers)
            {
                sb.Append(h.Key).Append(": ").Append(h.Value).Append("\r\n");
            }
            sb.Append("\r\n");

            byte[] headBytes = Encoding.ASCII.GetBytes(sb.ToString());
            stream.Write(headBytes, 0, headBytes.Length);
            if (body.Length > 0)
            {
                stream.Write(body, 0, body.Length);
            }
            stream.Flush();
        }

        private static byte[] ReadUntilHeaderEnd(NetworkStream stream, int maxHeaderBytes)
        {
            using (var ms = new MemoryStream())
            {
                byte[] buf = new byte[4096];
                while (ms.Length < maxHeaderBytes)
                {
                    int r = stream.Read(buf, 0, buf.Length);
                    if (r <= 0) break;
                    ms.Write(buf, 0, r);
                    byte[] arr = ms.ToArray();
                    int unused;
                    if (FindHeaderEnd(arr, out unused) >= 0)
                        return arr;
                }
                return ms.ToArray();
            }
        }

        private static int FindHeaderEnd(byte[] data, out int delimLen)
        {
            for (int i = 0; i <= data.Length - 4; i++)
            {
                if (data[i] == 13 && data[i + 1] == 10 && data[i + 2] == 13 && data[i + 3] == 10)
                {
                    delimLen = 4;
                    return i;
                }
            }
            for (int i = 0; i <= data.Length - 2; i++)
            {
                if (data[i] == 10 && data[i + 1] == 10)
                {
                    delimLen = 2;
                    return i;
                }
            }
            delimLen = 0;
            return -1;
        }

        private static void ParseQueryString(string query, NameValueCollection qs)
        {
            if (string.IsNullOrEmpty(query)) return;
            foreach (string part in query.Split('&'))
            {
                if (string.IsNullOrEmpty(part)) continue;
                int eq = part.IndexOf('=');
                if (eq >= 0)
                {
                    string k = Uri.UnescapeDataString(part.Substring(0, eq).Replace('+', ' '));
                    string v = Uri.UnescapeDataString(part.Substring(eq + 1).Replace('+', ' '));
                    qs[k] = v;
                }
                else
                {
                    qs[Uri.UnescapeDataString(part.Replace('+', ' '))] = "";
                }
            }
        }

        private static string StatusText(int code)
        {
            switch (code)
            {
                case 200: return "OK";
                case 201: return "Created";
                case 206: return "Partial Content";
                case 400: return "Bad Request";
                case 401: return "Unauthorized";
                case 403: return "Forbidden";
                case 404: return "Not Found";
                case 409: return "Conflict";
                case 413: return "Payload Too Large";
                case 416: return "Range Not Satisfiable";
                default: return "Internal Server Error";
            }
        }
    }
}
