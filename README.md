# FIT-UOM-Time-Table-Management-System
For Effective Future

## Run the whole system in Docker

Requirements: Docker Desktop only (no .NET or Node needed).

```bash
cp .env.example .env      # then set POSTGRES_PASSWORD, JWT_KEY and the SEED_* passwords
docker compose up --build -d
```

- Website: http://localhost:8080 (nginx serves the React app and forwards `/api` to the API)
- API: http://localhost:5000, health check at http://localhost:5000/health
- With `API_ENVIRONMENT=Development` (the default) the sample data and the test accounts
  `admin@uom.example` and `student@uom.example` are created, using the `SEED_*` passwords from `.env`.

Useful commands: `docker compose logs -f api`, `docker compose down` (stop), `docker compose down -v`
(stop and delete the database).

## CI/CD (GitHub Actions)

- **CI** (`.github/workflows/ci.yml`) runs on every pull request to `main` and every push to `main`:
  backend build + all tests (including the PostgreSQL tests), frontend lint + tests + build, and a
  Docker build of both images. Merge a pull request only when CI is green.
- **CD** (`.github/workflows/cd.yml`) runs after CI passes on `main`: it publishes the images to the
  GitHub Container Registry as `ghcr.io/<owner>/fit-timetable-api` and `ghcr.io/<owner>/fit-timetable-web`
  (tags `latest` and `sha-<commit>`). They appear under the repository's **Packages**.

## Backend: local setup

Requirements: .NET 10 SDK and Docker Desktop.

1. **Start the database** (PostgreSQL 17, plus pgAdmin on http://localhost:5050):
   ```bash
   cd backend
   cp .env.example .env        # change POSTGRES_PORT if 5432 is already used on your machine
   docker compose up -d
   ```
2. **Set the secrets** (stored outside the repo with user-secrets; never put them in appsettings):
   ```bash
   cd backend/Timetable.Api
   dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=timetable;Username=timetable;Password=timetable_dev"
   dotnet user-secrets set "Jwt:Key" "<a base64 string of at least 32 random bytes>"
   dotnet user-secrets set "Seed:AdminPassword" "<password for the dev admin, admin@uom.example>"
   ```
   To make a key in PowerShell: `[Convert]::ToBase64String((1..64 | % { Get-Random -Max 256 }))`
3. **Run the API**: `dotnet run` (http://localhost:5289). In Development it applies migrations and loads the seed data
   automatically. The OpenAPI document is at `/openapi/v1.json`. Sample requests are in `Timetable.Api.http`.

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
