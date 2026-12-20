using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml.Linq;

namespace SqlProcDebugger
{
    internal partial class MainForm
    {
        private readonly List<string> _allProcs = new List<string>();
        private string _selectedProc = "";
        private List<ProcParam> _params = new List<ProcParam>();
        private RunResult _lastRun;
        private SqlErrorInfo _mainError;
        private string _lastRootProc = "";
        private string _lastSqlText = "";
        private string _currentCode = "";
        private string _currentCodeProc = "";
        private readonly List<int> _codeErrorLines = new List<int>();
        private int _findPos;
        private SqlCommand _runningCmd;
        private volatile bool _stopMonitor;
        private readonly List<string> _liveTrace = new List<string>();
        private readonly object _traceGate = new object();

        private class SearchHit
        {
            public string Proc; public int Line; public string Text;
            public override string ToString()
            { return Proc + "  |  Line " + Line + "  |  " + Text; }
        }
        private readonly List<SearchHit> _searchHits = new List<SearchHit>();

        private class Callee { public string Name; public int Line; }

        private class XeEvent
        {
            public string Name; public string Time;
            public Dictionary<string, string> Data = new Dictionary<string, string>();
            public string Get(string k) { string v; return Data.TryGetValue(k, out v) ? v : ""; }
        }

        // ---------- تنظیمات ----------
        private void LoadSettingsToUi()
        {
            ConnSettings s = ConnSettings.Load();
            txtServer.Text = s.Server; txtPort.Text = s.Port;
            cmbDb.Text = s.Database; txtUser.Text = s.User; txtPass.Text = s.Password;
            chkWinAuth.Checked = s.WindowsAuth; chkEncrypt.Checked = s.Encrypt;
            chkTrust.Checked = s.TrustCert; chkRemember.Checked = s.Remember;
            txtUser.Enabled = txtPass.Enabled = !s.WindowsAuth;
        }

        private ConnSettings ReadSettingsFromUi()
        {
            ConnSettings s = new ConnSettings();
            s.Server = txtServer.Text.Trim(); s.Port = txtPort.Text.Trim();
            s.Database = cmbDb.Text.Trim(); s.User = txtUser.Text.Trim();
            s.Password = txtPass.Text;
            s.WindowsAuth = chkWinAuth.Checked; s.Encrypt = chkEncrypt.Checked;
            s.TrustCert = chkTrust.Checked; s.Remember = chkRemember.Checked;
            return s;
        }

        private void SaveConnectionClicked()
        {
            try
            {
                ConnSettings s = ReadSettingsFromUi();
                s.Save();
                AppLog.Info("Settings", Lang.T("تنظیمات اتصال ذخیره شد: ") + s.Describe() +
                    (s.Remember ? Lang.T(" (پسورد با DPAPI رمزنگاری شد)") : Lang.T(" (پسورد ذخیره نشد)")));
                SetStatus(Lang.T("تنظیمات اتصال ذخیره شد."));
            }
            catch (Exception ex)
            {
                AppLog.Error("Settings", Lang.T("ذخیره تنظیمات نشد: ") + ex.Message);
                MessageBox.Show(Lang.T("ذخیره تنظیمات نشد:\r\n") + ex.Message, Lang.T("خطا"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private SqlConnection OpenConn(ConnSettings s, string app)
        {
            SqlConnection c = new SqlConnection(s.BuildConnectionString(app));
            c.Open();
            return c;
        }

        // ---------- تست اتصال + لیست دیتابیس‌ها + لیست پروسیجرها ----------
        private async void TestConnectionClicked()
        {
            ConnSettings s = ReadSettingsFromUi();
            btnTest.Enabled = false;
            SetStatus(Lang.T("در حال اتصال به ") + s.Server + " ...");
            AppLog.Info("Connect", Lang.T("تست اتصال: ") + s.Describe());
            try
            {
                string info = await Task.Run(delegate
                {
                    using (SqlConnection c = OpenConn(s, "SqlProcDebugger-Test"))
                    using (SqlCommand cmd = new SqlCommand(
                        "SELECT @@SERVERNAME, DB_NAME(), SUSER_SNAME(), @@SPID, @@VERSION", c))
                    using (SqlDataReader r = cmd.ExecuteReader())
                    {
                        r.Read();
                        return Lang.T("سرور: ") + r.GetString(0) + Lang.T(" | دیتابیس: ") + r.GetString(1) +
                               Lang.T(" | لاگین: ") + r.GetString(2) + " | SPID: " + r.GetValue(3) +
                               Environment.NewLine + r.GetString(4).Replace("\n", " ").Replace("\r", "");
                    }
                });
                lblConnStatus.Text = Lang.T("متصل شد ✔");
                lblConnStatus.ForeColor = Color.FromArgb(134, 239, 172);
                AppLog.Info("Connect", Lang.T("اتصال موفق. ") + info);
                SetStatus(Lang.T("اتصال موفق بود. در حال بارگذاری لیست دیتابیس‌ها و پروسیجرها..."));
                await LoadDatabasesAsync(s);
                await RefreshProcsAsync(s);
            }
            catch (Exception ex)
            {
                lblConnStatus.Text = Lang.T("اتصال ناموفق ✖");
                lblConnStatus.ForeColor = Color.FromArgb(252, 165, 165);
                AppLog.Error("Connect", Lang.T("اتصال ناموفق: ") + DescribeException(ex));
                SetStatus(Lang.T("اتصال ناموفق بود؛ جزئیات در تب لاگ است."));
                MessageBox.Show(Lang.T("اتصال برقرار نشد:\r\n\r\n") + DescribeException(ex) +
                    Lang.T("\r\n\r\nاگر سرور داخل شبکه داخلی است، مطمئن شو VPN/شبکه وصل است و پورت ") + s.Port + Lang.T(" باز است."),
                    Lang.T("خطای اتصال"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { btnTest.Enabled = true; }
        }

        private async Task LoadDatabasesAsync(ConnSettings s)
        {
            try
            {
                List<string> dbs = await Task.Run(delegate
                {
                    List<string> list = new List<string>();
                    using (SqlConnection c = OpenConn(s, "SqlProcDebugger-Test"))
                    using (SqlCommand cmd = new SqlCommand(
                        "SELECT name FROM sys.databases WHERE state = 0 ORDER BY name", c))
                    using (SqlDataReader r = cmd.ExecuteReader())
                        while (r.Read()) list.Add(r.GetString(0));
                    return list;
                });
                string current = cmbDb.Text;
                cmbDb.Items.Clear();
                foreach (string d in dbs) cmbDb.Items.Add(d);
                cmbDb.Text = current;
                AppLog.Info("Connect", dbs.Count + Lang.T(" دیتابیس روی سرور دیده شد."));
            }
            catch (Exception ex) { AppLog.Warn("Connect", Lang.T("لیست دیتابیس‌ها خوانده نشد: ") + ex.Message); }
        }

        private async void RefreshProcsClicked()
        {
            await RefreshProcsAsync(ReadSettingsFromUi());
        }

        private async Task RefreshProcsAsync(ConnSettings s)
        {
            btnRefreshProcs.Enabled = false;
            try
            {
                List<string> procs = await Task.Run(delegate
                {
                    List<string> list = new List<string>();
                    using (SqlConnection c = OpenConn(s, "SqlProcDebugger-Browse"))
                    using (SqlCommand cmd = new SqlCommand(
                        "SELECT SCHEMA_NAME(schema_id) + '.' + name FROM sys.procedures " +
                        "WHERE is_ms_shipped = 0 ORDER BY 1", c))
                    using (SqlDataReader r = cmd.ExecuteReader())
                        while (r.Read()) list.Add(r.GetString(0));
                    return list;
                });
                _allProcs.Clear(); _allProcs.AddRange(procs);
                FilterProcList();
                AppLog.Info("Browse", procs.Count + Lang.T(" پروسیجر در دیتابیس ") + s.Database + Lang.T(" پیدا شد."));
                SetStatus(procs.Count + Lang.T(" پروسیجر بارگذاری شد. روی پروسیجر موردنظر دابل‌کلیک کن."));
            }
            catch (Exception ex)
            {
                AppLog.Error("Browse", Lang.T("خواندن لیست پروسیجرها نشد: ") + DescribeException(ex));
                MessageBox.Show(Lang.T("لیست پروسیجرها خوانده نشد:\r\n") + DescribeException(ex),
                    Lang.T("خطا"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { btnRefreshProcs.Enabled = true; }
        }

        private void FilterProcList()
        {
            string q = (txtProcSearch.Text ?? "").Trim().ToLowerInvariant();
            lstProcs.BeginUpdate();
            lstProcs.Items.Clear();
            int shown = 0;
            foreach (string p in _allProcs)
            {
                if (q.Length == 0 || p.ToLowerInvariant().IndexOf(q) >= 0)
                { lstProcs.Items.Add(p); shown++; }
            }
            lstProcs.EndUpdate();
            lblProcCount.Text = _allProcs.Count == 0
                ? Lang.T("لیست خالی است؛ اول تست اتصال بزن.")
                : shown + Lang.T(" از ") + _allProcs.Count + Lang.T(" پروسیجر نمایش داده می‌شود.");
        }

        private void ProcSelected()
        {
            if (lstProcs.SelectedItem != null)
                lblSelectedProc.Text = lstProcs.SelectedItem.ToString();
        }

        private async void ProcDoubleClicked()
        {
            if (lstProcs.SelectedItem == null) return;
            _selectedProc = lstProcs.SelectedItem.ToString();
            lblSelectedProc.Text = _selectedProc;
            txtCodeProc.Text = _selectedProc;
            txtTablesProc.Text = _selectedProc;
            rbProcMode.Checked = true;
            await LoadProcDetailsAsync(_selectedProc);
            tabMain.SelectedIndex = 0;
        }

        private async Task<bool> LoadProcDetailsAsync(string proc)
        {
            ConnSettings s = ReadSettingsFromUi();
            SetStatus(Lang.T("در حال خواندن پارامترهای ") + proc + " ...");
            try
            {
                string qualified = proc;
                List<ProcParam> pars = await Task.Run(delegate
                {
                    string q;
                    List<ProcParam> list = FetchParams(s, proc, out q);
                    qualified = q;
                    return list;
                });
                if (!string.Equals(qualified, proc, StringComparison.OrdinalIgnoreCase))
                {
                    AppLog.Info("Browse", Lang.T("اسم کامل پروسیجر پیدا شد: ") + proc + " -> " + qualified);
                    proc = qualified;
                    _selectedProc = qualified;
                    lblSelectedProc.Text = qualified;
                    txtCodeProc.Text = qualified;
                }
                _params = pars;
                FillParamGrid();
                AppLog.Info("Browse", Lang.T("پروسیجر ") + proc + Lang.T(" با ") + pars.Count + Lang.T(" پارامتر بارگذاری شد."));
                SetStatus(proc + Lang.T(" آماده اجراست (") + pars.Count + Lang.T(" پارامتر). مقدارها را وارد کن و F5 بزن."));
                // کد را هم بی‌سروصدا آماده کن تا تب کد خالی نباشد
                string code = await Task.Run(delegate { return FetchDefinition(s, proc); });
                if (!string.IsNullOrEmpty(code)) ShowCode(proc, code, 0, null);
                return true;
            }
            catch (Exception ex)
            {
                AppLog.Error("Browse", Lang.T("خواندن پارامترهای ") + proc + Lang.T(" نشد: ") + DescribeException(ex));
                MessageBox.Show(Lang.T("پارامترهای پروسیجر خوانده نشد:\r\n") + DescribeException(ex),
                    Lang.T("خطا"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        // ---------- خواندن EXEC پیست‌شده و پر کردن جدول پارامترها ----------
        private async void ParseExecClicked()
        {
            ParsedExec parsed;
            try
            {
                parsed = ExecParser.Parse(txtSql.Text);
            }
            catch (Exception ex)
            {
                AppLog.Warn("ExecParse", Lang.T("خواندن EXEC نشد: ") + ex.Message);
                MessageBox.Show(ex.Message, Lang.T("EXEC خوانده نشد"),
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            AppLog.Info("ExecParse", Lang.T("EXEC خوانده شد: ") + parsed.Proc +
                        Lang.T(" با ") + parsed.Args.Count + Lang.T(" پارامتر."));
            _selectedProc = parsed.Proc;
            lblSelectedProc.Text = parsed.Proc;
            txtCodeProc.Text = parsed.Proc;
            txtTablesProc.Text = parsed.Proc;
            int idx = lstProcs.Items.IndexOf(parsed.Proc);
            if (idx >= 0) lstProcs.SelectedIndex = idx;
            bool ok = await LoadProcDetailsAsync(parsed.Proc);
            if (!ok) return;

            List<string> warnings = new List<string>();
            int positional = 0;
            int applied = 0;
            foreach (ExecArg arg in parsed.Args)
            {
                int paramIndex = -1;
                if (!string.IsNullOrEmpty(arg.Name))
                {
                    for (int i = 0; i < _params.Count; i++)
                        if (string.Equals(_params[i].Name, arg.Name, StringComparison.OrdinalIgnoreCase))
                        { paramIndex = i; break; }
                    if (paramIndex < 0)
                    {
                        warnings.Add(Lang.T("پارامتر ") + arg.Name + Lang.T(" در پروسیجر ") + parsed.Proc + Lang.T(" وجود ندارد."));
                        continue;
                    }
                }
                else
                {
                    paramIndex = positional++;
                    if (paramIndex >= _params.Count)
                    {
                        warnings.Add(Lang.T("پارامتر موقعیتی اضافه: ") + arg.Raw);
                        continue;
                    }
                }
                if (paramIndex >= gridParams.Rows.Count) continue;
                DataGridViewRow row = gridParams.Rows[paramIndex];
                row.Cells["IsNull"].Value = arg.IsNull;
                // رشته خالی '' را همان‌طور در جدول نشان بده تا با «وارد نشده» اشتباه نشود
                row.Cells["Value"].Value = arg.IsNull ? "" :
                    (arg.Value.Length == 0 && arg.Raw.IndexOf("''") >= 0 ? "''" : arg.Value);
                if (_params[paramIndex].IsOutput && arg.Value.Length > 0)
                    row.Cells["Value"].ReadOnly = false;
                applied++;
                if (!string.IsNullOrEmpty(arg.UnresolvedVariable) && !arg.IsOutput)
                    warnings.Add(Lang.T("مقدار متغیر ") + arg.UnresolvedVariable + Lang.T(" برای ") +
                                 _params[paramIndex].Name + Lang.T(" پیدا نشد؛ خودت در جدول واردش کن."));
                AppLog.Write("DEBUG", "ExecParse",
                    _params[paramIndex].Name + " = " +
                    (arg.IsNull ? "NULL" : MaskIfSensitive(_params[paramIndex].Name, arg.Value)) +
                    (arg.IsOutput ? " OUTPUT" : ""), null);
            }
            rbProcMode.Checked = true;
            tabMain.SelectedIndex = 0;
            SetStatus(Lang.T("EXEC خوانده شد: ") + parsed.Proc + " — " + applied +
                      Lang.T(" پارامتر در جدول پر شد. بررسی کن و F5 بزن."));
            if (warnings.Count > 0)
                MessageBox.Show(string.Join("\r\n", warnings.ToArray()),
                    Lang.T("چند نکته در EXEC"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void DebugExecClicked()
        {
            string sql = (txtSql.Text ?? "").Trim();
            if (sql.Length == 0 || sql.StartsWith("-- کد EXEC را") || sql.StartsWith("-- Paste the EXEC"))
            {
                MessageBox.Show(Lang.T("اول کد EXEC را با پارامترهایش در کادر SQL پیست کن. مثال:\r\n\r\n") +
                    "EXEC dbo.MyProc @Id = 123, @Name = N'...', @FromDate = '2026-01-01'",
                    Lang.T("کد EXEC خالی است"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                txtSql.Focus();
                return;
            }
            rbSqlMode.Checked = true;
            RunClicked();
        }

        private List<ProcParam> FetchParams(ConnSettings s, string proc)
        {
            string qualified;
            return FetchParams(s, proc, out qualified);
        }

        private List<ProcParam> FetchParams(ConnSettings s, string proc, out string qualifiedName)
        {
            qualifiedName = proc;
            List<ProcParam> list = new List<ProcParam>();
            string norm = NormalizeName(proc);
            string schema = "", name = norm;
            int dot = norm.IndexOf('.');
            if (dot > 0) { schema = norm.Substring(0, dot); name = norm.Substring(dot + 1); }
            using (SqlConnection c = OpenConn(s, "SqlProcDebugger-Browse"))
            {
                // اسم پروسیجر ممکن است بدون اسکیما داده شده باشد (مثل spSaveOrder)؛
                // OBJECT_ID در آن حالت به اسکیمای پیش‌فرض یوزر نگاه می‌کند و ممکن است پیدایش نکند.
                // پس اول اسم کامل schema.proc را از sys.objects پیدا می‌کنیم.
                using (SqlCommand cmd = new SqlCommand(
                    "SELECT TOP 1 sc.name + '.' + o.name FROM sys.objects o " +
                    "JOIN sys.schemas sc ON sc.schema_id = o.schema_id " +
                    "WHERE o.type IN ('P','PC') AND o.name = @name " +
                    "AND (@schema = '' OR sc.name = @schema) " +
                    "ORDER BY CASE WHEN sc.name = @schema THEN 0 WHEN sc.name = 'dbo' THEN 1 ELSE 2 END", c))
                {
                    cmd.Parameters.AddWithValue("@name", name);
                    cmd.Parameters.AddWithValue("@schema", schema);
                    object v = cmd.ExecuteScalar();
                    if (v != null && v != DBNull.Value) qualifiedName = v.ToString();
                }
                using (SqlCommand cmd = new SqlCommand(
                    "SELECT p.name, t.name, p.max_length, p.precision, p.scale, p.is_output, p.has_default_value " +
                    "FROM sys.parameters p JOIN sys.types t ON t.user_type_id = p.user_type_id " +
                    "WHERE p.object_id = OBJECT_ID(@proc) AND p.parameter_id > 0 ORDER BY p.parameter_id", c))
                {
                    cmd.Parameters.AddWithValue("@proc", qualifiedName);
                    using (SqlDataReader r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            ProcParam p = new ProcParam();
                            p.Name = r.GetString(0);
                            p.TypeName = r.GetString(1);
                            p.MaxLength = r.GetInt16(2);
                            p.Precision = r.GetByte(3);
                            p.Scale = r.GetByte(4);
                            p.IsOutput = r.GetBoolean(5);
                            p.HasDefault = r.GetBoolean(6);
                            p.DbType = MapSqlType(p.TypeName);
                            list.Add(p);
                        }
                    }
                }
            }
            return list;
        }

        private void FillParamGrid()
        {
            gridParams.Rows.Clear();
            foreach (ProcParam p in _params)
            {
                string type = p.TypeName;
                if ((p.TypeName == "nvarchar" || p.TypeName == "varchar" ||
                     p.TypeName == "nchar" || p.TypeName == "char" || p.TypeName == "varbinary") && p.MaxLength != 0)
                {
                    int len = p.MaxLength;
                    if (p.TypeName.StartsWith("n") && len > 0) len = len / 2;
                    type += "(" + (p.MaxLength == -1 ? "max" : len.ToString()) + ")";
                }
                else if (p.TypeName == "decimal" || p.TypeName == "numeric")
                    type += "(" + p.Precision + "," + p.Scale + ")";
                if (p.HasDefault) type += Lang.T("  [پیش‌فرض دارد]");
                int i = gridParams.Rows.Add(p.Name, type, p.IsOutput, false, "");
                if (p.IsOutput) gridParams.Rows[i].Cells["Value"].ReadOnly = true;
            }
        }

        private void ReadParamsFromGrid()
        {
            for (int i = 0; i < _params.Count && i < gridParams.Rows.Count; i++)
            {
                DataGridViewRow row = gridParams.Rows[i];
                object v = row.Cells["Value"].Value;
                _params[i].ValueText = v == null ? "" : v.ToString();
                _params[i].ExplicitEmpty = _params[i].ValueText.Trim() == "''";
                if (_params[i].ExplicitEmpty) _params[i].ValueText = "";
                object n = row.Cells["IsNull"].Value;
                _params[i].IsNull = n != null && Convert.ToBoolean(n);
                _params[i].UseDefault = !_params[i].IsOutput && !_params[i].IsNull &&
                                        !_params[i].ExplicitEmpty &&
                                        string.IsNullOrWhiteSpace(_params[i].ValueText) && _params[i].HasDefault;
            }
        }

        private void GenerateExecText()
        {
            if (string.IsNullOrEmpty(_selectedProc))
            { MessageBox.Show(Lang.T("اول یک پروسیجر از لیست دابل‌کلیک کن.")); return; }
            ReadParamsFromGrid();
            StringBuilder sb = new StringBuilder();
            foreach (ProcParam p in _params)
                if (p.IsOutput)
                    sb.AppendLine("DECLARE " + p.Name + " " + p.TypeName + ";");
            sb.Append("EXEC " + _selectedProc);
            List<string> parts = new List<string>();
            foreach (ProcParam p in _params)
            {
                if (p.IsOutput) parts.Add(p.Name + " = " + p.Name + " OUTPUT");
                else if (p.UseDefault) { /* پیش‌فرض */ }
                else if (p.IsNull) parts.Add(p.Name + " = NULL");
                else parts.Add(p.Name + " = " + SqlLiteral(p));
            }
            if (parts.Count > 0) sb.Append(" " + string.Join(", ", parts.ToArray()));
            sb.AppendLine(";");
            foreach (ProcParam p in _params)
                if (p.IsOutput) sb.AppendLine("SELECT " + p.Name + " AS " + p.Name.TrimStart(new char[] { '@' }) + ";");
            txtSql.Text = sb.ToString();
            rbSqlMode.Checked = true;
            AppLog.Info("Run", Lang.T("متن EXEC ساخته شد برای ") + _selectedProc);
            SetStatus(Lang.T("متن EXEC در کادر SQL ساخته شد؛ حالت «SQL دستی» فعال است."));
        }

        private string SqlLiteral(ProcParam p)
        {
            string v = (p.ValueText ?? "").Trim();
            switch (p.DbType)
            {
                case SqlDbType.Int: case SqlDbType.BigInt: case SqlDbType.SmallInt:
                case SqlDbType.TinyInt: case SqlDbType.Decimal: case SqlDbType.Float:
                case SqlDbType.Real: case SqlDbType.Money: case SqlDbType.SmallMoney:
                    return v.Length == 0 ? "NULL" : v;
                case SqlDbType.Bit:
                    return (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase)) ? "1" : "0";
                default:
                    return "N'" + v.Replace("'", "''") + "'";
            }
        }

        // ---------- اجرا ----------
        private async void RunClicked()
        {
            if (!btnRun.Enabled) return;
            ConnSettings s = ReadSettingsFromUi();
            bool procMode = rbProcMode.Checked;
            if (procMode && string.IsNullOrEmpty(_selectedProc))
            {
                MessageBox.Show(Lang.T("اول از لیست سمت چپ روی پروسیجر اصلی دابل‌کلیک کن، یا حالت «SQL دستی» را انتخاب کن و EXEC بنویس."),
                    Lang.T("پروسیجر انتخاب نشده"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            ReadParamsFromGrid();
            if (!procMode)
            {
                string normalized = ExecParser.NormalizeForExecution(txtSql.Text);
                if (normalized != txtSql.Text)
                {
                    AppLog.Info("Run", Lang.T("فرم کوتاه EXEC به T-SQL معتبر تبدیل شد (DECLARE بدون نوع / OUTPUT بدون مساوی)."));
                    AppLog.Write("DEBUG", "Run", Lang.T("SQL بعد از تبدیل:"), normalized);
                    txtSql.Text = normalized;
                }
            }
            if (procMode)
            {
                List<string> missing = new List<string>();
                foreach (ProcParam p in _params)
                    if (!p.IsOutput && !p.IsNull && !p.UseDefault && !p.ExplicitEmpty &&
                        string.IsNullOrWhiteSpace(p.ValueText))
                        missing.Add(p.Name);
                if (missing.Count > 0)
                {
                    MessageBox.Show(Lang.T("برای این پارامترها مقدار وارد نشده و پیش‌فرض هم ندارند:\r\n") +
                        string.Join("\r\n", missing.ToArray()) +
                        Lang.T("\r\n\r\nمقدار بده، یا اگر واقعاً NULL می‌خواهی تیک ستون NULL را بزن."),
                        Lang.T("پارامتر خالی"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
            }
            string sql = txtSql.Text;
            string root = procMode ? _selectedProc : ParseExecTarget(sql);
            _lastRootProc = root;
            _lastSqlText = procMode ? ("EXEC " + _selectedProc) : sql;
            List<ProcParam> pars = new List<ProcParam>(_params);
            bool allErrors = chkAllErrors.Checked;
            bool liveTrace = chkLiveTrace.Checked;
            bool xeTrace = chkXeTrace.Checked;
            bool logParams = chkLogParams.Checked;
            int timeout = (int)numTimeout.Value;

            AppLog.CurrentRunId = Guid.NewGuid().ToString("N").Substring(0, 8);
            lock (_traceGate) _liveTrace.Clear();
            btnRun.Enabled = false; btnStop.Enabled = true;
            txtError.Text = Lang.T("در حال اجرا...");
            SetStatus(Lang.T("در حال اجرا: ") + (procMode ? _selectedProc : Lang.T("SQL دستی")) + " ...");
            AppLog.Write("INFO", "Run", Lang.T("شروع اجرا"), s.Describe() + Lang.T(" | حالت=") + (procMode ? Lang.T("پروسیجر") : Lang.T("SQL دستی")) +
                         Lang.T(" | هدف=") + root + Lang.T(" | همه خطاها=") + allErrors + Lang.T(" | ردیابی زنده=") + liveTrace +
                         " | ExtendedEvents=" + xeTrace + " | Timeout=" + timeout);
            if (procMode && logParams)
            {
                foreach (ProcParam p in pars)
                {
                    string val = p.IsOutput ? "(OUTPUT)" : p.UseDefault ? Lang.T("(پیش‌فرض)") :
                                 p.IsNull ? "NULL" : MaskIfSensitive(p.Name, p.ValueText);
                    AppLog.Write("DEBUG", "Param", p.Name + " " + p.TypeName + " = " + val, null);
                }
            }
            if (!procMode)
            {
                AppLog.Write("DEBUG", "Run", Lang.T("متن SQL اجرا شده:"), sql);
                try
                {
                    ParsedExec pe = ExecParser.Parse(sql);
                    AppLog.Info("Run", Lang.T("EXEC شناسایی شد: ") + pe.Proc + Lang.T(" با ") + pe.Args.Count + Lang.T(" پارامتر."));
                    if (logParams)
                        foreach (ExecArg a in pe.Args)
                            AppLog.Write("DEBUG", "Param",
                                (string.IsNullOrEmpty(a.Name) ? Lang.T("(موقعیتی)") : a.Name) + " = " +
                                (a.IsNull ? "NULL" : MaskIfSensitive(a.Name, a.Value)) +
                                (a.IsOutput ? " OUTPUT" : ""), null);
                }
                catch { /* SQL دستی بدون EXEC هم مجاز است */ }
            }

            RunResult result = null;
            List<XeEvent> xeEvents = null;
            try
            {
                result = await Task.Run(delegate
                {
                    return ExecuteRun(s, procMode, _selectedProc, sql, pars, allErrors,
                                      liveTrace, xeTrace, timeout, out xeEvents);
                });
            }
            catch (Exception ex)
            {
                result = new RunResult();
                result.FatalMessage = DescribeException(ex);
                AppLog.Error("Run", Lang.T("اجرای برنامه به خطای پیش‌بینی‌نشده خورد: ") + result.FatalMessage);
            }
            finally
            {
                btnRun.Enabled = true; btnStop.Enabled = false; _runningCmd = null;
            }

            _lastRun = result;
            ShowRunResult(result, xeEvents);
            AppLog.CurrentRunId = "-";
        }

        private void StopClicked()
        {
            AppLog.Warn("Run", Lang.T("کاربر دکمه توقف را زد؛ دستور در حال اجرا لغو می‌شود."));
            try { if (_runningCmd != null) _runningCmd.Cancel(); } catch { }
            SetStatus(Lang.T("درخواست توقف ارسال شد..."));
        }

        private RunResult ExecuteRun(ConnSettings s, bool procMode, string proc, string sql,
            List<ProcParam> pars, bool allErrors, bool liveTrace, bool xeTrace, int timeout,
            out List<XeEvent> xeEvents)
        {
            xeEvents = null;
            RunResult res = new RunResult();
            Stopwatch sw = Stopwatch.StartNew();
            string xeSession = null;
            Thread monitor = null;
            try
            {
                using (SqlConnection conn = new SqlConnection(s.BuildConnectionString("SqlProcDebugger-Run")))
                {
                    if (allErrors) conn.FireInfoMessageEventOnUserErrors = true;
                    conn.InfoMessage += delegate(object sender, SqlInfoMessageEventArgs e)
                    {
                        foreach (SqlError err in e.Errors)
                        {
                            if (err.Class <= 10)
                            {
                                lock (res.Prints) res.Prints.Add(err.Message);
                                AppLog.Write("INFO", "PRINT", err.Message,
                                    string.IsNullOrEmpty(err.Procedure) ? null : err.Procedure + " Line " + err.LineNumber);
                            }
                            else
                            {
                                SqlErrorInfo info = SqlErrorInfo.From(err, "InfoMessage");
                                lock (res.Errors) res.Errors.Add(info);
                                AppLog.Write("ERROR", "SqlError", info.Describe().Replace(Environment.NewLine, " | "),
                                    "Source=InfoMessage");
                            }
                        }
                    };
                    conn.Open();
                    using (SqlCommand spidCmd = new SqlCommand("SELECT @@SPID", conn))
                        res.Spid = Convert.ToInt32(spidCmd.ExecuteScalar());
                    AppLog.Info("Run", Lang.T("سشن اجرا باز شد. SPID=") + res.Spid);

                    if (xeTrace) xeSession = StartXeSession(s, res.Spid);

                    if (liveTrace)
                    {
                        _stopMonitor = false;
                        int spid = res.Spid;
                        monitor = new Thread(new ThreadStart(delegate { LiveMonitorLoop(s, spid); }));
                        monitor.IsBackground = true;
                        monitor.Start();
                    }

                    using (SqlCommand cmd = new SqlCommand(procMode ? proc : sql, conn))
                    {
                        cmd.CommandType = procMode ? CommandType.StoredProcedure : CommandType.Text;
                        cmd.CommandTimeout = timeout;
                        _runningCmd = cmd;
                        if (procMode)
                        {
                            foreach (ProcParam p in pars)
                            {
                                if (p.UseDefault) continue;
                                SqlParameter par = new SqlParameter(p.Name, p.DbType);
                                if (p.MaxLength != 0 && (p.DbType == SqlDbType.NVarChar || p.DbType == SqlDbType.VarChar ||
                                    p.DbType == SqlDbType.NChar || p.DbType == SqlDbType.Char || p.DbType == SqlDbType.VarBinary))
                                    par.Size = (p.DbType == SqlDbType.NVarChar || p.DbType == SqlDbType.NChar) && p.MaxLength > 0
                                        ? p.MaxLength / 2 : p.MaxLength;
                                if (p.DbType == SqlDbType.Decimal) { par.Precision = p.Precision; par.Scale = p.Scale; }
                                if (p.IsOutput)
                                {
                                    bool hasInitial = !string.IsNullOrWhiteSpace(p.ValueText) || p.ExplicitEmpty;
                                    par.Direction = hasInitial
                                        ? ParameterDirection.InputOutput
                                        : ParameterDirection.Output;
                                    if (hasInitial) par.Value = ConvertParamValue(p);
                                    if (par.Size == 0 && (p.DbType == SqlDbType.NVarChar || p.DbType == SqlDbType.VarChar ||
                                        p.DbType == SqlDbType.NChar || p.DbType == SqlDbType.Char || p.DbType == SqlDbType.VarBinary))
                                        par.Size = 4000;
                                }
                                else
                                {
                                    par.Value = p.IsNull ? (object)DBNull.Value : ConvertParamValue(p);
                                }
                                cmd.Parameters.Add(par);
                            }
                            SqlParameter ret = new SqlParameter("@__RETURN_VALUE", SqlDbType.Int);
                            ret.Direction = ParameterDirection.ReturnValue;
                            cmd.Parameters.Add(ret);
                        }
                        try
                        {
                            using (SqlDataReader reader = cmd.ExecuteReader())
                            {
                                do
                                {
                                    if (reader.FieldCount == 0) continue;
                                    DataTable dt = new DataTable();
                                    for (int i = 0; i < reader.FieldCount; i++)
                                    {
                                        string col = reader.GetName(i);
                                        if (string.IsNullOrEmpty(col)) col = "Column" + (i + 1);
                                        string baseCol = col; int n = 2;
                                        while (dt.Columns.Contains(col)) col = baseCol + "_" + (n++);
                                        dt.Columns.Add(col, typeof(object));
                                    }
                                    int rows = 0;
                                    while (reader.Read())
                                    {
                                        if (rows < 5000)
                                        {
                                            object[] vals = new object[reader.FieldCount];
                                            reader.GetValues(vals);
                                            dt.Rows.Add(vals);
                                        }
                                        rows++;
                                    }
                                    if (rows > 5000)
                                        AppLog.Warn("Run", Lang.T("نتیجه ") + rows + Lang.T(" ردیف داشت؛ فقط ۵۰۰۰ ردیف اول نمایش داده می‌شود."));
                                    res.Tables.Add(dt);
                                    AppLog.Info("Run", Lang.T("یک مجموعه نتیجه برگشت: ") + dt.Columns.Count +
                                                Lang.T(" ستون، ") + rows + Lang.T(" ردیف."));
                                } while (reader.NextResult());
                                res.RecordsAffected = reader.RecordsAffected;
                            }
                        }
                        catch (SqlException ex)
                        {
                            foreach (SqlError err in ex.Errors)
                            {
                                SqlErrorInfo info = SqlErrorInfo.From(err, "Exception");
                                bool dup = false;
                                lock (res.Errors)
                                {
                                    foreach (SqlErrorInfo old in res.Errors)
                                        if (old.Number == info.Number && old.Procedure == info.Procedure &&
                                            old.Line == info.Line && old.Message == info.Message) dup = true;
                                    if (!dup) res.Errors.Add(info);
                                }
                                if (dup) continue;
                                AppLog.Write("ERROR", "SqlError", info.Describe().Replace(Environment.NewLine, " | "),
                                    "Source=Exception");
                            }
                            if (ex.Number == 0 && ex.Message.IndexOf("cancel", StringComparison.OrdinalIgnoreCase) >= 0)
                                res.Cancelled = true;
                        }
                        if (procMode)
                        {
                            foreach (SqlParameter par in cmd.Parameters)
                            {
                                if (par.Direction == ParameterDirection.Output ||
                                    par.Direction == ParameterDirection.InputOutput)
                                    res.Outputs[par.ParameterName] =
                                        par.Value == null || par.Value == DBNull.Value ? "NULL" : par.Value.ToString();
                                else if (par.Direction == ParameterDirection.ReturnValue)
                                    res.ReturnValue = par.Value == null || par.Value == DBNull.Value ? "" : par.Value.ToString();
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                res.FatalMessage = DescribeException(ex);
                AppLog.Error("Run", Lang.T("اجرا با خطای اتصال/برنامه متوقف شد: ") + res.FatalMessage);
            }
            finally
            {
                _stopMonitor = true;
                if (monitor != null) { try { monitor.Join(1500); } catch { } }
                if (xeSession != null)
                {
                    Thread.Sleep(1200); // فرصت رسیدن رویدادها به ring_buffer
                    xeEvents = CollectXeEvents(s, xeSession);
                    DropXeSession(s, xeSession);
                }
                sw.Stop();
                res.DurationMs = sw.ElapsedMilliseconds;
                AppLog.Write(res.Errors.Count > 0 ? "ERROR" : "INFO", "Run",
                    Lang.T("پایان اجرا در ") + res.DurationMs + Lang.T(" میلی‌ثانیه | خطاها: ") + res.Errors.Count +
                    Lang.T(" | PRINTها: ") + res.Prints.Count + Lang.T(" | مجموعه نتیجه: ") + res.Tables.Count +
                    Lang.T(" | ردیف‌های تحت تأثیر: ") + res.RecordsAffected +
                    (string.IsNullOrEmpty(res.ReturnValue) ? "" : " | RETURN=" + res.ReturnValue), null);
            }
            return res;
        }

        private object ConvertParamValue(ProcParam p)
        {
            string v = (p.ValueText ?? "").Trim();
            if (v.Length == 0 && p.ExplicitEmpty)
            {
                // مثل خود SQL Server: '' برای رشته خالی، برای عدد صفر
                switch (p.DbType)
                {
                    case SqlDbType.Int: case SqlDbType.BigInt: case SqlDbType.SmallInt:
                    case SqlDbType.TinyInt: case SqlDbType.Bit: return 0;
                    case SqlDbType.Decimal: case SqlDbType.Money: case SqlDbType.SmallMoney:
                        return 0m;
                    case SqlDbType.Float: case SqlDbType.Real: return 0.0;
                    default: return "";
                }
            }
            if (v.Length == 0) return DBNull.Value;
            try
            {
                switch (p.DbType)
                {
                    case SqlDbType.Int: return int.Parse(v, CultureInfo.InvariantCulture);
                    case SqlDbType.BigInt: return long.Parse(v, CultureInfo.InvariantCulture);
                    case SqlDbType.SmallInt: return short.Parse(v, CultureInfo.InvariantCulture);
                    case SqlDbType.TinyInt: return byte.Parse(v, CultureInfo.InvariantCulture);
                    case SqlDbType.Decimal: case SqlDbType.Money: case SqlDbType.SmallMoney:
                        return decimal.Parse(v, CultureInfo.InvariantCulture);
                    case SqlDbType.Float: return double.Parse(v, CultureInfo.InvariantCulture);
                    case SqlDbType.Real: return float.Parse(v, CultureInfo.InvariantCulture);
                    case SqlDbType.Bit:
                        return v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
                    case SqlDbType.DateTime: case SqlDbType.DateTime2: case SqlDbType.Date:
                    case SqlDbType.SmallDateTime: case SqlDbType.DateTimeOffset:
                        return DateTime.Parse(v, CultureInfo.InvariantCulture);
                    case SqlDbType.UniqueIdentifier: return new Guid(v);
                    default: return p.ValueText;
                }
            }
            catch (Exception ex)
            {
                throw new Exception(Lang.T("مقدار پارامتر ") + p.Name + " (" + p.TypeName + Lang.T(") معتبر نیست: «") + v + "» — " + ex.Message);
            }
        }

        private static SqlDbType MapSqlType(string t)
        {
            switch ((t ?? "").ToLowerInvariant())
            {
                case "int": return SqlDbType.Int;
                case "bigint": return SqlDbType.BigInt;
                case "smallint": return SqlDbType.SmallInt;
                case "tinyint": return SqlDbType.TinyInt;
                case "bit": return SqlDbType.Bit;
                case "decimal": case "numeric": return SqlDbType.Decimal;
                case "float": return SqlDbType.Float;
                case "real": return SqlDbType.Real;
                case "money": return SqlDbType.Money;
                case "smallmoney": return SqlDbType.SmallMoney;
                case "datetime": return SqlDbType.DateTime;
                case "datetime2": return SqlDbType.DateTime2;
                case "date": return SqlDbType.Date;
                case "time": return SqlDbType.Time;
                case "smalldatetime": return SqlDbType.SmallDateTime;
                case "datetimeoffset": return SqlDbType.DateTimeOffset;
                case "uniqueidentifier": return SqlDbType.UniqueIdentifier;
                case "varchar": return SqlDbType.VarChar;
                case "char": return SqlDbType.Char;
                case "nchar": return SqlDbType.NChar;
                case "text": return SqlDbType.Text;
                case "ntext": return SqlDbType.NText;
                case "varbinary": return SqlDbType.VarBinary;
                case "binary": return SqlDbType.Binary;
                case "xml": return SqlDbType.Xml;
                default: return SqlDbType.NVarChar;
            }
        }

        private static string MaskIfSensitive(string name, string value)
        {
            string n = (name ?? "").ToLowerInvariant();
            if (n.IndexOf("pass") >= 0 || n.IndexOf("pwd") >= 0 || n.IndexOf("secret") >= 0 || n.IndexOf("token") >= 0)
                return "***";
            return value ?? "";
        }

        private static string ParseExecTarget(string sql)
        {
            if (string.IsNullOrEmpty(sql)) return "";
            Match m = Regex.Match(sql,
                @"(?i)\bEXEC(?:UTE)?\s+(?:@\w+\s*=\s*)?(\[?[\w]+\]?(?:\s*\.\s*\[?[\w]+\]?){0,2})");
            return m.Success ? NormalizeName(m.Groups[1].Value) : "";
        }

        private static string NormalizeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            string[] parts = name.Replace("[", "").Replace("]", "").Split(new char[] { '.' });
            List<string> clean = new List<string>();
            foreach (string p in parts) if (p.Trim().Length > 0) clean.Add(p.Trim());
            if (clean.Count == 0) return "";
            if (clean.Count == 1) return clean[0];
            return clean[clean.Count - 2] + "." + clean[clean.Count - 1];
        }

        private static string LastPart(string name)
        {
            string n = NormalizeName(name ?? "");
            int i = n.LastIndexOf('.');
            return i >= 0 ? n.Substring(i + 1) : n;
        }

        private static string DescribeException(Exception ex)
        {
            SqlException se = ex as SqlException;
            if (se != null)
            {
                StringBuilder sb = new StringBuilder();
                foreach (SqlError e in se.Errors)
                    sb.AppendLine(SqlErrorInfo.From(e, "Exception").Describe());
                return sb.ToString().Trim();
            }
            return ex.Message;
        }

        // ---------- ردیابی زنده با DMV (بدون مجوز خاص) ----------
        private void LiveMonitorLoop(ConnSettings s, int spid)
        {
            string lastKey = "";
            try
            {
                using (SqlConnection c = OpenConn(s, "SqlProcDebugger-Monitor"))
                {
                    while (!_stopMonitor)
                    {
                        try
                        {
                            using (SqlCommand cmd = new SqlCommand(
                                "SELECT r.status, ISNULL(r.wait_type,''), ISNULL(r.blocking_session_id,0), " +
                                Lang.T("ISNULL(OBJECT_SCHEMA_NAME(t.objectid, t.dbid) + '.' + OBJECT_NAME(t.objectid, t.dbid),'(SQL دستی)'), ") +
                                "r.statement_start_offset, r.statement_end_offset, " +
                                "SUBSTRING(t.text, (r.statement_start_offset/2)+1, " +
                                "((CASE r.statement_end_offset WHEN -1 THEN DATALENGTH(t.text) ELSE r.statement_end_offset END " +
                                "- r.statement_start_offset)/2)+1) " +
                                "FROM sys.dm_exec_requests r CROSS APPLY sys.dm_exec_sql_text(r.sql_handle) t " +
                                "WHERE r.session_id = @spid", c))
                            {
                                cmd.Parameters.AddWithValue("@spid", spid);
                                cmd.CommandTimeout = 5;
                                using (SqlDataReader r = cmd.ExecuteReader())
                                {
                                    if (r.Read())
                                    {
                                        string obj = r.GetString(3);
                                        string stmt = (r.IsDBNull(6) ? "" : r.GetString(6)).Trim();
                                        string key = obj + "|" + r.GetValue(4) + "|" + r.GetValue(5);
                                        if (key != lastKey)
                                        {
                                            lastKey = key;
                                            string wait = r.GetString(1);
                                            int blocking = Convert.ToInt32(r.GetValue(2));
                                            string entry = DateTime.Now.ToString("HH:mm:ss.fff") + "  " + obj +
                                                (blocking > 0 ? Lang.T("  [بلاک شده توسط SPID ") + blocking + "]" : "") +
                                                (wait.Length > 0 ? "  [wait: " + wait + "]" : "") +
                                                Environment.NewLine + "    " + OneLine(stmt, 300);
                                            lock (_traceGate) _liveTrace.Add(entry);
                                            AppLog.Write("DEBUG", "TraceLive", obj, OneLine(stmt, 300));
                                        }
                                    }
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            AppLog.Warn("TraceLive", Lang.T("ردیابی زنده متوقف شد (احتمالاً مجوز خواندن DMV نیست): ") + ex.Message);
                            return;
                        }
                        Thread.Sleep(100);
                    }
                }
            }
            catch (Exception ex)
            {
                AppLog.Warn("TraceLive", Lang.T("اتصال ردیابی زنده برقرار نشد: ") + ex.Message);
            }
        }

        private static string OneLine(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string t = Regex.Replace(s, @"\s+", " ").Trim();
            return t.Length > max ? t.Substring(0, max) + " ..." : t;
        }

        // ---------- Extended Events (ردیابی کامل، مجوز سرور می‌خواهد) ----------
        private string StartXeSession(ConnSettings s, int spid)
        {
            string name = "SqlProcDbg_" + Guid.NewGuid().ToString("N").Substring(0, 10);
            string sql =
                "CREATE EVENT SESSION [" + name + "] ON SERVER " +
                "ADD EVENT sqlserver.module_start (ACTION(sqlserver.session_id) WHERE sqlserver.session_id = " + spid + "), " +
                "ADD EVENT sqlserver.module_end (ACTION(sqlserver.session_id) WHERE sqlserver.session_id = " + spid + "), " +
                "ADD EVENT sqlserver.sp_statement_starting (ACTION(sqlserver.session_id) WHERE sqlserver.session_id = " + spid + "), " +
                "ADD EVENT sqlserver.error_reported (ACTION(sqlserver.session_id) WHERE sqlserver.session_id = " + spid + ") " +
                "ADD TARGET package0.ring_buffer (SET max_memory = 8192) " +
                "WITH (MAX_MEMORY = 8192 KB, EVENT_RETENTION_MODE = ALLOW_SINGLE_EVENT_LOSS, " +
                "MAX_DISPATCH_LATENCY = 1 SECONDS, STARTUP_STATE = OFF); " +
                "ALTER EVENT SESSION [" + name + "] ON SERVER STATE = START;";
            try
            {
                using (SqlConnection c = OpenConn(s, "SqlProcDebugger-XE"))
                using (SqlCommand cmd = new SqlCommand(sql, c))
                { cmd.CommandTimeout = 30; cmd.ExecuteNonQuery(); }
                AppLog.Info("XE", Lang.T("سشن Extended Events شروع شد: ") + name + Lang.T(" (فقط برای SPID ") + spid + ")");
                return name;
            }
            catch (Exception ex)
            {
                AppLog.Warn("XE", Lang.T("Extended Events شروع نشد؛ اجرا بدون آن ادامه پیدا می‌کند. ") +
                    Lang.T("علت معمول: یوزر مجوز ALTER ANY EVENT SESSION ندارد. جزئیات: ") + DescribeException(ex));
                return null;
            }
        }

        private List<XeEvent> CollectXeEvents(ConnSettings s, string name)
        {
            List<XeEvent> events = new List<XeEvent>();
            try
            {
                string xml = null;
                using (SqlConnection c = OpenConn(s, "SqlProcDebugger-XE"))
                using (SqlCommand cmd = new SqlCommand(
                    "SELECT CAST(t.target_data AS nvarchar(max)) FROM sys.dm_xe_session_targets t " +
                    "JOIN sys.dm_xe_sessions se ON se.address = t.event_session_address " +
                    "WHERE se.name = @name AND t.target_name = 'ring_buffer'", c))
                {
                    cmd.Parameters.AddWithValue("@name", name);
                    object v = cmd.ExecuteScalar();
                    if (v != null && v != DBNull.Value) xml = v.ToString();
                }
                if (string.IsNullOrEmpty(xml))
                {
                    AppLog.Warn("XE", Lang.T("از Extended Events داده‌ای برنگشت."));
                    return events;
                }
                XDocument doc = XDocument.Parse(xml);
                foreach (XElement ev in doc.Descendants("event"))
                {
                    XeEvent e = new XeEvent();
                    e.Name = (string)ev.Attribute("name") ?? "";
                    e.Time = (string)ev.Attribute("timestamp") ?? "";
                    foreach (XElement d in ev.Elements("data"))
                    {
                        string dn = (string)d.Attribute("name") ?? "";
                        XElement val = d.Element("value");
                        XElement txt = d.Element("text");
                        e.Data[dn] = txt != null ? txt.Value : (val != null ? val.Value : "");
                    }
                    events.Add(e);
                }
                ResolveXeObjectNames(s, events);
                AppLog.Info("XE", events.Count + Lang.T(" رویداد Extended Events جمع شد."));
            }
            catch (Exception ex)
            {
                AppLog.Warn("XE", Lang.T("خواندن رویدادهای Extended Events نشد: ") + DescribeException(ex));
            }
            return events;
        }

        // بعضی نسخه‌های SQL Server در رویداد فقط object_id می‌دهند؛ اسمش را از sys.objects درمی‌آوریم
        private void ResolveXeObjectNames(ConnSettings s, List<XeEvent> events)
        {
            try
            {
                Dictionary<string, bool> ids = new Dictionary<string, bool>();
                foreach (XeEvent e in events)
                {
                    string id = e.Get("object_id");
                    long n;
                    if (string.IsNullOrEmpty(e.Get("object_name")) && long.TryParse(id, out n) && n > 0)
                        ids[id] = true;
                }
                if (ids.Count == 0) return;
                Dictionary<string, string> names = new Dictionary<string, string>();
                using (SqlConnection c = OpenConn(s, "SqlProcDebugger-XE"))
                using (SqlCommand cmd = new SqlCommand(
                    "SELECT object_id, SCHEMA_NAME(schema_id) + '.' + name FROM sys.objects " +
                    "WHERE object_id IN (" + string.Join(",", new List<string>(ids.Keys).ToArray()) + ")", c))
                using (SqlDataReader r = cmd.ExecuteReader())
                    while (r.Read()) names[r.GetValue(0).ToString()] = r.GetString(1);
                foreach (XeEvent e in events)
                {
                    string nm;
                    if (string.IsNullOrEmpty(e.Get("object_name")) &&
                        names.TryGetValue(e.Get("object_id"), out nm))
                        e.Data["object_name"] = nm;
                }
            }
            catch (Exception ex)
            {
                AppLog.Warn("XE", Lang.T("تبدیل object_id به اسم پروسیجر نشد: ") + ex.Message);
            }
        }

        private void DropXeSession(ConnSettings s, string name)
        {
            try
            {
                using (SqlConnection c = OpenConn(s, "SqlProcDebugger-XE"))
                using (SqlCommand cmd = new SqlCommand(
                    "IF EXISTS (SELECT 1 FROM sys.server_event_sessions WHERE name = @name) " +
                    "DROP EVENT SESSION [" + name + "] ON SERVER;", c))
                {
                    cmd.Parameters.AddWithValue("@name", name);
                    cmd.ExecuteNonQuery();
                }
                AppLog.Info("XE", Lang.T("سشن Extended Events پاک شد: ") + name);
            }
            catch (Exception ex)
            {
                AppLog.Warn("XE", Lang.T("پاک کردن سشن Extended Events نشد (") + name + "): " + ex.Message +
                    Lang.T(" — اگر لازم بود دستی در SSMS پاکش کن."));
            }
        }

        // ---------- نمایش نتیجه اجرا ----------
        private void ShowRunResult(RunResult res, List<XeEvent> xeEvents)
        {
            // نتیجه‌ها
            tabResults.TabPages.Clear();
            for (int i = 0; i < res.Tables.Count; i++)
            {
                TabPage tp = new TabPage(Lang.T("نتیجه ") + (i + 1) + " (" + res.Tables[i].Rows.Count + Lang.T(" ردیف)"));
                DataGridView g = new DataGridView();
                g.Dock = DockStyle.Fill; g.ReadOnly = true;
                g.AllowUserToAddRows = false; g.RowHeadersVisible = false;
                g.DataSource = res.Tables[i];
                tp.Controls.Add(g);
                tabResults.TabPages.Add(tp);
            }
            if (res.Tables.Count == 0)
            {
                TabPage tp = new TabPage(Lang.T("بدون نتیجه"));
                Label l = new Label(); l.Dock = DockStyle.Fill;
                l.Text = Lang.T("این اجرا مجموعه نتیجه‌ای برنگرداند.");
                tp.Controls.Add(l);
                tabResults.TabPages.Add(tp);
            }
            StringBuilder ob = new StringBuilder();
            foreach (KeyValuePair<string, string> kv in res.Outputs)
                ob.AppendLine(kv.Key + " = " + kv.Value);
            if (!string.IsNullOrEmpty(res.ReturnValue))
                ob.AppendLine("RETURN = " + res.ReturnValue);
            ob.AppendLine(Lang.T("ردیف‌های تحت تأثیر (RecordsAffected): ") + res.RecordsAffected);
            ob.AppendLine(Lang.T("مدت اجرا: ") + res.DurationMs + Lang.T(" میلی‌ثانیه | SPID: ") + res.Spid);
            txtOutputs.Text = ob.ToString();

            // خطاها
            _mainError = null;
            foreach (SqlErrorInfo e in res.Errors)
                if (e.Severity >= 11 && !string.IsNullOrEmpty(e.Procedure)) { _mainError = e; break; }
            if (_mainError == null && res.Errors.Count > 0) _mainError = res.Errors[0];

            if (res.Errors.Count == 0 && string.IsNullOrEmpty(res.FatalMessage))
            {
                txtError.Text = Lang.T("✔ اجرا بدون خطا تمام شد در ") + res.DurationMs + Lang.T(" میلی‌ثانیه.") +
                    (res.Prints.Count > 0
                        ? Environment.NewLine + Environment.NewLine + Lang.T("پیام‌های PRINT:") + Environment.NewLine +
                          string.Join(Environment.NewLine, res.Prints.ToArray())
                        : "");
                SetStatus(Lang.T("اجرا موفق بود (") + res.DurationMs + Lang.T("ms). نتیجه در تب «نتیجه» است."));
            }
            else
            {
                StringBuilder eb = new StringBuilder();
                if (!string.IsNullOrEmpty(res.FatalMessage))
                    eb.AppendLine(Lang.T("خطای اتصال/اجرا: ") + res.FatalMessage).AppendLine();
                for (int i = 0; i < res.Errors.Count; i++)
                {
                    SqlErrorInfo e = res.Errors[i];
                    eb.AppendLine(Lang.T("— خطای ") + (i + 1) + Lang.T(" از ") + res.Errors.Count + " —");
                    eb.AppendLine(e.Describe());
                    eb.AppendLine();
                }
                if (_mainError != null && !string.IsNullOrEmpty(_mainError.Procedure))
                    eb.AppendLine(Lang.T("◀ منشأ خطا: پروسیجر «") + _mainError.Procedure + "»" +
                                  (_mainError.Line > 0 ? Lang.T(" خط ") + _mainError.Line : "") +
                                  Lang.T(" — دکمه «باز کردن محل دقیق خطا در کد» را بزن."));
                else if (_mainError != null)
                    eb.AppendLine(Lang.T("◀ SQL Server پروسیجر منشأ را اعلام نکرد (احتمالاً خطا در CATCH دوباره با پیام جدید پرتاب شده). ") +
                                  Lang.T("دکمه «جستجوی متن خطا در همه پروسیجرها» محل SET شدن پیام را پیدا می‌کند."));
                txtError.Text = eb.ToString();
                SetStatus(Lang.T("اجرا با ") + res.Errors.Count + Lang.T(" خطا تمام شد (") + res.DurationMs + "ms).");
            }

            // ردیابی
            ShowTraceTree(res, xeEvents);

            // اگر خطا از پروسیجر مشخصی آمده، کدش را خودکار آماده کن (بدون عوض کردن تب)
            if (_mainError != null && !string.IsNullOrEmpty(_mainError.Procedure))
            {
                string proc = _mainError.Procedure;
                int line = _mainError.Line;
                string msg = _mainError.Message;
                ConnSettings s = ReadSettingsFromUi();
                Task.Run(delegate { return FetchDefinition(s, proc); }).ContinueWith(delegate(Task<string> t)
                {
                    if (t.Status == TaskStatus.RanToCompletion && !string.IsNullOrEmpty(t.Result))
                    {
                        BeginInvoke(new Action(delegate
                        {
                            txtCodeProc.Text = proc;
                            ShowCode(proc, t.Result, line, msg);
                            AppLog.Info("Error", Lang.T("کد پروسیجر خطا (") + proc + Lang.T(") در تب «کد پروسیجر» آماده شد") +
                                        (line > 0 ? Lang.T(" و خط ") + line + Lang.T(" قرمز شد.") : "."));
                        }));
                    }
                });
            }
        }

        private void ShowTraceTree(RunResult res, List<XeEvent> xeEvents)
        {
            treeTrace.BeginUpdate();
            treeTrace.Nodes.Clear();
            if (xeEvents != null && xeEvents.Count > 0)
            {
                TreeNode root = new TreeNode(Lang.T("ردیابی کامل Extended Events (") + xeEvents.Count + Lang.T(" رویداد)"));
                treeTrace.Nodes.Add(root);
                List<TreeNode> stack = new List<TreeNode>();
                stack.Add(root);
                int shown = 0;
                foreach (XeEvent e in xeEvents)
                {
                    if (shown++ > 3000) break;
                    if (e.Name == "module_start")
                    {
                        string obj = e.Get("object_name");
                        if (string.IsNullOrEmpty(obj)) obj = "object_id=" + e.Get("object_id");
                        TreeNode n = new TreeNode("▶ " + obj);
                        n.Tag = Lang.T("ورود به ") + obj + Environment.NewLine + Lang.T("زمان: ") + e.Time +
                                Environment.NewLine + DumpXe(e);
                        stack[stack.Count - 1].Nodes.Add(n);
                        stack.Add(n);
                    }
                    else if (e.Name == "module_end")
                    {
                        if (stack.Count > 1)
                        {
                            TreeNode n = stack[stack.Count - 1];
                            stack.RemoveAt(stack.Count - 1);
                            string dur = e.Get("duration");
                            if (!string.IsNullOrEmpty(dur))
                                n.Text = n.Text + "   (" + dur + " µs)";
                        }
                    }
                    else if (e.Name == "sp_statement_starting")
                    {
                        string stmt = OneLine(e.Get("statement"), 120);
                        TreeNode n = new TreeNode("• " + stmt);
                        n.ForeColor = Color.FromArgb(75, 85, 99);
                        n.Tag = Lang.T("دستور در حال اجرا:") + Environment.NewLine + e.Get("statement") +
                                Environment.NewLine + DumpXe(e);
                        stack[stack.Count - 1].Nodes.Add(n);
                    }
                    else if (e.Name == "error_reported")
                    {
                        TreeNode n = new TreeNode(Lang.T("✖ خطا Msg ") + e.Get("error_number") + ": " +
                                                  OneLine(e.Get("message"), 100));
                        n.ForeColor = Color.FromArgb(185, 28, 28);
                        n.Tag = Lang.T("خطای گزارش‌شده:") + Environment.NewLine + DumpXe(e);
                        stack[stack.Count - 1].Nodes.Add(n);
                    }
                }
                root.Expand();
                foreach (TreeNode n in root.Nodes) n.Expand();
                txtTraceDetail.Text = Lang.T("درخت فراخوانی واقعی اجرا از Extended Events ساخته شد. ") +
                    Lang.T("گره قرمز یعنی همان‌جا خطا رخ داده. دابل‌کلیک روی هر پروسیجر کدش را باز می‌کند.");
            }
            else
            {
                List<string> live;
                lock (_traceGate) live = new List<string>(_liveTrace);
                TreeNode root = new TreeNode(Lang.T("ردیابی زنده حین اجرا (DMV) — ") + live.Count + Lang.T(" قدم"));
                treeTrace.Nodes.Add(root);
                foreach (string entry in live)
                {
                    string first = entry.Split(new char[] { '\n' })[0].Trim();
                    TreeNode n = new TreeNode(first);
                    n.Tag = entry;
                    root.Nodes.Add(n);
                }
                root.Expand();
                txtTraceDetail.Text = live.Count == 0
                    ? Lang.T("ردیابی زنده قدمی ثبت نکرد (اجرا خیلی سریع تمام شده یا گزینه‌اش خاموش بوده). ") +
                      Lang.T("برای درخت دقیق فراخوانی، گزینه Extended Events را روشن کن (مجوز سرور می‌خواهد) ") +
                      Lang.T("یا بعد از خطا دکمه «مسیر فراخوانی تا پروسیجر خطا» را بزن.")
                    : Lang.T("این قدم‌ها حین اجرا از sys.dm_exec_requests خوانده شدند؛ ترتیبشان همان ترتیب واقعی ورود به پروسیجرهای تو در تو است. ") +
                      Lang.T("برای دیدن دقیق‌تر هر دستور، Extended Events را روشن کن.");
            }
            treeTrace.EndUpdate();
        }

        private static string DumpXe(XeEvent e)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("event: " + e.Name + "  time: " + e.Time);
            foreach (KeyValuePair<string, string> kv in e.Data)
                sb.AppendLine(kv.Key + " = " + kv.Value);
            return sb.ToString();
        }

        private string ExtractProcNameFromNode(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            Match m = Regex.Match(text, @"([A-Za-z_][\w]*\.[A-Za-z_][\w]*)");
            if (m.Success) return m.Groups[1].Value;
            string t = text.Replace("▶", "").Trim();
            int sp = t.IndexOf(' ');
            if (sp > 0) t = t.Substring(0, sp);
            return Regex.IsMatch(t, @"^[A-Za-z_][\w]*$") ? t : "";
        }

        // ---------- کد پروسیجر ----------
        private string FetchDefinition(ConnSettings s, string proc)
        {
            string norm = NormalizeName(proc);
            string schema = "", name = norm;
            int dot = norm.IndexOf('.');
            if (dot > 0) { schema = norm.Substring(0, dot); name = norm.Substring(dot + 1); }
            using (SqlConnection c = OpenConn(s, "SqlProcDebugger-Browse"))
            using (SqlCommand cmd = new SqlCommand(
                "SELECT TOP 1 m.definition FROM sys.sql_modules m " +
                "JOIN sys.objects o ON o.object_id = m.object_id " +
                "JOIN sys.schemas sc ON sc.schema_id = o.schema_id " +
                "WHERE o.name = @name AND (@schema = '' OR sc.name = @schema) " +
                "ORDER BY CASE WHEN sc.name = @schema THEN 0 ELSE 1 END", c))
            {
                cmd.Parameters.AddWithValue("@name", name);
                cmd.Parameters.AddWithValue("@schema", schema);
                object v = cmd.ExecuteScalar();
                return (v == null || v == DBNull.Value) ? null : v.ToString();
            }
        }

        private async void LoadCodeClicked(string proc, int highlightLine, string searchText)
        {
            proc = (proc ?? "").Trim();
            if (proc.Length == 0) { MessageBox.Show(Lang.T("نام پروسیجر را وارد کن.")); return; }
            ConnSettings s = ReadSettingsFromUi();
            SetStatus(Lang.T("در حال خواندن کد ") + proc + " ...");
            try
            {
                string code = await Task.Run(delegate { return FetchDefinition(s, proc); });
                if (string.IsNullOrEmpty(code))
                {
                    AppLog.Warn("Code", Lang.T("کد ") + proc + Lang.T(" پیدا نشد یا قابل خواندن نیست (رمزنگاری‌شده یا بدون مجوز VIEW DEFINITION)."));
                    MessageBox.Show(Lang.T("کد «") + proc + Lang.T("» پیدا نشد یا قابل خواندن نیست.\r\n") +
                        Lang.T("علت‌های معمول: پروسیجر WITH ENCRYPTION ساخته شده، یا یوزرت مجوز VIEW DEFINITION ندارد، یا نام اشتباه است."),
                        Lang.T("کد پیدا نشد"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                txtCodeProc.Text = proc;
                ShowCode(proc, code, highlightLine, searchText);
                tabMain.SelectedIndex = 1;
            }
            catch (Exception ex)
            {
                AppLog.Error("Code", Lang.T("خواندن کد ") + proc + Lang.T(" نشد: ") + DescribeException(ex));
                MessageBox.Show(Lang.T("خواندن کد نشد:\r\n") + DescribeException(ex), Lang.T("خطا"),
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ShowCode(string proc, string code, int highlightLine, string searchText)
        {
            _currentCode = code;
            _currentCodeProc = proc;
            string[] lines = Regex.Split(code.Replace("\r\n", "\n"), "\n");
            int width = lines.Length.ToString().Length;
            StringBuilder sb = new StringBuilder();
            List<int> lineStarts = new List<int>();
            for (int i = 0; i < lines.Length; i++)
            {
                lineStarts.Add(sb.Length);
                sb.Append((i + 1).ToString().PadLeft(width)).Append(" | ").Append(lines[i]);
                if (i < lines.Length - 1) sb.Append("\n");
            }
            rtbCode.Text = sb.ToString();
            rtbCode.SelectionStart = 0;
            rtbCode.SelectionLength = rtbCode.TextLength;
            rtbCode.SelectionBackColor = rtbCode.BackColor;
            rtbCode.SelectionColor = rtbCode.ForeColor;

            // فقط خطای واقعیِ برخوردکرده نشان داده می‌شود، نه همه RAISERRORهای کد:
            // خط دقیق خطا + خطی که متن همان پیام خطا در آن SET شده باشد.
            _codeErrorLines.Clear();
            lstCodeErrors.Items.Clear();
            List<int> errLines = FindActualErrorLines(lines, highlightLine, searchText);
            foreach (int ln in errLines)
            {
                _codeErrorLines.Add(ln);
                lstCodeErrors.Items.Add("Line " + ln + ": " + OneLine(lines[ln - 1], 90));
                if (ln != highlightLine)
                    HighlightLine(lineStarts, lines, ln, Color.FromArgb(113, 63, 18), Color.FromArgb(254, 240, 138));
            }
            if (errLines.Count == 0)
                lstCodeErrors.Items.Add(Lang.T("هنوز خطایی برای این پروسیجر برخورد نکرده؛ بعد از اجرا فقط محل همان خطا اینجا می‌آید."));
            // خط دقیق خطا قرمز
            if (highlightLine >= 1 && highlightLine <= lines.Length)
            {
                HighlightLine(lineStarts, lines, highlightLine, Color.FromArgb(153, 27, 27), Color.White);
                int start = lineStarts[highlightLine - 1];
                rtbCode.SelectionStart = start;
                rtbCode.SelectionLength = 0;
                rtbCode.ScrollToCaret();
                // چند خط بالاتر را هم نشان بده تا زمینه دیده شود
                int context = Math.Max(0, highlightLine - 6);
                rtbCode.SelectionStart = lineStarts[context];
                rtbCode.ScrollToCaret();
                rtbCode.SelectionStart = start;
            }
            else
            {
                rtbCode.SelectionStart = 0;
                rtbCode.ScrollToCaret();
            }

            // فراخوانی‌ها
            lstCallees.Items.Clear();
            foreach (Callee cal in ExtractCallees(lines))
                lstCallees.Items.Add(cal.Name);
            lblCodeInfo.Text = proc + " — " + lines.Length + Lang.T(" خط") +
                (highlightLine > 0 ? Lang.T(" | خط خطا: ") + highlightLine + Lang.T(" (قرمز)") : "") +
                Lang.T(" | محل خطای واقعی: ") + errLines.Count + " | " +
                lstCallees.Items.Count + Lang.T(" فراخوانی داخلی");
            _findPos = 0;
            AppLog.Info("Code", Lang.T("کد ") + proc + Lang.T(" نمایش داده شد (") + lines.Length + Lang.T(" خط") +
                        (highlightLine > 0 ? Lang.T("، خط خطا ") + highlightLine : "") + ").");
        }

        private void HighlightLine(List<int> lineStarts, string[] lines, int lineNo, Color back, Color fore)
        {
            if (lineNo < 1 || lineNo > lines.Length) return;
            int start = lineStarts[lineNo - 1];
            int len = (lineNo < lines.Length ? lineStarts[lineNo] : rtbCode.TextLength) - start;
            if (len < 0) len = 0;
            rtbCode.SelectionStart = start;
            rtbCode.SelectionLength = len;
            rtbCode.SelectionBackColor = back;
            rtbCode.SelectionColor = fore;
        }

        // فقط محل خطای واقعی: خطی که SQL Server اعلام کرده + خطی که متن همان
        // پیام خطا در آن آمده باشد. بقیه RAISERRORهای کد نشان داده نمی‌شوند.
        private static List<int> FindActualErrorLines(string[] lines, int highlightLine, string searchText)
        {
            List<int> result = new List<int>();
            if (highlightLine >= 1 && highlightLine <= lines.Length)
                result.Add(highlightLine);
            if (!string.IsNullOrWhiteSpace(searchText))
            {
                foreach (string candidate in MessageCandidates(searchText))
                {
                    if (candidate.Length < 8) continue;
                    for (int i = 0; i < lines.Length && result.Count < 10; i++)
                    {
                        if (result.Contains(i + 1)) continue;
                        if (lines[i].IndexOf(candidate, StringComparison.OrdinalIgnoreCase) >= 0)
                            result.Add(i + 1);
                    }
                    if (result.Count > (highlightLine > 0 ? 1 : 0)) break;
                }
            }
            result.Sort();
            return result;
        }

        private static List<Callee> ExtractCallees(string[] lines)
        {
            List<Callee> list = new List<Callee>();
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            Regex rx = new Regex(@"(?i)\bEXEC(?:UTE)?\s+(?:@\w+\s*=\s*)?(\[?[\w]+\]?(?:\s*\.\s*\[?[\w]+\]?){0,2})");
            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i].TrimStart((char[])null);
                if (l.StartsWith("--")) continue;
                if (Regex.IsMatch(l, @"(?i)\bsp_executesql\b") && !seen.ContainsKey("(dynamic)"))
                {
                    seen["(dynamic)"] = true;
                    list.Add(new Callee { Name = Lang.T("(SQL داینامیک: sp_executesql)"), Line = i + 1 });
                }
                foreach (Match m in rx.Matches(lines[i]))
                {
                    string name = NormalizeName(m.Groups[1].Value);
                    string last = LastPart(name).ToLowerInvariant();
                    if (last == "sp_executesql" || last == "sp_execute") continue;
                    if (!seen.ContainsKey(name))
                    {
                        seen[name] = true;
                        list.Add(new Callee { Name = name, Line = i + 1 });
                    }
                }
            }
            return list;
        }

        private void CodeErrorDoubleClicked()
        {
            int i = lstCodeErrors.SelectedIndex;
            if (i < 0 || i >= _codeErrorLines.Count) return;
            JumpToCodeLine(_codeErrorLines[i]);
        }

        private void JumpToCodeLine(int lineNo)
        {
            string[] lines = Regex.Split(rtbCode.Text.Replace("\r\n", "\n"), "\n");
            if (lineNo < 1 || lineNo > lines.Length) return;
            int pos = 0;
            for (int i = 0; i < lineNo - 1; i++) pos += lines[i].Length + 1;
            int context = Math.Max(1, lineNo - 5);
            int cpos = 0;
            for (int i = 0; i < context - 1; i++) cpos += lines[i].Length + 1;
            rtbCode.SelectionStart = cpos;
            rtbCode.ScrollToCaret();
            rtbCode.SelectionStart = pos;
            rtbCode.SelectionLength = lines[lineNo - 1].Length;
            rtbCode.Focus();
        }

        private void FindNextInCode()
        {
            string q = txtFind.Text;
            if (string.IsNullOrEmpty(q) || rtbCode.TextLength == 0) return;
            int idx = rtbCode.Text.IndexOf(q, _findPos, StringComparison.OrdinalIgnoreCase);
            if (idx < 0 && _findPos > 0)
                idx = rtbCode.Text.IndexOf(q, 0, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) { SetStatus("«" + q + Lang.T("» در این کد پیدا نشد.")); return; }
            rtbCode.SelectionStart = idx;
            rtbCode.SelectionLength = q.Length;
            rtbCode.ScrollToCaret();
            rtbCode.Focus();
            _findPos = idx + q.Length;
        }

        private void CopyCodeClicked()
        {
            if (string.IsNullOrEmpty(_currentCode)) return;
            Clipboard.SetText(_currentCode);
            SetStatus(Lang.T("کد ") + _currentCodeProc + Lang.T(" بدون شماره خط کپی شد."));
        }

        private void OpenLogFolder()
        {
            try { Process.Start("explorer.exe", AppLog.LogDir); }
            catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        // ---------- دکمه‌های خطا ----------
        private void OpenErrorLocationClicked()
        {
            if (_mainError == null)
            { MessageBox.Show(Lang.T("هنوز خطایی ثبت نشده؛ اول پروسیجر را اجرا کن.")); return; }
            if (string.IsNullOrEmpty(_mainError.Procedure))
            {
                MessageBox.Show(Lang.T("SQL Server پروسیجر منشأ این خطا را اعلام نکرده (معمولاً چون خطا در CATCH با پیام جدید دوباره پرتاب شده).\r\n") +
                    Lang.T("الان جستجوی متن خطا در همه پروسیجرها را باز می‌کنم تا محل SET شدن پیام پیدا شود."),
                    Lang.T("منشأ اعلام نشده"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                SearchErrorTextClicked();
                return;
            }
            LoadCodeClicked(_mainError.Procedure, _mainError.Line, _mainError.Message);
        }

        private void SearchErrorTextClicked()
        {
            if (_mainError == null)
            { MessageBox.Show(Lang.T("هنوز خطایی ثبت نشده؛ اول پروسیجر را اجرا کن.")); return; }
            txtSearchText.Text = _mainError.Message;
            tabMain.SelectedIndex = 5;
            SearchModulesClicked();
        }

        private async void SearchModulesClicked()
        {
            string text = (txtSearchText.Text ?? "").Trim();
            if (text.Length < 3) { MessageBox.Show(Lang.T("متن جستجو خیلی کوتاه است.")); return; }
            ConnSettings s = ReadSettingsFromUi();
            btnSearchModules.Enabled = false;
            SetStatus(Lang.T("در حال جستجوی متن خطا در کد همه پروسیجرها..."));
            try
            {
                List<SearchHit> hits = await Task.Run(delegate { return SearchInModules(s, text); });
                _searchHits.Clear(); _searchHits.AddRange(hits);
                lstSearchResults.Items.Clear();
                foreach (SearchHit h in hits) lstSearchResults.Items.Add(h.ToString());
                SetStatus(hits.Count == 0
                    ? Lang.T("هیچ پروسیجری این متن را در کدش ندارد (ممکن است پیام با متغیر/چند تکه ساخته شده باشد؛ تکه کوتاه‌تری را امتحان کن).")
                    : hits.Count + Lang.T(" محل پیدا شد. روی هر کدام دابل‌کلیک کن تا کدش روی همان خط باز شود."));
                AppLog.Info("Search", Lang.T("جستجوی «") + OneLine(text, 80) + "» => " + hits.Count + Lang.T(" نتیجه."));
            }
            catch (Exception ex)
            {
                AppLog.Error("Search", Lang.T("جستجو در پروسیجرها نشد: ") + DescribeException(ex));
                MessageBox.Show(Lang.T("جستجو نشد:\r\n") + DescribeException(ex), Lang.T("خطا"),
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { btnSearchModules.Enabled = true; }
        }

        private List<SearchHit> SearchInModules(ConnSettings s, string message)
        {
            string trimmed = (message ?? "").Trim();
            bool isNumericId = Regex.IsMatch(trimmed, @"^\d+$");
            List<SearchHit> sysHits = new List<SearchHit>();
            if (isNumericId)
            {
                // آیدی ارور مسیج ممکن است در sys.messages تعریف شده باشد
                try
                {
                    using (SqlConnection c = OpenConn(s, "SqlProcDebugger-Search"))
                    using (SqlCommand cmd = new SqlCommand(
                        "SELECT TOP 5 message_id, severity, text FROM sys.messages " +
                        "WHERE message_id = @id ORDER BY language_id", c))
                    {
                        cmd.Parameters.AddWithValue("@id", int.Parse(trimmed));
                        using (SqlDataReader r = cmd.ExecuteReader())
                            while (r.Read())
                                sysHits.Add(new SearchHit
                                {
                                    Proc = "(sys.messages)",
                                    Line = r.GetInt32(0),
                                    Text = "Severity " + r.GetValue(1) + ": " + OneLine(r.GetString(2), 140)
                                });
                    }
                    if (sysHits.Count > 0)
                        AppLog.Info("Search", Lang.T("آیدی ") + trimmed + Lang.T(" در sys.messages پیدا شد."));
                }
                catch (Exception ex)
                {
                    AppLog.Warn("Search", Lang.T("خواندن sys.messages نشد: ") + ex.Message);
                }
            }
            foreach (string candidate in MessageCandidates(message))
            {
                List<SearchHit> hits = SearchCandidate(s, candidate);
                AppLog.Write("DEBUG", "Search", Lang.T("کاندید جستجو: «") + OneLine(candidate, 80) + "» => " + hits.Count + Lang.T(" نتیجه"), null);
                if (hits.Count > 0)
                {
                    if (isNumericId)
                    {
                        // محل‌های SET شدن آیدی را اول نشان بده
                        List<SearchHit> first = new List<SearchHit>();
                        List<SearchHit> rest = new List<SearchHit>();
                        foreach (SearchHit h in hits)
                        {
                            if (Regex.IsMatch(h.Text,
                                @"(?i)(@\w*(error|msg|message)\w*\s*=\s*" + trimmed + @"\b|RAISERROR\s*\(\s*" + trimmed + @"\b|=\s*" + trimmed + @"\b)"))
                                first.Add(h);
                            else rest.Add(h);
                        }
                        first.AddRange(rest);
                        hits = first;
                    }
                    sysHits.AddRange(hits);
                    return sysHits;
                }
            }
            return sysHits;
        }

        private List<SearchHit> SearchCandidate(ConnSettings s, string candidate)
        {
            List<SearchHit> hits = new List<SearchHit>();
            string pattern = EscapeLike(candidate);
            using (SqlConnection c = OpenConn(s, "SqlProcDebugger-Search"))
            using (SqlCommand cmd = new SqlCommand(
                "SELECT TOP 200 sc.name + '.' + o.name, m.definition FROM sys.sql_modules m " +
                "JOIN sys.objects o ON o.object_id = m.object_id " +
                "JOIN sys.schemas sc ON sc.schema_id = o.schema_id " +
                "WHERE m.definition LIKE '%' + @pat + '%' ESCAPE '\\'", c))
            {
                cmd.Parameters.AddWithValue("@pat", pattern);
                cmd.CommandTimeout = 120;
                using (SqlDataReader r = cmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        string proc = r.GetString(0);
                        string def = r.IsDBNull(1) ? "" : r.GetString(1);
                        string[] lines = Regex.Split(def.Replace("\r\n", "\n"), "\n");
                        bool numeric = Regex.IsMatch(candidate, @"^\d+$");
                        for (int i = 0; i < lines.Length; i++)
                        {
                            bool hit = numeric
                                ? Regex.IsMatch(lines[i], @"(?<!\d)" + candidate + @"(?!\d)")
                                : lines[i].IndexOf(candidate, StringComparison.OrdinalIgnoreCase) >= 0;
                            if (hit)
                            {
                                hits.Add(new SearchHit
                                {
                                    Proc = proc,
                                    Line = i + 1,
                                    Text = OneLine(lines[i], 140)
                                });
                                if (hits.Count >= 300) return hits;
                            }
                        }
                    }
                }
            }
            return hits;
        }

        private static List<string> MessageCandidates(string message)
        {
            List<string> list = new List<string>();
            string m = Regex.Replace((message ?? "").Trim(), @"\s+", " ");
            if (m.Length == 0) return list;
            // آیدی عددی ارور مسیج (مثل 827) خودش کاندید جستجوست، هرچقدر کوتاه باشد
            if (Regex.IsMatch(m, @"^\d+$")) { list.Add(m); return list; }
            AddCandidate(list, m.Length > 120 ? m.Substring(0, 120) : m);
            // بدون مقادیر داخل کوتیشن و عددها (پیام واقعی معمولاً با متغیر ساخته شده)
            string cleaned = Regex.Replace(m, @"'[^']*'", " ");
            cleaned = Regex.Replace(cleaned, @"\d+", " ");
            cleaned = Regex.Replace(cleaned, @"\s+", " ").Trim();
            if (cleaned.Length > 60) cleaned = cleaned.Substring(0, 60).Trim();
            AddCandidate(list, cleaned);
            string[] words = cleaned.Split(new char[] { ' ' });
            if (words.Length >= 4)
                AddCandidate(list, string.Join(" ", words, 0, Math.Min(6, words.Length)));
            if (words.Length >= 8)
                AddCandidate(list, string.Join(" ", words, 2, Math.Min(6, words.Length - 2)));
            // بلندترین کلمه‌های متمایز
            List<string> longWords = new List<string>();
            foreach (string w in words) if (w.Length >= 5) longWords.Add(w);
            if (longWords.Count >= 3)
                AddCandidate(list, string.Join(" ", longWords.GetRange(0, Math.Min(4, longWords.Count)).ToArray()));
            return list;
        }

        private static void AddCandidate(List<string> list, string c)
        {
            c = (c ?? "").Trim();
            if (c.Length >= 4 && !list.Contains(c)) list.Add(c);
        }

        private static string EscapeLike(string s)
        {
            return s.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")
                    .Replace("[", "\\[").Replace("]", "\\]");
        }

        private void SearchResultDoubleClicked()
        {
            int i = lstSearchResults.SelectedIndex;
            if (i < 0 || i >= _searchHits.Count) return;
            SearchHit h = _searchHits[i];
            if (h.Proc == "(sys.messages)")
            {
                MessageBox.Show(Lang.T("این آیدی در sys.messages تعریف شده:\r\n\r\n") + h.Text,
                    "sys.messages", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            LoadCodeClicked(h.Proc, h.Line, txtSearchText.Text.Trim());
        }

        // ---------- مسیر فراخوانی از پروسیجر اصلی تا پروسیجر خطا ----------
        private async void CallPathClicked()
        {
            if (_mainError == null || string.IsNullOrEmpty(_mainError.Procedure))
            {
                MessageBox.Show(Lang.T("اول باید خطایی با پروسیجر مشخص ثبت شده باشد.\r\n") +
                    Lang.T("اگر پروسیجر منشأ اعلام نشده، از «جستجوی متن خطا» استفاده کن."),
                    Lang.T("مسیر فراخوانی"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string root = !string.IsNullOrEmpty(_lastRootProc) ? _lastRootProc : _selectedProc;
            if (string.IsNullOrEmpty(root))
            { MessageBox.Show(Lang.T("پروسیجر اصلی مشخص نیست.")); return; }
            string target = _mainError.Procedure;
            ConnSettings s = ReadSettingsFromUi();
            btnCallPath.Enabled = false;
            SetStatus(Lang.T("در حال پیدا کردن مسیر فراخوانی از ") + root + Lang.T(" تا ") + target + " ...");
            try
            {
                List<string> path = await Task.Run(delegate { return FindCallPath(s, root, target); });
                tabMain.SelectedIndex = 4;
                treeTrace.BeginUpdate();
                treeTrace.Nodes.Clear();
                if (path != null && path.Count > 0)
                {
                    TreeNode parent = null;
                    for (int i = 0; i < path.Count; i++)
                    {
                        bool last = i == path.Count - 1;
                        TreeNode n = new TreeNode((last ? "✖ " : "▶ ") + path[i] +
                            (last && _mainError.Line > 0 ? Lang.T("   ← خطا در خط ") + _mainError.Line : ""));
                        n.Tag = path[i] + Environment.NewLine +
                                (last ? _mainError.Describe() : Lang.T("این پروسیجر، پروسیجر بعدی زنجیره را EXEC می‌کند. دابل‌کلیک = نمایش کد"));
                        if (last) n.ForeColor = Color.FromArgb(185, 28, 28);
                        if (parent == null) treeTrace.Nodes.Add(n); else parent.Nodes.Add(n);
                        parent = n;
                    }
                    treeTrace.ExpandAll();
                    txtTraceDetail.Text = Lang.T("مسیر فراخوانی پیدا شد:\r\n") +
                        string.Join(Lang.T("\r\n  ← EXEC می‌کند\r\n"), path.ToArray()) +
                        Lang.T("\r\n\r\nیعنی خطا از عمیق‌ترین پروسیجر این زنجیره آمده. روی هر گره دابل‌کلیک کن تا کدش باز شود.");
                    AppLog.Info("CallPath", Lang.T("مسیر: ") + string.Join(" -> ", path.ToArray()));
                    SetStatus(Lang.T("مسیر فراخوانی پیدا شد: ") + string.Join(" ← ", path.ToArray()));
                }
                else
                {
                    TreeNode n = new TreeNode(Lang.T("مسیر مستقیمی از ") + root + Lang.T(" تا ") + target + Lang.T(" در کدها پیدا نشد"));
                    n.ForeColor = Color.FromArgb(185, 28, 28);
                    treeTrace.Nodes.Add(n);
                    txtTraceDetail.Text =
                        Lang.T("در کد پروسیجرها زنجیره EXEC مستقیمی از «") + root + Lang.T("» تا «") + target + Lang.T("» پیدا نشد.\r\n\r\n") +
                        Lang.T("علت‌های معمول:\r\n") +
                        Lang.T("• فراخوانی با SQL داینامیک (sp_executesql) انجام می‌شود؛\r\n") +
                        Lang.T("• پروسیجر خطا از داخل تریگر صدا زده می‌شود؛\r\n") +
                        Lang.T("• نام پروسیجر با متغیر ساخته می‌شود.\r\n\r\n") +
                        Lang.T("در این حالت «ردیابی زنده» و مخصوصاً «Extended Events» مسیر واقعی اجرا را نشان می‌دهند؛ ") +
                        Lang.T("گزینه Extended Events را روشن کن و دوباره اجرا کن.");
                    AppLog.Warn("CallPath", Lang.T("مسیر مستقیمی از ") + root + Lang.T(" تا ") + target + Lang.T(" پیدا نشد."));
                    SetStatus(Lang.T("مسیر مستقیم پیدا نشد؛ توضیح در تب ردیابی است."));
                }
                treeTrace.EndUpdate();
            }
            catch (Exception ex)
            {
                AppLog.Error("CallPath", Lang.T("پیدا کردن مسیر فراخوانی نشد: ") + DescribeException(ex));
                MessageBox.Show(Lang.T("پیدا کردن مسیر نشد:\r\n") + DescribeException(ex), Lang.T("خطا"),
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { btnCallPath.Enabled = true; }
        }

        private List<string> FindCallPath(ConnSettings s, string root, string target)
        {
            string targetLast = LastPart(target).ToLowerInvariant();
            if (LastPart(root).ToLowerInvariant() == targetLast)
                return new List<string> { NormalizeName(root) };

            Dictionary<string, string> parentOf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> displayName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            List<string> queue = new List<string>();
            int queueIndex = 0;
            Dictionary<string, bool> visited = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            string rootNorm = NormalizeName(root);
            queue.Add(rootNorm);
            visited[LastPart(rootNorm)] = true;
            displayName[LastPart(rootNorm)] = rootNorm;
            int fetched = 0;

            while (queueIndex < queue.Count && fetched < 250)
            {
                string current = queue[queueIndex++];
                string code = null;
                try { code = FetchDefinition(s, current); } catch { }
                fetched++;
                if (string.IsNullOrEmpty(code)) continue;
                string[] lines = Regex.Split(code.Replace("\r\n", "\n"), "\n");
                foreach (Callee cal in ExtractCallees(lines))
                {
                    if (cal.Name.StartsWith("(")) continue;
                    string calLast = LastPart(cal.Name);
                    if (!displayName.ContainsKey(calLast)) displayName[calLast] = cal.Name;
                    if (!parentOf.ContainsKey(calLast))
                        parentOf[calLast] = LastPart(current);
                    if (calLast.ToLowerInvariant() == targetLast)
                    {
                        List<string> path = new List<string>();
                        string cur = calLast;
                        Dictionary<string, bool> guard = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                        while (cur != null && !guard.ContainsKey(cur))
                        {
                            guard[cur] = true;
                            string disp;
                            path.Insert(0, displayName.TryGetValue(cur, out disp) ? disp : cur);
                            string p;
                            cur = parentOf.TryGetValue(cur, out p) ? p : null;
                        }
                        return path;
                    }
                    if (!visited.ContainsKey(calLast))
                    {
                        visited[calLast] = true;
                        queue.Add(cal.Name);
                    }
                }
            }
            return null;
        }

        // ---------- جدول‌های پروسیجر و زیرپروسیجرهایش ----------
        private class TableAgg
        {
            public string Name = "";
            public string Type = "";
            public Dictionary<string, bool> Ops = new Dictionary<string, bool>();
            public List<string> Procs = new List<string>();
            public string OpsText()
            {
                List<string> ops = new List<string>(Ops.Keys);
                ops.Sort();
                return string.Join(", ", ops.ToArray());
            }
        }

        private class ProcTablesInfo
        {
            public string Proc = "";
            public int Depth;
            public List<TableAgg> Tables = new List<TableAgg>();
            public List<string> Children = new List<string>();
        }

        private class TablesResult
        {
            public string Root = "";
            public List<ProcTablesInfo> Order = new List<ProcTablesInfo>();
            public Dictionary<string, ProcTablesInfo> ByLastName =
                new Dictionary<string, ProcTablesInfo>(StringComparer.OrdinalIgnoreCase);
            public List<TableAgg> Aggs = new List<TableAgg>();
        }

        private TablesResult _lastTables;

        private string ResolveProcName(ConnSettings s, string proc)
        {
            string norm = NormalizeName(proc);
            string schema = "", name = norm;
            int dot = norm.IndexOf('.');
            if (dot > 0) { schema = norm.Substring(0, dot); name = norm.Substring(dot + 1); }
            try
            {
                using (SqlConnection c = OpenConn(s, "SqlProcDebugger-Browse"))
                using (SqlCommand cmd = new SqlCommand(
                    "SELECT TOP 1 sc.name + '.' + o.name FROM sys.objects o " +
                    "JOIN sys.schemas sc ON sc.schema_id = o.schema_id " +
                    "WHERE o.type IN ('P','PC','FN','IF','TF','FS','FT') AND o.name = @name " +
                    "AND (@schema = '' OR sc.name = @schema) " +
                    "ORDER BY CASE WHEN sc.name = @schema THEN 0 WHEN sc.name = 'dbo' THEN 1 ELSE 2 END", c))
                {
                    cmd.Parameters.AddWithValue("@name", name);
                    cmd.Parameters.AddWithValue("@schema", schema);
                    object v = cmd.ExecuteScalar();
                    if (v != null && v != DBNull.Value) return v.ToString();
                }
            }
            catch (Exception ex)
            {
                AppLog.Warn("Tables", Lang.T("پیدا کردن اسم کامل ") + proc + Lang.T(" نشد: ") + ex.Message);
            }
            return norm;
        }

        private async void FindTablesClicked()
        {
            string root = (txtTablesProc.Text ?? "").Trim();
            if (root.Length == 0)
            {
                MessageBox.Show(Lang.T("نام پروسیجر را وارد کن."), Lang.T("جدول‌های پروسیجر"),
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                txtTablesProc.Focus();
                return;
            }
            ConnSettings s = ReadSettingsFromUi();
            int maxDepth = (int)numTablesDepth.Value;
            btnFindTables.Enabled = false;
            SetStatus(Lang.T("در حال پیدا کردن جدول‌های ") + root + Lang.T(" و زیرپروسیجرهایش..."));
            AppLog.Info("Tables", Lang.T("شروع پیدا کردن جدول‌ها: ") + root + Lang.T(" | عمق=") + maxDepth);
            try
            {
                TablesResult result = await Task.Run(delegate { return CollectTables(s, root, maxDepth); });
                _lastTables = result;
                ShowTablesResult(result);
                AppLog.Info("Tables", Lang.T("تمام شد: ") + result.Order.Count + Lang.T(" پروسیجر بررسی شد، ") +
                            result.Aggs.Count + Lang.T(" جدول/ویوی یکتا پیدا شد."));
                SetStatus(result.Aggs.Count + Lang.T(" جدول یکتا در ") + result.Order.Count +
                          Lang.T(" پروسیجر پیدا شد."));
            }
            catch (Exception ex)
            {
                AppLog.Error("Tables", Lang.T("پیدا کردن جدول‌ها نشد: ") + DescribeException(ex));
                MessageBox.Show(Lang.T("پیدا کردن جدول‌ها نشد:\r\n") + DescribeException(ex),
                    Lang.T("خطا"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { btnFindTables.Enabled = true; }
        }

        private TablesResult CollectTables(ConnSettings s, string root, int maxDepth)
        {
            TablesResult result = new TablesResult();
            result.Root = ResolveProcName(s, root);
            List<string> queue = new List<string>();
            Dictionary<string, int> depthOf = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            queue.Add(result.Root);
            depthOf[LastPart(result.Root)] = 0;
            int index = 0;
            Dictionary<string, TableAgg> aggByName =
                new Dictionary<string, TableAgg>(StringComparer.OrdinalIgnoreCase);

            while (index < queue.Count && result.Order.Count < 300)
            {
                string proc = queue[index++];
                string last = LastPart(proc);
                if (result.ByLastName.ContainsKey(last)) continue;
                int depth;
                if (!depthOf.TryGetValue(last, out depth)) depth = 0;
                ProcTablesInfo info = new ProcTablesInfo();
                info.Proc = proc;
                info.Depth = depth;
                result.ByLastName[last] = info;
                result.Order.Add(info);

                string code = null;
                try { code = FetchDefinition(s, proc); }
                catch (Exception ex) { AppLog.Warn("Tables", Lang.T("کد ") + proc + Lang.T(" خوانده نشد: ") + ex.Message); }

                Dictionary<string, TableAgg> myTables =
                    new Dictionary<string, TableAgg>(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, bool> childSeen =
                    new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

                // ۱) وابستگی‌های رسمی SQL Server
                try
                {
                    using (SqlConnection c = OpenConn(s, "SqlProcDebugger-Browse"))
                    using (SqlCommand cmd = new SqlCommand(
                        "SELECT e.referenced_schema_name, e.referenced_entity_name, o.type " +
                        "FROM sys.dm_sql_referenced_entities(@proc, 'OBJECT') e " +
                        "LEFT JOIN sys.objects o ON o.object_id = e.referenced_id", c))
                    {
                        cmd.Parameters.AddWithValue("@proc", proc);
                        cmd.CommandTimeout = 60;
                        using (SqlDataReader r = cmd.ExecuteReader())
                        {
                            while (r.Read())
                            {
                                string entity = r.IsDBNull(1) ? "" : r.GetString(1);
                                if (entity.Length == 0) continue;
                                string sch = r.IsDBNull(0) ? "" : r.GetString(0);
                                string type = r.IsDBNull(2) ? "" : r.GetString(2).Trim();
                                string full = sch.Length > 0 ? sch + "." + entity : entity;
                                if (type == "U" || type == "V" || type == "SN")
                                {
                                    if (!myTables.ContainsKey(full))
                                    {
                                        TableAgg ta = new TableAgg();
                                        ta.Name = full;
                                        ta.Type = type == "U" ? Lang.T("جدول") : type == "V" ? Lang.T("ویو") : Lang.T("سینونیم");
                                        myTables[full] = ta;
                                    }
                                }
                                else if (type == "P" || type == "PC" || type == "FN" ||
                                         type == "IF" || type == "TF" || type == "FS" || type == "FT")
                                {
                                    if (!childSeen.ContainsKey(LastPart(full)))
                                    {
                                        childSeen[LastPart(full)] = true;
                                        info.Children.Add(full);
                                    }
                                }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    AppLog.Warn("Tables", Lang.T("وابستگی‌های رسمی ") + proc + Lang.T(" خوانده نشد؛ فقط از روی کد ادامه می‌دهم: ") + ex.Message);
                }

                // ۲) از روی متن کد: عملیات هر جدول + جدول‌های موقت + فراخوانی‌ها
                if (!string.IsNullOrEmpty(code))
                {
                    foreach (TableUseInfo use in TableExtractor.Extract(code))
                    {
                        TableAgg ta = null;
                        if (!myTables.TryGetValue(use.Name, out ta))
                        {
                            // شاید با اسکیما در DMV آمده باشد
                            foreach (KeyValuePair<string, TableAgg> kv in myTables)
                                if (string.Equals(LastPart(kv.Key), LastPart(use.Name),
                                        StringComparison.OrdinalIgnoreCase))
                                { ta = kv.Value; break; }
                        }
                        if (ta == null)
                        {
                            ta = new TableAgg();
                            ta.Name = use.Name;
                            ta.Type = use.Name.StartsWith("#") ? Lang.T("جدول موقت") : Lang.T("جدول (از کد)");
                            myTables[use.Name] = ta;
                        }
                        ta.Ops[use.Op] = true;
                    }
                    string[] lines = Regex.Split(code.Replace("\r\n", "\n"), "\n");
                    foreach (Callee cal in ExtractCallees(lines))
                    {
                        if (cal.Name.StartsWith("(")) continue;
                        if (!childSeen.ContainsKey(LastPart(cal.Name)))
                        {
                            childSeen[LastPart(cal.Name)] = true;
                            info.Children.Add(cal.Name);
                        }
                    }
                }

                foreach (KeyValuePair<string, TableAgg> kv in myTables)
                    info.Tables.Add(kv.Value);
                info.Tables.Sort(delegate(TableAgg a, TableAgg b)
                { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });

                foreach (TableAgg ta in info.Tables)
                {
                    TableAgg agg;
                    if (!aggByName.TryGetValue(ta.Name, out agg))
                    {
                        agg = new TableAgg();
                        agg.Name = ta.Name;
                        agg.Type = ta.Type;
                        aggByName[ta.Name] = agg;
                    }
                    foreach (string op in ta.Ops.Keys) agg.Ops[op] = true;
                    if (!agg.Procs.Contains(proc)) agg.Procs.Add(proc);
                }

                AppLog.Write("DEBUG", "Tables", proc + Lang.T(" (عمق ") + depth + "): " +
                    info.Tables.Count + Lang.T(" جدول، ") + info.Children.Count + Lang.T(" زیرپروسیجر"), null);

                if (depth < maxDepth)
                {
                    foreach (string child in info.Children)
                    {
                        string childLast = LastPart(child);
                        if (result.ByLastName.ContainsKey(childLast)) continue;
                        if (!depthOf.ContainsKey(childLast))
                        {
                            depthOf[childLast] = depth + 1;
                            queue.Add(ResolveProcName(s, child));
                        }
                    }
                }
            }
            if (index < queue.Count)
                AppLog.Warn("Tables", Lang.T("به سقف ۳۰۰ پروسیجر رسیدیم؛ بقیه بررسی نشدند."));
            result.Aggs = new List<TableAgg>(aggByName.Values);
            result.Aggs.Sort(delegate(TableAgg a, TableAgg b)
            { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
            return result;
        }

        private void ShowTablesResult(TablesResult result)
        {
            treeTables.BeginUpdate();
            treeTables.Nodes.Clear();
            ProcTablesInfo rootInfo;
            if (result.ByLastName.TryGetValue(LastPart(result.Root), out rootInfo))
            {
                Dictionary<string, bool> expanded =
                    new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                treeTables.Nodes.Add(BuildTablesNode(rootInfo, result, expanded));
                treeTables.ExpandAll();
            }
            treeTables.EndUpdate();

            gridTables.Rows.Clear();
            foreach (TableAgg agg in result.Aggs)
                gridTables.Rows.Add(agg.Name, agg.Type, agg.OpsText(),
                    string.Join(", ", agg.Procs.ToArray()));
            lblTablesInfo.Text = result.Root + " — " + result.Order.Count +
                Lang.T(" پروسیجر بررسی شد، ") + result.Aggs.Count +
                Lang.T(" جدول/ویوی یکتا پیدا شد. سمت راست لیست کامل بدون تکرار است.");
        }

        private TreeNode BuildTablesNode(ProcTablesInfo info, TablesResult result,
            Dictionary<string, bool> expanded)
        {
            TreeNode node = new TreeNode("▶ " + info.Proc + "  (" + info.Tables.Count + Lang.T(" جدول)"));
            foreach (TableAgg ta in info.Tables)
            {
                TreeNode tn = new TreeNode("▦ " + ta.Name +
                    (ta.Ops.Count > 0 ? "  [" + ta.OpsText() + "]" : "") +
                    (ta.Type != Lang.T("جدول") ? "  (" + ta.Type + ")" : ""));
                tn.ForeColor = Color.FromArgb(22, 101, 52);
                node.Nodes.Add(tn);
            }
            bool already = expanded.ContainsKey(LastPart(info.Proc));
            expanded[LastPart(info.Proc)] = true;
            if (!already)
            {
                foreach (string child in info.Children)
                {
                    ProcTablesInfo childInfo;
                    if (result.ByLastName.TryGetValue(LastPart(child), out childInfo))
                    {
                        if (expanded.ContainsKey(LastPart(child)))
                        {
                            TreeNode cn = new TreeNode("▶ " + childInfo.Proc + Lang.T("  (قبلاً باز شده)"));
                            cn.ForeColor = Color.FromArgb(107, 114, 128);
                            node.Nodes.Add(cn);
                        }
                        else
                        {
                            node.Nodes.Add(BuildTablesNode(childInfo, result, expanded));
                        }
                    }
                    else
                    {
                        TreeNode cn = new TreeNode("▶ " + child + Lang.T("  (بررسی نشد؛ عمق یا سقف)"));
                        cn.ForeColor = Color.FromArgb(107, 114, 128);
                        node.Nodes.Add(cn);
                    }
                }
            }
            return node;
        }

        private void CopyTablesClicked()
        {
            if (_lastTables == null || _lastTables.Aggs.Count == 0)
            { MessageBox.Show(Lang.T("اول جدول‌ها را پیدا کن.")); return; }
            List<string> names = new List<string>();
            foreach (TableAgg agg in _lastTables.Aggs) names.Add(agg.Name);
            Clipboard.SetText(string.Join(Environment.NewLine, names.ToArray()));
            SetStatus(names.Count + Lang.T(" اسم جدول کپی شد."));
        }

        private void SaveTablesClicked()
        {
            if (_lastTables == null)
            { MessageBox.Show(Lang.T("اول جدول‌ها را پیدا کن.")); return; }
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(Lang.T("جدول‌های پروسیجر ") + _lastTables.Root);
            sb.AppendLine(Lang.T("تاریخ: ") + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine(_lastTables.Order.Count + Lang.T(" پروسیجر بررسی شد، ") +
                          _lastTables.Aggs.Count + Lang.T(" جدول/ویوی یکتا."));
            sb.AppendLine();
            sb.AppendLine(Lang.T("=== لیست کامل جدول‌ها (بدون تکرار) ==="));
            foreach (TableAgg agg in _lastTables.Aggs)
                sb.AppendLine(agg.Name + " | " + agg.Type + " | " + agg.OpsText() +
                              Lang.T(" | در: ") + string.Join(", ", agg.Procs.ToArray()));
            sb.AppendLine();
            sb.AppendLine(Lang.T("=== به تفکیک پروسیجر ==="));
            foreach (ProcTablesInfo info in _lastTables.Order)
            {
                sb.AppendLine(info.Proc + Lang.T(" (عمق ") + info.Depth + ")");
                foreach (TableAgg ta in info.Tables)
                    sb.AppendLine("    " + ta.Name + " [" + ta.OpsText() + "]");
                foreach (string child in info.Children)
                    sb.AppendLine(Lang.T("    -> زیرپروسیجر: ") + child);
            }
            try
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Reports");
                Directory.CreateDirectory(dir);
                string safe = Regex.Replace(LastPart(_lastTables.Root), @"[^\w\-]", "_");
                string file = Path.Combine(dir, "tables-" + safe + "-" +
                    DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt");
                File.WriteAllText(file, sb.ToString(), new UTF8Encoding(true));
                Clipboard.SetText(sb.ToString());
                AppLog.Info("Tables", Lang.T("گزارش جدول‌ها ذخیره شد: ") + file);
                MessageBox.Show(Lang.T("گزارش جدول‌ها ذخیره و کپی شد:\r\n") + file,
                    Lang.T("جدول‌های پروسیجر"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                AppLog.Error("Tables", Lang.T("ذخیره گزارش جدول‌ها نشد: ") + ex.Message);
                MessageBox.Show(Lang.T("ذخیره گزارش نشد:\r\n") + ex.Message, Lang.T("خطا"),
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ---------- گزارش کامل خطا ----------
        private async void SaveReportClicked()
        {
            if (_lastRun == null)
            { MessageBox.Show(Lang.T("هنوز اجرایی انجام نشده.")); return; }
            ConnSettings s = ReadSettingsFromUi();
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(Lang.T("گزارش دیباگ پروسیجر — SqlProcDebugger"));
            sb.AppendLine(Lang.T("تاریخ: ") + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine(Lang.T("اتصال: ") + s.Describe() + Lang.T("  (پسورد در گزارش نیست)"));
            sb.AppendLine(Lang.T("پروسیجر اصلی: ") + _lastRootProc);
            sb.AppendLine(Lang.T("دستور اجرا شده:"));
            sb.AppendLine(_lastSqlText);
            ReadParamsFromGrid();
            if (_params.Count > 0)
            {
                sb.AppendLine(Lang.T("پارامترها:"));
                foreach (ProcParam p in _params)
                    sb.AppendLine("  " + p.Name + " " + p.TypeName + " = " +
                        (p.IsOutput ? "(OUTPUT)" : p.UseDefault ? Lang.T("(پیش‌فرض)") :
                         p.IsNull ? "NULL" : MaskIfSensitive(p.Name, p.ValueText)));
            }
            sb.AppendLine(Lang.T("مدت اجرا: ") + _lastRun.DurationMs + Lang.T(" میلی‌ثانیه | SPID: ") + _lastRun.Spid +
                          Lang.T(" | ردیف‌های تحت تأثیر: ") + _lastRun.RecordsAffected);
            sb.AppendLine();
            sb.AppendLine(Lang.T("=== خطاها (") + _lastRun.Errors.Count + ") ===");
            foreach (SqlErrorInfo e in _lastRun.Errors)
            {
                sb.AppendLine(e.Describe());
                sb.AppendLine("---");
            }
            if (_lastRun.Prints.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine(Lang.T("=== PRINTها ==="));
                foreach (string p in _lastRun.Prints) sb.AppendLine(p);
            }
            List<string> live;
            lock (_traceGate) live = new List<string>(_liveTrace);
            if (live.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine(Lang.T("=== ردیابی زنده حین اجرا ==="));
                foreach (string t in live) sb.AppendLine(t);
            }
            if (_mainError != null && !string.IsNullOrEmpty(_mainError.Procedure))
            {
                try
                {
                    string proc = _mainError.Procedure;
                    int line = _mainError.Line;
                    string code = await Task.Run(delegate { return FetchDefinition(s, proc); });
                    if (!string.IsNullOrEmpty(code) && line > 0)
                    {
                        string[] lines = Regex.Split(code.Replace("\r\n", "\n"), "\n");
                        sb.AppendLine();
                        sb.AppendLine(Lang.T("=== کد اطراف خط خطا (") + proc + Lang.T(" خط ") + line + ") ===");
                        int from = Math.Max(1, line - 15);
                        int to = Math.Min(lines.Length, line + 15);
                        for (int i = from; i <= to; i++)
                            sb.AppendLine((i == line ? ">>> " : "    ") + i + " | " + lines[i - 1]);
                    }
                }
                catch (Exception ex)
                {
                    sb.AppendLine(Lang.T("(خواندن کد اطراف خطا نشد: ") + ex.Message + ")");
                }
            }

            try
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Reports");
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, "report-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt");
                File.WriteAllText(file, sb.ToString(), new UTF8Encoding(true));
                Clipboard.SetText(sb.ToString());
                AppLog.Info("Report", Lang.T("گزارش ذخیره شد: ") + file);
                SetStatus(Lang.T("گزارش ذخیره و کپی شد: ") + file);
                MessageBox.Show(Lang.T("گزارش کامل ذخیره شد و در کلیپ‌بورد هم کپی شد:\r\n") + file,
                    Lang.T("گزارش خطا"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                AppLog.Error("Report", Lang.T("ذخیره گزارش نشد: ") + ex.Message);
                MessageBox.Show(Lang.T("ذخیره گزارش نشد:\r\n") + ex.Message, Lang.T("خطا"),
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
