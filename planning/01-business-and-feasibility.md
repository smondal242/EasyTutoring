# EasyTutoring – Business Idea & Feasibility (Sydney, AU)

> Name: **EasyTutoring**. Product: multi-tenant web app that replaces the "front desk person + spreadsheet + WhatsApp" for private coaching/tutoring centres.
> Note: market claims below come from my general knowledge, not live research. Verify competitor pricing/features before relying on them.

## 1. Verdict (short)
**Feasible, worth a lean validation phase, but not a "build everything then sell" project.** The pain is real and the product is technically cheap to run. The risk is not tech, it is *distribution* (reaching many small owners, getting them to switch, keeping churn low).

## 2. Why it can work in Sydney
- Large private-tuition culture: selective-school/OC prep, NAPLAN, HSC, language and music schools, maths/English centres. Thousands of small centres, many run by 1–3 people.
- Many centres still run on Excel/Google Sheets, paper rolls, WhatsApp/WeChat groups, bank transfers and a front-desk person. That is your real competitor.
- Pain points that are concrete and sellable:
  1. Double bookings / over-capacity classes.
  2. Parents phoning to cancel, reschedule or ask for makeups.
  3. Empty seats appearing late with nobody to fill them (waitlist solves this = direct revenue).
  4. Term-start enrolment chaos.
  5. Parents asking "how is my child doing?" – owners have no easy answer.
- Diverse communities: consider multi-language later (e.g. Simplified/Traditional Chinese, Hindi, Korean, Vietnamese) – a differentiator the big global tools handle poorly.

## 3. Likely competition (verify)
| Type | Examples | Gap you can exploit |
|---|---|---|
| Global class-management SaaS | Jackrabbit Class, Teachworks, TutorCruncher, Pike13, Mindbody | Priced in USD, per-student or per-feature tiers, built for gyms/dance, heavy UI, not AU-tuned |
| AU recreation/education platforms | Xplor and similar | Enterprise-oriented, sales-led, overkill for a 60-student centre |
| General tools | Google Calendar/Forms, Calendly, Square Appointments | Not capacity/term/waitlist aware; no student progress |
| School-style LMS | Google Classroom, Compass, Schoolbox | Built for schools, not paying customers/fees/makeups |

**Positioning:** "The simplest booking, waitlist and progress tool for small coaching centres. Flat price, no per-student fee, set up in an afternoon."

## 4. Differentiators (what makes you worth switching to)
1. **Waitlist that auto-fills seats** (offer to next family with a time-limited hold). Provable ROI.
2. **Makeup-class credits** handled automatically (absence -> credit -> parent books another session).
3. **Parent-facing progress with a plain "traffic light"** (On track / Watch / Needs attention) – owners look professional, parents stay longer.
4. **Flat, low price** and genuinely simple UI (mobile-first for parents).
5. **Demand analytics**: waitlist counts tell the owner which class to open next. Few small tools do this.

## 5. Business model options
- **SaaS subscription per centre** (recommended): e.g. Free up to ~20 students; Starter ~A$39–59/mo; Pro ~A$99–149/mo (analytics, multiple teachers/locations, payments). Flat, not per-student, is your marketing angle.
- Payment processing margin later (Stripe AU ~1.7% + 30c domestic cards; you can add a small platform fee, but be transparent).
- Onboarding/migration service (paid one-off) – small centres pay to have their spreadsheet imported.
- Avoid: ads, selling data (children's data – reputational and legal suicide).

## 6. Rough unit economics (indicative)
- Infra for first ~20–50 centres: roughly A$30–100/mo (one small API host + managed Postgres + static frontend + email).
- Variable cost per centre is tiny (email/SMS dominate; SMS is the one to meter).
- Break-even is a handful of paying centres on infra alone; the real cost is *your time and customer acquisition*.
- Target for sanity check: 30 paying centres x A$79 = ~A$2.4k MRR. Churn for SMB SaaS is typically high (monthly 3–5%) so retention features (progress reports, parent usage) matter.

## 7. Go-to-market (cheap, local)
- Start with **3–5 design-partner centres** (free for a term, in exchange for weekly feedback and a testimonial). Friends/family networks, local Facebook/WeChat groups, Sydney tutoring communities.
- Walk into centres in clusters (Chatswood, Strathfield, Epping, Parramatta, Hurstville, Burwood, Castle Hill, etc.). Owners are reachable in person.
- Sell at the **term break** (NSW school terms); that is when owners rebuild timetables.
- Offer **free spreadsheet import** to remove switching pain.
- Content: simple "how to stop no-shows" and "fill your empty seats" posts; local SEO ("tutoring centre management software Sydney").

## 8. Risks & mitigations
| Risk | Mitigation |
|---|---|
| Owners are non-technical, slow to switch | Done-for-you import, 30-min onboarding call, very simple first screen |
| Parents won't use another app | No app install: link + magic-link login, works in mobile browser, SMS/email nudges |
| Children's data / privacy | Australian Privacy Act (APPs) compliance, minimal data, AU-hosted (Sydney region), parental-consent model; watch OAIC's upcoming Children's Online Privacy Code. Get proper legal advice before launch |
| Feature creep to compete with big tools | Stay opinionated: classes, bookings, waitlist, progress. Add via roadmap, not request-by-request |
| Churn after a term | Progress reports and parent engagement are retention; track tenant-level usage |
| Payment/compliance (ASIC/AUSTRAC) | Never hold funds; use a licensed provider (Stripe). Start by only *recording* payments |
| Single founder bottleneck | Keep stack boring, automate deploys/backups, document everything |
| Fee/GST/invoicing rules | Show GST-inclusive prices; invoices need ABN/GST details; confirm with an accountant |

## 9. Validate before building too much (2–3 weeks)
1. Interview **15 centre owners**: how do they take bookings today, what hurts, what do they pay for tools now, who handles the front desk.
2. Show a **clickable prototype** (Figma or the first working slice) to 5 of them.
3. Get **3 written intents to pilot**, ideally 1 willing to pay.
4. Decision gate: if fewer than 3 say "I'd switch this term", rethink the wedge (maybe waitlist/makeups only).

## 10. Gaps you can grow into (post-MVP)
- Online payments, auto-invoicing, term fee plans, sibling discounts, refunds
- SMS/WhatsApp reminders (metered)
- Trial-class / lead capture page per centre (public enrolment page + "book a trial") – a big growth feature for owners
- Teacher portal (attendance, marking, lesson notes) and teacher payroll hours
- Resource/room management and clashes
- Online classes (Zoom/Meet links, recordings)
- AI assist: draft progress comments, predict at-risk students/churn, suggest class timings from demand
- Multi-location franchises
- Integrations: Xero/MYOB export, Google/Apple calendar sync, Stripe, school-year auto-promotion
- Multi-language UI
- Native app wrapper (Capacitor) only if push notifications prove essential
