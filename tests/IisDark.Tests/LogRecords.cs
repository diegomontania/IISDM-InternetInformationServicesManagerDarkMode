using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace IisDark.Tests
{
    internal static class LogRecords
    {
        internal static List<Dictionary<string, string>> ForRun(string runId)
        {
            List<Dictionary<string, string>> matches = new List<Dictionary<string, string>>();
            if (string.IsNullOrEmpty(runId) || !Directory.Exists(TestPaths.TestLogDirectory))
            {
                return matches;
            }

            foreach (string log in Directory.GetFiles(TestPaths.TestLogDirectory, "hook-*.log"))
            {
                try
                {
                    foreach (string line in File.ReadAllLines(log))
                    {
                        if (!line.Contains("runId=" + runId))
                        {
                            continue;
                        }

                        Dictionary<string, string> record = ParseLine(line);
                        string parsedRunId;
                        if (record.TryGetValue("runId", out parsedRunId) && parsedRunId == runId)
                        {
                            matches.Add(record);
                        }
                    }
                }
                catch (IOException)
                {
                    // Um log pode estar em uso por outro processo; tenta o próximo.
                }
            }

            return matches;
        }

        internal static Dictionary<string, string> ParseLine(string line)
        {
            Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.Ordinal);
            int index = 0;
            while (index < line.Length)
            {
                while (index < line.Length && char.IsWhiteSpace(line[index]))
                {
                    index++;
                }

                int keyStart = index;
                while (index < line.Length && line[index] != '=' && !char.IsWhiteSpace(line[index]))
                {
                    index++;
                }

                if (index >= line.Length || line[index] != '=')
                {
                    break;
                }

                string key = line.Substring(keyStart, index - keyStart);
                index++;
                string value;
                if (index < line.Length && line[index] == '"')
                {
                    index++;
                    StringBuilder builder = new StringBuilder();
                    while (index < line.Length)
                    {
                        char character = line[index++];
                        if (character == '"')
                        {
                            break;
                        }

                        if (character == '\\' && index < line.Length)
                        {
                            char escaped = line[index++];
                            if (escaped == 'n') builder.Append('\n');
                            else if (escaped == 'r') builder.Append('\r');
                            else if (escaped == 't') builder.Append('\t');
                            else builder.Append(escaped);
                        }
                        else
                        {
                            builder.Append(character);
                        }
                    }

                    value = builder.ToString();
                }
                else
                {
                    int valueStart = index;
                    while (index < line.Length && !char.IsWhiteSpace(line[index]))
                    {
                        index++;
                    }

                    value = line.Substring(valueStart, index - valueStart);
                }

                values[key] = value;
            }

            return values;
        }
    }
}
