# RoomKaroo

RoomKaroo is an ASP.NET Core MVC project for finding hostels and roommates in Lahore. It uses .NET 9, SQL Server LocalDB, ASP.NET Core Identity, Dapper and SignalR.

## Run locally

1. Open `RoomIQ.sln` in Visual Studio with the ASP.NET and web development workload and LocalDB installed.
2. For a new development database, open **Manage User Secrets** on the RoomIQ project. Set `Admin:Password` to a unique local password before the first run. Use a secret provider for deployed environments. Keep credentials out of Git.
3. Select the HTTPS launch profile and run the project. Startup applies Identity migrations and initializes the application tables. Back up existing databases first.

The first startup with a configured password creates one administrator at `admin@roomkaroo.local` if no administrator exists. Changing the configuration later does not reset that account. Registration is limited to students and owners.

## Review a submission

- Owners submit hostels from **List a hostel**. Students submit ads from **Roommates**.
- **Dashboard** shows recent requests and a live preview. **Hostels** and **Roommate ads** have separate Pending, Live and Denied views. Open a card to inspect details. A denial can include a reason.
- Admins get a bell notification for each submission or resubmission. Opening an alert marks only that alert read. Decisions and withdrawals clear the corresponding admin alert. The queue count tracks pending work independently.
- An owner can preview only their own hostels. Guests and students see recommendations for approved hostels.
- Approval makes the post visible. **Live** allows unpublishing. **Denied** allows reconsideration. Editing a hostel returns it to review. Existing listings and ads keep their published status on the first upgrade.
- Authors receive decisions in the notification bell. Only participants can open chat history. Older roommate ads without a linked account remain in the admin-only **Unlinked** view. Their authors can post again while signed in to receive messages.

## Tests

See [browser test instructions](tests/README.md). The tests create a disposable LocalDB database with separate credentials.
