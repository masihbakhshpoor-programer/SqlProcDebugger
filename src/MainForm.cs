using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace SqlProcDebugger
{
    internal partial class MainForm : Form
    {
        // اتصال
        private TextBox txtServer, txtPort, txtUser, txtPass;
        private ComboBox cmbDb;
        private CheckBox chkWinAuth, chkEncrypt, chkTrust, chkRemember;
        private Button btnTest, btnSaveConn, btnLang;
        private RichTextBox rtbHelp;
        private Label lblConnStatus;
        // لیست پروسیجرها
        private TextBox txtProcSearch;
        private ListBox lstProcs;
        private Button btnRefreshProcs;
        private Label lblProcCount;
        // اجرا
        private Label lblSelectedProc;
        private RadioButton rbProcMode, rbSqlMode;
        private DataGridView gridParams;
        private TextBox txtSql;
        private Button btnGenExec, btnRun, btnStop, btnParseExec, btnDebugExec;
        private CheckBox chkAllErrors, chkLiveTrace, chkXeTrace, chkLogParams;
        private NumericUpDown numTimeout;
        private RichTextBox txtError;
        private Button btnOpenErrorLoc, btnSearchErrorText, btnCallPath, btnSaveReport;
        // کد
        private TextBox txtCodeProc, txtFind;
        private Button btnLoadCode, btnFindNext, btnCopyCode;
        private RichTextBox rtbCode;
        private ListBox lstCallees, lstCodeErrors;
        private Label lblCodeInfo;
        // نتیجه / ردیابی / جستجو / لاگ
        private TextBox txtTablesProc;
        private Button btnFindTables, btnCopyTables, btnSaveTables;
        private NumericUpDown numTablesDepth;
        private TreeView treeTables;
        private DataGridView gridTables;
        private Label lblTablesInfo;
        private TabControl tabResults;
        private TextBox txtOutputs;
        private TreeView treeTrace;
        private TextBox txtTraceDetail;
        private TextBox txtSearchText;
        private Button btnSearchModules;
        private ListBox lstSearchResults;
        private ComboBox cmbLogFilter;
        private RichTextBox rtbLog;
        private TabControl tabMain;
        private ToolStripStatusLabel lblStatus;
        private SplitContainer _mainSplit, _codeSplit, _traceSplit;
        private bool _splittersApplied;

        private readonly Font UiFont = new Font("Segoe UI", 9.5f);
        private readonly Font CodeFont = new Font("Consolas", 10f);

        public MainForm()
        {
            Text = Lang.T("دیباگر پروسیجر SQL Server  —  SqlProcDebugger");
            Width = 1440; Height = 880;
            MinimumSize = new Size(1100, 700);
            StartPosition = FormStartPosition.CenterScreen;
            Font = UiFont;
            KeyPreview = true;
            KeyDown += MainForm_KeyDown;

            BuildLayout();
            ApplyLanguage();
            // فاصله جداکننده‌ها فقط بعد از نمایش و اندازه گرفتن پنجره تنظیم می‌شود؛
            // تنظیمشان قبل از آن روی ویندوز Exception می‌دهد و پنجره اصلاً باز نمی‌شود.
            Shown += delegate
            {
                ApplySplitterDistances();
                AppLog.Info("App", Lang.T("پنجره اصلی نمایش داده شد."));
            };
            LoadSettingsToUi();
            AppLog.OnLog += OnAppLog;
            SetStatus(Lang.T("آماده. اول «تست اتصال» را بزن، بعد پروسیجر را از لیست انتخاب کن."));
            LogUi("INFO", Lang.T("برنامه آماده است. لاگ‌ها در پوشه Logs کنار برنامه ذخیره می‌شوند."));
        }

        private void MainForm_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F5) { e.Handled = true; RunClicked(); }
            if (e.Control && e.KeyCode == Keys.F && tabMain.SelectedIndex == 1)
            { e.Handled = true; txtFind.Focus(); txtFind.SelectAll(); }
        }

        // ---------- ساخت رابط ----------
        private void BuildLayout()
        {
            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1; root.RowCount = 3;
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            Controls.Add(root);

            root.Controls.Add(BuildConnectionPanel(), 0, 0);

            SplitContainer split = new SplitContainer();
            split.Dock = DockStyle.Fill;
            split.Orientation = Orientation.Vertical;
            _mainSplit = split;
            root.Controls.Add(split, 0, 1);
            split.Panel1.Controls.Add(BuildProcListPanel());
            split.Panel2.Controls.Add(BuildTabs());

            StatusStrip strip = new StatusStrip();
            lblStatus = new ToolStripStatusLabel(Lang.T("آماده"));
            strip.Items.Add(lblStatus);
            root.Controls.Add(strip, 0, 2);
        }

        private Control BuildConnectionPanel()
        {
            TableLayoutPanel p = new TableLayoutPanel();
            p.Dock = DockStyle.Fill;
            p.BackColor = Color.FromArgb(31, 41, 55);
            p.Padding = new Padding(10, 4, 10, 2);
            p.ColumnCount = 1; p.RowCount = 2;
            p.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            p.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));

            FlowLayoutPanel row1 = new FlowLayoutPanel();
            row1.Dock = DockStyle.Fill; row1.WrapContents = false;
            row1.Controls.Add(HeaderLabel(Lang.T("سرور:")));
            txtServer = HeaderText(150); row1.Controls.Add(txtServer);
            row1.Controls.Add(HeaderLabel(Lang.T("پورت:")));
            txtPort = HeaderText(60); row1.Controls.Add(txtPort);
            row1.Controls.Add(HeaderLabel(Lang.T("دیتابیس:")));
            cmbDb = new ComboBox(); cmbDb.Width = 170; cmbDb.Font = UiFont;
            row1.Controls.Add(cmbDb);
            row1.Controls.Add(HeaderLabel(Lang.T("یوزرنیم:")));
            txtUser = HeaderText(130); row1.Controls.Add(txtUser);
            row1.Controls.Add(HeaderLabel(Lang.T("پسورد:")));
            txtPass = HeaderText(150); txtPass.UseSystemPasswordChar = true; row1.Controls.Add(txtPass);
            btnTest = new Button(); btnTest.Text = Lang.T("تست اتصال"); btnTest.Width = 100; btnTest.Height = 28;
            btnTest.BackColor = Color.FromArgb(37, 99, 235); btnTest.ForeColor = Color.White;
            btnTest.FlatStyle = FlatStyle.Flat; btnTest.Click += delegate { TestConnectionClicked(); };
            row1.Controls.Add(btnTest);
            btnSaveConn = new Button(); btnSaveConn.Text = Lang.T("ذخیره اتصال"); btnSaveConn.Width = 100; btnSaveConn.Height = 28;
            btnSaveConn.FlatStyle = FlatStyle.Flat; btnSaveConn.BackColor = Color.FromArgb(55, 65, 81); btnSaveConn.ForeColor = Color.White;
            btnSaveConn.Click += delegate { SaveConnectionClicked(); };
            row1.Controls.Add(btnSaveConn);
            btnLang = new Button(); btnLang.Width = 90; btnLang.Height = 28;
            btnLang.FlatStyle = FlatStyle.Flat; btnLang.BackColor = Color.FromArgb(55, 65, 81); btnLang.ForeColor = Color.White;
            btnLang.Click += delegate { ToggleLanguage(); };
            row1.Controls.Add(btnLang);
            p.Controls.Add(row1, 0, 0);

            FlowLayoutPanel row2 = new FlowLayoutPanel();
            row2.Dock = DockStyle.Fill; row2.WrapContents = false;
            chkWinAuth = HeaderCheck(Lang.T("احراز هویت ویندوز"));
            chkWinAuth.CheckedChanged += delegate { txtUser.Enabled = txtPass.Enabled = !chkWinAuth.Checked; };
            row2.Controls.Add(chkWinAuth);
            chkEncrypt = HeaderCheck("Encrypt"); row2.Controls.Add(chkEncrypt);
            chkTrust = HeaderCheck("Trust Server Certificate"); row2.Controls.Add(chkTrust);
            chkRemember = HeaderCheck(Lang.T("ذخیره پسورد (رمزنگاری‌شده با DPAPI همین ویندوز)")); row2.Controls.Add(chkRemember);
            lblConnStatus = new Label();
            lblConnStatus.ForeColor = Color.FromArgb(147, 197, 253);
            lblConnStatus.AutoSize = true;
            lblConnStatus.Padding = new Padding(14, 6, 0, 0);
            lblConnStatus.Text = Lang.T("هنوز متصل نشده");
            row2.Controls.Add(lblConnStatus);
            p.Controls.Add(row2, 0, 1);
            return p;
        }

        private Label HeaderLabel(string t)
        {
            Label l = new Label(); l.Text = t; l.AutoSize = true;
            l.ForeColor = Color.White; l.Padding = new Padding(8, 7, 2, 0);
            return l;
        }
        private TextBox HeaderText(int w)
        {
            TextBox t = new TextBox(); t.Width = w; t.Font = UiFont;
            t.Margin = new Padding(2, 4, 6, 0);
            return t;
        }
        private CheckBox HeaderCheck(string t)
        {
            CheckBox c = new CheckBox(); c.Text = t; c.AutoSize = true;
            c.ForeColor = Color.White; c.Padding = new Padding(8, 5, 4, 0);
            return c;
        }

        private Control BuildProcListPanel()
        {
            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Fill; t.ColumnCount = 1; t.RowCount = 4;
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            t.Padding = new Padding(6);

            Label title = new Label();
            title.Text = Lang.T("پروسیجرهای دیتابیس (دابل‌کلیک = بارگذاری)");
            title.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            title.Dock = DockStyle.Fill;
            t.Controls.Add(title, 0, 0);

            TableLayoutPanel searchRow = new TableLayoutPanel();
            searchRow.Dock = DockStyle.Fill; searchRow.ColumnCount = 2;
            searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            searchRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92));
            txtProcSearch = new TextBox(); txtProcSearch.Dock = DockStyle.Fill;
            txtProcSearch.TextChanged += delegate { FilterProcList(); };
            searchRow.Controls.Add(txtProcSearch, 0, 0);
            btnRefreshProcs = new Button(); btnRefreshProcs.Text = Lang.T("بارگذاری لیست");
            btnRefreshProcs.Dock = DockStyle.Fill;
            btnRefreshProcs.Click += delegate { RefreshProcsClicked(); };
            searchRow.Controls.Add(btnRefreshProcs, 1, 0);
            t.Controls.Add(searchRow, 0, 1);

            lstProcs = new ListBox();
            lstProcs.Dock = DockStyle.Fill;
            lstProcs.Font = new Font("Consolas", 9.5f);
            lstProcs.DoubleClick += delegate { ProcDoubleClicked(); };
            lstProcs.SelectedIndexChanged += delegate { ProcSelected(); };
            t.Controls.Add(lstProcs, 0, 2);

            lblProcCount = new Label(); lblProcCount.Dock = DockStyle.Fill;
            lblProcCount.Text = Lang.T("لیست خالی است؛ اول تست اتصال بزن.");
            t.Controls.Add(lblProcCount, 0, 3);
            return t;
        }

        private Control BuildTabs()
        {
            tabMain = new TabControl();
            tabMain.Dock = DockStyle.Fill;
            tabMain.TabPages.Add(BuildRunTab());
            tabMain.TabPages.Add(BuildCodeTab());
            tabMain.TabPages.Add(BuildTablesTab());
            tabMain.TabPages.Add(BuildResultTab());
            tabMain.TabPages.Add(BuildTraceTab());
            tabMain.TabPages.Add(BuildSearchTab());
            tabMain.TabPages.Add(BuildLogTab());
            tabMain.TabPages.Add(BuildHelpTab());
            return tabMain;
        }

        private TabPage BuildRunTab()
        {
            TabPage page = new TabPage(Lang.T("اجرا و خطا"));
            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Fill; t.ColumnCount = 1; t.RowCount = 5;
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 34));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 26));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 74));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
            t.Padding = new Padding(8);
            page.Controls.Add(t);

            FlowLayoutPanel top = new FlowLayoutPanel();
            top.Dock = DockStyle.Fill; top.WrapContents = false;
            lblSelectedProc = new Label();
            lblSelectedProc.Text = Lang.T("پروسیجر انتخاب نشده");
            lblSelectedProc.Font = new Font("Consolas", 11f, FontStyle.Bold);
            lblSelectedProc.AutoSize = true; lblSelectedProc.Padding = new Padding(0, 5, 16, 0);
            top.Controls.Add(lblSelectedProc);
            rbProcMode = new RadioButton(); rbProcMode.Text = Lang.T("اجرای پروسیجر با پارامترهای جدول");
            rbProcMode.Checked = true; rbProcMode.AutoSize = true; rbProcMode.Padding = new Padding(0, 5, 10, 0);
            top.Controls.Add(rbProcMode);
            rbSqlMode = new RadioButton(); rbSqlMode.Text = Lang.T("اجرای SQL دستی (مثل SSMS)");
            rbSqlMode.AutoSize = true; rbSqlMode.Padding = new Padding(0, 5, 10, 0);
            top.Controls.Add(rbSqlMode);
            t.Controls.Add(top, 0, 0);

            gridParams = new DataGridView();
            gridParams.Dock = DockStyle.Fill;
            gridParams.AllowUserToAddRows = false;
            gridParams.AllowUserToDeleteRows = false;
            gridParams.RowHeadersVisible = false;
            gridParams.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            gridParams.Columns.Add("Name", Lang.T("پارامتر"));
            gridParams.Columns.Add("Type", Lang.T("نوع"));
            DataGridViewCheckBoxColumn cOut = new DataGridViewCheckBoxColumn();
            cOut.Name = "Output"; cOut.HeaderText = "OUTPUT"; cOut.FillWeight = 45;
            gridParams.Columns.Add(cOut);
            DataGridViewCheckBoxColumn cNull = new DataGridViewCheckBoxColumn();
            cNull.Name = "IsNull"; cNull.HeaderText = "NULL"; cNull.FillWeight = 40;
            gridParams.Columns.Add(cNull);
            gridParams.Columns.Add("Value", Lang.T("مقدار (خالی + پیش‌فرض دارد = استفاده از پیش‌فرض)"));
            gridParams.Columns["Name"].ReadOnly = true;
            gridParams.Columns["Type"].ReadOnly = true;
            gridParams.Columns["Output"].ReadOnly = true;
            gridParams.Columns["Name"].FillWeight = 70;
            gridParams.Columns["Type"].FillWeight = 60;
            gridParams.Columns["Value"].FillWeight = 160;
            t.Controls.Add(gridParams, 0, 1);

            GroupBox sqlBox = new GroupBox();
            sqlBox.Text = Lang.T("کد EXEC با پارامترها / SQL دستی");
            sqlBox.Dock = DockStyle.Fill;
            TableLayoutPanel sqlLayout = new TableLayoutPanel();
            sqlLayout.Dock = DockStyle.Fill; sqlLayout.ColumnCount = 1; sqlLayout.RowCount = 2;
            sqlLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            sqlLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            txtSql = new TextBox();
            txtSql.Multiline = true; txtSql.Dock = DockStyle.Fill;
            txtSql.Font = CodeFont; txtSql.ScrollBars = ScrollBars.Both;
            txtSql.WordWrap = false;
            txtSql.Text = Lang.T("-- کد EXEC را با پارامترهایش اینجا پیست کن، مثال:") + Environment.NewLine +
                          "-- EXEC dbo.MyProc @Id = 123, @Name = N'...', @FromDate = '2026-01-01'" + Environment.NewLine +
                          Lang.T("-- بعد یا «خواندن EXEC و پر کردن پارامترها» را بزن تا جدول بالا پر شود،") + Environment.NewLine +
                          Lang.T("-- یا «دیباگ همین EXEC» را بزن تا دقیقاً همان کد اجرا و دیباگ شود.");
            sqlLayout.Controls.Add(txtSql, 0, 0);
            FlowLayoutPanel sqlButtons = new FlowLayoutPanel();
            sqlButtons.Dock = DockStyle.Fill; sqlButtons.WrapContents = false;
            btnParseExec = new Button();
            btnParseExec.Text = Lang.T("خواندن EXEC و پر کردن پارامترها");
            btnParseExec.Width = 280; btnParseExec.Height = 32;
            btnParseExec.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btnParseExec.Click += delegate { ParseExecClicked(); };
            sqlButtons.Controls.Add(btnParseExec);
            btnDebugExec = new Button();
            btnDebugExec.Text = Lang.T("▶ دیباگ همین EXEC (اجرا دقیقاً با همین کد)");
            btnDebugExec.Width = 340; btnDebugExec.Height = 32;
            btnDebugExec.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btnDebugExec.BackColor = Color.FromArgb(37, 99, 235); btnDebugExec.ForeColor = Color.White;
            btnDebugExec.FlatStyle = FlatStyle.Flat;
            btnDebugExec.Click += delegate { DebugExecClicked(); };
            sqlButtons.Controls.Add(btnDebugExec);
            Label sqlHint = new Label();
            sqlHint.Text = Lang.T("هر دو حالت خطا، مسیر فراخوانی، ردیابی و لاگ کامل دارند.");
            sqlHint.AutoSize = true; sqlHint.Padding = new Padding(12, 8, 0, 0);
            sqlButtons.Controls.Add(sqlHint);
            sqlLayout.Controls.Add(sqlButtons, 0, 1);
            sqlBox.Controls.Add(sqlLayout);
            t.Controls.Add(sqlBox, 0, 2);

            FlowLayoutPanel actions = new FlowLayoutPanel();
            actions.Dock = DockStyle.Fill; actions.WrapContents = true;
            btnRun = new Button(); btnRun.Text = Lang.T("▶  اجرا  (F5)");
            btnRun.Width = 130; btnRun.Height = 36;
            btnRun.Font = new Font("Segoe UI", 11f, FontStyle.Bold);
            btnRun.BackColor = Color.FromArgb(22, 163, 74); btnRun.ForeColor = Color.White;
            btnRun.FlatStyle = FlatStyle.Flat;
            btnRun.Click += delegate { RunClicked(); };
            actions.Controls.Add(btnRun);
            btnStop = new Button(); btnStop.Text = Lang.T("توقف"); btnStop.Width = 80; btnStop.Height = 36;
            btnStop.Enabled = false; btnStop.Click += delegate { StopClicked(); };
            actions.Controls.Add(btnStop);
            btnGenExec = new Button(); btnGenExec.Text = Lang.T("ساخت متن EXEC از پارامترها");
            btnGenExec.Width = 190; btnGenExec.Height = 36;
            btnGenExec.Click += delegate { GenerateExecText(); };
            actions.Controls.Add(btnGenExec);
            chkAllErrors = new CheckBox(); chkAllErrors.Text = Lang.T("دریافت همه خطاها (نه فقط اولی)");
            chkAllErrors.Checked = true; chkAllErrors.AutoSize = true; chkAllErrors.Padding = new Padding(10, 9, 6, 0);
            actions.Controls.Add(chkAllErrors);
            chkLiveTrace = new CheckBox(); chkLiveTrace.Text = Lang.T("ردیابی زنده حین اجرا (DMV)");
            chkLiveTrace.Checked = true; chkLiveTrace.AutoSize = true; chkLiveTrace.Padding = new Padding(6, 9, 6, 0);
            actions.Controls.Add(chkLiveTrace);
            chkXeTrace = new CheckBox(); chkXeTrace.Text = Lang.T("ردیابی کامل Extended Events (مجوز سرور می‌خواهد)");
            chkXeTrace.Checked = false; chkXeTrace.AutoSize = true; chkXeTrace.Padding = new Padding(6, 9, 6, 0);
            actions.Controls.Add(chkXeTrace);
            chkLogParams = new CheckBox(); chkLogParams.Text = Lang.T("ثبت مقادیر پارامترها در لاگ");
            chkLogParams.Checked = true; chkLogParams.AutoSize = true; chkLogParams.Padding = new Padding(6, 9, 6, 0);
            actions.Controls.Add(chkLogParams);
            Label lt = new Label(); lt.Text = Lang.T("Timeout ثانیه (0=نامحدود):"); lt.AutoSize = true; lt.Padding = new Padding(10, 10, 2, 0);
            actions.Controls.Add(lt);
            numTimeout = new NumericUpDown(); numTimeout.Minimum = 0; numTimeout.Maximum = 86400;
            numTimeout.Value = 0; numTimeout.Width = 80; numTimeout.Margin = new Padding(2, 8, 0, 0);
            actions.Controls.Add(numTimeout);
            t.Controls.Add(actions, 0, 3);

            GroupBox errBox = new GroupBox();
            errBox.Text = Lang.T("خطا — از کدام پروسیجر و کدام خط آمده؟");
            errBox.Dock = DockStyle.Fill;
            errBox.ForeColor = Color.FromArgb(153, 27, 27);
            TableLayoutPanel et = new TableLayoutPanel();
            et.Dock = DockStyle.Fill; et.ColumnCount = 1; et.RowCount = 2;
            et.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            et.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            txtError = new RichTextBox();
            txtError.Dock = DockStyle.Fill; txtError.ReadOnly = true;
            txtError.Font = new Font("Consolas", 10.5f);
            txtError.BackColor = Color.FromArgb(254, 242, 242);
            txtError.Text = Lang.T("هنوز خطایی ثبت نشده.");
            et.Controls.Add(txtError, 0, 0);
            FlowLayoutPanel eb = new FlowLayoutPanel();
            eb.Dock = DockStyle.Fill; eb.WrapContents = false;
            btnOpenErrorLoc = ErrButton(Lang.T("باز کردن محل دقیق خطا در کد"), 230);
            btnOpenErrorLoc.Click += delegate { OpenErrorLocationClicked(); };
            eb.Controls.Add(btnOpenErrorLoc);
            btnSearchErrorText = ErrButton(Lang.T("جستجوی متن خطا در همه پروسیجرها"), 260);
            btnSearchErrorText.Click += delegate { SearchErrorTextClicked(); };
            eb.Controls.Add(btnSearchErrorText);
            btnCallPath = ErrButton(Lang.T("مسیر فراخوانی تا پروسیجر خطا"), 230);
            btnCallPath.Click += delegate { CallPathClicked(); };
            eb.Controls.Add(btnCallPath);
            btnSaveReport = ErrButton(Lang.T("ذخیره گزارش کامل خطا"), 190);
            btnSaveReport.Click += delegate { SaveReportClicked(); };
            eb.Controls.Add(btnSaveReport);
            et.Controls.Add(eb, 0, 1);
            errBox.Controls.Add(et);
            t.Controls.Add(errBox, 0, 4);
            return page;
        }

        private Button ErrButton(string text, int w)
        {
            Button b = new Button(); b.Text = text; b.Width = w; b.Height = 32;
            b.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            return b;
        }

        private TabPage BuildCodeTab()
        {
            TabPage page = new TabPage(Lang.T("کد پروسیجر"));
            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Fill; t.ColumnCount = 1; t.RowCount = 3;
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            t.Padding = new Padding(8);
            page.Controls.Add(t);

            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Fill; bar.WrapContents = false;
            Label l1 = new Label(); l1.Text = Lang.T("نام پروسیجر:"); l1.AutoSize = true; l1.Padding = new Padding(0, 7, 4, 0);
            bar.Controls.Add(l1);
            txtCodeProc = new TextBox(); txtCodeProc.Width = 300; txtCodeProc.Font = CodeFont;
            txtCodeProc.Margin = new Padding(2, 4, 6, 0);
            bar.Controls.Add(txtCodeProc);
            btnLoadCode = new Button(); btnLoadCode.Text = Lang.T("نمایش کد"); btnLoadCode.Width = 100; btnLoadCode.Height = 30;
            btnLoadCode.Click += delegate { LoadCodeClicked(txtCodeProc.Text, 0, null); };
            bar.Controls.Add(btnLoadCode);
            Label l2 = new Label(); l2.Text = Lang.T("جستجو در کد:"); l2.AutoSize = true; l2.Padding = new Padding(14, 7, 4, 0);
            bar.Controls.Add(l2);
            txtFind = new TextBox(); txtFind.Width = 220; txtFind.Font = CodeFont;
            txtFind.Margin = new Padding(2, 4, 6, 0);
            txtFind.KeyDown += delegate(object s, KeyEventArgs e)
            { if (e.KeyCode == Keys.Enter) { e.Handled = true; FindNextInCode(); } };
            bar.Controls.Add(txtFind);
            btnFindNext = new Button(); btnFindNext.Text = Lang.T("بعدی"); btnFindNext.Width = 70; btnFindNext.Height = 30;
            btnFindNext.Click += delegate { FindNextInCode(); };
            bar.Controls.Add(btnFindNext);
            btnCopyCode = new Button(); btnCopyCode.Text = Lang.T("کپی کد بدون شماره خط"); btnCopyCode.Width = 180; btnCopyCode.Height = 30;
            btnCopyCode.Click += delegate { CopyCodeClicked(); };
            bar.Controls.Add(btnCopyCode);
            t.Controls.Add(bar, 0, 0);

            SplitContainer split = new SplitContainer();
            split.Dock = DockStyle.Fill; split.Orientation = Orientation.Vertical;
            _codeSplit = split;
            rtbCode = new RichTextBox();
            rtbCode.Dock = DockStyle.Fill; rtbCode.ReadOnly = true;
            rtbCode.Font = CodeFont; rtbCode.WordWrap = false;
            rtbCode.BackColor = Color.FromArgb(17, 24, 39);
            rtbCode.ForeColor = Color.FromArgb(229, 231, 235);
            rtbCode.Text = Lang.T("-- کد پروسیجر اینجا با شماره خط نمایش داده می‌شود. فقط خطای واقعیِ برخوردکرده قرمز می‌شود، نه همه RAISERRORهای کد.");
            split.Panel1.Controls.Add(rtbCode);

            TableLayoutPanel side = new TableLayoutPanel();
            side.Dock = DockStyle.Fill; side.ColumnCount = 1; side.RowCount = 4;
            side.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            side.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            side.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            side.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            Label lc = new Label(); lc.Text = Lang.T("فراخوانی‌های داخل این کد (دابل‌کلیک = باز کردن)"); lc.Dock = DockStyle.Fill;
            lc.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            side.Controls.Add(lc, 0, 0);
            lstCallees = new ListBox(); lstCallees.Dock = DockStyle.Fill; lstCallees.Font = CodeFont;
            lstCallees.DoubleClick += delegate
            {
                if (lstCallees.SelectedItem != null)
                    LoadCodeClicked(lstCallees.SelectedItem.ToString(), 0, null);
            };
            side.Controls.Add(lstCallees, 0, 1);
            Label le = new Label(); le.Text = Lang.T("محل خطای برخوردکرده (دابل‌کلیک = رفتن به خط)"); le.Dock = DockStyle.Fill;
            le.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            side.Controls.Add(le, 0, 2);
            lstCodeErrors = new ListBox(); lstCodeErrors.Dock = DockStyle.Fill;
            lstCodeErrors.Font = new Font("Consolas", 8.5f);
            lstCodeErrors.DoubleClick += delegate { CodeErrorDoubleClicked(); };
            side.Controls.Add(lstCodeErrors, 0, 3);
            split.Panel2.Controls.Add(side);
            t.Controls.Add(split, 0, 1);

            lblCodeInfo = new Label(); lblCodeInfo.Dock = DockStyle.Fill;
            lblCodeInfo.Text = "";
            t.Controls.Add(lblCodeInfo, 0, 2);
            return page;
        }


        private TabPage BuildTablesTab()
        {
            TabPage page = new TabPage(Lang.T("جدول‌های پروسیجر"));
            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Fill; t.ColumnCount = 1; t.RowCount = 3;
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            t.Padding = new Padding(8);
            page.Controls.Add(t);

            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Fill; bar.WrapContents = false;
            Label l1 = new Label(); l1.Text = Lang.T("نام پروسیجر:"); l1.AutoSize = true;
            l1.Padding = new Padding(0, 8, 4, 0);
            bar.Controls.Add(l1);
            txtTablesProc = new TextBox(); txtTablesProc.Width = 320; txtTablesProc.Font = CodeFont;
            txtTablesProc.Margin = new Padding(2, 5, 6, 0);
            txtTablesProc.KeyDown += delegate(object s, KeyEventArgs e)
            { if (e.KeyCode == Keys.Enter) { e.Handled = true; FindTablesClicked(); } };
            bar.Controls.Add(txtTablesProc);
            btnFindTables = new Button();
            btnFindTables.Text = Lang.T("پیدا کردن همه جدول‌ها (با زیرپروسیجرها)");
            btnFindTables.Width = 320; btnFindTables.Height = 34;
            btnFindTables.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btnFindTables.BackColor = Color.FromArgb(37, 99, 235); btnFindTables.ForeColor = Color.White;
            btnFindTables.FlatStyle = FlatStyle.Flat;
            btnFindTables.Click += delegate { FindTablesClicked(); };
            bar.Controls.Add(btnFindTables);
            Label l2 = new Label(); l2.Text = Lang.T("عمق زیرپروسیجر:"); l2.AutoSize = true;
            l2.Padding = new Padding(12, 8, 4, 0);
            bar.Controls.Add(l2);
            numTablesDepth = new NumericUpDown();
            numTablesDepth.Minimum = 0; numTablesDepth.Maximum = 30; numTablesDepth.Value = 10;
            numTablesDepth.Width = 60; numTablesDepth.Margin = new Padding(2, 6, 10, 0);
            bar.Controls.Add(numTablesDepth);
            btnCopyTables = new Button(); btnCopyTables.Text = Lang.T("کپی لیست جدول‌ها");
            btnCopyTables.Width = 160; btnCopyTables.Height = 34;
            btnCopyTables.Click += delegate { CopyTablesClicked(); };
            bar.Controls.Add(btnCopyTables);
            btnSaveTables = new Button(); btnSaveTables.Text = Lang.T("ذخیره گزارش جدول‌ها");
            btnSaveTables.Width = 180; btnSaveTables.Height = 34;
            btnSaveTables.Click += delegate { SaveTablesClicked(); };
            bar.Controls.Add(btnSaveTables);
            t.Controls.Add(bar, 0, 0);

            SplitContainer split = new SplitContainer();
            split.Dock = DockStyle.Fill; split.Orientation = Orientation.Vertical;
            treeTables = new TreeView(); treeTables.Dock = DockStyle.Fill;
            treeTables.Font = new Font("Consolas", 10f);
            treeTables.NodeMouseDoubleClick += delegate(object s, TreeNodeMouseClickEventArgs e)
            {
                string proc = ExtractProcNameFromNode(e.Node.Text);
                if (!string.IsNullOrEmpty(proc) && e.Node.Text.StartsWith("▶"))
                    LoadCodeClicked(proc, 0, null);
            };
            split.Panel1.Controls.Add(treeTables);
            gridTables = new DataGridView();
            gridTables.Dock = DockStyle.Fill; gridTables.ReadOnly = true;
            gridTables.AllowUserToAddRows = false; gridTables.RowHeadersVisible = false;
            gridTables.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            gridTables.Columns.Add("Table", Lang.T("جدول / ویو"));
            gridTables.Columns.Add("Type", Lang.T("نوع"));
            gridTables.Columns.Add("Ops", Lang.T("عملیات"));
            gridTables.Columns.Add("UsedIn", Lang.T("در کدام پروسیجرها"));
            gridTables.Columns["Table"].FillWeight = 80;
            gridTables.Columns["Type"].FillWeight = 40;
            gridTables.Columns["Ops"].FillWeight = 70;
            gridTables.Columns["UsedIn"].FillWeight = 140;
            split.Panel2.Controls.Add(gridTables);
            t.Controls.Add(split, 0, 1);

            lblTablesInfo = new Label(); lblTablesInfo.Dock = DockStyle.Fill;
            lblTablesInfo.Text = Lang.T("نام پروسیجر را بده تا همه جدول‌های خودش و زیرپروسیجرهای تو در تویش را نشان بدهم. دابل‌کلیک روی پروسیجر در درخت، کدش را باز می‌کند.");
            t.Controls.Add(lblTablesInfo, 0, 2);
            page.Enter += delegate
            {
                if (string.IsNullOrWhiteSpace(txtTablesProc.Text))
                    txtTablesProc.Text = !string.IsNullOrEmpty(_selectedProc) ? _selectedProc : _currentCodeProc;
            };
            return page;
        }

        private TabPage BuildResultTab()
        {
            TabPage page = new TabPage(Lang.T("نتیجه"));
            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Fill; t.ColumnCount = 1; t.RowCount = 2;
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 110));
            t.Padding = new Padding(8);
            page.Controls.Add(t);
            tabResults = new TabControl(); tabResults.Dock = DockStyle.Fill;
            t.Controls.Add(tabResults, 0, 0);
            GroupBox g = new GroupBox(); g.Text = Lang.T("پارامترهای OUTPUT و مقدار بازگشتی (RETURN)");
            g.Dock = DockStyle.Fill;
            txtOutputs = new TextBox(); txtOutputs.Multiline = true; txtOutputs.ReadOnly = true;
            txtOutputs.Dock = DockStyle.Fill; txtOutputs.Font = CodeFont;
            txtOutputs.ScrollBars = ScrollBars.Vertical;
            g.Controls.Add(txtOutputs);
            t.Controls.Add(g, 0, 1);
            return page;
        }

        private TabPage BuildTraceTab()
        {
            TabPage page = new TabPage(Lang.T("ردیابی و مسیر فراخوانی"));
            SplitContainer split = new SplitContainer();
            split.Dock = DockStyle.Fill; split.Orientation = Orientation.Vertical;
            _traceSplit = split;
            page.Controls.Add(split);
            treeTrace = new TreeView(); treeTrace.Dock = DockStyle.Fill;
            treeTrace.Font = new Font("Consolas", 10f);
            treeTrace.AfterSelect += delegate
            {
                if (treeTrace.SelectedNode != null && treeTrace.SelectedNode.Tag != null)
                    txtTraceDetail.Text = treeTrace.SelectedNode.Tag.ToString();
            };
            treeTrace.NodeMouseDoubleClick += delegate(object s, TreeNodeMouseClickEventArgs e)
            {
                string proc = ExtractProcNameFromNode(e.Node.Text);
                if (!string.IsNullOrEmpty(proc)) LoadCodeClicked(proc, 0, null);
            };
            split.Panel1.Controls.Add(treeTrace);
            txtTraceDetail = new TextBox(); txtTraceDetail.Multiline = true; txtTraceDetail.ReadOnly = true;
            txtTraceDetail.Dock = DockStyle.Fill; txtTraceDetail.Font = CodeFont;
            txtTraceDetail.ScrollBars = ScrollBars.Both; txtTraceDetail.WordWrap = false;
            txtTraceDetail.Text = Lang.T("اینجا مسیر فراخوانی (از پروسیجر اصلی تا پروسیجر خطا) و رویدادهای ردیابی زنده / Extended Events نمایش داده می‌شود.\r\nدابل‌کلیک روی هر گره، کد همان پروسیجر را باز می‌کند.");
            split.Panel2.Controls.Add(txtTraceDetail);
            return page;
        }

        private TabPage BuildSearchTab()
        {
            TabPage page = new TabPage(Lang.T("جستجوی متن خطا"));
            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Fill; t.ColumnCount = 1; t.RowCount = 3;
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            t.Padding = new Padding(8);
            page.Controls.Add(t);
            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Fill; bar.WrapContents = false;
            Label l = new Label(); l.Text = Lang.T("متن خطا یا آیدی ارور مسیج (مثل 827):"); l.AutoSize = true; l.Padding = new Padding(0, 7, 4, 0);
            bar.Controls.Add(l);
            txtSearchText = new TextBox(); txtSearchText.Width = 560; txtSearchText.Font = UiFont;
            txtSearchText.Margin = new Padding(2, 4, 6, 0);
            txtSearchText.KeyDown += delegate(object s, KeyEventArgs e)
            { if (e.KeyCode == Keys.Enter) { e.Handled = true; SearchModulesClicked(); } };
            bar.Controls.Add(txtSearchText);
            btnSearchModules = new Button(); btnSearchModules.Text = Lang.T("جستجو در کد همه پروسیجرها");
            btnSearchModules.Width = 230; btnSearchModules.Height = 32;
            btnSearchModules.Click += delegate { SearchModulesClicked(); };
            bar.Controls.Add(btnSearchModules);
            t.Controls.Add(bar, 0, 0);
            lstSearchResults = new ListBox(); lstSearchResults.Dock = DockStyle.Fill;
            lstSearchResults.Font = new Font("Consolas", 9.5f);
            lstSearchResults.DoubleClick += delegate { SearchResultDoubleClicked(); };
            t.Controls.Add(lstSearchResults, 0, 1);
            Label hint = new Label(); hint.Dock = DockStyle.Fill;
            hint.Text = Lang.T("دابل‌کلیک روی هر نتیجه، کد همان پروسیجر را دقیقاً روی همان خط باز می‌کند. این جستجو حتی وقتی خطا در CATCH دوباره پرتاب شده و پروسیجر اصلی گم شده هم محل SET کردن پیام را پیدا می‌کند.");
            t.Controls.Add(hint, 0, 2);
            return page;
        }

        private TabPage BuildLogTab()
        {
            TabPage page = new TabPage(Lang.T("لاگ"));
            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Fill; t.ColumnCount = 1; t.RowCount = 2;
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            t.Padding = new Padding(8);
            page.Controls.Add(t);
            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Fill; bar.WrapContents = false;
            Label l = new Label(); l.Text = Lang.T("فیلتر:"); l.AutoSize = true; l.Padding = new Padding(0, 7, 4, 0);
            bar.Controls.Add(l);
            cmbLogFilter = new ComboBox(); cmbLogFilter.Width = 130;
            cmbLogFilter.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbLogFilter.Items.AddRange(new object[] { Lang.T("همه"), "INFO", "WARN", "ERROR", "DEBUG" });
            cmbLogFilter.SelectedIndex = 0;
            cmbLogFilter.Margin = new Padding(2, 4, 10, 0);
            bar.Controls.Add(cmbLogFilter);
            Button bFolder = new Button(); bFolder.Text = Lang.T("باز کردن پوشه لاگ"); bFolder.Width = 160; bFolder.Height = 30;
            bFolder.Click += delegate { OpenLogFolder(); };
            bar.Controls.Add(bFolder);
            Button bCopy = new Button(); bCopy.Text = Lang.T("کپی لاگ"); bCopy.Width = 90; bCopy.Height = 30;
            bCopy.Click += delegate { if (rtbLog.Text.Length > 0) Clipboard.SetText(rtbLog.Text); };
            bar.Controls.Add(bCopy);
            Button bClear = new Button(); bClear.Text = Lang.T("پاک کردن نمایش"); bClear.Width = 130; bClear.Height = 30;
            bClear.Click += delegate { rtbLog.Clear(); };
            bar.Controls.Add(bClear);
            Label note = new Label();
            note.Text = Lang.T("لاگ کامل در فایل‌های .log و .jsonl داخل پوشه Logs کنار برنامه هم ذخیره می‌شود (پسورد هرگز در لاگ نمی‌آید).");
            note.AutoSize = true; note.Padding = new Padding(14, 7, 0, 0);
            bar.Controls.Add(note);
            t.Controls.Add(bar, 0, 0);
            rtbLog = new RichTextBox(); rtbLog.Dock = DockStyle.Fill; rtbLog.ReadOnly = true;
            rtbLog.Font = new Font("Consolas", 9f); rtbLog.WordWrap = false;
            rtbLog.BackColor = Color.FromArgb(17, 24, 39);
            rtbLog.ForeColor = Color.FromArgb(209, 213, 219);
            t.Controls.Add(rtbLog, 0, 1);
            return page;
        }

        private TabPage BuildHelpTab()
        {
            TabPage page = new TabPage(Lang.T("راهنما"));
            RichTextBox r = new RichTextBox();
            r.Dock = DockStyle.Fill; r.ReadOnly = true;
            r.Font = new Font("Segoe UI", 10.5f);
            r.Text = HelpText;
            rtbHelp = r;
            page.Controls.Add(r);
            return page;
        }

        private static string HelpText { get { return Lang.English ? HelpTextEn : HelpTextFa; } }

        private const string HelpTextFa =
@"روش کار با دیباگر پروسیجر
=========================

۱) بالای صفحه آدرس سرور، پورت، دیتابیس، یوزرنیم و پسورد را وارد کن و «تست اتصال» را بزن.
   پسورد فقط داخل همین برنامه و روی همین ویندوز می‌ماند؛ در لاگ نوشته نمی‌شود و اگر «ذخیره پسورد» را بزنی با DPAPI ویندوز رمزنگاری می‌شود.

۲) از لیست سمت چپ پروسیجر اصلی را دابل‌کلیک کن تا پارامترهایش در جدول بیاید. مقدارها را وارد کن و F5 (اجرا) را بزن.
   یا حالت «SQL دستی» را انتخاب کن و مستقیم EXEC ... بنویس، دقیقاً مثل SSMS.

۳) اگر خطا بیاید، در کادر قرمز می‌بینی خطا از کدام پروسیجر و کدام خط آمده (Msg / Severity / State / Procedure / Line).
   - «باز کردن محل دقیق خطا در کد»: کد همان پروسیجر باز می‌شود و فقط خطای واقعیِ برخوردکرده قرمز می‌شود (خطی که متن همان پیام در آن SET شده زرد می‌شود)؛ بقیه RAISERRORهای کد نشان داده نمی‌شوند.
   - «جستجوی متن خطا در همه پروسیجرها»: اگر پیام خطا در یک پروسیجر داخلی SET شده ولی در پروسیجر بیرونی دوباره پرتاب شده باشد، این جستجو دقیقاً همان خط SET / RAISERROR را پیدا می‌کند.
   - «مسیر فراخوانی تا پروسیجر خطا»: زنجیره EXECها از پروسیجر اصلی تا پروسیجر خطا را در تب ردیابی نشان می‌دهد.
   - «ذخیره گزارش کامل خطا»: یک فایل متنی شامل اتصال، پارامترها، خطاها، مسیر فراخوانی و چند خط کد اطراف خطا می‌سازد که می‌توانی برای بررسی بفرستی.

ردیابی حین اجرا
---------------
- «ردیابی زنده (DMV)»: حین اجرا هر ۱۰۰ میلی‌ثانیه از sys.dm_exec_requests می‌خواند الان داخل کدام پروسیجر و کدام دستور هستیم و در لاگ و تب ردیابی ثبت می‌کند. مجوز خاصی نمی‌خواهد (سشن خودت است) ولی اگر پروسیجر خیلی سریع تمام شود ممکن است بعضی قدم‌ها دیده نشوند.
- «Extended Events»: ردیابی کامل و دقیق ورود/خروج هر پروسیجر تو در تو و هر دستور و هر خطا، با درخت فراخوانی. این یکی مجوز ALTER ANY EVENT SESSION روی سرور می‌خواهد؛ اگر یوزرت آن مجوز را نداشته باشد برنامه خطای مجوز را در لاگ می‌نویسد و اجرا را بدون ردیابی ادامه می‌دهد (چیزی خراب نمی‌شود).

نکته خیلی مهم درباره پروسیجرهای تو در تو
----------------------------------------
اگر پروسیجر داخلی خطا بدهد ولی پروسیجر بیرونی آن را در BEGIN CATCH بگیرد و با RAISERROR یک پیام جدید بسازد،
SQL Server دیگر نمی‌گوید خطای اصلی از کجا آمده؛ فقط پروسیجر بیرونی دیده می‌شود.
در این حالت «جستجوی متن خطا» راه نجات است، چون متن پیام را در کد همه پروسیجرها پیدا می‌کند.

برای اینکه از این به بعد منشأ خطا هیچ‌وقت گم نشود، در CATCHها این الگو را استفاده کن:

BEGIN CATCH
    DECLARE @msg nvarchar(4000) = ERROR_MESSAGE();
    DECLARE @proc nvarchar(200) = ERROR_PROCEDURE();
    DECLARE @line int = ERROR_LINE();
    DECLARE @num int = ERROR_NUMBER();
    -- یا ساده‌تر: THROW;  (همان خطای اصلی با همان پروسیجر و خط دوباره پرتاب می‌شود)
    RAISERROR(N'خطا در %s خط %d (Msg %d): %s', 16, 1, @proc, @line, @num, @msg);
END CATCH

بهترین حالت THROW; بدون آرگومان است، چون Procedure و Line اصلی را حفظ می‌کند و این برنامه مستقیم روی همان خط می‌رود.

مجوزهای لازم
------------
- اجرا و دیدن کد پروسیجرها: دسترسی به دیتابیس + VIEW DEFINITION (اگر کد پروسیجر دیده نشد، همین مجوز کم است).
- ردیابی زنده DMV: معمولاً بدون مجوز اضافه برای سشن خودت کار می‌کند.
- Extended Events: مجوز ALTER ANY EVENT SESSION.
- برنامه هیچ تغییری روی دیتابیس نمی‌دهد، مگر سشن Extended Events که خودش می‌سازد و بعد از اجرا پاکش می‌کند (فقط وقتی آن گزینه را روشن کنی).
";

        private const string HelpTextEn =
@"How to use the procedure debugger
=================================

1) At the top, enter the server address, port, database, username and password, then click ""Test connection"".
   The password stays inside this program on this Windows only; it is never written to the log, and if you enable ""Save password"" it is encrypted with Windows DPAPI.

2) Double-click the main procedure in the list on the left so its parameters appear in the grid. Enter the values and press F5 (Run).
   Or choose ""Manual SQL"" mode and write EXEC ... directly, exactly like SSMS.

3) If an error occurs, the red box shows which procedure and which line it came from (Msg / Severity / State / Procedure / Line).
   - ""Open the exact error location in code"": the code of that procedure opens and only the real error that was hit is highlighted red (the line where that message text is SET is yellow); other RAISERRORs in the code are not shown.
   - ""Search the error text in all procedures"": if the error message was SET in an inner procedure but rethrown in an outer one, this search finds exactly that SET / RAISERROR line.
   - ""Call path to the error procedure"": shows the EXEC chain from the main procedure to the error procedure in the Tracing tab.
   - ""Save full error report"": creates a text file with the connection, parameters, errors, call path and a few lines of code around the error, which you can send for review.

Tracing while running
---------------------
- ""Live tracing (DMV)"": while running, reads sys.dm_exec_requests every 100 ms to see which procedure and statement we are in, and records it in the log and the Tracing tab. It needs no special permission (it is your own session), but if a procedure finishes very fast some steps may be missed.
- ""Extended Events"": complete, exact tracing of entry/exit of every nested procedure, every statement and every error, with a call tree. This one needs ALTER ANY EVENT SESSION permission on the server; if your user does not have it, the program writes the permission error to the log and continues without tracing (nothing breaks).

Very important note about nested procedures
-------------------------------------------
If an inner procedure errors but the outer procedure catches it in BEGIN CATCH and builds a new message with RAISERROR,
SQL Server no longer says where the original error came from; only the outer procedure is visible.
In that case ""Search the error text"" is the rescue, because it finds the message text in the code of all procedures.

So the error origin never gets lost again, use this pattern in CATCH blocks:

BEGIN CATCH
    DECLARE @msg nvarchar(4000) = ERROR_MESSAGE();
    DECLARE @proc nvarchar(200) = ERROR_PROCEDURE();
    DECLARE @line int = ERROR_LINE();
    DECLARE @num int = ERROR_NUMBER();
    -- or simpler: THROW;  (rethrows the original error with its original procedure and line)
    RAISERROR(N'Error in %s line %d (Msg %d): %s', 16, 1, @proc, @line, @num, @msg);
END CATCH

The best option is THROW; with no arguments, because it preserves the original Procedure and Line and this program jumps straight to that line.

Required permissions
--------------------
- Running procedures and viewing their code: database access + VIEW DEFINITION (if procedure code is not visible, this permission is missing).
- Live DMV tracing: usually works for your own session with no extra permission.
- Extended Events: ALTER ANY EVENT SESSION permission.
- The program makes no changes to the database, except the Extended Events session it creates itself and deletes after the run (only when you enable that option).
";

        // ---------- زبان رابط: فارسی / English ----------
        private void ToggleLanguage()
        {
            Lang.English = !Lang.English;
            Lang.Save();
            ApplyLanguage();
            AppLog.Info("App", Lang.T("زبان رابط عوض شد."));
        }

        private void ApplyLanguage()
        {
            Lang.ApplyTo(this);
            if (btnLang != null) btnLang.Text = Lang.English ? "فارسی" : "English";
            if (lblStatus != null) lblStatus.Text = Lang.Switch(lblStatus.Text);
            if (rtbHelp != null) rtbHelp.Text = HelpText;
            if (cmbLogFilter != null && cmbLogFilter.Items.Count > 0)
            {
                int idx = cmbLogFilter.SelectedIndex;
                cmbLogFilter.Items[0] = Lang.T("همه");
                cmbLogFilter.SelectedIndex = idx < 0 ? 0 : idx;
            }
            // متن راهنمای کادر SQL فقط وقتی دست نخورده است عوض می‌شود
            if (txtSql != null && (txtSql.Text.StartsWith("-- کد EXEC را") || txtSql.Text.StartsWith("-- Paste the EXEC")))
                txtSql.Text = SqlPlaceholder();
        }

        private string SqlPlaceholder()
        {
            return Lang.T("-- کد EXEC را با پارامترهایش اینجا پیست کن، مثال:") + Environment.NewLine +
                   "-- EXEC dbo.MyProc @Id = 123, @Name = N'...', @FromDate = '2026-01-01'" + Environment.NewLine +
                   Lang.T("-- بعد یا «خواندن EXEC و پر کردن پارامترها» را بزن تا جدول بالا پر شود،") + Environment.NewLine +
                   Lang.T("-- یا «دیباگ همین EXEC» را بزن تا دقیقاً همان کد اجرا و دیباگ شود.");
        }

        // ---------- کمک‌های رابط ----------
        private void ApplySplitterDistances()
        {
            if (_splittersApplied) return;
            _splittersApplied = true;
            try
            {
                if (_mainSplit != null && _mainSplit.Width > 500)
                {
                    _mainSplit.Panel1MinSize = 200;
                    _mainSplit.Panel2MinSize = 400;
                    _mainSplit.SplitterDistance = Math.Min(300, _mainSplit.Width / 4);
                }
                if (_codeSplit != null && _codeSplit.Width > 500)
                {
                    _codeSplit.Panel1MinSize = 300;
                    _codeSplit.Panel2MinSize = 200;
                    _codeSplit.SplitterDistance = _codeSplit.Width * 65 / 100;
                }
                if (_traceSplit != null && _traceSplit.Width > 500)
                {
                    _traceSplit.Panel1MinSize = 250;
                    _traceSplit.Panel2MinSize = 200;
                    _traceSplit.SplitterDistance = _traceSplit.Width * 55 / 100;
                }
            }
            catch (Exception ex)
            {
                AppLog.Warn("App", Lang.T("تنظیم فاصله جداکننده‌ها نشد (برنامه با اندازه پیش‌فرض ادامه می‌دهد): ") + ex.Message);
            }
        }

        private void SetStatus(string s)
        {
            if (InvokeRequired) { BeginInvoke(new Action<string>(SetStatus), s); return; }
            lblStatus.Text = s;
        }

        private void LogUi(string level, string line)
        {
            if (rtbLog == null) return;
            if (InvokeRequired) { BeginInvoke(new Action<string, string>(LogUi), level, line); return; }
            string filter = cmbLogFilter.SelectedItem == null ? Lang.T("همه") : cmbLogFilter.SelectedItem.ToString();
            if (filter != Lang.T("همه") && level != filter) return;
            Color c = Color.FromArgb(209, 213, 219);
            if (level == "ERROR") c = Color.FromArgb(248, 113, 113);
            else if (level == "WARN") c = Color.FromArgb(251, 191, 36);
            else if (level == "DEBUG") c = Color.FromArgb(156, 163, 175);
            else if (level == "INFO") c = Color.FromArgb(147, 197, 253);
            rtbLog.SelectionStart = rtbLog.TextLength;
            rtbLog.SelectionColor = c;
            rtbLog.AppendText(line + Environment.NewLine);
            rtbLog.ScrollToCaret();
        }

        private void OnAppLog(string level, string line) { LogUi(level, line); }
    }
}
