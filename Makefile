# Convenience targets for macOS / Linux (Windows users: use the scripts in scripts/*.ps1).
.PHONY: help doctor setup dev test web-build db-up db-reset clean

help:            ## list targets
	@grep -E '^[a-z-]+:.*##' $(MAKEFILE_LIST) | sed 's/:.*## /\t/' | column -t -s "$$(printf '\t')"

doctor:          ## check prerequisites (changes nothing)
	@bash scripts/doctor.sh

setup:           ## first-time setup: database, migrations, seed data, web deps
	@bash scripts/setup.sh

dev:             ## run API (hot reload) + web dev server
	@bash scripts/dev.sh

test:            ## run all .NET tests
	dotnet test

web-build:       ## type-check and build the web app
	cd web && npm ci && npm run build

db-up:           ## start the bundled PostgreSQL (only needed if you do not run your own)
	@if command -v podman >/dev/null 2>&1; then podman compose --profile db up -d postgres; else docker compose --profile db up -d postgres; fi

db-reset:        ## drop and recreate the easytutoring database (asks first)
	@bash scripts/reset-db.sh

clean:           ## remove build output
	find . -name bin -o -name obj | grep -v node_modules | xargs rm -rf
	rm -rf web/dist
