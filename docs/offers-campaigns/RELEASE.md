# Offers & Campaigns — release runbook

Nothing in this runbook has been run. Each step that touches production needs
the owner's go-ahead. Steps are in order; do not skip ahead.

## 0. Before anything: separate the offers work from the push-notification work

The DeBlissSystem working folder currently also holds **unfinished, uncommitted
push-notification work from another session** (`PushNotificationsController`,
`Notifications/Push/*`, `PushDispatchWorker`, `PushRepository`, …). Three files
contain lines from both pieces of work:

- `backend/DeBliss.Application/DependencyInjection.cs`
- `backend/DeBliss.Infrastructure/DependencyInjection.cs`
- `backend/DeBliss.Infrastructure/Persistence/DeBlissDbContext.cs`
- (and `backend/DeBliss.Application/Common/Security/Permissions.cs`)

**Blocker:** the push work adds four tables to the model but has **no
migration yet**, and registers a background worker (`PushDispatchWorker`).
Deploying the API with that code before its tables exist would make the worker
fail against production. So:

1. Commit the offers work on its own (only the offers lines in the shared files).
2. Keep the push work out of the `production` branch until it has its own
   migration and its own release.
3. Re-run the backend tests on the offers-only commit. Expected: only the four
   known pre-existing failures (loyalty ×2, staff time-off, customer import).

Offers files (DeBlissSystem):
- `backend/DeBliss.Domain/Marketing/*`, `backend/DeBliss.Domain/Scheduling/Appointment.cs`
- `backend/DeBliss.Application/Marketing/*`, `Scheduling/{AppointmentService,AppointmentMapping,CustomerBookingService,IAppointmentService}.cs`,
  `Scheduling/Dtos/{SchedulingContracts,CustomerBookingContracts}.cs`, `Billing/InvoiceService.cs`
- `backend/DeBliss.Infrastructure/Persistence/{Configurations/Marketing/*,Configurations/Scheduling/AppointmentConfiguration.cs,Repositories/CampaignRepository.cs,Repositories/AppointmentRepository.cs}`
- `backend/DeBliss.Infrastructure/Persistence/Migrations/20261210064832_AddCampaigns*.cs` + `DeBlissDbContextModelSnapshot.cs`
- `backend/DeBliss.Api/Controllers/{CampaignsController,PublicCampaignsController}.cs`
- `tests/DeBliss.UnitTests/{Api/CampaignsApiTests.cs,Marketing/OfferRulesTests.cs}` + the three structural test updates
- `frontend/debliss-web/src/{api/marketing.ts,marketing/*}`, `App.tsx`, `app/router.ts`, `layout/navConfig.ts`, `layout/AppSidebar.test.tsx`, `index.css`
- `docs/offers-campaigns/*`

Offers files (DeBlissCustomerExperience): everything listed by `git status` —
`packages/api-contracts`, `packages/shared-utils`, `apps/web/**/offers*`,
`apps/web` booking wizard / proxies / nav, `apps/mobile` offers screen, book
screen, Home, Explore, after-auth.

## 1. Database (DeBlissDb) — needs approval

The migration `AddCampaigns` is **additive only**: five new tables, four new
nullable columns and one index on `Appointments`, one foreign key. No data is
changed or removed. The deploy workflow does not run migrations.

1. Confirm Azure SQL point-in-time restore is available for `DeBlissDb`
   (it is on by default) and note the current time.
2. Run `docs/offers-campaigns/migrate-to-AddCampaigns.idempotent.sql` against
   `DeBlissDb` (Azure portal query editor, SSMS or `sqlcmd`). It is
   idempotent: every migration is guarded by `__EFMigrationsHistory`, so only
   what is missing is applied, and re-running it is harmless.
3. Verify:
   ```sql
   SELECT TOP 3 MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId DESC;  -- …AddCampaigns on top
   SELECT COUNT(*) FROM Campaigns;                                                -- 0
   SELECT TOP 1 CampaignOfferId, OfferPriceSnapshot FROM Appointments;           -- columns exist, NULL
   ```

The old API keeps working with the new columns (they are nullable and unused
by it), so the database can be migrated before the API is deployed.

## 2. API — needs approval

Deployed by pushing the offers-only commit to `production` (workflow
`deploy-api-production.yml`). No new App Service settings are required.

Smoke test:
- `GET /api/public/campaigns/active` → `200 {"campaign":null,"serverTime":…}`
- `GET /api/public/services` and `GET /api/public/availability?...` still answer as before
- Sign in to the admin; Calendar, Billing and Customers load.

## 3. Admin — same push

`deploy-admin-production.yml` deploys on the same push. Smoke test: the owner
sees **Marketing** in the sidebar; the receptionist does not.

## 4. Website — needs approval

Push the customer repo's offers commit to `production`
(`deploy-web-production.yml`; it builds the shared packages first). No new
App Service settings.

Smoke test:
- `/offers` shows "New offers are on their way" (no campaign yet).
- Header, footer and mobile bar show **Offers**.
- An ordinary booking still works end to end (`/book/<service>`).

## 5. First campaign (owner, in the admin)

1. Marketing → New campaign (Draft) → add offers → **Preview**.
2. Publish (or Schedule for a future start).
3. On the website: `/offers` shows it; book one offer with a test customer
   account; check the appointment shows the offer price in the calendar; then
   cancel it and confirm the slot comes back.
4. Check the slot counter drops on the website within a minute.

## 6. iOS app — owner runs it (needs Apple login)

The Offers screen is new app code, so **one new build is needed for this first
release**. After that, offers, prices, photos, dates and slots are all data —
no further builds for content.

- App version is `1.0.0` with the build number auto-incremented by EAS
  (`appVersionSource: remote`). If 1.0.0 has already been released on the App
  Store (not just TestFlight), bump `expo.version` in `apps/mobile/app.json`
  (e.g. 1.1.0) before building; for TestFlight-only, no bump is needed.
- Build and submit:
  ```
  cd apps/mobile
  eas build --profile production --platform ios --auto-submit
  ```
- On TestFlight: Home shows the live campaign card; Explore shows the Offers
  banner; Offers screen loads, pull-to-refresh works; book an offer and see it
  in My Visits with the offer price.

Older app builds keep working; they simply do not show Offers.

## Rollback

- **Website / admin / API:** redeploy the previous commit. The new tables are
  simply unused.
- **Offers only:** pause or unpublish the campaign in the admin — customers
  stop seeing it immediately; existing bookings are untouched.
- **Database:** leave the new tables and columns in place (harmless). The
  migration's `Down` drops them and would delete offer snapshots from
  appointments — only with a deliberate decision.

## Known limits

- The SQL Server last-slot race relies on the existing deadlock→409 handling
  (proven on SQLite in tests; confirm once on a test copy if possible).
- Offer images are https links (e.g. the `website-images` storage container);
  there is no upload button in the admin.
- Views/conversion reporting is not included (no analytics exists).
