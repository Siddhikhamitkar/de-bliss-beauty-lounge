# Offers + Push notifications — combined release runbook

Nothing in this runbook has been run. Every step that touches production needs
the owner's go-ahead. Steps are in order.

Why combined: `production` in both repos is still behind the offers work, so
offers (1f76cc7 / 43350d2) and push (ce1fe7d, e5654fc, 1c7e5f9 / 839a91c)
ship together. This replaces steps 1–4 of `docs/offers-campaigns/RELEASE.md`.

## 1. Database (DeBlissDb) — needs approval

Script: `docs/push-notifications/migrate-to-AddPushReminderChannel.idempotent.sql`
(full idempotent script; every migration is guarded by `__EFMigrationsHistory`,
so only what is missing is applied, and re-running it is harmless).

What it applies on production (everything after `AddExpenses`):

| Migration | Change |
|---|---|
| `AddCampaigns` | 5 new tables, 4 nullable columns + 1 index + 1 FK on `Appointments` |
| `AddPushNotifications` | 5 new tables (`PushDevices`, `CustomerPushPreferences`, `PushNotifications`, `PushDeliveries`, …) |
| `AddPushReminderChannel` | drops and recreates one filtered unique index on `AppointmentReminders` with `Channel` added |

No data is changed or removed. The only `DROP` is that index, recreated
immediately and wider, so existing rows always satisfy it.

1. Confirm point-in-time restore is available for `DeBlissDb`; note the time.
2. Run the script (Azure portal query editor, SSMS or `sqlcmd`).
3. Verify:
   ```sql
   SELECT TOP 3 MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId DESC; -- AddPushReminderChannel on top
   SELECT COUNT(*) FROM Campaigns;      -- 0
   SELECT COUNT(*) FROM PushDevices;    -- 0
   ```

The current production API keeps working against the new schema, so the
database goes first.

## 2. API + admin — needs approval

Merge `develop` into `production` in DeBlissSystem and push
(`deploy-api-production.yml`, `deploy-admin-production.yml`).

App Service settings: **leave `Push__DispatchEnabled` unset (false) for now.**
With it off, devices can register and the owner can draft notifications, but
nothing is sent to Expo and no Push reminder rows are dispatched.

Smoke test:
- `GET /api/public/campaigns/active` → 200.
- Admin: Marketing shows Campaigns and Push notifications tabs; Calendar,
  Billing, Customers and Reminders load as before.
- WhatsApp reminders keep going out (Reminders page).

## 3. Website — needs approval

Merge `develop` into `production` in DeBlissCustomerExperience and push
(`deploy-web-production.yml`). The website has no push code; this ships offers.
Smoke test as in the offers runbook (`/offers`, ordinary booking end to end).

## 4. Push credentials — owner

iOS (the only store target in `eas.json`):
- Expo sends to iOS through an **APNs key**. `eas credentials` (or the first
  `eas build` below) offers to create one with the Apple login; accept
  "set up Push Notifications". Nothing goes into the repo.

Android (only if an Android release is planned; not configured today):
- Firebase project → Android app `com.debliss.customer` →
  `google-services.json` into `apps/mobile/`, `android.googleServicesFile`
  in `app.json`, and the FCM V1 service-account key uploaded with
  `eas credentials`. Skip for an iOS-only release.

Optional: Expo "enhanced push security" → access token as App Service setting
`Push__ExpoAccessToken`. Never in the repo or the app.

## 5. iOS build — owner (needs Apple login)

The app gains new native code (expo-notifications), so a new build is needed.
If 1.0.0 is already live on the App Store, bump `expo.version` in
`apps/mobile/app.json` first (e.g. 1.1.0).

```
cd apps/mobile
eas build --profile production --platform ios --auto-submit
```

## 6. Turn sending on — needs approval

1. App Service setting `Push__DispatchEnabled=true`; restart the API.
2. Log stream shows the push worker running, no errors.

## 7. First real test (TestFlight, owner's own phone only)

1. Install the TestFlight build, sign in with the owner's customer account,
   Profile → Notifications → turn on (permission is asked here, not at launch).
2. Admin → Marketing → Push notifications → new notification → **Send test**
   to that account. Tap it: it opens the right screen; the report shows
   Accepted / Opened.
3. Book an appointment for that account: a "Booking confirmed" push arrives;
   the Reminders page shows the Push row as "(app) Accepted".
4. Only after this, send anything to real customers — and only with approval.

## Rollback

- Stop all sending at once: `Push__DispatchEnabled=false` (or remove it).
- API / admin / website: redeploy the previous commit; new tables stay unused.
- Database: leave the new tables and index in place (harmless).
- Older app builds keep working; they just never register for push.

## 8. Long-lived app sessions (follow-up) — needs approval

Keeps customers signed in to the app (90 days from last use) instead of one hour.

1. Database: run `docs/push-notifications/migrate-to-AddAppSessions.idempotent.sql`
   (creates the `AppSessions` table and three indexes; nothing else changes).
   Run sqlcmd with `-I` (QUOTED_IDENTIFIER ON).
2. API: push `develop` to `production` (no new App Service settings).
3. App: new iOS build of 1.1.0 (build 3) — build 2 does not contain this.
   Submit build 3 for review, not build 2.

Older app builds keep working as before (signed out after an hour).
