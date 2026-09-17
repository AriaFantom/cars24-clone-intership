# Cars marketplace backend

ASP.NET Core 10 API backed by MongoDB. The models and controller/service structure are adapted from the provided Cars24 sample. The API covers cars, user signup/login, bookings, and appointments.

## Run locally

1. Start MongoDB. From this directory, `docker compose up -d mongodb` starts the included local database. The default local connection is `mongodb://admin:changeme@localhost:27017` and database `mydb`.
2. Run `dotnet run --launch-profile http` from this directory.
3. Open `http://localhost:5035/swagger` for the API, or use [backend.http](backend.http) for example requests. `GET /health/db` checks the MongoDB connection.

To run both services in Docker, use `docker compose up --build` from this directory. The API then listens on `http://localhost:5000` and reaches MongoDB through the Compose network.

`MongoSettings__ConnectionString` and `MongoSettings__DatabaseName` override the values in `appsettings.json`. Change the example database credentials before using the Compose file outside local development. `Cors__AllowedOrigins__0` can override the default frontend origin (`http://localhost:3000`).

## API routes

| Route | Purpose |
| --- | --- |
| `GET /api/cars`, `GET /api/cars/summaries`, `GET /api/cars/{id}` | Browse cars |
| `POST /api/cars` | Add a car |
| `POST /api/users/signup`, `POST /api/users/login`, `GET /api/users/{id}` | User accounts |
| `POST /api/bookings`, `GET /api/bookings/{id}`, `GET /api/bookings/user/{userId}` | Bookings |
| `POST /api/appointments`, `GET /api/appointments/{id}`, `GET /api/appointments/user/{userId}` | Appointments |

Create a user and a car first, then use their returned MongoDB IDs to create a booking or appointment. Dates are ISO 8601 UTC timestamps. User passwords are stored as salted PBKDF2 hashes and are never returned by the API.

This is a development baseline, not a complete authorization system: login validates credentials but does not issue a session or token, and the other routes are not access-controlled. Add authentication/authorization before exposing it publicly. The frontend currently uses demo data and is not wired to this API.
