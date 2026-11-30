# Deployment guide (Azure vs AWS, Sydney)

> Prices below are **indicative, from general knowledge plus a partial web check**, and change often. Confirm with the Azure and AWS pricing calculators before committing. Currency: USD unless stated.

## What we deploy
One container image serves the API **and** the built React app (same origin, no CORS), plus a one-shot migrator image, plus managed PostgreSQL. Nothing else is required to start: no Redis, no queue, no separate frontend host.

## Recommendation
| Stage | Choice | Rough monthly cost |
|---|---|---|
| First pilots (1–10 centres) | **Option A: one Sydney VPS** running `docker compose` (API + Postgres + backups to object storage) | ~US$10–25 |
| First paying customers | **Option B: Azure Container Apps + Azure Database for PostgreSQL Flexible Server (Burstable)** | ~US$30–60 |
| Alternative on AWS | **Option C: ECS Fargate + RDS** | ~US$60–90 (the load balancer is the surprise cost) |

**Azure is the cheaper managed option for this app** because Container Apps can scale to zero, has a monthly free grant (180,000 vCPU-seconds, 360,000 GiB-seconds, 2M requests; confirmed on Microsoft's pricing page), and does not need a separate load balancer. AWS App Runner was the equivalent, but unverified reports say it stopped accepting new customers from 30 April 2026, so check before planning around it. Azure also suits a .NET team, and has an Australia East (Sydney) region for data residency.

## Option B in detail (Azure)
Region: **Australia East** (Sydney). Keep everything in one resource group.

1. **Container registry:** GitHub Container Registry (free for private images) or Azure Container Registry Basic (~US$5).
2. **PostgreSQL:** Flexible Server, Burstable B1ms, 32 GB, automated backups (7 days). Allow the `vector` extension (`azure.extensions`) only when AI features need it.
3. **Create the two roles** (run once as the server admin):
   ```sql
   CREATE ROLE easytutoring_app LOGIN PASSWORD '<strong>' NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS;
   GRANT CONNECT ON DATABASE easytutoring TO easytutoring_app;
   GRANT USAGE ON SCHEMA public TO easytutoring_app;
   ```
   The admin (or a dedicated `easytutoring_owner`) runs migrations; `easytutoring_app` is the API's runtime login. **Never** point the API at the owner/admin login, or Row-Level Security is bypassed.
4. **Container Apps environment + app** (image target `api`, port 8080, HTTPS ingress, managed certificate on your domain). Settings (as secrets/env vars):
   - `ASPNETCORE_ENVIRONMENT=Production`
   - `ConnectionStrings__Default` = the `easytutoring_app` connection string (`SSL Mode=Require`)
   - `App__PublicBaseUrl` = `https://your-domain`
   - `Smtp__Host/Port/User/Password/From`, `Smtp__UseTls=true` (Azure Communication Services Email, or Resend/SES SMTP)
5. **Migrations:** a Container Apps **Job** (image target `migrator`, env `EASYTUTORING_OWNER_CONNECTION`) run before each release. Never run `--seed` in production.
6. **Waitlist expiry:** the API has a built-in timer. If the app scales to zero it will not run, so either set **min replicas = 1** (small cost) or add a scheduled job that calls the expiry endpoint (to be built).
7. **Monitoring:** Container Apps logs + Application Insights (optional), and the `/health` endpoint.
8. **CI/CD:** GitHub Actions: build and test, build image, push, run migrator job, update the Container App revision.

Cost drivers (indicative): Postgres B1ms ~US$13–20 plus storage ~US$4; Container Apps likely inside the free grant at pilot scale, ~US$10–20 with one always-on small replica; registry ~US$0–5; email and domain extra.

## Option A in brief (VPS, cheapest)
A Sydney VPS (Lightsail, Vultr, DigitalOcean) running `docker compose` with the API, Postgres, and a reverse proxy (Caddy for automatic HTTPS). **You must automate backups** (nightly `pg_dump` to object storage) and patching. Good for design partners; move to managed Postgres once you have paying customers.

## Option C (AWS) notes
ECS Fargate (0.25 vCPU / 0.5 GB) + RDS PostgreSQL (db.t4g.micro) + an Application Load Balancer (the ALB alone is roughly US$20/month and dominates the bill at this scale). Use SES for email, Secrets Manager for credentials, and ECS scheduled tasks for migrations. Comparable features, higher floor cost.

## Where Kubernetes fits
Not needed for the pilot. The Dockerfile targets (`api`, `migrator`) are ready; when you have several services or real scale, add a Helm chart and move to AKS/EKS (migrator becomes a pre-install hook Job).

## Production checklist
- [ ] API connects as `easytutoring_app`; the RLS isolation tests pass in CI
- [ ] `ASPNETCORE_ENVIRONMENT=Production` (no sign-in link shown on screen, secure cookies)
- [ ] Real SMTP configured; SPF/DKIM set on the sending domain
- [ ] Automated Postgres backups and a tested restore
- [ ] Secrets in the platform secret store, not in git or images
- [ ] Privacy policy and consent flow for children's data; AU-region hosting
- [ ] Rate limits and alerts on `/health`
