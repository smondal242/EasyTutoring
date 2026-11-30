# Developer workflow

## Daily loop
```bash
./scripts/dev.sh        # macOS/Linux   (Windows: .\scripts\dev.ps1)
```
The API reloads on save (`dotnet watch`); the web app hot-reloads. Sign in with a seeded account ([README](../README.md#seeded-accounts)).
Run `dotnet test` before pushing.

## Editors
VS Code (C# Dev Kit + ESLint-free TypeScript), Rider, or Visual Studio 2022+. Open `EasyTutoring.sln`.
Formatting rules live in `.editorconfig` (LF endings, 4 spaces for C#, 2 for TS/JSON). Close Visual Studio before renaming project folders on Windows (it locks them).

## Coding rules
- **Core stays pure:** no EF, HTTP or clock access in `EasyTutoring.Core`; pass `TimeProvider`/values in. Business rules there get plain unit tests.
- **Every tenant table:** `tenant_id`, EF query filter, RLS policy migration, entry in `AppDbContext.TenantTables`. A test fails otherwise.
- **Never connect the API as the owner role.**
- **Concurrency:** anything that changes seat counts goes through `EnrolmentService` inside its row-locked transaction.
- **Money** in integer cents; **times** UTC in storage, `Australia/Sydney` (tenant time zone) for display/messages via NodaTime.
- **Errors** are `Err(status, "code", "message")` JSON; messages are shown to parents, so keep them plain and kind.
- **No MediatR/AutoMapper-style commercial or heavy dependencies** without discussion; check licences before adding packages.

## Add a database change
```bash
dotnet tool restore
export EASYTUTORING_OWNER_CONNECTION="Host=localhost;Port=5432;Database=easytutoring;Username=easytutoring_owner;Password=easytutoring_owner_dev"   # PowerShell: $env:EASYTUTORING_OWNER_CONNECTION=...
dotnet ef migrations add AddHomework --project src/EasyTutoring.Data --startup-project src/EasyTutoring.Data
dotnet run --project src/EasyTutoring.Migrator          # apply
```
For a new tenant-owned table also add a migration that enables RLS and the `tenant_isolation` policy (copy the pattern in `EnableRowLevelSecurity`) and grants privileges to `easytutoring_app`.

## Add a feature (checklist)
1. Entity/rules in Core (+ unit tests).
2. Mapping in `AppDbContext`, migration (+ RLS if tenant-owned).
3. Service/endpoint in Api; role checks (`OwnerOnly`, `CanActForStudent`).
4. Notification + `domain_events` entry for user-visible actions.
5. Web page, types in `api.ts`, confirm dialog if destructive.
6. API test (HTTP + database) and, for money/capacity logic, a concurrency test.
7. Update [api.md](api.md) and the roadmap.

## Git hygiene
- `.gitattributes` keeps LF line endings so scripts run on macOS.
- Shell scripts need the executable bit in git: `git update-index --chmod=+x scripts/*.sh` (once, after the first add).
- Build output (`bin/`, `obj/`, `web/dist`, `node_modules`, `.vs`) is ignored.
- Commit messages: imperative summary line, then why.

## Useful commands
| Task | Command |
|---|---|
| Build everything | `dotnet build` |
| All tests | `dotnet test` |
| One test | `dotnet test --filter "FullyQualifiedName~Enrolment"` |
| Web type-check + build | `cd web && npm run build` |
| Reset local DB | `./scripts/reset-db.sh` / `.\scripts\reset-db.ps1` |
| Prod-like containers | `podman compose --profile full up -d --build` (UI on :8088) |
| Check prerequisites (Mac) | `./scripts/doctor.sh` |
