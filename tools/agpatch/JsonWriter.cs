using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace AgPatch
{
    public static class JsonWriter
    {
        public static string SerializeRun(string operation, int overallExitCode, double totalElapsedMs, List<TargetReport> reports)
        {
            StringBuilder sb = new StringBuilder(1024);
            sb.Append('{');
            AppendProp(sb, "version", CliParser.VersionString, false);
            AppendProp(sb, "operation", operation, true);
            AppendPropInt(sb, "exitCode", overallExitCode, true);
            AppendPropDouble(sb, "elapsedMs", totalElapsedMs, true);
            sb.Append(",\"targets\":[");
            for (int i = 0; i < reports.Count; i++)
            {
                if (i > 0) sb.Append(',');
                AppendTarget(sb, reports[i]);
            }
            sb.Append("]}");
            return sb.ToString();
        }

        private static void AppendTarget(StringBuilder sb, TargetReport r)
        {
            sb.Append('{');
            AppendProp(sb, "targetKind", r.TargetKind, false);
            AppendProp(sb, "label", r.Label, true);
            AppendProp(sb, "path", r.Path, true);
            AppendPropBool(sb, "exists", r.Exists, true);
            AppendPropLong(sb, "fileSize", r.FileSize, true);
            AppendPropNullable(sb, "engine", r.Engine, true);
            AppendPropLong(sb, "goFuncCount", r.GoFuncCount, true);
            AppendProp(sb, "status", r.Status, true);
            AppendProp(sb, "action", r.Action, true);
            AppendPropInt(sb, "stockCount", r.StockCount, true);
            AppendPropInt(sb, "patchedCount", r.PatchedCount, true);
            if (r.PatchOffset >= 0)
            {
                AppendPropLong(sb, "patchOffset", r.PatchOffset, true);
                AppendProp(sb, "patchOffsetHex", "0x" + r.PatchOffset.ToString("X", CultureInfo.InvariantCulture), true);
            }
            else
            {
                AppendPropNull(sb, "patchOffset", true);
                AppendPropNull(sb, "patchOffsetHex", true);
            }
            AppendPropNullable(sb, "matchedHex", r.MatchedHex, true);
            AppendPropNullable(sb, "backupPath", r.BackupPath, true);
            AppendPropBool(sb, "backupCreated", r.BackupCreated, true);
            AppendPropInt(sb, "processesStopped", r.ProcessesStopped, true);
            AppendPropBool(sb, "launched", r.Launched, true);
            AppendPropDouble(sb, "scanMs", r.ScanMs, true);
            AppendPropDouble(sb, "totalMs", r.TotalMs, true);
            AppendPropNullable(sb, "message", r.Message, true);
            AppendPropInt(sb, "exitCode", r.ExitCode, true);

            sb.Append(",\"sites\":[");
            if (r.Sites != null)
            {
                for (int i = 0; i < r.Sites.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    PatchSite s = r.Sites[i];
                    sb.Append('{');
                    AppendProp(sb, "rule", s.RuleId, false);
                    AppendPropNullable(sb, "function", s.FunctionName, true);
                    AppendPropNullable(sb, "engine", s.Engine, true);
                    AppendPropNullable(sb, "detail", s.Detail, true);
                    AppendProp(sb, "state", s.IsPatched ? "patched" : "stock", true);
                    AppendPropLong(sb, "writeOffset", s.WriteOffset, true);
                    AppendProp(sb, "writeOffsetHex", "0x" + s.WriteOffset.ToString("X", CultureInfo.InvariantCulture), true);
                    AppendProp(sb, "hex", BinaryPatcher.FormatHex(s.ContextWindow), true);
                    sb.Append('}');
                }
            }
            sb.Append(']');

            sb.Append(",\"symbols\":[");
            if (r.Symbols != null)
            {
                for (int i = 0; i < r.Symbols.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    GoFunctionInfo fn = r.Symbols[i];
                    sb.Append('{');
                    AppendProp(sb, "key", fn.Key, false);
                    AppendProp(sb, "fullName", fn.FullName, true);
                    AppendProp(sb, "vaStart", "0x" + fn.VaStart.ToString("X", CultureInfo.InvariantCulture), true);
                    AppendPropLong(sb, "fileOffset", fn.FileOffset, true);
                    AppendProp(sb, "fileOffsetHex", "0x" + fn.FileOffset.ToString("X", CultureInfo.InvariantCulture), true);
                    AppendPropInt(sb, "size", fn.Size, true);
                    sb.Append('}');
                }
            }
            sb.Append(']');

            sb.Append(",\"backups\":[");
            if (r.Backups != null)
            {
                for (int i = 0; i < r.Backups.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    BackupEntry b = r.Backups[i];
                    sb.Append('{');
                    AppendProp(sb, "path", b.FullPath, false);
                    AppendPropLong(sb, "sizeBytes", b.SizeBytes, true);
                    AppendProp(sb, "lastWriteUtc", b.LastWriteTimeUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture), true);
                    sb.Append('}');
                }
            }
            sb.Append("]}");
        }

        private static void AppendProp(StringBuilder sb, string name, string value, bool comma)
        {
            if (comma) sb.Append(',');
            AppendEscaped(sb, name);
            sb.Append(':');
            AppendEscaped(sb, value ?? string.Empty);
        }

        private static void AppendPropNullable(StringBuilder sb, string name, string value, bool comma)
        {
            if (comma) sb.Append(',');
            AppendEscaped(sb, name);
            sb.Append(':');
            if (value == null) sb.Append("null");
            else AppendEscaped(sb, value);
        }

        private static void AppendPropNull(StringBuilder sb, string name, bool comma)
        {
            if (comma) sb.Append(',');
            AppendEscaped(sb, name);
            sb.Append(":null");
        }

        private static void AppendPropInt(StringBuilder sb, string name, int value, bool comma)
        {
            if (comma) sb.Append(',');
            AppendEscaped(sb, name);
            sb.Append(':');
            sb.Append(value.ToString(CultureInfo.InvariantCulture));
        }

        private static void AppendPropLong(StringBuilder sb, string name, long value, bool comma)
        {
            if (comma) sb.Append(',');
            AppendEscaped(sb, name);
            sb.Append(':');
            sb.Append(value.ToString(CultureInfo.InvariantCulture));
        }

        private static void AppendPropDouble(StringBuilder sb, string name, double value, bool comma)
        {
            if (comma) sb.Append(',');
            AppendEscaped(sb, name);
            sb.Append(':');
            sb.Append(Math.Round(value, 2).ToString("0.##", CultureInfo.InvariantCulture));
        }

        private static void AppendPropBool(StringBuilder sb, string name, bool value, bool comma)
        {
            if (comma) sb.Append(',');
            AppendEscaped(sb, name);
            sb.Append(value ? ":true" : ":false");
        }

        private static void AppendEscaped(StringBuilder sb, string text)
        {
            sb.Append('"');
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                        {
                            sb.Append("\\u");
                            sb.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            sb.Append('"');
        }
    }
}
