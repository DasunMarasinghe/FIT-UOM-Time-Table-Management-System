# FIT-UOM-Time-Table-Management-System
For Effective Future

## Project structure

```
.
├── backend/                      ASP.NET Core API (.NET 10) + PostgreSQL
│   ├── src/
│   │   ├── Timetable.Api/        Web API: HTTP endpoints, database, security
│   │   ├── Timetable.Application/  Scheduling logic with no database code (clashes, free slots, halls, workload)
│   │   └── Timetable.Domain/     Core timetable rules and types used by the logic above
│   ├── tests/
│   │   ├── Timetable.Api.Tests/  API tests (real PostgreSQL through Testcontainers)
│   │   └── Timetable.UnitTests/  Fast tests for Timetable.Application and Timetable.Domain
│   ├── Dockerfile                API image
│   └── docker-compose.yml        Database, Keycloak, pgAdmin and Mailpit for local development
├── frontend/                     React + TypeScript (Vite)
│   ├── src/
│   │   ├── auth/                 Sign-in state, roles and route protection
│   │   ├── components/
│   │   │   ├── common/           Reusable UI pieces used by many pages (Dialog, Field)
│   │   │   └── layout/           App shell: sidebar, header, navigation
│   │   ├── constants/            Shared limits that match the API (text lengths, counts)
│   │   ├── pages/                Screens, grouped by role or by feature (see below)
│   │   ├── routes/               All routes in one place (AppRoutes.tsx)
│   │   ├── services/             Calls to the API, one file per area
│   │   └── test/                 Test setup and helpers
│   ├── Dockerfile                Website image (nginx)
│   └── nginx.conf.template
├── keycloak/
│   ├── realm/                    The Keycloak realm: clients, password rules, lockout (loaded on first start)
│   └── themes/fit-timetable/     The sign-in page in the FIT Timetable colours
├── .github/workflows/            CI (build + tests) and CD (publish images)
├── docker-compose.yml            The whole system in Docker
└── docker-compose.prod.yml       Changes for a real server (Keycloak in production mode)
```

Inside `Timetable.Api`, every kind of file has its own folder, and inside each one there is a folder per
module (`Academic`, `Auth`, `Halls`, `Notifications`, `Student`, `Timetable`, `Users`, ...):

| Folder | What goes in it |
|---|---|
| `Controllers/<Module>/` | Endpoints: receive the request, check the role, call a service |
| `Contracts/<Module>/` | Request and response classes (DTOs) sent as JSON |
| `Validators/<Module>/` | FluentValidation rules for the requests |
| `Services/<Module>/` | The work: reading and saving data, business rules |
| `Domain/<Module>/` | Database entities (one class per table); `Domain/Identity/` has the user and the roles |
| `Data/` | `ApplicationDbContext`, table configurations (`Configurations/<Module>/`) and seed data (`Seed/`) |
| `Migrations/` | EF Core migrations, created with `dotnet ef migrations add` |
| `Common/` | Shared pieces: error responses, paging, validation filter |
| `http/` | Sample requests to try the API from VS Code or Visual Studio |

`Timetable.Api/Domain/` and the `Timetable.Domain` project are different things. `Timetable.Api/Domain/`
holds the EF Core entities that map to tables (for example `Domain/Timetable/Session.cs` is the `sessions`
table). The `Timetable.Domain` project holds plain timetable types and rules with no database code (for
example `Timetable.Domain/Timetable/Session.cs` is the shape the clash and free-slot logic works on). The
services turn entities into these types before calling `Timetable.Application`, so the scheduling logic
can be unit tested without a database.

Tests follow the same module folders. To add a feature, create the files in the same module folder in
each place, e.g. `Controllers/Reports/`, `Contracts/Reports/`, `Services/Reports/`.

In `frontend/src/pages/`, a folder is either a role or a feature:

| Folder | Screens |
|---|---|
| `auth/`, `account/`, `public/` | Sign-in and password reset, the user's own profile, pages that need no sign-in |
| `admin/`, `coordinator/`, `lecturer/`, `student/`, `hallManager/` | Dashboards and screens only that role uses |
| `academic/`, `halls/`, `exams/`, `planning/`, `reports/`, `requests/`, `notifications/` | Features shared by more than one role |
| `common/` | Pages and the timetable grid that every role shares |

Tests (`*.test.tsx`) and styles sit in the same folder as the pages they belong to.

## Run the whole system in Docker

Requirements: Docker Desktop only (no .NET or Node needed).

```bash
cp .env.example .env      # then set POSTGRES_PASSWORD, JWT_KEY, the KEYCLOAK_* secrets and the SEED_* passwords
docker compose up --build -d
```

- Website: http://localhost:8080 (nginx serves the React app and forwards `/api` to the API)
- API: http://localhost:5000, health check at http://localhost:5000/health
- Keycloak: http://localhost:8180, the sign-in page; its admin console signs in with `KEYCLOAK_ADMIN`
  and `KEYCLOAK_ADMIN_PASSWORD`
- With `API_ENVIRONMENT=Development` (the default) the sample data and the test accounts
  `admin@uom.example`, `student@uom.example`, `lecturer@uom.example` (linked to the seeded lecturer
  Dr. Kasun Wijesinghe) and `hallmanager@uom.example` (manager of the two sample buildings) are
  created, in this database and in Keycloak, using the `SEED_*` passwords from `.env`.
- Development also fills every sample batch with students up to its size ("Student 001",
  `student001.it24@student.example`, ...), each with a made-up index number such as `244001A`, for
  the CA exam planner. They have no password and cannot sign in; `student@uom.example` is `244087I`
  in IT 2024.

Useful commands: `docker compose logs -f api`, `docker compose down` (stop), `docker compose down -v`
(stop and delete the database).

**Before a real deployment** (a server other people use):
- Start it with both files. `docker-compose.prod.yml` runs Keycloak with `start` and its own
  PostgreSQL database, runs the API as Production (no detailed errors, OpenAPI document or test
  accounts), and opens the website and Keycloak only to the server itself:
  ```bash
  docker compose -f docker-compose.yml -f docker-compose.prod.yml up --build -d
  ```
- Put HTTPS in front with a proxy on the same server. With Caddy, which gets the certificates itself:
  ```
  timetable.example.lk {
      reverse_proxy localhost:8080
  }
  login.example.lk {
      reverse_proxy localhost:8180
  }
  ```
  Then set `APP_BASE_URL=https://timetable.example.lk` and `KEYCLOAK_URL=https://login.example.lk`.
- Use a new long `JWT_KEY`, `KEYCLOAK_API_CLIENT_SECRET`, `KEYCLOAK_ADMIN_PASSWORD`,
  `KEYCLOAK_DB_PASSWORD` and strong passwords that were never used on a laptop.
- Set `FIRST_ADMIN_EMAIL` and `FIRST_ADMIN_PASSWORD`. While the system has no administrator, the API
  creates this one at startup (in Keycloak too, with a temporary password). Sign in, change the
  password, then clear `FIRST_ADMIN_PASSWORD`.
- Set the `EMAIL_*` values for a real mail server. Keycloak sends the password reset emails and has
  its own mail settings: after the first start, open its admin console, realm *fit-timetable*,
  *Realm settings > Email*, and enter the server's encryption, user name and password there.
- In the same console, *Clients > timetable-web*, remove the two `http://localhost` redirect
  addresses. They are only for development.

### Optional private VS Code Dev Tunnel

Forward only the web port (8080) and keep it private. In the root `.env`, set
`DEV_TUNNEL_HOST` to the exact forwarded hostname without a scheme or path.
On Windows set `COMPOSE_FILE=docker-compose.yml;docker-compose.tunnel.yml`
(use `:` between filenames on Linux and macOS). Run `docker compose up -d --build`.
Use this overlay only with the Development API. It proxies the timetable realm and
login assets through the web port and keeps the Keycloak console on loopback.

New realms import the tunnel redirect automatically. For an existing realm, open the
local Keycloak console, choose **fit-timetable → Clients → timetable-web**, and add
`https://<forwarded-hostname>/*` to **Valid redirect URIs**. Keep the localhost
entries and the existing `+` web origins setting. Remove obsolete tunnel redirects
when the hostname changes or before relinquishing the tunnel. To return to local-only
sign-in, remove the tunnel redirect and both environment settings, then rerun Compose.

## Security

### Timetable administrator sign-in

For an existing local realm, run `node keycloak/configure-security.mjs` with Node 24
from the repository root while Keycloak is running. This updates the local realm
in place, replaces its recorded event types and sets retention to 30 days. New
realms get these settings from the import. The API service account needs
`view-events` and `view-clients` in its role mappings and scope mappings alongside
its existing user permissions. Keep the default browser flow with conditional OTP.

Timetable administrators enroll a personal authenticator on their next sign-in.
Scan the QR code and enter the current code. If prompted after a role change,
sign out and back in. A Keycloak administrator can reset a lost authenticator
after confirming the account owner's identity. This applies to the timetable
Admin role. The separate master realm has its own access policy.

Open **Security** in the administrator sidebar for active website sessions and
login history. Event recording starts when enabled. Ending a session prevents
renewal, but existing access tokens can last up to five minutes.

New accounts must verify their email. Existing verified accounts retain their
status. To recover a password, select **Sign In** and **Forgot password?**.
The Docker development setup uses Mailpit on port 1025. Open the local inbox at
`http://localhost:8025` and keep it private. For external delivery configure
**Realm settings ? Email** with the university SMTP settings and test delivery
before onboarding users. The API mail configuration alone does not update a
previously imported realm.


- **SQL:** all queries go through EF Core LINQ, which sends values as parameters, so SQL injection is
  not possible. Do not add `FromSqlRaw`/`ExecuteSqlRaw` with values joined into the SQL text; if raw
  SQL is ever needed, use `FromSql($"... {value}")`, which still sends `value` as a parameter.
- **Sign-in (Keycloak):** people sign in on Keycloak's page (OpenID Connect, authorization code with
  PKCE). The sign-in password goes directly to Keycloak. Keycloak keeps the passwords (hashed),
  enforces the password rules (8+ characters, upper and lower case, a digit, not the email, not one
  of the last 3), locks an account for 5 minutes after 5 wrong passwords, and sends the password
  reset emails. A password the admin sets on the Users page is temporary: Keycloak asks for a new one
  at the first sign-in.
- **Tokens:** the API accepts only Keycloak tokens signed with the realm's key, issued by
  `Keycloak:Url`, for the audience `timetable-api` and not expired. Keycloak tokens last 5 minutes;
  the website renews them in the background and keeps them in memory only.
- **Email addresses:** new accounts need an `@uom.lk` address (`Accounts:EmailDomain`; empty allows any).
  For students the form suggests surname + initials + batch year. The
  role is never worked out from the address: the admin always chooses it.
- **Several roles:** one person has one account. Staff roles can be combined, e.g. Lecturer and
  Administrator, and a student can also be a student representative; student and staff roles cannot be
  mixed. Staff with several roles pick one under *View as* in the sidebar, which changes the menu and
  dashboard, not their permissions. Nobody can approve or reject their own class request.
- **Lecturer accounts:** choose the *Lecturer record* when adding or editing the account, or the lecturer
  sees no classes.
- **Accounts:** admins edit, deactivate and delete accounts on Users & Access. A role change or a
  deactivation works at once, also for people who are signed in. An account with requests or timetable
  changes cannot be deleted, only deactivated, and admins cannot remove their own access.
- **Audit log:** every change a signed-in person makes to accounts, academic data, halls and the
  timetable is recorded with who, when and the old and new values (`audit_entries`, written by
  `AuditInterceptor`). Passwords and phone numbers are never written to it. A new table is recorded
  only after it is added to the list in that class.
- **Roles stay here:** Keycloak proves who someone is; their roles, batch and lecturer record are in
  this database. The first sign-in links the Keycloak account to the timetable account with the same
  email (`AspNetUsers.KeycloakId`); a Keycloak account with no timetable account gets 401.
- **Without Keycloak** (`Keycloak:Enabled=false`): the API signs people in itself, as before.
  Passwords are hashed by ASP.NET Identity, an account is locked for 5 minutes after 5 wrong
  passwords, and one address may try to sign in at most 10 times a minute
  (`RateLimiting:LoginsPerMinute`); after that the API answers 429 with code `RATE_LIMITED`. With
  Keycloak enabled these endpoints answer 404 `KEYCLOAK_SIGN_IN`.
- **Access:** every endpoint needs a signed-in user; changes need the right role. Endpoints for "my"
  data (notifications, the student timetable) only ever read the signed-in user's own records.
- **Website:** nginx sends security headers (Content-Security-Policy, X-Frame-Options, nosniff,
  Referrer-Policy). The page may only load scripts and styles from this site, and only call this
  site and Keycloak.
- **Secrets** live in user-secrets or `.env`, never in Git.

## CI/CD (GitHub Actions)

- **CI** (`.github/workflows/ci.yml`) runs on every pull request to `main` and every push to `main`:
  backend build + all tests (including the PostgreSQL tests), frontend lint + tests + build, and a
  Docker build of both images. Merge a pull request only when CI is green.
- **CD** (`.github/workflows/cd.yml`) runs after CI passes on `main`: it publishes the images to the
  GitHub Container Registry as `ghcr.io/<owner>/fit-timetable-api` and `ghcr.io/<owner>/fit-timetable-web`
  (tags `latest` and `sha-<commit>`). They appear under the repository's **Packages**.

## Backend: local setup

Requirements: .NET 10 SDK and Docker Desktop.

1. **Start the database and Keycloak** (PostgreSQL 17, Keycloak on http://localhost:8180 with its
   admin console signed in as admin / admin, pgAdmin on http://localhost:5050, Mailpit on
   http://localhost:8025):
   ```bash
   cd backend
   cp .env.example .env        # change POSTGRES_PORT if 5432 is already used on your machine
   docker compose up -d
   ```
2. **Set the secrets** (stored outside the repo with user-secrets; never put them in appsettings):
   ```bash
   cd backend/src/Timetable.Api
   dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=timetable;Username=timetable;Password=timetable_dev"
   dotnet user-secrets set "Jwt:Key" "<a base64 string of at least 32 random bytes>"
   dotnet user-secrets set "Seed:AdminPassword" "<password for the dev admin, admin@uom.example>"
   dotnet user-secrets set "Seed:StudentPassword" "<password for student@uom.example>"     # optional
   dotnet user-secrets set "Seed:LecturerPassword" "<password for lecturer@uom.example>"   # optional
   dotnet user-secrets set "Seed:HallManagerPassword" "<password for hallmanager@uom.example>"   # optional
   ```
   To make a key in PowerShell: `[Convert]::ToBase64String((1..64 | % { Get-Random -Max 256 }))`
3. **Run the API**: `dotnet run` (http://localhost:5289). In Development it applies migrations and loads the seed data
   automatically, and creates the test accounts in Keycloak too. Development uses Keycloak
   (`Keycloak` in `appsettings.Development.json`); to sign in without it, run
   `dotnet user-secrets set "Keycloak:Enabled" "false"`. The OpenAPI document is at `/openapi/v1.json`. Sample requests are in the `http/` folder.
4. **Run the tests** from `backend/`: `dotnet test TimetableSystem.sln` (Docker Desktop must be running for the
   PostgreSQL tests). `dotnet ef` is installed as a local tool: run `dotnet tool restore` once.

### Database conventions (all module tables)
- Tables and columns are snake_case. Every table has `id` (UUID), `created_at` and `updated_at`.
- Delete is a soft delete: `deleted_at` is set and the row disappears from queries (global query filter).
- Enums are stored and sent in JSON as UPPER_SNAKE text, e.g. `DRAFT` or `EXAM_WEEK`.
- To add tables: put an entity deriving from `BaseEntity` in `Domain/<Module>/`, add a `DbSet` and an
  `IEntityTypeConfiguration` under `Data/Configurations/<Module>/`, then pull main and run
  `dotnet ef migrations add <Name>`. Only one migration should be in flight at a time, and Member 2 reviews every migration.
- Seed rows have fixed ids: `SeedIds.For("subject:IN2101")`, `SeedIds.For("batch:IT:2024")`,
  `SeedIds.For("semester:2026/2027:1")`.

### Errors
Errors are ProblemDetails with an extra `code`: `VALIDATION` (400), `NOT_FOUND` (404), `DUPLICATE` (409),
`IN_USE` (409, for example when deleting a subject that still has offerings).
