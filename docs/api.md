# HTTP API reference

Base URL (dev): `http://localhost:5173/api` (proxied) or `http://localhost:5080/api` (direct). JSON in and out. Interactive spec in development: `http://localhost:5080/openapi/v1.json`.

## Conventions
- **Auth:** cookie `easytutoring.auth` (HttpOnly, SameSite=Lax) set by the sign-in link. Unauthenticated calls get **401**.
- **CSRF:** every non-GET `/api` call must send `X-Requested-With: easytutoring-web`, otherwise **400** `csrf`. The web client does this automatically.
- **Tenancy:** everything under `/api/centre/{slug}/…` requires membership in that centre. Unknown centre and non-member both return **404**.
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
| `GET /api/me` | | `{ id, name, email, tenants: [{ slug, name, role }], isPlatformAdmin }` |
| `GET /health` | | `{ status: "ok" }` or 503 if the database is unreachable (no auth) |

## Platform endpoints (`/api/platform`)
For whoever runs EasyTutoring, not for centres. Caller must be in `platform_admins` (otherwise **403**) and must have signed in within the last 8 hours
(otherwise **401** `reauth`). Limited to 30 requests/minute. Platform admins hold no centre membership, so `/api/centre/{slug}/…` is a 404 for them.
Nothing here returns a student, teacher or parent: only counts, plus each centre's owner name and email.

| Method & path | Body | Result |
|---|---|---|
| `GET /centres` | | Per centre: `id, name, slug, createdAt, owners[{userId,name,email}], teachers, students, families, activeClasses, lastActivity` (counts come from the `platform_centre_stats()` database function) |
| `POST /centres` | `{ name, slug?, ownerName, ownerEmail }` | 201 `{ id, message, devLink }`. Blank slug is derived from the name. 400 for a bad name/slug/email (slug rules: `Core/Rules/SlugRules.cs`), 409 if the slug is taken. Reuses the login if the email already exists. Emails the owner a sign-in link |
| `POST /centres/{id}/owners` | `{ name, email }` | Adds another owner. 409 if already an owner, or the email belongs to a teacher/parent there |
| `POST /centres/{id}/resend-owner-link` | | Sends a fresh sign-in link to every owner (409 if none) |
| `GET /audit?limit=` | | Recent platform actions: who, what, which centre |

`devLink` is only present in Development.

## Centre endpoints (`/api/centre/{slug}`)
| Method & path | Who | Body / query | Notes |
|---|---|---|---|
| `GET /classes` | all | | Classes (Monday first) with `subjectId`/`subject`, `yearLevel`/`yearLabel`, seats left, waitlist count and `mine` (per-child state for the signed-in parent). The class page filters this list in the browser |
| `POST /classes` | Owner | `CreateClassDto`: title, subjectId, yearLevel (0 = Kindergarten, 1 to 12), description?, teacherId, capacity, priceCents, priceNote?, dayOfWeek, startTime `"16:00"`, durationMinutes, startDate, endDate, roomId? | Generates weekly sessions in the centre's time zone. `roomId` must be a room from `/venues`, not archived, and free at that time (409 names the class in the way) |
| `PUT /classes/{id}` | Owner | Same fields as create, plus `note?` (message to families, max 1000 chars) | Edits subject, year level, schedule, dates, teacher, capacity, fee, room (same room rules as create; the clash check only runs when the room, time or dates change). A new room is sent to families with its venue address. Upcoming sessions are rebuilt (past ones kept). Families with a place, offer or waitlist spot get a `class_updated` alert listing what changed. Capacity below enrolled + open offers → 409; extra capacity is offered to the waitlist first |
| `GET /subjects` | Owner | | The centre's subject list with the active classes teaching each. A new centre gets the default list (Maths, English, Science, Reading, Writing, Coding, Test preparation) the first time it is opened |
| `POST /subjects` · `PUT /subjects/{id}` · `POST /subjects/{id}/delete` | Owner | `{ name, archived }` | Names are unique per centre (any case). Renaming updates every class using it. Delete is refused (409) once a class has used the subject: archive instead. A class must pick a live subject from its own centre (400 otherwise), but may keep an archived one it already has. Year level is required on every save (400 without one) |
| `GET /venues` | Owner | | Venues with their rooms (capacity, archived flag, and the active classes using each room) |
| `POST /venues` · `PUT /venues/{id}` · `POST /venues/{id}/delete` | Owner | `{ name, address?, archived }` | Names are unique per centre (any case). Delete is refused (409) once a class has used any of its rooms: archive instead. Archived venues keep their classes but cannot be picked for new ones |
| `POST /venues/{id}/rooms` · `PUT /rooms/{id}` · `POST /rooms/{id}/delete` | Owner | `{ name, capacity?, archived }` | Names are unique within a venue. Capacity is informational (the class form warns if a class is bigger). Delete refused (409) once a class has used the room |
| `POST /teachers/{id}/invite` | Owner | `{ email }` | Links a teacher profile to a login (role Teacher) and emails a sign-in link. 409 if the email belongs to a parent or another teacher |
| `GET /teach/overview` | Teacher, Owner | | My classes (curriculum progress, week, pending wrap-ups), lessons in the next 7 days, past 14 days' lessons without a wrap-up |
| `GET /teach/classes/{id}` | Teacher of the class, Owner | | Roster (first names, year, notes, parent first names, attendance counts), sessions, curriculum with per-topic status, homework, curricula you can assign. Other teachers' classes → 404 |
| `POST /teach/classes/{id}/homework` | Teacher of the class, Owner | `{ title, instructions?, dueDate? }` | Returns the new id. Parents of enrolled students get a `homework_set` alert |
| `PUT /teach/homework/{id}` · `POST /teach/homework/{id}/delete` | Teacher of the class, Owner | | Edit / delete (deletes its files) |
| `POST /teach/homework/{id}/attachments` | Teacher of the class, Owner | multipart, field `file` | PDF only (checked by content), max 10 MB, max 5 per homework. Stored in Postgres (`attachment_blobs`) behind `IFileStore` |
| `GET /attachments/{id}` | Teacher of the class, Owner, parent of an enrolled child | `?download=true` for a download | `application/pdf`, `nosniff`, restrictive CSP. Anyone else → 404 |
| `GET` / `POST /teach/sessions/{id}/wrap-up` | Teacher of the class, Owner | `{ attendance: [{studentId, status: Present\|Late\|Absent}], coveredTopicIds, partialTopicIds, note?, shareNoteWithParents, homework? }` | After-class wrap-up; saving again edits it. Unticking a topic only reverts what that lesson recorded |
| `GET/POST /teach/curricula`, `GET/PUT /teach/curricula/{id}`, `POST /teach/curricula/{id}/delete` | Teacher (own), Owner (all) | `{ title, subject, description?, topics: [{id?, title, details?, plannedWeek?}], teacherId? }` | `PUT` saves the full ordered topic list (topics left out are removed with their progress). Delete refused while a class uses it |
| `POST /teach/classes/{id}/curriculum` | Teacher of the class, Owner | `{ curriculumId \| null }` | Teachers can only use their own curricula |
| `POST /teach/homework/{id}/completion` | Teacher of the class, Owner | `{ marks: [{ studentId, status: Done\|Late\|Missing\|null }] }` | Hand-in grid; `null` clears a mark. Roster shows done/late/missing counts; each parent sees only their own child's status |
| `POST /teach/classes/{id}/students/{studentId}/progress` | Teacher of the class, Owner | `{ flag: OnTrack\|NeedsAttention\|Excelling, comment?, shareWithParents }` | Kept as history (`GET` the same path lists it). Private unless shared; shared → parents get a `progress_update` alert. Sharing "needs attention" requires a comment |
| `POST /teach/classes/{id}/announcements` · `POST /teach/announcements/{id}/delete` | Teacher of the class, Owner | `{ body }` (max 2000) | One `announcement` alert per family in the class. Delete only removes it from the class page |
| `GET` / `POST /teach/classes/{id}/assessments` | Teacher of the class, Owner | `{ title, date, maxScore, shareWithParents }` (max score 0–1000) | Tests per class, newest first, each with every student's score and the class average. Scores are private until released |
| `PUT /teach/assessments/{id}` · `POST /teach/assessments/{id}/delete` | Teacher of the class, Owner | same body as create | Edit / delete (its scores go with it). Max score cannot drop below an existing score. Turning `shareWithParents` on sends a `result_released` alert (no marks in it) to the parents of students who have a score |
| `POST /teach/assessments/{id}/scores` | Teacher of the class, Owner | `{ scores: [{ studentId, score \| null }] }` | `null` clears a score. 0 ≤ score ≤ max; only students in the class. If the test is already released, a newly entered score alerts that family once (corrections do not) |
| `GET /classes/{id}/students/{studentId}/report` | Teacher of the class, Owner, parent of that student | | Printable term report: attendance and homework rates, curriculum topics, **released** scores, **shared** check-ins. Identical for every role, so teachers print what families read; no class averages. Anyone else, or a student not enrolled in the class → 404 |
| `POST /teach/topics/{id}/resources` | Whoever can edit the curriculum | multipart, field `file` | Reusable PDF on a curriculum topic (max 5 per topic). Visible to every class on that curriculum, its teacher and its parents. Removed with the topic |
| `GET /learning` | Parent | | Per child and class: homework (with files), curriculum progress, notes the teacher shared, attendance counts |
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
curl -s -b jar localhost:5080/api/centre/sunrise-tutoring/classes
```

## Adding an endpoint
Add a handler in `Endpoints/TenantEndpoints.cs` (or a new file), register it in the tenant group, return `Err(code, "slug", "message")` for failures, and add a test. See [development.md](development.md).
A typed TypeScript client can be generated from `/openapi/v1.json` (planned; the web app currently has hand-written types in `web/src/api.ts`).
