// SqlProcDebugger - UI language (Persian / English)
// Every Persian UI string in the code is wrapped in Lang.T(...); when English
// is selected, T returns the translation from the table below. The choice is
// saved in language.settings next to the exe. C# 5 compatible.
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;

namespace SqlProcDebugger
{
    internal static class Lang
    {
        public static bool English;

        private static string SettingsPath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "language.settings"); }
        }

        public static void Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                    English = File.ReadAllText(SettingsPath).Trim().Equals("en", StringComparison.OrdinalIgnoreCase);
            }
            catch { English = false; }
        }

        public static void Save()
        {
            try { File.WriteAllText(SettingsPath, English ? "en" : "fa"); }
            catch { /* language choice is a preference, never crash for it */ }
        }

        public static string T(string fa)
        {
            if (!English || fa == null) return fa;
            string en;
            return En.TryGetValue(fa, out en) ? en : fa;
        }

        // Translate one already-displayed string to the current language.
        public static string Switch(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            string mapped;
            if (English && En.TryGetValue(s, out mapped)) return mapped;
            if (!English && Fa.TryGetValue(s, out mapped)) return mapped;
            return s;
        }

        // Translate already-built controls in place (static labels, buttons,
        // tab pages, group boxes, grid headers). Dynamic content (results,
        // logs, tree items) is produced in the selected language from then on.
        public static void ApplyTo(Control root)
        {
            if (root == null) return;
            string text = root.Text;
            if (!string.IsNullOrEmpty(text))
            {
                string mapped;
                if (English && En.TryGetValue(text, out mapped)) root.Text = mapped;
                else if (!English && Fa.TryGetValue(text, out mapped)) root.Text = mapped;
            }
            DataGridView grid = root as DataGridView;
            if (grid != null)
            {
                foreach (DataGridViewColumn col in grid.Columns)
                {
                    string mapped;
                    if (English && En.TryGetValue(col.HeaderText, out mapped)) col.HeaderText = mapped;
                    else if (!English && Fa.TryGetValue(col.HeaderText, out mapped)) col.HeaderText = mapped;
                }
            }
            foreach (Control child in root.Controls) ApplyTo(child);
        }

        private static readonly Dictionary<string, string> En = BuildEn();
        private static readonly Dictionary<string, string> Fa = BuildFa();

        private static Dictionary<string, string> BuildFa()
        {
            Dictionary<string, string> d = new Dictionary<string, string>();
            foreach (KeyValuePair<string, string> kv in En)
                if (!d.ContainsKey(kv.Value)) d[kv.Value] = kv.Key;
            return d;
        }

        private static Dictionary<string, string> BuildEn()
        {
            Dictionary<string, string> d = new Dictionary<string, string>();
            d["خطای پیش‌بینی‌نشده در رابط کاربری: "] = "Unexpected UI error: ";
            d["خطای پیش‌بینی‌نشده:\r\n\r\n"] = "Unexpected error:\r\n\r\n";
            d["\r\n\r\nجزئیات کامل در پوشه Logs کنار برنامه ثبت شد."] = "\r\n\r\nFull details were written to the Logs folder next to the program.";
            d["خطای پیش‌بینی‌نشده: "] = "Unexpected error: ";
            d["برنامه شروع شد. نسخه 2.1 | "] = "Program started. Version 2.1 | ";
            d[" | کاربر ویندوز: "] = " | Windows user: ";
            d["پنجره اصلی ساخته شد؛ در حال نمایش..."] = "Main window created; showing...";
            d["ساختن/نمایش پنجره اصلی نشد: "] = "Could not create/show the main window: ";
            d["پنجره برنامه باز نشد:\r\n\r\n"] = "The program window did not open:\r\n\r\n";
            d["\r\n\r\nجزئیات کامل در پوشه Logs کنار برنامه ثبت شد؛ همان فایل لاگ را بفرست."] = "\r\n\r\nFull details were written to the Logs folder next to the program; send that log file.";
            d["برنامه بسته شد."] = "Program closed.";
            d["خواندن تنظیمات ذخیره‌شده نشد: "] = "Could not read saved settings: ";
            d["دیباگر پروسیجر SQL Server  —  SqlProcDebugger"] = "SQL Server Procedure Debugger  —  SqlProcDebugger";
            d["پنجره اصلی نمایش داده شد."] = "Main window shown.";
            d["آماده. اول «تست اتصال» را بزن، بعد پروسیجر را از لیست انتخاب کن."] = "Ready. First click \"Test connection\", then select a procedure from the list.";
            d["برنامه آماده است. لاگ‌ها در پوشه Logs کنار برنامه ذخیره می‌شوند."] = "The program is ready. Logs are saved in the Logs folder next to the program.";
            d["آماده"] = "Ready";
            d["سرور:"] = "Server:";
            d["پورت:"] = "Port:";
            d["دیتابیس:"] = "Database:";
            d["یوزرنیم:"] = "Username:";
            d["پسورد:"] = "Password:";
            d["تست اتصال"] = "Test connection";
            d["ذخیره اتصال"] = "Save connection";
            d["احراز هویت ویندوز"] = "Windows authentication";
            d["ذخیره پسورد (رمزنگاری‌شده با DPAPI همین ویندوز)"] = "Save password (encrypted with this Windows DPAPI)";
            d["هنوز متصل نشده"] = "Not connected yet";
            d["پروسیجرهای دیتابیس (دابل‌کلیک = بارگذاری)"] = "Database procedures (double-click = load)";
            d["بارگذاری لیست"] = "Load list";
            d["لیست خالی است؛ اول تست اتصال بزن."] = "The list is empty; test the connection first.";
            d["اجرا و خطا"] = "Run & error";
            d["پروسیجر انتخاب نشده"] = "No procedure selected";
            d["اجرای پروسیجر با پارامترهای جدول"] = "Run procedure with table parameters";
            d["اجرای SQL دستی (مثل SSMS)"] = "Run manual SQL (like SSMS)";
            d["پارامتر"] = "Parameter";
            d["نوع"] = "Type";
            d["مقدار (خالی + پیش‌فرض دارد = استفاده از پیش‌فرض)"] = "Value (empty + has default = use the default)";
            d["کد EXEC با پارامترها / SQL دستی"] = "EXEC code with parameters / manual SQL";
            d["-- کد EXEC را با پارامترهایش اینجا پیست کن، مثال:"] = "-- Paste the EXEC code with its parameters here, e.g.:";
            d["-- بعد یا «خواندن EXEC و پر کردن پارامترها» را بزن تا جدول بالا پر شود،"] = "-- Then either click \"Read EXEC and fill parameters\" to fill the table above,";
            d["-- یا «دیباگ همین EXEC» را بزن تا دقیقاً همان کد اجرا و دیباگ شود."] = "-- or click \"Debug this EXEC\" to run and debug exactly this code.";
            d["خواندن EXEC و پر کردن پارامترها"] = "Read EXEC and fill parameters";
            d["▶ دیباگ همین EXEC (اجرا دقیقاً با همین کد)"] = "▶ Debug this EXEC (run exactly this code)";
            d["هر دو حالت خطا، مسیر فراخوانی، ردیابی و لاگ کامل دارند."] = "Both modes have full error, call-path, tracing and logging.";
            d["▶  اجرا  (F5)"] = "▶  Run  (F5)";
            d["توقف"] = "Stop";
            d["ساخت متن EXEC از پارامترها"] = "Build EXEC text from parameters";
            d["دریافت همه خطاها (نه فقط اولی)"] = "Capture all errors (not just the first)";
            d["ردیابی زنده حین اجرا (DMV)"] = "Live tracing during execution (DMV)";
            d["ردیابی کامل Extended Events (مجوز سرور می‌خواهد)"] = "Full Extended Events tracing (needs server permission)";
            d["ثبت مقادیر پارامترها در لاگ"] = "Log parameter values";
            d["Timeout ثانیه (0=نامحدود):"] = "Timeout seconds (0=unlimited):";
            d["خطا — از کدام پروسیجر و کدام خط آمده؟"] = "Error — which procedure and which line did it come from?";
            d["هنوز خطایی ثبت نشده."] = "No error recorded yet.";
            d["باز کردن محل دقیق خطا در کد"] = "Open the exact error location in code";
            d["جستجوی متن خطا در همه پروسیجرها"] = "Search error text in all procedures";
            d["مسیر فراخوانی تا پروسیجر خطا"] = "Call path to the error procedure";
            d["ذخیره گزارش کامل خطا"] = "Save full error report";
            d["کد پروسیجر"] = "Procedure code";
            d["نام پروسیجر:"] = "Procedure name:";
            d["نمایش کد"] = "Show code";
            d["جستجو در کد:"] = "Search in code:";
            d["بعدی"] = "Next";
            d["کپی کد بدون شماره خط"] = "Copy code without line numbers";
            d["-- کد پروسیجر اینجا با شماره خط نمایش داده می‌شود. فقط خطای واقعیِ برخوردکرده قرمز می‌شود، نه همه RAISERRORهای کد."] = "-- Procedure code is shown here with line numbers. Only the real error that was hit turns red, not every RAISERROR in the code.";
            d["فراخوانی‌های داخل این کد (دابل‌کلیک = باز کردن)"] = "Calls inside this code (double-click = open)";
            d["محل خطای برخوردکرده (دابل‌کلیک = رفتن به خط)"] = "Hit error locations (double-click = go to line)";
            d["جدول‌های پروسیجر"] = "Procedure tables";
            d["پیدا کردن همه جدول‌ها (با زیرپروسیجرها)"] = "Find all tables (with sub-procedures)";
            d["عمق زیرپروسیجر:"] = "Sub-procedure depth:";
            d["کپی لیست جدول‌ها"] = "Copy table list";
            d["ذخیره گزارش جدول‌ها"] = "Save table report";
            d["جدول / ویو"] = "Table / view";
            d["عملیات"] = "Operation";
            d["در کدام پروسیجرها"] = "In which procedures";
            d["نام پروسیجر را بده تا همه جدول‌های خودش و زیرپروسیجرهای تو در تویش را نشان بدهم. دابل‌کلیک روی پروسیجر در درخت، کدش را باز می‌کند."] = "Give a procedure name and I will show all tables of it and its nested sub-procedures. Double-clicking a procedure in the tree opens its code.";
            d["نتیجه"] = "Result";
            d["پارامترهای OUTPUT و مقدار بازگشتی (RETURN)"] = "OUTPUT parameters and return value (RETURN)";
            d["ردیابی و مسیر فراخوانی"] = "Tracing and call path";
            d["اینجا مسیر فراخوانی (از پروسیجر اصلی تا پروسیجر خطا) و رویدادهای ردیابی زنده / Extended Events نمایش داده می‌شود.\r\nدابل‌کلیک روی هر گره، کد همان پروسیجر را باز می‌کند."] = "Here the call path (from the main procedure to the error procedure) and live / Extended Events tracing events are shown.\r\nDouble-clicking any node opens that procedure's code.";
            d["جستجوی متن خطا"] = "Search error text";
            d["متن خطا یا آیدی ارور مسیج (مثل 827):"] = "Error text or error message ID (e.g. 827):";
            d["جستجو در کد همه پروسیجرها"] = "Search in all procedures' code";
            d["دابل‌کلیک روی هر نتیجه، کد همان پروسیجر را دقیقاً روی همان خط باز می‌کند. این جستجو حتی وقتی خطا در CATCH دوباره پرتاب شده و پروسیجر اصلی گم شده هم محل SET کردن پیام را پیدا می‌کند."] = "Double-clicking any result opens that procedure's code exactly on that line. This search finds where the message was SET even when the error was rethrown in CATCH and the original procedure was lost.";
            d["لاگ"] = "Log";
            d["فیلتر:"] = "Filter:";
            d["همه"] = "All";
            d["باز کردن پوشه لاگ"] = "Open log folder";
            d["کپی لاگ"] = "Copy log";
            d["پاک کردن نمایش"] = "Clear view";
            d["لاگ کامل در فایل‌های .log و .jsonl داخل پوشه Logs کنار برنامه هم ذخیره می‌شود (پسورد هرگز در لاگ نمی‌آید)."] = "The full log is also saved in .log and .jsonl files in the Logs folder next to the program (the password never goes into the log).";
            d["راهنما"] = "Help";
            d["روش کار با دیباگر پروسیجر\n=========================\n\n۱) بالای صفحه آدرس سرور، پورت، دیتابیس، یوزرنیم و پسورد را وارد کن و «تست اتصال» را بزن.\n   پسورد فقط داخل همین برنامه و روی همین ویندوز می‌ماند؛ در لاگ نوشته نمی‌شود و اگر «ذخیره پسورد» را بزنی با DPAPI ویندوز رمزنگاری می‌شود.\n\n۲) از لیست سمت چپ پروسیجر اصلی را دابل‌کلیک کن تا پارامترهایش در جدول بیاید. مقدارها را وارد کن و F5 (اجرا) را بزن.\n   یا حالت «SQL دستی» را انتخاب کن و مستقیم EXEC ... بنویس، دقیقاً مثل SSMS.\n\n۳) اگر خطا بیاید، در کادر قرمز می‌بینی خطا از کدام پروسیجر و کدام خط آمده (Msg / Severity / State / Procedure / Line).\n   - «باز کردن محل دقیق خطا در کد»: کد همان پروسیجر باز می‌شود و فقط خطای واقعیِ برخوردکرده قرمز می‌شود (خطی که متن همان پیام در آن SET شده زرد می‌شود)؛ بقیه RAISERRORهای کد نشان داده نمی‌شوند.\n   - «جستجوی متن خطا در همه پروسیجرها»: اگر پیام خطا در یک پروسیجر داخلی SET شده ولی در پروسیجر بیرونی دوباره پرتاب شده باشد، این جستجو دقیقاً همان خط SET / RAISERROR را پیدا می‌کند.\n   - «مسیر فراخوانی تا پروسیجر خطا»: زنجیره EXECها از پروسیجر اصلی تا پروسیجر خطا را در تب ردیابی نشان می‌دهد.\n   - «ذخیره گزارش کامل خطا»: یک فایل متنی شامل اتصال، پارامترها، خطاها، مسیر فراخوانی و چند خط کد اطراف خطا می‌سازد که می‌توانی برای بررسی بفرستی.\n\nردیابی حین اجرا\n---------------\n- «ردیابی زنده (DMV)»: حین اجرا هر ۱۰۰ میلی‌ثانیه از sys.dm_exec_requests می‌خواند الان داخل کدام پروسیجر و کدام دستور هستیم و در لاگ و تب ردیابی ثبت می‌کند. مجوز خاصی نمی‌خواهد (سشن خودت است) ولی اگر پروسیجر خیلی سریع تمام شود ممکن است بعضی قدم‌ها دیده نشوند.\n- «Extended Events»: ردیابی کامل و دقیق ورود/خروج هر پروسیجر تو در تو و هر دستور و هر خطا، با درخت فراخوانی. این یکی مجوز ALTER ANY EVENT SESSION روی سرور می‌خواهد؛ اگر یوزرت آن مجوز را نداشته باشد برنامه خطای مجوز را در لاگ می‌نویسد و اجرا را بدون ردیابی ادامه می‌دهد (چیزی خراب نمی‌شود).\n\nنکته خیلی مهم درباره پروسیجرهای تو در تو\n----------------------------------------\nاگر پروسیجر داخلی خطا بدهد ولی پروسیجر بیرونی آن را در BEGIN CATCH بگیرد و با RAISERROR یک پیام جدید بسازد،\nSQL Server دیگر نمی‌گوید خطای اصلی از کجا آمده؛ فقط پروسیجر بیرونی دیده می‌شود.\nدر این حالت «جستجوی متن خطا» راه نجات است، چون متن پیام را در کد همه پروسیجرها پیدا می‌کند.\n\nبرای اینکه از این به بعد منشأ خطا هیچ‌وقت گم نشود، در CATCHها این الگو را استفاده کن:\n\nBEGIN CATCH\n    DECLARE @msg nvarchar(4000) = ERROR_MESSAGE();\n    DECLARE @proc nvarchar(200) = ERROR_PROCEDURE();\n    DECLARE @line int = ERROR_LINE();\n    DECLARE @num int = ERROR_NUMBER();\n    -- یا ساده‌تر: THROW;  (همان خطای اصلی با همان پروسیجر و خط دوباره پرتاب می‌شود)\n    RAISERROR(N'خطا در %s خط %d (Msg %d): %s', 16, 1, @proc, @line, @num, @msg);\nEND CATCH\n\nبهترین حالت THROW; بدون آرگومان است، چون Procedure و Line اصلی را حفظ می‌کند و این برنامه مستقیم روی همان خط می‌رود.\n\nمجوزهای لازم\n------------\n- اجرا و دیدن کد پروسیجرها: دسترسی به دیتابیس + VIEW DEFINITION (اگر کد پروسیجر دیده نشد، همین مجوز کم است).\n- ردیابی زنده DMV: معمولاً بدون مجوز اضافه برای سشن خودت کار می‌کند.\n- Extended Events: مجوز ALTER ANY EVENT SESSION.\n- برنامه هیچ تغییری روی دیتابیس نمی‌دهد، مگر سشن Extended Events که خودش می‌سازد و بعد از اجرا پاکش می‌کند (فقط وقتی آن گزینه را روشن کنی).\n"] = "How to use the procedure debugger\n=========================\n\n1) At the top of the page enter the server address, port, database, username and password, then click \"Test connection\".\n   The password stays only inside this program and on this Windows; it is not written to the log, and if you check \"Save password\" it is encrypted with Windows DPAPI.\n\n2) Double-click the main procedure in the left list so its parameters appear in the table. Enter the values and press F5 (Run).\n   Or select \"Manual SQL\" mode and write EXEC ... directly, exactly like SSMS.\n\n3) If an error occurs, the red box shows which procedure and which line the error came from (Msg / Severity / State / Procedure / Line).\n   - \"Open the exact error location in code\": that procedure's code opens and only the real error that was hit turns red (the line where that message text was SET turns yellow); the other RAISERRORs in the code are not marked.\n   - \"Search error text in all procedures\": if the error message was SET in an inner procedure but rethrown in the outer one, this search finds exactly that SET / RAISERROR line.\n   - \"Call path to the error procedure\": shows the EXEC chain from the main procedure to the error procedure in the Tracing tab.\n   - \"Save full error report\": creates a text file with the connection, parameters, errors, call path and a few code lines around the error, which you can send for review.\n\nTracing during execution\n---------------\n- \"Live tracing (DMV)\": during execution it reads sys.dm_exec_requests every 100 ms to see which procedure and statement we are in, and records it in the log and the Tracing tab. It needs no special permission (it is your own session), but if the procedure finishes very fast some steps may not be seen.\n- \"Extended Events\": complete, exact tracing of entry/exit of every nested procedure, every statement and every error, with a call tree. This one needs ALTER ANY EVENT SESSION permission on the server; if your user lacks that permission the program writes the permission error to the log and continues the run without tracing (nothing breaks).\n\nVery important note about nested procedures\n----------------------------------------\nIf an inner procedure errors but the outer procedure catches it in BEGIN CATCH and builds a new message with RAISERROR,\nSQL Server no longer says where the original error came from; only the outer procedure is seen.\nIn that case \"Search error text\" is the rescue, because it finds the message text in the code of all procedures.\n\nSo the error origin is never lost from now on, use this pattern in CATCH blocks:\n\nBEGIN CATCH\n    DECLARE @msg nvarchar(4000) = ERROR_MESSAGE();\n    DECLARE @proc nvarchar(200) = ERROR_PROCEDURE();\n    DECLARE @line int = ERROR_LINE();\n    DECLARE @num int = ERROR_NUMBER();\n    -- or simpler: THROW;  (the same original error is rethrown with the same procedure and line)\n    RAISERROR(N'Error in %s line %d (Msg %d): %s', 16, 1, @proc, @line, @num, @msg);\nEND CATCH\n\nThe best option is THROW; with no arguments, because it preserves the original Procedure and Line and this program goes straight to that line.\n\nRequired permissions\n------------\n- Running and viewing procedure code: database access + VIEW DEFINITION (if procedure code is not visible, this permission is missing).\n- Live DMV tracing: usually works for your own session with no extra permission.\n- Extended Events: ALTER ANY EVENT SESSION permission.\n- The program makes no changes to the database, except the Extended Events session it creates itself and deletes after the run (only when you enable that option).\n";
            d["تنظیم فاصله جداکننده‌ها نشد (برنامه با اندازه پیش‌فرض ادامه می‌دهد): "] = "Could not set splitter distances (the program continues with the default size): ";
            d["تنظیمات اتصال ذخیره شد: "] = "Connection settings saved: ";
            d[" (پسورد با DPAPI رمزنگاری شد)"] = " (password encrypted with DPAPI)";
            d[" (پسورد ذخیره نشد)"] = " (password not saved)";
            d["تنظیمات اتصال ذخیره شد."] = "Connection settings saved.";
            d["ذخیره تنظیمات نشد: "] = "Could not save settings: ";
            d["ذخیره تنظیمات نشد:\r\n"] = "Could not save settings:\r\n";
            d["خطا"] = "Error";
            d["در حال اتصال به "] = "Connecting to ";
            d["تست اتصال: "] = "Connection test: ";
            d["سرور: "] = "Server: ";
            d[" | دیتابیس: "] = " | Database: ";
            d[" | لاگین: "] = " | Login: ";
            d["متصل شد ✔"] = "Connected ✔";
            d["اتصال موفق. "] = "Connection succeeded. ";
            d["اتصال موفق بود. در حال بارگذاری لیست دیتابیس‌ها و پروسیجرها..."] = "Connection succeeded. Loading the list of databases and procedures...";
            d["اتصال ناموفق ✖"] = "Connection failed ✖";
            d["اتصال ناموفق: "] = "Connection failed: ";
            d["اتصال ناموفق بود؛ جزئیات در تب لاگ است."] = "Connection failed; details are in the Log tab.";
            d["اتصال برقرار نشد:\r\n\r\n"] = "Could not connect:\r\n\r\n";
            d["\r\n\r\nاگر سرور داخل شبکه داخلی است، مطمئن شو VPN/شبکه وصل است و پورت "] = "\r\n\r\nIf the server is on an internal network, make sure the VPN/network is connected and port ";
            d[" باز است."] = " is open.";
            d["خطای اتصال"] = "Connection error";
            d[" دیتابیس روی سرور دیده شد."] = " databases were found on the server.";
            d["لیست دیتابیس‌ها خوانده نشد: "] = "Could not read the list of databases: ";
            d[" پروسیجر در دیتابیس "] = " procedures in database ";
            d[" پیدا شد."] = " found.";
            d[" پروسیجر بارگذاری شد. روی پروسیجر موردنظر دابل‌کلیک کن."] = " procedures loaded. Double-click the procedure you want.";
            d["خواندن لیست پروسیجرها نشد: "] = "Could not read the list of procedures: ";
            d["لیست پروسیجرها خوانده نشد:\r\n"] = "Could not read the list of procedures:\r\n";
            d[" از "] = " of ";
            d[" پروسیجر نمایش داده می‌شود."] = " procedures shown.";
            d["در حال خواندن پارامترهای "] = "Loading parameters of ";
            d["اسم کامل پروسیجر پیدا شد: "] = "Full procedure name found: ";
            d["پروسیجر "] = "Procedure ";
            d[" با "] = " with ";
            d[" پارامتر بارگذاری شد."] = " parameters loaded.";
            d[" آماده اجراست ("] = " is ready to run (";
            d[" پارامتر). مقدارها را وارد کن و F5 بزن."] = " parameters). Enter the values and press F5.";
            d["خواندن پارامترهای "] = "Reading parameters of ";
            d[" نشد: "] = " failed: ";
            d["پارامترهای پروسیجر خوانده نشد:\r\n"] = "Could not read procedure parameters:\r\n";
            d["خواندن EXEC نشد: "] = "Could not read EXEC: ";
            d["EXEC خوانده نشد"] = "Failed to read EXEC";
            d["EXEC خوانده شد: "] = "EXEC read: ";
            d[" پارامتر."] = " parameters.";
            d["پارامتر "] = "Parameter ";
            d[" در پروسیجر "] = " in procedure ";
            d[" وجود ندارد."] = " does not exist.";
            d["پارامتر موقعیتی اضافه: "] = "Extra positional parameter: ";
            d["مقدار متغیر "] = "Value of variable ";
            d[" برای "] = " for ";
            d[" پیدا نشد؛ خودت در جدول واردش کن."] = " not found; enter it in the grid yourself.";
            d[" پارامتر در جدول پر شد. بررسی کن و F5 بزن."] = " parameters filled in the grid. Check them and press F5.";
            d["چند نکته در EXEC"] = "A few notes on the EXEC";
            d["-- کد EXEC"] = "-- EXEC code";
            d["اول کد EXEC را با پارامترهایش در کادر SQL پیست کن. مثال:\r\n\r\n"] = "First paste the EXEC code with its parameters into the SQL box. Example:\r\n\r\n";
            d["کد EXEC خالی است"] = "EXEC code is empty";
            d["  [پیش‌فرض دارد]"] = "  [has default]";
            d["اول یک پروسیجر از لیست دابل‌کلیک کن."] = "First double-click a procedure in the list.";
            d["متن EXEC ساخته شد برای "] = "EXEC text generated for ";
            d["متن EXEC در کادر SQL ساخته شد؛ حالت «SQL دستی» فعال است."] = "EXEC text generated in the SQL box; \"Manual SQL\" mode is active.";
            d["اول از لیست سمت چپ روی پروسیجر اصلی دابل‌کلیک کن، یا حالت «SQL دستی» را انتخاب کن و EXEC بنویس."] = "First double-click the main procedure in the left list, or select \"Manual SQL\" mode and write an EXEC.";
            d["فرم کوتاه EXEC به T-SQL معتبر تبدیل شد (DECLARE بدون نوع / OUTPUT بدون مساوی)."] = "Short-form EXEC converted to valid T-SQL (DECLARE without type / OUTPUT without equals).";
            d["SQL بعد از تبدیل:"] = "SQL after conversion:";
            d["برای این پارامترها مقدار وارد نشده و پیش‌فرض هم ندارند:\r\n"] = "No value entered for these parameters and they have no default:\r\n";
            d["\r\n\r\nمقدار بده، یا اگر واقعاً NULL می‌خواهی تیک ستون NULL را بزن."] = "\r\n\r\nEnter a value, or if you really want NULL, check the NULL column.";
            d["پارامتر خالی"] = "Empty parameter";
            d["در حال اجرا..."] = "Running...";
            d["در حال اجرا: "] = "Running: ";
            d["SQL دستی"] = "Manual SQL";
            d["شروع اجرا"] = "Execution started";
            d[" | حالت="] = " | mode=";
            d["پروسیجر"] = "Procedure";
            d[" | هدف="] = " | target=";
            d[" | همه خطاها="] = " | all errors=";
            d[" | ردیابی زنده="] = " | live tracing=";
            d["(پیش‌فرض)"] = "(default)";
            d["متن SQL اجرا شده:"] = "Executed SQL text:";
            d["EXEC شناسایی شد: "] = "EXEC detected: ";
            d["(موقعیتی)"] = "(positional)";
            d["اجرای برنامه به خطای پیش‌بینی‌نشده خورد: "] = "The program hit an unexpected error: ";
            d["کاربر دکمه توقف را زد؛ دستور در حال اجرا لغو می‌شود."] = "User pressed the Stop button; the running command is being cancelled.";
            d["درخواست توقف ارسال شد..."] = "Stop request sent...";
            d["سشن اجرا باز شد. SPID="] = "Execution session opened. SPID=";
            d["نتیجه "] = "Result ";
            d[" ردیف داشت؛ فقط ۵۰۰۰ ردیف اول نمایش داده می‌شود."] = " rows; only the first 5000 rows are shown.";
            d["یک مجموعه نتیجه برگشت: "] = "A result set returned: ";
            d[" ستون، "] = " columns, ";
            d[" ردیف."] = " rows.";
            d["اجرا با خطای اتصال/برنامه متوقف شد: "] = "Execution stopped due to a connection/program error: ";
            d["پایان اجرا در "] = "Execution finished in ";
            d[" میلی‌ثانیه | خطاها: "] = " ms | errors: ";
            d[" | PRINTها: "] = " | PRINTs: ";
            d[" | مجموعه نتیجه: "] = " | result sets: ";
            d[" | ردیف‌های تحت تأثیر: "] = " | Rows affected: ";
            d["مقدار پارامتر "] = "Parameter value ";
            d[") معتبر نیست: «"] = ") is not valid: \"";
            d["ISNULL(OBJECT_SCHEMA_NAME(t.objectid, t.dbid) + '.' + OBJECT_NAME(t.objectid, t.dbid),'(SQL دستی)'), "] = "ISNULL(OBJECT_SCHEMA_NAME(t.objectid, t.dbid) + '.' + OBJECT_NAME(t.objectid, t.dbid),'(manual SQL)'), ";
            d["  [بلاک شده توسط SPID "] = "  [blocked by SPID ";
            d["ردیابی زنده متوقف شد (احتمالاً مجوز خواندن DMV نیست): "] = "Live tracing stopped (probably no permission to read DMVs): ";
            d["اتصال ردیابی زنده برقرار نشد: "] = "Live tracing connection failed: ";
            d["سشن Extended Events شروع شد: "] = "Extended Events session started: ";
            d[" (فقط برای SPID "] = " (only for SPID ";
            d["Extended Events شروع نشد؛ اجرا بدون آن ادامه پیدا می‌کند. "] = "Extended Events did not start; execution continues without it. ";
            d["علت معمول: یوزر مجوز ALTER ANY EVENT SESSION ندارد. جزئیات: "] = "Usual cause: the user does not have ALTER ANY EVENT SESSION permission. Details: ";
            d["از Extended Events داده‌ای برنگشت."] = "No data returned from Extended Events.";
            d[" رویداد Extended Events جمع شد."] = " Extended Events events collected.";
            d["خواندن رویدادهای Extended Events نشد: "] = "Could not read Extended Events events: ";
            d["تبدیل object_id به اسم پروسیجر نشد: "] = "Could not convert object_id to procedure name: ";
            d["سشن Extended Events پاک شد: "] = "Extended Events session deleted: ";
            d["پاک کردن سشن Extended Events نشد ("] = "Could not delete Extended Events session (";
            d[" — اگر لازم بود دستی در SSMS پاکش کن."] = " — delete it manually in SSMS if needed.";
            d[" ردیف)"] = " rows)";
            d["بدون نتیجه"] = "No result";
            d["این اجرا مجموعه نتیجه‌ای برنگرداند."] = "This execution returned no result set.";
            d["ردیف‌های تحت تأثیر (RecordsAffected): "] = "Rows affected (RecordsAffected): ";
            d["مدت اجرا: "] = "Execution duration: ";
            d[" میلی‌ثانیه | SPID: "] = " milliseconds | SPID: ";
            d["✔ اجرا بدون خطا تمام شد در "] = "✔ Execution completed without errors in ";
            d[" میلی‌ثانیه."] = " milliseconds.";
            d["پیام‌های PRINT:"] = "PRINT messages:";
            d["اجرا موفق بود ("] = "Execution succeeded (";
            d["ms). نتیجه در تب «نتیجه» است."] = "ms). The result is in the \"Result\" tab.";
            d["خطای اتصال/اجرا: "] = "Connection/execution error: ";
            d["— خطای "] = "— error ";
            d["◀ منشأ خطا: پروسیجر «"] = "◀ Error source: procedure \"";
            d[" خط "] = " line ";
            d[" — دکمه «باز کردن محل دقیق خطا در کد» را بزن."] = " — click the \"Open exact error location in code\" button.";
            d["◀ SQL Server پروسیجر منشأ را اعلام نکرد (احتمالاً خطا در CATCH دوباره با پیام جدید پرتاب شده). "] = "◀ SQL Server did not report the source procedure (the error was probably rethrown in CATCH with a new message). ";
            d["دکمه «جستجوی متن خطا در همه پروسیجرها» محل SET شدن پیام را پیدا می‌کند."] = "The \"Search error text in all procedures\" button finds where the message is SET.";
            d["اجرا با "] = "Execution finished with ";
            d[" خطا تمام شد ("] = " errors (";
            d["کد پروسیجر خطا ("] = "Error procedure code (";
            d[") در تب «کد پروسیجر» آماده شد"] = ") is ready in the \"Procedure Code\" tab";
            d[" و خط "] = " and line ";
            d[" قرمز شد."] = " is highlighted in red.";
            d["ردیابی کامل Extended Events ("] = "Full Extended Events trace (";
            d[" رویداد)"] = " events)";
            d["ورود به "] = "Entering ";
            d["زمان: "] = "Time: ";
            d["دستور در حال اجرا:"] = "Currently executing statement:";
            d["✖ خطا Msg "] = "✖ Error Msg ";
            d["خطای گزارش‌شده:"] = "Reported error:";
            d["درخت فراخوانی واقعی اجرا از Extended Events ساخته شد. "] = "The actual execution call tree was built from Extended Events. ";
            d["گره قرمز یعنی همان‌جا خطا رخ داده. دابل‌کلیک روی هر پروسیجر کدش را باز می‌کند."] = "A red node means the error occurred there. Double-click any procedure to open its code.";
            d["ردیابی زنده حین اجرا (DMV) — "] = "Live tracing during execution (DMV) — ";
            d[" قدم"] = " steps";
            d["ردیابی زنده قدمی ثبت نکرد (اجرا خیلی سریع تمام شده یا گزینه‌اش خاموش بوده). "] = "Live tracing recorded no steps (execution finished too quickly or the option was off). ";
            d["برای درخت دقیق فراخوانی، گزینه Extended Events را روشن کن (مجوز سرور می‌خواهد) "] = "For an exact call tree, turn on the Extended Events option (requires server permission) ";
            d["یا بعد از خطا دکمه «مسیر فراخوانی تا پروسیجر خطا» را بزن."] = "or after an error, click the \"Call path to error procedure\" button.";
            d["این قدم‌ها حین اجرا از sys.dm_exec_requests خوانده شدند؛ ترتیبشان همان ترتیب واقعی ورود به پروسیجرهای تو در تو است. "] = "These steps were read during execution from sys.dm_exec_requests; their order is the actual order of entry into nested procedures. ";
            d["برای دیدن دقیق‌تر هر دستور، Extended Events را روشن کن."] = "To see each statement in more detail, turn on Extended Events.";
            d["نام پروسیجر را وارد کن."] = "Enter the procedure name.";
            d["در حال خواندن کد "] = "Reading code ";
            d["کد "] = "Code ";
            d[" پیدا نشد یا قابل خواندن نیست (رمزنگاری‌شده یا بدون مجوز VIEW DEFINITION)."] = " was not found or is not readable (encrypted or no VIEW DEFINITION permission).";
            d["کد «"] = "Code \"";
            d["» پیدا نشد یا قابل خواندن نیست.\r\n"] = "\" was not found or is not readable.\r\n";
            d["علت‌های معمول: پروسیجر WITH ENCRYPTION ساخته شده، یا یوزرت مجوز VIEW DEFINITION ندارد، یا نام اشتباه است."] = "Usual causes: the procedure was created WITH ENCRYPTION, your user lacks VIEW DEFINITION permission, or the name is wrong.";
            d["کد پیدا نشد"] = "Code not found";
            d["خواندن کد "] = "Reading code ";
            d["خواندن کد نشد:\r\n"] = "Could not read code:\r\n";
            d["هنوز خطایی برای این پروسیجر برخورد نکرده؛ بعد از اجرا فقط محل همان خطا اینجا می‌آید."] = "No error has hit this procedure yet; after execution, only that error's location will appear here.";
            d[" خط"] = " lines";
            d[" | خط خطا: "] = " | Error line: ";
            d[" (قرمز)"] = " (red)";
            d[" | محل خطای واقعی: "] = " | Actual error location: ";
            d[" فراخوانی داخلی"] = " internal calls";
            d[" نمایش داده شد ("] = " displayed (";
            d["، خط خطا "] = ", error line ";
            d["(SQL داینامیک: sp_executesql)"] = "(dynamic SQL: sp_executesql)";
            d["» در این کد پیدا نشد."] = "\" was not found in this code.";
            d[" بدون شماره خط کپی شد."] = " copied without line numbers.";
            d["هنوز خطایی ثبت نشده؛ اول پروسیجر را اجرا کن."] = "No error recorded yet; run the procedure first.";
            d["SQL Server پروسیجر منشأ این خطا را اعلام نکرده (معمولاً چون خطا در CATCH با پیام جدید دوباره پرتاب شده).\r\n"] = "SQL Server did not report the source procedure for this error (usually because the error was rethrown in CATCH with a new message).\r\n";
            d["الان جستجوی متن خطا در همه پروسیجرها را باز می‌کنم تا محل SET شدن پیام پیدا شود."] = "Opening the error-text search across all procedures now to find where the message is SET.";
            d["منشأ اعلام نشده"] = "Source not reported";
            d["متن جستجو خیلی کوتاه است."] = "Search text is too short.";
            d["در حال جستجوی متن خطا در کد همه پروسیجرها..."] = "Searching error text in the code of all procedures...";
            d["هیچ پروسیجری این متن را در کدش ندارد (ممکن است پیام با متغیر/چند تکه ساخته شده باشد؛ تکه کوتاه‌تری را امتحان کن)."] = "No procedure contains this text in its code (the message may be built with variables/in pieces; try a shorter fragment).";
            d[" محل پیدا شد. روی هر کدام دابل‌کلیک کن تا کدش روی همان خط باز شود."] = " locations found. Double-click any of them to open its code at that line.";
            d["جستجوی «"] = "Search \"";
            d[" نتیجه."] = " results.";
            d["جستجو در پروسیجرها نشد: "] = "Search in procedures failed: ";
            d["جستجو نشد:\r\n"] = "Search failed:\r\n";
            d["آیدی "] = "ID ";
            d[" در sys.messages پیدا شد."] = " was found in sys.messages.";
            d["خواندن sys.messages نشد: "] = "Could not read sys.messages: ";
            d["کاندید جستجو: «"] = "Search candidate: \"";
            d[" نتیجه"] = " results";
            d["این آیدی در sys.messages تعریف شده:\r\n\r\n"] = "This ID is defined in sys.messages:\r\n\r\n";
            d["اول باید خطایی با پروسیجر مشخص ثبت شده باشد.\r\n"] = "An error with a specified procedure must be recorded first.\r\n";
            d["اگر پروسیجر منشأ اعلام نشده، از «جستجوی متن خطا» استفاده کن."] = "If the source procedure is not reported, use \"Search error text\".";
            d["مسیر فراخوانی"] = "Call path";
            d["پروسیجر اصلی مشخص نیست."] = "The main procedure is not specified.";
            d["در حال پیدا کردن مسیر فراخوانی از "] = "Finding the call path from ";
            d[" تا "] = " to ";
            d["   ← خطا در خط "] = "   ← error on line ";
            d["این پروسیجر، پروسیجر بعدی زنجیره را EXEC می‌کند. دابل‌کلیک = نمایش کد"] = "This procedure EXECs the next procedure in the chain. Double-click = show code";
            d["مسیر فراخوانی پیدا شد:\r\n"] = "Call path found:\r\n";
            d["\r\n  ← EXEC می‌کند\r\n"] = "\r\n  ← EXECs\r\n";
            d["\r\n\r\nیعنی خطا از عمیق‌ترین پروسیجر این زنجیره آمده. روی هر گره دابل‌کلیک کن تا کدش باز شود."] = "\r\n\r\nThat means the error came from the deepest procedure in this chain. Double-click any node to open its code.";
            d["مسیر: "] = "Path: ";
            d["مسیر فراخوانی پیدا شد: "] = "Call path found: ";
            d["مسیر مستقیمی از "] = "A direct path from ";
            d[" در کدها پیدا نشد"] = " was not found in the code";
            d["در کد پروسیجرها زنجیره EXEC مستقیمی از «"] = "In the procedure code, no direct EXEC chain from \"";
            d["» تا «"] = "\" to \"";
            d["» پیدا نشد.\r\n\r\n"] = "\" was found.\r\n\r\n";
            d["علت‌های معمول:\r\n"] = "Common causes:\r\n";
            d["• فراخوانی با SQL داینامیک (sp_executesql) انجام می‌شود؛\r\n"] = "• The call is made with dynamic SQL (sp_executesql);\r\n";
            d["• پروسیجر خطا از داخل تریگر صدا زده می‌شود؛\r\n"] = "• The error procedure is called from inside a trigger;\r\n";
            d["• نام پروسیجر با متغیر ساخته می‌شود.\r\n\r\n"] = "• The procedure name is built with a variable.\r\n\r\n";
            d["در این حالت «ردیابی زنده» و مخصوصاً «Extended Events» مسیر واقعی اجرا را نشان می‌دهند؛ "] = "In this case, \"Live tracing\" and especially \"Extended Events\" show the real execution path; ";
            d["گزینه Extended Events را روشن کن و دوباره اجرا کن."] = "turn on the Extended Events option and run again.";
            d[" پیدا نشد."] = " not found.";
            d["مسیر مستقیم پیدا نشد؛ توضیح در تب ردیابی است."] = "No direct path found; the explanation is in the Tracing tab.";
            d["پیدا کردن مسیر فراخوانی نشد: "] = "Finding the call path failed: ";
            d["پیدا کردن مسیر نشد:\r\n"] = "Finding the path failed:\r\n";
            d["پیدا کردن اسم کامل "] = "Finding the full name of ";
            d["در حال پیدا کردن جدول‌های "] = "Finding tables of ";
            d[" و زیرپروسیجرهایش..."] = " and its sub-procedures...";
            d["شروع پیدا کردن جدول‌ها: "] = "Started finding tables: ";
            d[" | عمق="] = " | depth=";
            d["تمام شد: "] = "Done: ";
            d[" پروسیجر بررسی شد، "] = " procedures checked, ";
            d[" جدول/ویوی یکتا پیدا شد."] = " unique tables/views found.";
            d[" جدول یکتا در "] = " unique tables in ";
            d[" پروسیجر پیدا شد."] = " procedures found.";
            d["پیدا کردن جدول‌ها نشد: "] = "Finding tables failed: ";
            d["پیدا کردن جدول‌ها نشد:\r\n"] = "Finding tables failed:\r\n";
            d[" خوانده نشد: "] = " could not be read: ";
            d["جدول"] = "Table";
            d["ویو"] = "View";
            d["سینونیم"] = "Synonym";
            d["وابستگی‌های رسمی "] = "Official dependencies of ";
            d[" خوانده نشد؛ فقط از روی کد ادامه می‌دهم: "] = " could not be read; continuing from code only: ";
            d["جدول موقت"] = "Temp table";
            d["جدول (از کد)"] = "Table (from code)";
            d[" (عمق "] = " (depth ";
            d[" جدول، "] = " tables, ";
            d[" زیرپروسیجر"] = " sub-procedures";
            d["به سقف ۳۰۰ پروسیجر رسیدیم؛ بقیه بررسی نشدند."] = "Reached the 300-procedure cap; the rest were not checked.";
            d[" جدول/ویوی یکتا پیدا شد. سمت راست لیست کامل بدون تکرار است."] = " unique tables/views found. The full deduplicated list is on the right.";
            d[" جدول)"] = " tables)";
            d["  (قبلاً باز شده)"] = "  (already opened)";
            d["  (بررسی نشد؛ عمق یا سقف)"] = "  (not checked; depth or cap)";
            d["اول جدول‌ها را پیدا کن."] = "Find the tables first.";
            d[" اسم جدول کپی شد."] = " table names copied.";
            d["جدول‌های پروسیجر "] = "Tables of procedure ";
            d["تاریخ: "] = "Date: ";
            d[" جدول/ویوی یکتا."] = " unique tables/views.";
            d["=== لیست کامل جدول‌ها (بدون تکرار) ==="] = "=== Full list of tables (no duplicates) ===";
            d[" | در: "] = " | in: ";
            d["=== به تفکیک پروسیجر ==="] = "=== By procedure ===";
            d["    -> زیرپروسیجر: "] = "    -> sub-procedure: ";
            d["گزارش جدول‌ها ذخیره شد: "] = "Tables report saved: ";
            d["گزارش جدول‌ها ذخیره و کپی شد:\r\n"] = "Tables report saved and copied:\r\n";
            d["ذخیره گزارش جدول‌ها نشد: "] = "Saving the tables report failed: ";
            d["ذخیره گزارش نشد:\r\n"] = "Saving the report failed:\r\n";
            d["هنوز اجرایی انجام نشده."] = "No execution has been run yet.";
            d["گزارش دیباگ پروسیجر — SqlProcDebugger"] = "Procedure debug report — SqlProcDebugger";
            d["اتصال: "] = "Connection: ";
            d["  (پسورد در گزارش نیست)"] = "  (password is not in the report)";
            d["پروسیجر اصلی: "] = "Main procedure: ";
            d["دستور اجرا شده:"] = "Executed command:";
            d["پارامترها:"] = "Parameters:";
            d["=== خطاها ("] = "=== Errors (";
            d["=== PRINTها ==="] = "=== PRINTs ===";
            d["=== ردیابی زنده حین اجرا ==="] = "=== Live tracing during execution ===";
            d["=== کد اطراف خط خطا ("] = "=== Code around the error line (";
            d["(خواندن کد اطراف خطا نشد: "] = "(Could not read the code around the error: ";
            d["گزارش ذخیره شد: "] = "Report saved: ";
            d["گزارش ذخیره و کپی شد: "] = "Report saved and copied: ";
            d["گزارش کامل ذخیره شد و در کلیپ‌بورد هم کپی شد:\r\n"] = "Full report saved and also copied to the clipboard:\r\n";
            d["گزارش خطا"] = "Error report";
            d["ذخیره گزارش نشد: "] = "Saving the report failed: ";
            d["کد EXEC خالی است."] = "The EXEC code is empty.";
            d["دستور EXEC در متن پیدا نشد. مثال:\r\nEXEC dbo.MyProc @Id = 123, @Name = N'...'"] = "No EXEC command found in the text. Example:\r\nEXEC dbo.MyProc @Id = 123, @Name = N'...'";
            d["این EXEC داینامیک است (EXEC با رشته/متغیر) و پارامترهایش قابل خواندن نیست؛ "] = "This is a dynamic EXEC (EXEC with a string/variable) and its parameters cannot be read; ";
            d["با دکمه «دیباگ همین EXEC» مستقیم اجراش کن تا خطا و ردیابی‌اش گرفته شود."] = "run it directly with the \"Debug this EXEC\" button so its error and tracing are captured.";
            d["نام پروسیجر بعد از EXEC خوانده نشد."] = "The procedure name after EXEC could not be read.";
            d["زبان رابط عوض شد."] = "UI language changed.";
            return d;
        }
    }
}
