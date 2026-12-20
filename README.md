# SqlProcDebugger

A portable Windows desktop tool for debugging deeply nested SQL Server stored
procedures. It shows exactly which procedure an error comes from, opens that
procedure's code at the exact error line, and traces the whole call chain —
without installing anything and without any third-party dependency.

The user interface is bilingual — Persian (Farsi) and English — switchable
any time with the language button in the top bar; the choice is remembered
next to the exe (`language.settings`). The code is plain C# / WinForms
targeting .NET Framework, so it runs on any modern Windows as a single `.exe`.

![Platform](https://img.shields.io/badge/platform-Windows-blue)
![.NET Framework](https://img.shields.io/badge/.NET%20Framework-4.x-purple)
![SQL Server](https://img.shields.io/badge/SQL%20Server-2012%2B-red)
![License](https://img.shields.io/badge/license-MIT-green)

## Why

In codebases where stored procedures call procedures that call procedures,
an error message alone rarely tells you where it was raised — especially when
`TRY/CATCH` blocks rethrow a generic message or set an error-message ID in an
`OUTPUT` parameter. SqlProcDebugger was built for exactly that situation.

## Features

### Execute and catch everything
- Connect by server address, port, database, username and password
  (SQL authentication or Windows authentication, optional encryption).
- Browse and search all stored procedures in the database; parameters are
  loaded with their real types, `OUTPUT` flags and defaults into an editable
  grid. Empty value + has-default means "use the default".
- Or paste an existing `EXEC` statement with its parameters and either fill
  the grid from it or debug it exactly as written. Named and positional
  arguments, `NULL`, `OUTPUT`, `DECLARE`-set variables, schema-less procedure
  names and `''` as a real empty-string value are all understood. Common
  shorthand forms (for example `DECLARE @ErrorId 148` and
  `@ErrorId 148 OUTPUT`) are normalised to valid T-SQL before execution.
- Captures **all** errors (not just the first) with message number, severity,
  state, **procedure name and line number**, plus `PRINT` messages, result
  sets, `OUTPUT` parameter values (including their initial value), the
  `RETURN` value, rows affected, duration and SPID. A Stop button cancels a
  running execution; the timeout is configurable (0 = unlimited).

### Find the exact error location
- Opens the error procedure's code with line numbers and highlights **only
  the error that was actually hit**: the exact line reported by SQL Server in
  red, and — if that same message is `SET` in the code — only that line in
  yellow. Other `RAISERROR`s in the procedure are not highlighted.
- Search an error message text **or a numeric error-message ID** (for example
  `827`) across the code of every module in the database. Numeric IDs are
  matched with numeric boundaries (`827` matches, `8270` and `1827` do not),
  locations where the ID is assigned are listed first, and `sys.messages` is
  searched as well. Double-clicking a hit opens that procedure at that line.
- Static call path: the `EXEC` chain from the root procedure down to the
  procedure that raised the error.
- Live tracing during execution by polling `sys.dm_exec_requests` (current
  procedure/statement, wait type, blocking SPID).
- Optional Extended Events tracing (`module_start`/`module_end`,
  `sp_statement_starting`, `error_reported`, filtered to the run's SPID)
  building the real call tree. The session is created and dropped by the app;
  if the login lacks permission, execution continues without it.
- Full error report export (connection without password, parameters, errors,
  `PRINT`s, live trace, ±15 lines of code around the error) to a file and the
  clipboard.

### Tables of a procedure and all its nested procedures
- Given a procedure, lists every table/view it uses **and** every table used
  by all nested sub-procedures (and functions) inside it, up to a configurable
  depth.
- Hierarchical tree (procedure → its tables with operation type
  `SELECT`/`INSERT`/`UPDATE`/`DELETE`/`MERGE` → sub-procedures → …) plus a
  deduplicated flat list showing each table's operations and which procedures
  use it. Temporary tables (`#Temp`) are included and marked.
- Sources are combined: SQL Server's own dependency data
  (`sys.dm_sql_referenced_entities`) and static analysis of the code text, so
  temp tables and code-only references are not missed.
- Copy the table list or save a full report; double-click a procedure in the
  tree to open its code.

### Professional logging
- In-app log tab with level filter, plus daily `Logs\debugger-YYYY-MM-DD.log`
  and structured `.jsonl` files next to the executable.
- Every run has a short run ID; connection, parameters (sensitive values
  masked), `PRINT`s, all errors, trace steps and duration are logged.
- Global crash handlers log stack traces and show a dialog — the program never
  dies silently.

## Requirements

- Windows with .NET Framework 4.x (preinstalled on Windows 10/11 and recent
  Windows Server). No installation, no NuGet packages, no downloads.
- Network access to the SQL Server instance.
- Permissions:
  - Normal database access to execute procedures.
  - `VIEW DEFINITION` to see procedure code, search module text and analyse
    tables.
  - `ALTER ANY EVENT SESSION` only for the optional Extended Events tracing.

> **Warning:** executed procedures really run. If a procedure inserts, updates
> or deletes data, debugging it will change real data. Use a test database or
> wrap risky calls yourself.

## Usage

1. Run `SqlProcDebugger.exe`.
2. Enter server, port, database, username and password, then click
   **Test connection**. Databases and procedures are listed automatically.
3. Either double-click a procedure and fill its parameters, or paste an
   `EXEC ...` statement and use the parse/debug buttons under the SQL box.
4. Run it. If an error occurs, use the buttons in the error panel to open the
   exact error location, search the message/ID everywhere, or view the call
   path.
5. Use the **Tables** tab to see every table used by a procedure and all of
   its nested procedures.

Connection settings are remembered locally. The password is only stored if you
explicitly choose to save it, encrypted with Windows DPAPI for your user
account; it is never written to logs or reports.

## Building from source

No SDK or Visual Studio is required. On Windows, run:

```bat
build.bat
```

It compiles `src\*.cs` with the .NET Framework C# compiler (`csc.exe`) that
ships with Windows and produces `SqlProcDebugger.exe`.

## Project structure

```
src/
  Program.cs        Entry point, logging, settings, DPAPI password storage
  MainForm.cs       WinForms user interface (Persian / English)
  Lang.cs           UI language table (Persian -> English) + switching
  MainForm.Logic.cs Connection, execution, tracing, search, tables analysis
  ExecParser.cs     EXEC statement parser + table extractor
build.bat           One-click build with Windows' built-in csc.exe
README-fa.txt       Persian user guide
```

## Security notes

- The app connects only to the SQL Server you specify. It sends nothing
  anywhere else.
- It changes nothing on the database except its own Extended Events session
  when you enable that option (created and dropped by the app).
- Passwords are entered locally, never logged, and only stored DPAPI-encrypted
  on your own machine if you ask for it.
- Do not commit `Logs\`, `Reports\` or your settings file to source control —
  the included `.gitignore` already excludes them.

## Limitations

- Static table/call analysis cannot see through fully dynamic SQL
  (`sp_executesql` with built-up strings); such calls are flagged in the UI.
- If a `CATCH` block rethrows a new generic message without
  `ERROR_PROCEDURE()`/`ERROR_LINE()`, SQL Server itself no longer knows the
  origin; use the message/ID search and the call path in that case. The
  built-in help tab shows the recommended `CATCH` pattern (`THROW;`).

## License

MIT — see [LICENSE](LICENSE).

---

## خلاصه فارسی

**SqlProcDebugger** یک برنامهٔ ویندوزی بدون نیاز به نصب برای دیباگ
پروسیجرهای تو در توی SQL Server است. با آدرس سرور و یوزر/پسورد وصل می‌شود،
پروسیجر یا متن `EXEC` آماده را اجرا می‌کند، همهٔ خطاها را با نام پروسیجر و
شمارهٔ خط می‌گیرد، کد همان پروسیجر را دقیقاً روی خط خطا باز می‌کند و فقط
همان ارور مسیجی را که واقعاً برخورد کرده نشان می‌دهد. جستجوی متن خطا یا
آیدی عددی ارور مسیج (مثل 827) در کد همهٔ پروسیجرها و `sys.messages`، مسیر
فراخوانی، ردیابی زنده و Extended Events، لیست همهٔ جدول‌های پروسیجر و
زیرپروسیجرهایش، لاگ حرفه‌ای روزانه و گزارش کامل خطا از امکانات آن است.
راهنمای کامل فارسی در فایل `README-fa.txt` است.
