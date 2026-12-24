using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace IisDark.Diagnostics
{
    internal static class DiagnosticLog
    {
        private static readonly object Gate = new object();
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        internal static string GetLogDirectory()
        {
            try
            {
                if (string.Equals(
                    Environment.GetEnvironmentVariable(HookContract.TestModeEnvironmentVariable),
                    "1",
                    StringComparison.Ordinal))
                {
                    string testDirectory = Environment.GetEnvironmentVariable(HookContract.TestLogDirectoryEnvironmentVariable);
                    if (!string.IsNullOrEmpty(testDirectory))
                    {
                        return Path.GetFullPath(testDirectory);
                    }
                }

                string localDirectory = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrEmpty(localDirectory))
                {
                    localDirectory = Path.GetTempPath();
                }

                return Path.Combine(localDirectory, "IisDark", "Logs");
            }
            catch
            {
                return null;
            }
        }

        internal static string GetLogPath(string prefix, int processId)
        {
            string directory = GetLogDirectory();
            if (directory == null)
            {
                return null;
            }

            return Path.Combine(
                directory,
                prefix + "-" + processId.ToString(CultureInfo.InvariantCulture) + ".log");
        }

        internal static bool TryWrite(string prefix, string eventName, IDictionary<string, string> fields)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    string path = GetLogPath(prefix, unchecked((int)NativeMethods.GetCurrentProcessId()));
                    if (string.IsNullOrEmpty(path))
                    {
                        return false;
                    }

                    string directory = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(directory))
                    {
                        Directory.CreateDirectory(directory);
                    }

                    byte[] bytes = Utf8NoBom.GetBytes(BuildLine(eventName, fields));
                    lock (Gate)
                    {
                        using (FileStream stream = new FileStream(
                            path,
                            FileMode.Append,
                            FileAccess.Write,
                            FileShare.ReadWrite))
                        {
                            stream.Write(bytes, 0, bytes.Length);
                            stream.Flush();
                        }
                    }

                    return true;
                }
                catch (IOException)
                {
                    if (attempt == 2)
                    {
                        return false;
                    }

                    Thread.Sleep(10);
                }
                catch
                {
                    return false;
                }
            }

            return false;
        }

        private static string BuildLine(string eventName, IDictionary<string, string> fields)
        {
            StringBuilder builder = new StringBuilder(256);
            builder.Append("ts=").Append(DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
            builder.Append(" event=").Append(eventName);

            if (fields != null)
            {
                foreach (KeyValuePair<string, string> field in fields)
                {
                    if (string.IsNullOrEmpty(field.Key))
                    {
                        continue;
                    }

                    builder.Append(' ').Append(field.Key).Append('=').Append(FormatValue(field.Value));
                }
            }

            builder.AppendLine();
            return builder.ToString();
        }

        private static string FormatValue(string value)
        {
            if (value == null)
            {
                return "null";
            }

            if (value.Length == 0)
            {
                return "\"\"";
            }

            bool needsQuotes = false;
            foreach (char character in value)
            {
                if (char.IsWhiteSpace(character) || character == '"' || character == '\\' || char.IsControl(character))
                {
                    needsQuotes = true;
                    break;
                }
            }

            if (!needsQuotes)
            {
                return value;
            }

            StringBuilder builder = new StringBuilder(value.Length + 2);
            builder.Append('"');
            foreach (char character in value)
            {
                switch (character)
                {
                    case '\\':
                        builder.Append("\\\\");
                        break;
                    case '"':
                        builder.Append("\\\"");
                        break;
                    case '\r':
                        builder.Append("\\r");
                        break;
                    case '\n':
                        builder.Append("\\n");
                        break;
                    case '\t':
                        builder.Append("\\t");
                        break;
                    default:
                        builder.Append(character);
                        break;
                }
            }

            builder.Append('"');
            return builder.ToString();
        }
    }
}
