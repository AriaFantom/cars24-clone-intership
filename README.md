# Cars24 frontend

Next.js 16 + React, connected to the ASP.NET Core backend in `../backend`.

## Run locally

1. From `../backend`, run `./scripts/setup-dev.ps1` in PowerShell 7, then `dotnet run --launch-profile http`.
2. In this folder, run `npm install` and `npm run dev -- --hostname localhost`.
3. Open http://localhost:3000/dashboard and create an account. List a car on **Sell car**, browse it on **Buy used car**, and submit a booking or test-drive request. Your dashboard reads your persisted records.

The setup script creates ignored `.env.local` containing `NEXT_PUBLIC_API_URL=http://localhost:5035`. You can also copy `.env.example` to `.env.local` manually. Use `localhost` consistently for both apps. If port 3000 is occupied, stop the other server or explicitly update the backend CORS origin to the chosen port.

The shared client in `src/lib/api.ts` sends credentials and a fresh CSRF token for every write. Session cookies are HttpOnly; no password or authentication token is kept in localStorage. Failed requests show a retry/error state instead of silently falling back to demo records.

## Hosting later

Set `NEXT_PUBLIC_API_URL=https://api.example.com` before building, and serve this frontend at a sibling HTTPS domain such as `https://app.example.com`. Configure that exact frontend origin in the backend CORS allowlist. Next.js embeds public environment variables into the browser bundle, so changing this URL requires a new build. Never put secrets in `NEXT_PUBLIC_*` variables.

See the backend README for production HTTPS, proxy, cookie, database and persistent key configuration. Nothing has been deployed by the development setup.

## Checks

```powershell
npx tsc --noEmit
npm run lint
npm run build
```

The app uses a system font, so production builds do not require a font download. The backend's `scripts/smoke-test.py` verifies the API integration and security boundaries against an isolated database.

Payments, completed-sale workflows, and account recovery are not implemented. Home-page promotional content and vehicle photo placeholders remain presentational.
The dashboard now includes private offers, seller appointment decisions, conversations, price editing, and notification preferences. Signed-in saved cars persist and receive price-drop alerts. The inbox works without Firebase; push activates only after the backend Firebase settings are configured and the user enables it on a supported device. Attachments require the backend scanner service. The app manifest supports Home Screen installation.
