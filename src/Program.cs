// SqlProcDebugger - دیباگر پروسیجرهای SQL Server
// C# 5 compatible: builds with the csc.exe that ships with Windows (.NET Framework 4.x),
// no SDK / NuGet / download needed. See build.bat.
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace SqlProcDebugger
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Lang.Load();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            AppLog.Init();
            // هر خطای پیش‌بینی‌نشده هم در لاگ ثبت شود هم به کاربر نشان داده شود؛
            // برنامه نباید بی‌صدا بمیرد.
            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                AppLog.Write("ERROR", "Crash", Lang.T("خطای پیش‌بینی‌نشده در رابط کاربری: ") + e.Exception, null);
                MessageBox.Show(Lang.T("خطای پیش‌بینی‌نشده:\r\n\r\n") + e.Exception.Message +
                    Lang.T("\r\n\r\nجزئیات کامل در پوشه Logs کنار برنامه ثبت شد."),
                    "SqlProcDebugger", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                AppLog.Write("ERROR", "Crash", Lang.T("خطای پیش‌بینی‌نشده: ") + e.ExceptionObject, null);
            };
            AppLog.Write("INFO", "App", Lang.T("برنامه شروع شد. نسخه 2.1 | ") + Environment.OSVersion + Lang.T(" | کاربر ویندوز: ") + Environment.UserName, null);
            try
            {
                MainForm form = new MainForm();
                AppLog.Write("INFO", "App", Lang.T("پنجره اصلی ساخته شد؛ در حال نمایش..."), null);
                Application.Run(form);
            }
            catch (Exception ex)
            {
                AppLog.Write("ERROR", "Crash", Lang.T("ساختن/نمایش پنجره اصلی نشد: ") + ex, null);
                MessageBox.Show(Lang.T("پنجره برنامه باز نشد:\r\n\r\n") + ex.Message +
                    Lang.T("\r\n\r\nجزئیات کامل در پوشه Logs کنار برنامه ثبت شد؛ همان فایل لاگ را بفرست."),
                    "SqlProcDebugger", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            AppLog.Write("INFO", "App", Lang.T("برنامه بسته شد."), null);
        }
    }

    // ---------- لاگ حرفه‌ای: فایل متنی روزانه + JSONL ساخت‌یافته، کنار exe ----------
    internal static class AppLog
    {
        private static readonly object Gate = new object();
        public static string LogDir;
        public static string CurrentRunId = "-";
        // level, formattedLine
        public static event Action<string, string> OnLog;

        public static void Init()
        {
            try
            {
                LogDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Logs");
                Directory.CreateDirectory(LogDir);
            }
            catch { LogDir = Path.GetTempPath(); }
        }

        public static void Write(string level, string category, string message, string data)
        {
            string ts = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
            string line = ts + " [" + level.PadRight(5) + "] [" + category + "] [run:" + CurrentRunId + "] " + message +
                          (string.IsNullOrEmpty(data) ? "" : " | " + data);
            lock (Gate)
            {
                try
                {
                    string day = DateTime.Now.ToString("yyyy-MM-dd");
                    File.AppendAllText(Path.Combine(LogDir, "debugger-" + day + ".log"),
                        line + Environment.NewLine, new UTF8Encoding(false));
                    string json = "{\"ts\":\"" + ts + "\",\"level\":\"" + Esc(level) + "\",\"category\":\"" + Esc(category) +
                                  "\",\"run\":\"" + Esc(CurrentRunId) + "\",\"message\":\"" + Esc(message) +
                                  "\",\"data\":\"" + Esc(data ?? "") + "\"}";
                    File.AppendAllText(Path.Combine(LogDir, "debugger-" + day + ".jsonl"),
                        json + Environment.NewLine, new UTF8Encoding(false));
                }
                catch { /* لاگ نباید برنامه را بیندازد */ }
            }
            Action<string, string> h = OnLog;
            if (h != null) { try { h(level, line); } catch { } }
        }

        private static string Esc(string s)
        {
            if (s == null) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");
        }

        public static void Info(string cat, string msg) { Write("INFO", cat, msg, null); }
        public static void Warn(string cat, string msg) { Write("WARN", cat, msg, null); }
        public static void Error(string cat, string msg) { Write("ERROR", cat, msg, null); }
        public static void Debug(string cat, string msg, string data) { Write("DEBUG", cat, msg, data); }
    }

    // ---------- تنظیمات اتصال + ذخیره رمزنگاری‌شده با DPAPI ویندوز ----------
    internal class ConnSettings
    {
        public string Server = "localhost";
        public string Port = "1433";
        public string Database = "master";
        public string User = "sa";
        public string Password = "";
        public bool WindowsAuth = false;
        public bool Encrypt = false;
        public bool TrustCert = true;
        public bool Remember = false;

        public string BuildConnectionString(string appName)
        {
            SqlConnectionStringBuilder b = new SqlConnectionStringBuilder();
            string srv = (Server ?? "").Trim();
            string port = (Port ?? "").Trim();
            // اگر کاربر خودش پورت/اینستنس را در آدرس نوشته باشد، دست نمی‌زنیم
            if (port.Length > 0 && srv.IndexOf(',') < 0 && srv.IndexOf('\\') < 0)
                srv = srv + "," + port;
            b.DataSource = srv;
            b.InitialCatalog = string.IsNullOrWhiteSpace(Database) ? "master" : Database.Trim();
            b.ApplicationName = appName;
            b.ConnectTimeout = 15;
            b.Encrypt = Encrypt;
            b.TrustServerCertificate = TrustCert;
            b.Pooling = false; // هر اجرا سشن جدا و تمیز؛ برای ردیابی SPID مهم است
            if (WindowsAuth) b.IntegratedSecurity = true;
            else { b.UserID = (User ?? "").Trim(); b.Password = Password ?? ""; }
            return b.ConnectionString;
        }

        public string Describe()
        {
            return "Server=" + Server + (string.IsNullOrWhiteSpace(Port) ? "" : "," + Port) +
                   " Database=" + Database + " User=" + (WindowsAuth ? "(Windows Auth)" : User) +
                   " Encrypt=" + Encrypt + " TrustCert=" + TrustCert;
        }

        private static string SettingsPath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "connection.settings"); }
        }

        public void Save()
        {
            List<string> lines = new List<string>();
            lines.Add("Server=" + Server);
            lines.Add("Port=" + Port);
            lines.Add("Database=" + Database);
            lines.Add("User=" + User);
            lines.Add("WindowsAuth=" + WindowsAuth);
            lines.Add("Encrypt=" + Encrypt);
            lines.Add("TrustCert=" + TrustCert);
            lines.Add("Remember=" + Remember);
            if (Remember && !WindowsAuth && !string.IsNullOrEmpty(Password))
                lines.Add("PasswordDpapi=" + Dpapi.Protect(Password));
            File.WriteAllLines(SettingsPath, lines.ToArray(), new UTF8Encoding(false));
        }

        public static ConnSettings Load()
        {
            ConnSettings s = new ConnSettings();
            try
            {
                if (!File.Exists(SettingsPath)) return s;
                foreach (string raw in File.ReadAllLines(SettingsPath))
                {
                    int i = raw.IndexOf('=');
                    if (i <= 0) continue;
                    string k = raw.Substring(0, i).Trim();
                    string v = raw.Substring(i + 1);
                    if (k == "Server") s.Server = v;
                    else if (k == "Port") s.Port = v;
                    else if (k == "Database") s.Database = v;
                    else if (k == "User") s.User = v;
                    else if (k == "WindowsAuth") s.WindowsAuth = ParseBool(v);
                    else if (k == "Encrypt") s.Encrypt = ParseBool(v);
                    else if (k == "TrustCert") s.TrustCert = ParseBool(v);
                    else if (k == "Remember") s.Remember = ParseBool(v);
                    else if (k == "PasswordDpapi") { try { s.Password = Dpapi.Unprotect(v.Trim()); } catch { s.Password = ""; } }
                }
            }
            catch (Exception ex) { AppLog.Warn("Settings", Lang.T("خواندن تنظیمات ذخیره‌شده نشد: ") + ex.Message); }
            return s;
        }

        private static bool ParseBool(string v) { bool b; return bool.TryParse((v ?? "").Trim(), out b) && b; }
    }

    // DPAPI از طریق crypt32 ویندوز؛ پسورد فقط روی همین ویندوز و همین کاربر باز می‌شود
    internal static class Dpapi
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DataBlob { public int cbData; public IntPtr pbData; }

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptProtectData(ref DataBlob pDataIn, string szDataDescr, IntPtr pOptionalEntropy,
            IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, ref DataBlob pDataOut);

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptUnprotectData(ref DataBlob pDataIn, IntPtr ppszDataDescr, IntPtr pOptionalEntropy,
            IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, ref DataBlob pDataOut);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr hMem);

        public static string Protect(string plain)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(plain);
            DataBlob inBlob = new DataBlob();
            DataBlob outBlob = new DataBlob();
            inBlob.pbData = Marshal.AllocHGlobal(bytes.Length);
            try
            {
                Marshal.Copy(bytes, 0, inBlob.pbData, bytes.Length);
                inBlob.cbData = bytes.Length;
                if (!CryptProtectData(ref inBlob, "SqlProcDebugger", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref outBlob))
                    throw new Exception("CryptProtectData failed: " + Marshal.GetLastWin32Error());
                byte[] outBytes = new byte[outBlob.cbData];
                Marshal.Copy(outBlob.pbData, outBytes, 0, outBlob.cbData);
                return Convert.ToBase64String(outBytes);
            }
            finally
            {
                if (inBlob.pbData != IntPtr.Zero) Marshal.FreeHGlobal(inBlob.pbData);
                if (outBlob.pbData != IntPtr.Zero) LocalFree(outBlob.pbData);
            }
        }

        public static string Unprotect(string base64)
        {
            byte[] bytes = Convert.FromBase64String(base64);
            DataBlob inBlob = new DataBlob();
            DataBlob outBlob = new DataBlob();
            inBlob.pbData = Marshal.AllocHGlobal(bytes.Length);
            try
            {
                Marshal.Copy(bytes, 0, inBlob.pbData, bytes.Length);
                inBlob.cbData = bytes.Length;
                if (!CryptUnprotectData(ref inBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref outBlob))
                    throw new Exception("CryptUnprotectData failed: " + Marshal.GetLastWin32Error());
                byte[] outBytes = new byte[outBlob.cbData];
                Marshal.Copy(outBlob.pbData, outBytes, 0, outBlob.cbData);
                return Encoding.UTF8.GetString(outBytes);
            }
            finally
            {
                if (inBlob.pbData != IntPtr.Zero) Marshal.FreeHGlobal(inBlob.pbData);
                if (outBlob.pbData != IntPtr.Zero) LocalFree(outBlob.pbData);
            }
        }
    }

    // ---------- مدل‌ها ----------
    internal class SqlErrorInfo
    {
        public int Number;
        public int Severity;
        public int State;
        public string Procedure = "";
        public int Line;
        public string Message = "";
        public string Server = "";
        public DateTime Time = DateTime.Now;
        public string Source = ""; // InfoMessage / Exception

        public static SqlErrorInfo From(SqlError e, string source)
        {
            SqlErrorInfo i = new SqlErrorInfo();
            i.Number = e.Number; i.Severity = e.Class; i.State = e.State;
            i.Procedure = e.Procedure ?? ""; i.Line = e.LineNumber;
            i.Message = e.Message ?? ""; i.Server = e.Server ?? ""; i.Source = source;
            return i;
        }

        public string Describe()
        {
            return "Msg " + Number + ", Severity " + Severity + ", State " + State +
                   (string.IsNullOrEmpty(Procedure) ? "" : ", Procedure " + Procedure) +
                   (Line > 0 ? ", Line " + Line : "") + Environment.NewLine + Message;
        }
    }

    internal class ProcParam
    {
        public string Name = "";
        public string TypeName = "";
        public SqlDbType DbType = SqlDbType.NVarChar;
        public int MaxLength;
        public byte Precision;
        public byte Scale;
        public bool IsOutput;
        public bool HasDefault;
        public string ValueText = "";
        public bool IsNull;
        public bool UseDefault; // مقدار خالی + پیش‌فرض دارد => پارامتر ارسال نشود
        public bool ExplicitEmpty; // مقدار واقعاً رشته خالی '' است، نه «وارد نشده»
    }

    internal class RunResult
    {
        public List<DataTable> Tables = new List<DataTable>();
        public List<SqlErrorInfo> Errors = new List<SqlErrorInfo>();
        public List<string> Prints = new List<string>();
        public Dictionary<string, string> Outputs = new Dictionary<string, string>();
        public string ReturnValue = "";
        public int RecordsAffected;
        public long DurationMs;
        public int Spid;
        public string FatalMessage = "";
        public bool Cancelled;
    }
}
