# EasyTutoring documentation

| I want to... | Read |
|---|---|
| Run the app on a Mac | [getting-started-macos.md](getting-started-macos.md) |
| Run the app on Windows | [getting-started-windows.md](getting-started-windows.md) |
| Understand how it is built | [architecture.md](architecture.md) |
| Understand the data, tenants and Row-Level Security | [database.md](database.md) |
| Call or extend the HTTP API | [api.md](api.md) |
| Change the UI or theme | [frontend.md](frontend.md) |
| Look up a setting or environment variable | [configuration.md](configuration.md) |
| Add a feature or migration | [development.md](development.md) |
| Run or write tests | [testing.md](testing.md) |
| Review the security model | [security.md](security.md) |
| Fix something that broke | [troubleshooting.md](troubleshooting.md) |
| Deploy to Azure, AWS or a VPS | [deployment.md](deployment.md) |
| Contribute | [../CONTRIBUTING.md](../CONTRIBUTING.md) |
| See the business case, stack decisions and roadmap | [../planning/](../planning/) |
| See current status | [../PROGRESS.md](../PROGRESS.md) |

## Glossary
- **Centre / tenant:** one coaching business. All its data carries its `tenant_id`.
- **Class (series):** a recurring weekly class with capacity and price; generates **sessions** (individual dates).
- **Enrolment:** a student's seat in a class. **Waitlist entry:** a queue place; when a seat frees, the first entry gets a 24-hour **offer**.
- **Owner / Parent:** the two personas. Roles are per centre (a person can be a parent at one centre and owner at another).
- **RLS:** PostgreSQL Row-Level Security, the database-level tenant wall.
