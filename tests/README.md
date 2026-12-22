# RoomIQ browser tests

Run from the repository root on Windows with .NET 9, PowerShell 7, Node.js, Chrome, SQL Server LocalDB and sqlcmd installed.

```powershell
npm ci --prefix tests
npm test --prefix tests
```

Each run builds Release, starts a loopback-only server on a free port and creates a unique LocalDB database. The runner stops its own server and removes only that database on exit. No existing credentials or sample listings are needed.

The suite exercises a guest, two students, two owners and one administrator. The administrator password is random for each test database. It checks role restrictions, hostel and roommate review decisions, resubmission, photo visibility, unpublishing, private roommate chat, listing ownership, optional photo uploads, gallery previews, custom areas, live fetch filters, heart toggles, live two-way SignalR delivery, private threads, recipient-only unread badges, notification history, confirmation dialogs, archived conversations, the neutral palette and footer placement at four widths. External images are disabled during the run.

For optional screenshots, set the ROOMIQ_SCREENSHOTS environment variable to an output directory before the run. Test accounts have fictional names and unique email addresses. The suite checks single-field duplicate email validation, separate hostels and roommate review pages, individual notification links, conversation names and owner-only previews with another live listing present.
