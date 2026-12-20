// خواندن دستور EXEC با پارامترهایش و تبدیل به پروسیجر + مقدار پارامترها
// مثال‌های پشتیبانی‌شده:
//   EXEC dbo.MyProc @Id = 123, @Name = N'علی', @FromDate = '2026-01-01', @Result = @r OUTPUT
//   EXECUTE MyProc 123, N'علی', NULL
//   DECLARE @id int = 123; EXEC dbo.MyProc @Id = @id
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace SqlProcDebugger
{
    internal class ExecArg
    {
        public string Name = "";          // خالی یعنی پارامتر موقعیتی (بدون نام)
        public string Value = "";         // مقدار متنی برای جدول پارامترها
        public bool IsNull;
        public bool IsOutput;
        public string UnresolvedVariable = ""; // متغیری که مقدارش در DECLARE پیدا نشد
        public string Raw = "";
    }

    internal class ParsedExec
    {
        public string Proc = "";
        public List<ExecArg> Args = new List<ExecArg>();
    }

    internal static class ExecParser
    {
        public static ParsedExec Parse(string sql)
        {
            if (string.IsNullOrWhiteSpace(sql))
                throw new FormatException(Lang.T("کد EXEC خالی است."));
            string clean = StripComments(sql);
            int execPos = FindKeyword(clean, "EXEC", 0);
            int executePos = FindKeyword(clean, "EXECUTE", 0);
            if (execPos < 0 || (executePos >= 0 && executePos < execPos)) execPos = executePos;
            if (execPos < 0)
                throw new FormatException(Lang.T("دستور EXEC در متن پیدا نشد. مثال:\r\nEXEC dbo.MyProc @Id = 123, @Name = N'...'"));

            Dictionary<string, string> vars = ParseDeclares(clean.Substring(0, execPos));

            int i = execPos;
            while (i < clean.Length && (char.IsLetter(clean[i]))) i++; // رد کردن EXEC/EXECUTE
            i = SkipWs(clean, i);

            // EXEC @returnValue = dbo.Proc ...
            if (i < clean.Length && clean[i] == '@')
            {
                int save = i;
                string varName = ReadVariable(clean, ref i);
                int j = SkipWs(clean, i);
                if (j < clean.Length && clean[j] == '=' && varName.Length > 0)
                {
                    i = SkipWs(clean, j + 1);
                }
                else
                {
                    i = save;
                }
            }

            if (i < clean.Length && (clean[i] == '(' || clean[i] == '@'))
                throw new FormatException(
                    Lang.T("این EXEC داینامیک است (EXEC با رشته/متغیر) و پارامترهایش قابل خواندن نیست؛ ") +
                    Lang.T("با دکمه «دیباگ همین EXEC» مستقیم اجراش کن تا خطا و ردیابی‌اش گرفته شود."));

            string proc = ReadProcName(clean, ref i);
            if (proc.Length == 0)
                throw new FormatException(Lang.T("نام پروسیجر بعد از EXEC خوانده نشد."));

            string rest = clean.Substring(i);
            int semi = FindTopLevel(rest, ';');
            if (semi >= 0) rest = rest.Substring(0, semi);
            // جداکننده بچ GO در خط جدا
            Match go = Regex.Match(rest, @"(?im)^\s*GO\s*$");
            if (go.Success) rest = rest.Substring(0, go.Index);

            ParsedExec result = new ParsedExec();
            result.Proc = proc;
            foreach (string part in SplitTopLevel(rest, ','))
            {
                string arg = part.Trim();
                if (arg.Length == 0) continue;
                result.Args.Add(ParseArg(arg, vars));
            }
            return result;
        }

        private static ExecArg ParseArg(string arg, Dictionary<string, string> vars)
        {
            ExecArg a = new ExecArg();
            a.Raw = arg;
            string s = arg.Trim();

            Match outMatch = Regex.Match(s, @"(?i)\s+(OUTPUT|OUT)\s*$");
            if (outMatch.Success)
            {
                a.IsOutput = true;
                s = s.Substring(0, outMatch.Index).Trim();
            }

            Match named = Regex.Match(s, @"^@(\w+)\s*=\s*(.+)$", RegexOptions.Singleline);
            // فرم بدون مساوی هم پشتیبانی می‌شود: @TheErrorMessageID 148 OUTPUT
            Match namedNoEq = Regex.Match(s, @"^@(\w+)\s+(.+)$", RegexOptions.Singleline);
            string valueText;
            if (named.Success)
            {
                a.Name = "@" + named.Groups[1].Value;
                valueText = named.Groups[2].Value.Trim();
            }
            else if (namedNoEq.Success)
            {
                a.Name = "@" + namedNoEq.Groups[1].Value;
                valueText = namedNoEq.Groups[2].Value.Trim();
            }
            else
            {
                valueText = s;
            }

            if (valueText.Equals("NULL", StringComparison.OrdinalIgnoreCase))
            {
                a.IsNull = true;
                return a;
            }
            if (valueText.StartsWith("@"))
            {
                string varName = valueText.Trim();
                string resolved;
                if (vars.TryGetValue(varName.ToLowerInvariant(), out resolved))
                {
                    ApplyLiteral(a, resolved);
                }
                else
                {
                    a.UnresolvedVariable = varName;
                    a.Value = "";
                }
                return a;
            }
            ApplyLiteral(a, valueText);
            return a;
        }

        private static void ApplyLiteral(ExecArg a, string valueText)
        {
            string v = (valueText ?? "").Trim();
            if (v.Equals("NULL", StringComparison.OrdinalIgnoreCase)) { a.IsNull = true; return; }
            Match str = Regex.Match(v, @"(?is)^N?'((?:[^']|'')*)'\s*$");
            if (str.Success)
            {
                a.Value = str.Groups[1].Value.Replace("''", "'");
                return;
            }
            a.Value = v;
        }

        // فرم‌های کوتاه کاربر را به T-SQL معتبر تبدیل می‌کند تا اجرای مستقیم هم کار کند:
        //   DECLARE @TheErrorMessageID 148            -> DECLARE @TheErrorMessageID INT = 148;
        //   @TheErrorMessageID 148 OUTPUT             -> @TheErrorMessageID = @TheErrorMessageID OUTPUT
        public static string NormalizeForExecution(string sql)
        {
            if (string.IsNullOrEmpty(sql)) return sql;
            string s = sql;
            s = Regex.Replace(s,
                @"(?i)\bDECLARE\s+(@\w+)\s+(-?\d+)\s*(?=EXEC|EXECUTE|;|$)",
                "DECLARE $1 INT = $2; ");
            s = Regex.Replace(s,
                @"(?i)\bDECLARE\s+(@\w+)\s+(-?\d+\.\d+)\s*(?=EXEC|EXECUTE|;|$)",
                "DECLARE $1 DECIMAL(18,4) = $2; ");
            s = Regex.Replace(s,
                @"(?i)\bDECLARE\s+(@\w+)\s+(N?'(?:[^']|'')*')\s*(?=EXEC|EXECUTE|;|$)",
                "DECLARE $1 NVARCHAR(4000) = $2; ");
            s = Regex.Replace(s,
                @"(@\w+)\s+-?\d+(?:\.\d+)?\s+(OUTPUT|OUT)\b",
                "$1 = $1 OUTPUT", RegexOptions.IgnoreCase);
            return s;
        }

        // DECLARE @id int = 123, @name nvarchar(50) = N'علی';
        private static Dictionary<string, string> ParseDeclares(string text)
        {
            Dictionary<string, string> vars = new Dictionary<string, string>();
            int pos = 0;
            while (true)
            {
                int d = FindKeyword(text, "DECLARE", pos);
                if (d < 0) break;
                int start = d + "DECLARE".Length;
                int semi = FindTopLevel(text.Substring(start), ';');
                string segment = semi >= 0 ? text.Substring(start, semi) : text.Substring(start);
                foreach (string part in SplitTopLevel(segment, ','))
                {
                    Match m = Regex.Match(part, @"(?is)@(\w+)\b[^=]*=\s*(.+)$");
                    if (m.Success)
                    {
                        vars[("@" + m.Groups[1].Value).ToLowerInvariant()] = m.Groups[2].Value.Trim();
                        continue;
                    }
                    // فرم کوتاه: DECLARE @TheErrorMessageID 148  (بدون نوع و مساوی)
                    Match shortForm = Regex.Match(part,
                        @"(?is)^\s*@(\w+)\s+(-?\d+(?:\.\d+)?|N?'(?:[^']|'')*'|NULL)\s*$");
                    if (shortForm.Success)
                        vars[("@" + shortForm.Groups[1].Value).ToLowerInvariant()] =
                            shortForm.Groups[2].Value.Trim();
                }
                pos = start + segment.Length;
            }
            return vars;
        }

        // ---------- ابزارهای اسکن متن SQL ----------
        private static string StripComments(string sql)
        {
            StringBuilder sb = new StringBuilder(sql.Length);
            bool inStr = false, inBracket = false;
            for (int i = 0; i < sql.Length; i++)
            {
                char c = sql[i];
                if (inStr)
                {
                    sb.Append(c);
                    if (c == '\'')
                    {
                        if (i + 1 < sql.Length && sql[i + 1] == '\'') { sb.Append(sql[++i]); }
                        else inStr = false;
                    }
                    continue;
                }
                if (inBracket)
                {
                    sb.Append(c);
                    if (c == ']') inBracket = false;
                    continue;
                }
                if (c == '\'') { inStr = true; sb.Append(c); continue; }
                if (c == '[') { inBracket = true; sb.Append(c); continue; }
                if (c == '-' && i + 1 < sql.Length && sql[i + 1] == '-')
                {
                    while (i < sql.Length && sql[i] != '\n') i++;
                    if (i < sql.Length) sb.Append('\n');
                    continue;
                }
                if (c == '/' && i + 1 < sql.Length && sql[i + 1] == '*')
                {
                    i += 2;
                    while (i + 1 < sql.Length && !(sql[i] == '*' && sql[i + 1] == '/')) i++;
                    i++;
                    sb.Append(' ');
                    continue;
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        private static int FindKeyword(string text, string keyword, int from)
        {
            bool inStr = false, inBracket = false;
            for (int i = from; i < text.Length; i++)
            {
                char c = text[i];
                if (inStr)
                {
                    if (c == '\'')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '\'') i++;
                        else inStr = false;
                    }
                    continue;
                }
                if (inBracket) { if (c == ']') inBracket = false; continue; }
                if (c == '\'') { inStr = true; continue; }
                if (c == '[') { inBracket = true; continue; }
                if ((c == keyword[0] || char.ToUpperInvariant(c) == keyword[0]) &&
                    i + keyword.Length <= text.Length &&
                    string.Compare(text.Substring(i, keyword.Length), keyword,
                        StringComparison.OrdinalIgnoreCase) == 0)
                {
                    bool beforeOk = i == 0 || !(char.IsLetterOrDigit(text[i - 1]) || text[i - 1] == '_' || text[i - 1] == '@');
                    int after = i + keyword.Length;
                    bool afterOk = after >= text.Length ||
                                   !(char.IsLetterOrDigit(text[after]) || text[after] == '_');
                    if (beforeOk && afterOk) return i;
                }
            }
            return -1;
        }

        private static int SkipWs(string s, int i)
        {
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
            return i;
        }

        private static string ReadVariable(string s, ref int i)
        {
            if (i >= s.Length || s[i] != '@') return "";
            int start = i;
            i++;
            while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
            return s.Substring(start, i - start);
        }

        private static string ReadProcName(string s, ref int i)
        {
            List<string> parts = new List<string>();
            while (true)
            {
                i = SkipWs(s, i);
                if (i < s.Length && s[i] == '[')
                {
                    int end = s.IndexOf(']', i);
                    if (end < 0) return "";
                    parts.Add(s.Substring(i + 1, end - i - 1));
                    i = end + 1;
                }
                else
                {
                    int start = i;
                    while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_' || s[i] == '#' || s[i] == '$')) i++;
                    if (i == start) break;
                    parts.Add(s.Substring(start, i - start));
                }
                i = SkipWs(s, i);
                if (i < s.Length && s[i] == '.') { i++; continue; }
                break;
            }
            if (parts.Count == 0) return "";
            if (parts.Count == 1) return parts[0];
            return parts[parts.Count - 2] + "." + parts[parts.Count - 1];
        }

        private static int FindTopLevel(string s, char target)
        {
            bool inStr = false, inBracket = false;
            int depth = 0;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (inStr)
                {
                    if (c == '\'')
                    {
                        if (i + 1 < s.Length && s[i + 1] == '\'') i++;
                        else inStr = false;
                    }
                    continue;
                }
                if (inBracket) { if (c == ']') inBracket = false; continue; }
                if (c == '\'') { inStr = true; continue; }
                if (c == '[') { inBracket = true; continue; }
                if (c == '(') depth++;
                else if (c == ')') depth--;
                else if (c == target && depth == 0) return i;
            }
            return -1;
        }

        private static List<string> SplitTopLevel(string s, char sep)
        {
            List<string> parts = new List<string>();
            bool inStr = false, inBracket = false;
            int depth = 0, start = 0;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (inStr)
                {
                    if (c == '\'')
                    {
                        if (i + 1 < s.Length && s[i + 1] == '\'') i++;
                        else inStr = false;
                    }
                    continue;
                }
                if (inBracket) { if (c == ']') inBracket = false; continue; }
                if (c == '\'') { inStr = true; continue; }
                if (c == '[') { inBracket = true; continue; }
                if (c == '(') depth++;
                else if (c == ')') depth--;
                else if (c == sep && depth == 0)
                {
                    parts.Add(s.Substring(start, i - start));
                    start = i + 1;
                }
            }
            parts.Add(s.Substring(start));
            return parts;
        }
    }
}

namespace SqlProcDebugger
{
    internal class TableUseInfo
    {
        public string Name = "";
        public string Op = "";
    }

    // استخراج جدول‌ها از متن کد پروسیجر (مکمل dm_sql_referenced_entities؛
    // جدول‌های موقت و مواردی که DMV نمی‌بیند را هم می‌گیرد)
    internal static class TableExtractor
    {
        public static List<TableUseInfo> Extract(string code)
        {
            List<TableUseInfo> result = new List<TableUseInfo>();
            if (string.IsNullOrEmpty(code)) return result;
            string clean = StripCommentsAndStrings(code);

            // نام‌های مستعار (alias) جدول‌ها تا UPDATE t / DELETE t اشتباه گرفته نشوند
            Dictionary<string, bool> aliases = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (Match m in Regex.Matches(clean,
                @"(?i)\b(?:FROM|JOIN)\s+(?:\[?[\w#]+\]?\s*\.\s*)?\[?[\w#]+\]?\s+(?:AS\s+)?([A-Za-z_]\w*)\b"))
            {
                string a = m.Groups[1].Value;
                if (!IsKeyword(a)) aliases[a] = true;
            }

            Regex rx = new Regex(
                @"(?i)\b(INSERT\s+INTO|DELETE\s+FROM|MERGE\s+INTO|TRUNCATE\s+TABLE|UPDATE|DELETE|MERGE|FROM|JOIN|USING)\s+" +
                @"(\[?[#\w]+\]?(?:\s*\.\s*\[?[#\w]+\]?){0,2})");
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (Match m in rx.Matches(clean))
            {
                string keyword = Regex.Replace(m.Groups[1].Value.ToUpperInvariant(), @"\s+", " ");
                string name = Normalize(m.Groups[2].Value);
                if (name.Length == 0) continue;
                string last = LastPart(name);
                if (IsKeyword(last)) continue;
                string schema = SchemaPart(name);
                if (schema.Equals("sys", StringComparison.OrdinalIgnoreCase) ||
                    schema.Equals("INFORMATION_SCHEMA", StringComparison.OrdinalIgnoreCase))
                    continue;
                // UPDATE alias / DELETE alias جدول نیست
                if ((keyword == "UPDATE" || keyword == "DELETE") &&
                    schema.Length == 0 && aliases.ContainsKey(last))
                    continue;
                string op;
                if (keyword.StartsWith("INSERT")) op = "INSERT";
                else if (keyword == "UPDATE") op = "UPDATE";
                else if (keyword.StartsWith("DELETE")) op = "DELETE";
                else if (keyword.StartsWith("MERGE")) op = "MERGE";
                else if (keyword.StartsWith("TRUNCATE")) op = "TRUNCATE";
                else op = "SELECT";
                string key = name.ToLowerInvariant() + "|" + op;
                if (seen.ContainsKey(key)) continue;
                seen[key] = true;
                result.Add(new TableUseInfo { Name = name, Op = op });
            }
            return result;
        }

        private static bool IsKeyword(string w)
        {
            switch ((w ?? "").ToUpperInvariant())
            {
                case "SELECT": case "WHERE": case "ON": case "GROUP": case "ORDER":
                case "HAVING": case "UNION": case "VALUES": case "SET": case "INTO":
                case "INNER": case "LEFT": case "RIGHT": case "FULL": case "CROSS":
                case "OUTER": case "JOIN": case "AND": case "OR": case "WHEN":
                case "THEN": case "ELSE": case "END": case "CASE": case "WITH":
                case "OPENJSON": case "OPENXML": case "STRING_SPLIT":
                    return true;
                default:
                    return false;
            }
        }

        private static string Normalize(string name)
        {
            string[] parts = name.Replace("[", "").Replace("]", "")
                .Split(new char[] { '.' });
            List<string> clean = new List<string>();
            foreach (string p in parts)
                if (p.Trim().Length > 0) clean.Add(p.Trim());
            if (clean.Count == 0) return "";
            if (clean.Count == 1) return clean[0];
            return clean[clean.Count - 2] + "." + clean[clean.Count - 1];
        }

        private static string LastPart(string name)
        {
            int i = name.LastIndexOf('.');
            return i >= 0 ? name.Substring(i + 1) : name;
        }

        private static string SchemaPart(string name)
        {
            int i = name.IndexOf('.');
            return i > 0 ? name.Substring(0, i) : "";
        }

        private static string StripCommentsAndStrings(string sql)
        {
            StringBuilder sb = new StringBuilder(sql.Length);
            bool inStr = false, inBracket = false;
            for (int i = 0; i < sql.Length; i++)
            {
                char c = sql[i];
                if (inStr)
                {
                    sb.Append(c == '\n' ? '\n' : ' ');
                    if (c == '\'')
                    {
                        if (i + 1 < sql.Length && sql[i + 1] == '\'') { sb.Append(' '); i++; }
                        else inStr = false;
                    }
                    continue;
                }
                if (inBracket)
                {
                    sb.Append(c);
                    if (c == ']') inBracket = false;
                    continue;
                }
                if (c == '\'') { inStr = true; sb.Append(' '); continue; }
                if (c == '[') { inBracket = true; sb.Append(c); continue; }
                if (c == '-' && i + 1 < sql.Length && sql[i + 1] == '-')
                {
                    while (i < sql.Length && sql[i] != '\n') i++;
                    if (i < sql.Length) sb.Append('\n');
                    continue;
                }
                if (c == '/' && i + 1 < sql.Length && sql[i + 1] == '*')
                {
                    i += 2;
                    while (i + 1 < sql.Length && !(sql[i] == '*' && sql[i + 1] == '/')) i++;
                    i++;
                    sb.Append(' ');
                    continue;
                }
                sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
