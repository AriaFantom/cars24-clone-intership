# Cars marketplace backend

ASP.NET Core 10 API backed by MongoDB. The API covers cars, user accounts, bookings, appointments, private offers, saved-car price alerts, messaging, and notifications.

## Run locally

1. Run `./scripts/setup-dev.ps1` if this checkout is new. Start MongoDB with `docker compose up -d mongodb`. To test file attachments, also run `docker compose up -d clamav`, then set `Attachments__ClamAvHost=localhost` for a directly-run API and expose the ClamAV port locally. The Docker API service connects to the included ClamAV service automatically.
2. Run `dotnet run --launch-profile http` from this directory.
3. Open `http://localhost:5035/swagger` for the API, or use [backend.http](backend.http) for example requests. `GET /health/db` checks the MongoDB connection.

To run the API, MongoDB, and scanner in Docker, use `docker compose up --build` from this directory. The API listens on `http://localhost:5035`.

`MongoSettings__ConnectionString` and `MongoSettings__DatabaseName` override the values in `appsettings.json`. Change the example database credentials before using the Compose file outside local development. `Cors__AllowedOrigins__0` can override the default frontend origin (`http://localhost:3000`).

## API routes

| Route | Purpose |
| --- | --- |
| `GET /api/cars`, `GET /api/cars/summaries`, `GET /api/cars/{id}` | Browse cars with maintenance and regional price summaries; accepts `regionId` |
| `GET /api/cars/{id}/maintenance-estimate` | Public maintenance budget, assumptions, insights, and sources |
| `GET /api/pricing/regions`, `GET /api/pricing/context` | Supported Indian regions and selected/IP-derived context |
| `GET /api/cars/{id}/recommended-price`, `POST /api/cars/{id}/pricing-quote` | Regional explanation and 24-hour signed buyer quote |
| `POST /api/pricing/preview`, `POST /api/marketplace/cars/{id}/pricing-settings` | Seller recommendation preview and opt-in controls |
| `POST /api/cars` | Add a car |
| `POST /api/users/signup`, `POST /api/users/login`, `GET /api/users/{id}` | User accounts |
| `POST /api/bookings`, `GET /api/bookings/{id}`, `GET /api/bookings/user/{userId}` | Bookings |
| `POST /api/appointments`, `GET /api/appointments/{id}`, `GET /api/appointments/user/{userId}` | Appointments |
| `GET/POST /api/marketplace/saved-cars`, `POST /api/marketplace/cars/{id}/price` | Saved cars and seller price updates |
| `GET/POST /api/marketplace/offers`, `POST /api/marketplace/offers/{id}/{decision}` | Private offers |
| `GET/POST /api/conversations`, `GET/POST /api/conversations/{id}/messages` | Private chat |
| `POST /api/conversations/{id}/attachments`, `GET /api/conversations/{id}/attachments/{fileId}` | Scanned private files |
| `GET /api/notifications`, `GET/POST /api/notifications/preferences`, `GET /api/notifications/stream` | Inbox, choices, and live events |
| `GET /api/rewards/referral`, `GET /api/rewards/wallet`, `GET/POST /api/rewards/deals` | Referral link, points ledger, and participant deal confirmations |
| `GET /api/rewards/catalog`, `POST /api/rewards/vouchers` | Versioned service catalog and personal voucher requests |
| `GET /api/staff/capabilities`, `GET/POST /api/staff/deals`, `GET/POST /api/staff/vouchers` | Server-authorized staff review and fulfillment |

Create a user and a car first, then use their returned MongoDB IDs to create a booking or appointment. Dates are ISO 8601 UTC timestamps. User passwords are stored as salted PBKDF2 hashes and are never returned by the API.

Maintenance estimates are computed from the versioned [catalog](Maintenance/catalog.v1.json), never stored in MongoDB. The catalog records sourced service schedules and wear-cost references for six starter models. Its wear/repair reserve is an explicit budgeting assumption, and brand fallback uses a small researched model sample rather than claiming a manufacturer brand average. Listing year provides approximate age; no maintenance history is assumed. Review and update the catalog's research date, sources and planning ranges before production use.

Run `dotnet run --project tests/MaintenanceChecks.csproj` for calculation and threshold checks. Run `python scripts/smoke-test.py http://localhost:5036` against a development API configured with an isolated test database for API, CORS and booking checks.

## Regional pricing data and rules

Regional recommendations are computed from the seller's unchanged base price using the versioned [pricing rules](Pricing/rules.v1.json). The current rules apply a 3% monsoon adjustment and a 5% configured hill-market adjustment only to SUVs and off-road vehicles, compound them once, cap the result at 10%, and round to the nearest ₹1,000. They are platform planning assumptions rather than measured demand or guaranteed sale values. Fuel observations from [API Mitra](https://docs.apimitra.in/fuel/overview/) are cached daily, shown with their timestamp, omitted from current-market explanations after 48 hours, and never alter the recommendation.

IP detection is optional. Create a MaxMind account and license key, set `Pricing__GeoLiteAccountId`, `Pricing__GeoLiteLicenseKey`, and `Pricing__GeoLiteDatabasePath`, or use `GEOLITE_ACCOUNT_ID` and `GEOLITE_LICENSE_KEY` with Compose. The backend downloads the GeoLite2 City MMDB over authenticated HTTPS and refreshes it weekly; credentials stay server-side. Databases older than 35 days, private/loopback addresses, non-Indian results, and lookup failures are ignored. GeoLite locations are approximate and must be confirmed by a buyer when IP-derived. Attribution: this product includes GeoLite2 data created by MaxMind, available from [MaxMind](https://www.maxmind.com).

Automatic asking prices remain disabled until a seller enables them and confirms a minimum and maximum. A seller base-price, limit, classification, or automation change increments the listing version and invalidates older signed quotes. Scheduled daily recalculation at 06:00 Asia/Kolkata does not change the base price and does not invalidate an already issued quote. Saved-car alerts compare prices in the region recorded when the car was saved.

## Push and file security

Push starts in **simulated** mode. The API records simulated delivery separately from FCM acceptance; it does not claim that a device received a push. In-app notifications work without Firebase. To enable real push:

1. Create a Firebase project and web app, enable Cloud Messaging and its Registration API, and generate a Web Push VAPID public key.
2. Store a Firebase service-account JSON **outside the repository** on a protected backend volume. Set `Firebase__ProjectId`, `Firebase__ServiceAccountPath`, `Firebase__FrontendOrigin`, and the public web values `Firebase__Web__ApiKey`, `Firebase__Web__AuthDomain`, `Firebase__Web__AppId`, `Firebase__Web__MessagingSenderId`, and `Firebase__Web__VapidPublicKey`. Configure an HTTPS frontend origin for production.
3. Test a real device from Notification settings. The browser requests permission only when the user enables push. The server uses FCM HTTP v1 with a short-lived OAuth access token; no service credential is sent to browsers.

The web client loads Firebase's hosted compatibility scripts only when push is enabled. Keep the Firebase project, service account, and VAPID keys together. Failed FCM requests retry; invalid registrations are removed. The worker logs structured push backlog counts and scanner readiness every minute, warning when jobs have been pending over five minutes or scanning is unavailable.

Attachments require a reachable ClamAV daemon. Uploads fail closed when scanning is unavailable. JPEG, PNG, WebP, and unencrypted PDFs are accepted, up to 10 MB per file and five files per message. Stored files are accessible only to conversation participants. The worker removes unreferenced staged files after 24 hours.

## Referrals and points safety

The local Compose database now runs as a single-node replica set so paired rewards, reversals, redemptions, refunds, listing sale state, and audit events commit atomically. `scripts/setup-dev.ps1` preserves the existing data volume and updates the direct-run connection with `replicaSet=rs0&directConnection=true`. Back up the MongoDB volume before changing an existing production topology; production must use a transaction-capable replica set or sharded cluster. If transaction support is unavailable, the API reports rewards as unavailable and refuses all balance-changing actions while ordinary marketplace activity continues.

Set `Rewards__StaffUserIds__0` (or `REWARDS_STAFF_USER_ID` in Compose) to a MongoDB user ObjectId. Staff authority is never accepted from the browser and is checked on every staff request. Staff cannot decide a deal they participate in or one that could reward them. Review notes and external verification references are required and stored in an append-only audit collection.

Referral rewards are fixed at 500 points for both accounts after the referred user's first qualifying, mutually confirmed, staff-approved deal. Direct referrer–referee deals, self/overlapping identities, repeat claims, historical activity, transfers, cash withdrawal, and vehicle-price discounts are excluded. Reversals add compensating ledger entries; a negative balance becomes a recovery balance and blocks redemption until future earnings repay it.

The versioned service catalog is [Rewards/catalog.v1.json](Rewards/catalog.v1.json). It intentionally contains no enabled production services. Before enabling an item, supply a stable ID, reviewed description, positive integer point cost, fulfillment instructions, and `enabled: true`. Existing vouchers retain a snapshot of those terms. The health worker reports transaction availability, pending deal reviews, voucher backlog, and wallet/ledger reconciliation discrepancies without logging private identities or referral codes.
