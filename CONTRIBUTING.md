# Contributing to EasyTutoring

Thanks for helping. Read [docs/development.md](docs/development.md) first; it holds the rules and checklists.

## Setup
Follow [macOS](docs/getting-started-macos.md) or [Windows](docs/getting-started-windows.md). Confirm `dotnet test` passes before changing anything.

## Branches and commits
- Branch from `main`: `feature/<short-name>` or `fix/<short-name>`.
- Small, focused commits with an imperative summary line (`Add makeup class booking`) and a body explaining why.
- Do not commit secrets, `.env` files, build output or IDE folders (see `.gitignore`).
- Shell scripts must keep LF endings and the executable bit (`git update-index --chmod=+x scripts/*.sh`).

## Pull request checklist
- [ ] `dotnet build` has no warnings you introduced; `dotnet test` passes (database tests must run, not skip)
- [ ] `cd web && npm run build` passes
- [ ] New tenant table? `tenant_id`, query filter, RLS migration, `TenantTables` entry
- [ ] New endpoint? Role check, tenant scoping, error codes, test, entry in [docs/api.md](docs/api.md)
- [ ] UI change? Checked at phone width, light and dark; destructive actions confirm
- [ ] Works on macOS and Windows (no OS-specific paths; scripts exist for both)
- [ ] Docs updated; no new dependency without checking its licence ([planning/02](planning/02-architecture-and-tech-stack.md))

## Reporting problems
Include OS and chip, tool versions, exact steps, expected versus actual result, and logs (`./scripts/doctor.sh` output helps).
Security issues: do not open a public issue; see [docs/security.md](docs/security.md).
