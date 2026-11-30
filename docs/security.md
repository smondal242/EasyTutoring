# Security model

Education data about children is sensitive. This page states what is implemented, what is assumed, and what is still to do.
Under Australian law the Privacy Act and the Notifiable Data Breaches scheme apply once you hold personal information; get proper advice before launch.

## Implemented
| Area | Control |
|---|---|
| Authentication | Passwordless magic link: 32 random bytes, only a SHA-256 hash stored, 20-minute lifetime, single use. Same response whether or not the email exists |
| Session | HttpOnly, SameSite=Lax cookie (`easytutoring.auth`), `Secure` always outside Development, 30-day sliding expiry |
| CSRF | Every non-GET `/api` call needs `X-Requested-With: easytutoring-web`, which browsers will not send cross-site without a CORS preflight (never granted) |
| Brute force | `/api/auth/*` rate-limited to 10 requests/minute/IP |
| Tenant isolation | Membership check per request (404 for non-members), EF query filters, Postgres Row-Level Security (fails closed with no tenant), write guard |
| Least privilege | API connects as `easytutoring_app` (no ownership, no superuser, `NOBYPASSRLS`); schema changes only via the migrator as the owner role |
| Authorisation | Owner-only endpoints check the role; parents can act only for their own children (`CanActForStudent`) |
| Concurrency | Row lock prevents double-booking races (tested with 20 parallel requests) |
| Transport | TLS terminated by the cloud ingress; forwarded headers honoured so links and cookies use https |
| Secrets | None in the repo except clearly-labelled local dev passwords; production values come from environment variables |
| Data hygiene | `domain_events` and notifications carry ids and short text, not free-form personal dumps |

## Assumptions to keep true
- The API is never run as `ASPNETCORE_ENVIRONMENT=Development` in the cloud (it shows sign-in links on screen and relaxes cookie security).
- The API never connects as `easytutoring_owner` or a superuser.
- The database is not exposed to the internet; only the API reaches it.

## Before going live (checklist)
- [ ] Unique strong passwords for both DB roles; secrets in Key Vault / Secrets Manager.
- [ ] Real email provider with SPF/DKIM on your domain; confirm magic-link emails land in the inbox.
- [ ] `AllowedHosts` restricted; HTTPS only; HSTS at the ingress.
- [ ] Security headers (CSP, `X-Content-Type-Options`, `Referrer-Policy`) at the ingress or middleware.
- [ ] Automated backups with a tested restore; Sydney region only (data residency).
- [ ] Privacy policy and terms; parental consent wording; data export and delete process.
- [ ] Audit log for owner actions on student data; monitoring and alerts (errors, auth failures).
- [ ] Dependency updates and vulnerability scanning in CI (`dotnet list package --vulnerable`, `npm audit`).
- [ ] Penetration test or at least an OWASP ASVS pass before signing a paying customer.

## Reporting a vulnerability
This is a private project today. When it goes public, add a `SECURITY.md` with a contact address and response expectations.
