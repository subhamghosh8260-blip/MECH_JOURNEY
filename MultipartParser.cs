using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace MechJourney
{
    public class MultipartFile
    {
        public string FieldName { get; set; }
        public string FileName { get; set; }
        public string ContentType { get; set; }
        public byte[] Data { get; set; }
    }

    public class MultipartFormData
    {
        public Dictionary<string, string> Fields { get; private set; }
        public Dictionary<string, MultipartFile> Files { get; private set; }

        public MultipartFormData()
        {
            Fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Files = new Dictionary<string, MultipartFile>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public static class MultipartParser
    {
        public static MultipartFormData Parse(Stream inputStream, string contentType, int maxBytes, int displayLimitMb = 0)
        {
            if (string.IsNullOrWhiteSpace(contentType))
                throw new InvalidOperationException("Missing Content-Type header.");

            string boundary = ExtractBoundary(contentType);
            if (string.IsNullOrEmpty(boundary))
                throw new InvalidOperationException("Missing multipart boundary.");

            byte[] body = ReadAllBytesWithLimit(inputStream, maxBytes, displayLimitMb);
            byte[] boundaryBytes = Encoding.ASCII.GetBytes("--" + boundary);

            var result = new MultipartFormData();
            int pos = IndexOf(body, boundaryBytes, 0);
            if (pos < 0)
                return result;

            while (pos >= 0)
            {
                int partStart = pos + boundaryBytes.Length;
                if (partStart + 2 <= body.Length && body[partStart] == (byte)'-' && body[partStart + 1] == (byte)'-')
                    break; // closing boundary

                if (partStart + 2 <= body.Length && body[partStart] == (byte)'\r' && body[partStart + 1] == (byte)'\n')
                    partStart += 2;
                else if (partStart + 1 <= body.Length && body[partStart] == (byte)'\n')
                    partStart += 1;

                int nextBoundary = IndexOf(body, boundaryBytes, partStart);
                if (nextBoundary < 0)
                    break;

                int partEnd = nextBoundary;
                if (partEnd >= 2 && body[partEnd - 2] == (byte)'\r' && body[partEnd - 1] == (byte)'\n')
                    partEnd -= 2;
                else if (partEnd >= 1 && body[partEnd - 1] == (byte)'\n')
                    partEnd -= 1;

                ParsePart(body, partStart, partEnd, result);
                pos = nextBoundary;
            }

            return result;
        }

        private static void ParsePart(byte[] body, int start, int end, MultipartFormData result)
        {
            byte[] headerDelimCrlf = new byte[] { 13, 10, 13, 10 };
            byte[] headerDelimLf = new byte[] { 10, 10 };

            int headerEnd = IndexOf(body, headerDelimCrlf, start, end);
            int delimLen = 4;
            if (headerEnd < 0)
            {
                headerEnd = IndexOf(body, headerDelimLf, start, end);
                delimLen = 2;
            }
            if (headerEnd < 0)
                return;

            string headersText = Encoding.UTF8.GetString(body, start, headerEnd - start);
            int dataStart = headerEnd + delimLen;
            int dataLen = end - dataStart;
            if (dataLen < 0) dataLen = 0;

            string name = null;
            string fileName = null;
            string partContentType = "application/octet-stream";

            string[] lines = headersText.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string line in lines)
            {
                int colon = line.IndexOf(':');
                if (colon <= 0) continue;
                string key = line.Substring(0, colon).Trim();
                string val = line.Substring(colon + 1).Trim();

                if (key.Equals("Content-Disposition", StringComparison.OrdinalIgnoreCase))
                {
                    name = ExtractParam(val, "name");
                    fileName = ExtractParam(val, "filename");
                }
                else if (key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
                {
                    partContentType = val;
                }
            }

            if (string.IsNullOrEmpty(name))
                return;

            if (fileName != null)
            {
                byte[] fileBytes = new byte[dataLen];
                Buffer.BlockCopy(body, dataStart, fileBytes, 0, dataLen);
                result.Files[name] = new MultipartFile
                {
                    FieldName = name,
                    FileName = Path.GetFileName(fileName),
                    ContentType = partContentType,
                    Data = fileBytes
                };
            }
            else
            {
                result.Fields[name] = Encoding.UTF8.GetString(body, dataStart, dataLen);
            }
        }

        private static string ExtractBoundary(string contentType)
        {
            foreach (string part in contentType.Split(';'))
            {
                string trimmed = part.Trim();
                if (trimmed.StartsWith("boundary=", StringComparison.OrdinalIgnoreCase))
                {
                    return trimmed.Substring("boundary=".Length).Trim('"');
                }
            }
            return null;
        }

        private static string ExtractParam(string headerVal, string paramName)
        {
            string needle = paramName + "=";
            int idx = headerVal.IndexOf(needle, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return null;

            int valStart = idx + needle.Length;
            if (valStart >= headerVal.Length) return null;

            if (headerVal[valStart] == '"')
            {
                int close = headerVal.IndexOf('"', valStart + 1);
                if (close > valStart)
                    return headerVal.Substring(valStart + 1, close - valStart - 1);
            }
            else
            {
                int semi = headerVal.IndexOf(';', valStart);
                if (semi > valStart)
                    return headerVal.Substring(valStart, semi - valStart).Trim();
                return headerVal.Substring(valStart).Trim();
            }
            return null;
        }

        private static byte[] ReadAllBytesWithLimit(Stream stream, int maxBytes, int displayLimitMb = 0)
        {
            int limitMb = displayLimitMb > 0 ? displayLimitMb : (maxBytes / (1024 * 1024));
            using (var ms = new MemoryStream())
            {
                byte[] buffer = new byte[81920];
                int total = 0;
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    total += read;
                    if (total > maxBytes)
                        throw new InvalidOperationException("Uploaded payload exceeds maximum allowed size (" + limitMb + " MB).");
                    ms.Write(buffer, 0, read);
                }
                return ms.ToArray();
            }
        }

        private static int IndexOf(byte[] haystack, byte[] needle, int startIndex, int limitIndex = -1)
        {
            int end = limitIndex < 0 ? haystack.Length : Math.Min(limitIndex, haystack.Length);
            int maxStart = end - needle.Length;
            for (int i = startIndex; i <= maxStart; i++)
            {
                bool match = true;
                for (int j = 0; j < needle.Length; j++)
                {
                    if (haystack[i + j] != needle[j])
                    {
                        match = false;
                        break;
                    }
                }
                if (match) return i;
            }
            return -1;
        }
    }
}
