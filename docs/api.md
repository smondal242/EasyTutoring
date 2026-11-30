# HTTP API reference

Base URL (dev): `http://localhost:5173/api` (proxied) or `http://localhost:5080/api` (direct). JSON in and out. Interactive spec in development: `http://localhost:5080/openapi/v1.json`.

## Conventions
- **Auth:** cookie `easytutoring.auth` (HttpOnly, SameSite=Lax) set by the sign-in link. Unauthenticated calls get **401**.
- **CSRF:** every non-GET `/api` call must send `X-Requested-With: easytutoring-web`, otherwise **400** `csrf`. The web client does this automatically.
- **Tenancy:** everything under `/api/c/{slug}/…` requires membership in that centre. Unknown centre and non-member both return **404**.
- **Roles:** some endpoints are **Owner** only (marked below); a parent calling them gets **403** `forbidden`.
- **Errors:** `{ "code": "...", "message": "..." }`. Codes: `invalid` (400), `forbidden` (403), `not_found` (404), `class_full` / `conflict` / `seats_available` (409), `offer_expired` (410).
- **Rate limit:** `/api/auth/*` is limited to 10 requests/minute/IP (**429**).
- Enums are strings; money is integer cents; timestamps are ISO-8601 UTC.

## Auth and session
| Method & path | Body | Result |
|---|---|---|
| `POST /api/auth/request-link` | `{ "email": "…" }` | `{ ok: true, devLink }` always (no account enumeration). `devLink` only in Development |
| `GET /api/auth/verify?token=…` | | Single-use, 20 minutes. Sets cookie, redirects to `/`; invalid/expired redirects to `/login?error=expired` |
| `POST /api/auth/logout` | | 200 |
| `GET /api/me` | | `{ id, name, email, tenants: [{ slug, name, role }] }` |
| `GET /health` | | `{ status: "ok" }` or 503 if the database is unreachable (no auth) |

## Centre endpoints (`/api/c/{slug}`)
| Method & path | Who | Body / query | Notes |
|---|---|---|---|
| `GET /classes` | all | | Classes with seats left, waitlist count and `mine` (per-child state for the signed-in parent) |
| `POST /classes` | Owner | `CreateClassDto`: title, subject, description?, teacherId, capacity, priceCents, priceNote?, dayOfWeek, startTime `"16:00"`, durationMinutes, startDate, endDate, room? | Generates weekly sessions in the centre's time zone |
| `PUT /classes/{id}` | Owner | Same fields as create, plus `note?` (message to families, max 1000 chars) | Edits schedule, dates, teacher, capacity, fee, room. Upcoming sessions are rebuilt (past ones kept). Families with a place, offer or waitlist spot get a `class_updated` alert listing what changed. Capacity below enrolled + open offers → 409; extra capacity is offered to the waitlist first |
| `GET /fees` | Owner | | Per parent: status `paid` / `owing` / `none`, totals, last reminder time, and one line per child + class (fee, paid, outstanding). Fee = the class's current fee; outstanding = fee − payments recorded |
| `POST /fees/enrolments/{id}/payments` | Owner | `{ amountCents?, note? }` | Records money received; omit `amountCents` to mark the whole outstanding amount as paid. More than outstanding → 400. Parent gets a `payment_received` alert |
| `POST /fees/payments/{id}/undo` | Owner | | Removes a payment recorded by mistake |
| `POST /fees/parents/{userId}/remind` | Owner | | Gentle reminder listing each child, class and amount outstanding: `fee_reminder` alert + email. At most once per 24 h per parent (409); 409 if nothing is owed |
| `POST /classes/{id}/delete` | Owner | `{ note? }` | Cancels all places, offers, waitlist spots and upcoming sessions; class is archived (rows kept for history). Families get a `class_deleted` alert |
| `GET /calendar?from=&to=` | all | ISO instants | Sessions in range |
| `GET /teachers` | all | | |
| `POST /teachers` | Owner | `{ name, bio?, photoUrl? }` | |
| `GET /students` | all | | Parents: their own children; owners: all students (each with enrolments and waitlist) |
| `POST /parents` | Owner | `{ email, name, studentFirstName, yearLevel? }` | Creates/links the parent account and child |
| `POST /classes/{id}/enrol` | Parent (own child) or Owner | `{ studentId }` | 409 `class_full` when no seat; 409 `conflict` if already enrolled |
| `POST /classes/{id}/waitlist` | Parent (own child) or Owner | `{ studentId }` | 409 `seats_available` if you could just enrol |
| `POST /enrolments/{id}/cancel` | Parent (own child) or Owner | | Frees the seat and offers it to the next family (FIFO) |
| `POST /waitlist/{id}/accept` | Parent (own child) or Owner | | 410 `offer_expired` if the 24-hour hold lapsed |
| `POST /waitlist/{id}/leave` | Parent (own child) or Owner | | Also used to decline an offer |
| `GET /notifications` | all | | Your confirmations/alerts |
| `POST /notifications/{id}/read`, `POST /notifications/read-all` | all | | |
| `GET /analytics/summary` | Owner | | fill rate, waiting families, outstanding offers, empty-seat value, per-class fill |

## Example
```bash
# with the API running in Development
curl -s -c jar -X POST localhost:5080/api/auth/request-link -H 'Content-Type: application/json' \
     -H 'X-Requested-With: easytutoring-web' -d '{"email":"owner@sunrise.test"}'
# open the returned devLink with curl -L -c jar -b jar "<devLink>" -o /dev/null
curl -s -b jar localhost:5080/api/me
curl -s -b jar localhost:5080/api/c/sunrise-tutoring/classes
```

## Adding an endpoint
Add a handler in `Endpoints/TenantEndpoints.cs` (or a new file), register it in the tenant group, return `Err(code, "slug", "message")` for failures, and add a test. See [development.md](development.md).
A typed TypeScript client can be generated from `/openapi/v1.json` (planned; the web app currently has hand-written types in `web/src/api.ts`).
