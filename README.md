# RoomKaroo

RoomKaroo is an ASP.NET Core MVC project for finding hostels and roommates in Lahore. It uses .NET 9, SQL Server LocalDB, ASP.NET Core Identity, Dapper and SignalR.

## Run locally

1. Open `RoomIQ.sln` in Visual Studio with the ASP.NET and web development workload and LocalDB installed.
2. For a new development database, open **Manage User Secrets** on the RoomIQ project. Set `Admin:Password` to a unique local password before the first run. Use a secret provider for deployed environments. Keep credentials out of Git.
3. Select the HTTPS launch profile and run the project. Startup applies Identity migrations and initializes the application tables. Back up existing databases first.

The first startup with a configured password creates one administrator at `admin@roomkaroo.local` if no administrator exists. Changing the configuration later does not reset that account. Registration is limited to students and owners.

## Review a submission

- Owners submit hostels from **List a hostel**. Students submit ads from **Roommates**.
- An administrator opens **Review dashboard**, filters by post type and checks the **Pending** tab. Open a hostel to inspect its photos and details. A denial can include a reason.
- Approval makes the post visible. **Live** allows unpublishing. **Denied** allows reconsideration. Editing a hostel returns it to review. Existing listings and ads keep their published status on the first upgrade.
- Authors receive decisions in the notification bell. Only participants can open chat history. An ad without a linked account cannot receive messages.

## Tests

See [browser test instructions](tests/README.md). The tests create a disposable LocalDB database with separate credentials.
