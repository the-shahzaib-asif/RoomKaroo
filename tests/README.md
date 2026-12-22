# RoomIQ browser tests

Run from the repository root on Windows with .NET 9, PowerShell 7, Node.js, Chrome, SQL Server LocalDB and sqlcmd installed.

```powershell
npm ci --prefix tests
npm test --prefix tests
```

Each run builds Release, starts a loopback-only server on a free port and creates a unique LocalDB database. The runner stops its own server and removes only that database on exit. No existing credentials or sample listings are needed.

The suite exercises a guest, two students, two owners and one administrator. The administrator password is random for each test database. It checks role restrictions, hostel and roommate review decisions, resubmission, photo visibility, unpublishing, private roommate chat, listing ownership, optional photo uploads, gallery previews, custom areas, live fetch filters, heart toggles, live two-way SignalR delivery, private threads, recipient-only unread badges, notification history, confirmation dialogs, archived conversations, the neutral palette and responsive layouts at eight widths from 320 to 1920 pixels. External images are disabled during the run.

For optional screenshots, set the ROOMIQ_SCREENSHOTS environment variable to an output directory before the run. Test accounts have fictional names and unique email addresses. The suite checks single-field duplicate email validation, separate hostels and roommate review pages, individual notification links, conversation names and owner-only previews with another live listing present.

## HTTPS and browser coverage

For a trusted localhost run, use the HTTPS setup in the [project README](../README.md) and then run the following in PowerShell 7.4 or later.

```powershell
$env:ROOMIQ_TEST_HTTPS = "1"
$env:ROOMIQ_BROWSER = "chrome"
npm test --prefix tests
$env:ROOMIQ_BROWSER = "msedge"
npm test --prefix tests
```

The runner checks the server certificate with Windows before exposing just the public certificate to the test process. Browser validation stays enabled. It also checks the Identity cookie and secure SignalR connections. The default test command uses HTTP on loopback and Chrome when these variables are unset.

The layout checks exercise the sign-in and registration states, student search and details, listing forms, admin queues, conversations, confirmation dialogs, notification panels and error pages. They check for clipping, page overflow, missing control labels, duplicate IDs, headings and footer placement. With `ROOMIQ_SCREENSHOTS` configured, the runner saves phone and desktop views for visual inspection.
