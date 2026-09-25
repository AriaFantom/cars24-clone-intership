"""Integration/security checks against a development API; creates uniquely named test records.

Run against an isolated database: MongoSettings__DatabaseName=cars24_integration.
Usage: python scripts/smoke-test.py http://localhost:5036
"""
import http.cookiejar
import json
import secrets
import sys
import urllib.error
import urllib.request
from datetime import datetime, timedelta, timezone

BASE = sys.argv[1] if len(sys.argv) > 1 else "http://localhost:5036"
ORIGIN = "http://localhost:3000"


class Client:
    def __init__(self):
        self.cookies = http.cookiejar.CookieJar()
        self.opener = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(self.cookies))

    def call(self, path, method="GET", data=None, expected=200, csrf=True, headers=None):
        request_headers = {"Origin": ORIGIN, **(headers or {})}
        if method == "POST" and csrf:
            token, _ = self.call("/api/auth/csrf")
            request_headers["X-CSRF-TOKEN"] = token["token"]
        body = json.dumps(data).encode() if data is not None else None
        if body is not None:
            request_headers["Content-Type"] = "application/json"
        request = urllib.request.Request(BASE + path, data=body, method=method, headers=request_headers)
        try:
            response = self.opener.open(request, timeout=20)
        except urllib.error.HTTPError as error:
            response = error
        raw = response.read()
        assert response.status == expected, f"{method} {path}: expected {expected}, got {response.status}: {raw[:300]!r}"
        try:
            payload = json.loads(raw) if raw else None
        except json.JSONDecodeError:
            payload = None
        return payload, response.headers


anonymous, alice, bob = Client(), Client(), Client()
anonymous.call("/health/db")
_, headers = anonymous.call("/api/cars", "OPTIONS", expected=204, headers={"Access-Control-Request-Method": "POST", "Access-Control-Request-Headers": "content-type,x-csrf-token"})
assert headers["Access-Control-Allow-Origin"] == ORIGIN
assert headers["Access-Control-Allow-Credentials"] == "true"
_, headers = anonymous.call("/api/cars", "OPTIONS", expected=204, headers={"Origin": "https://untrusted.example", "Access-Control-Request-Method": "POST"})
assert "Access-Control-Allow-Origin" not in headers
_, headers = anonymous.call("/api/cars", "OPTIONS", expected=204, headers={"Origin": "http://localhost:3000.evil.example", "Access-Control-Request-Method": "POST"})
assert "Access-Control-Allow-Origin" not in headers
anonymous.call("/api/users/me", expected=401)
anonymous.call("/api/cars", "POST", {}, expected=401)
anonymous.call("/api/users/signup", "POST", {}, csrf=False, expected=400)
print("PASS: CORS exact origins, credentials, unauthenticated access and missing CSRF rejection")

tag = secrets.token_hex(6)
password = secrets.token_urlsafe(24)
def register(client, name):
    profile = {"fullName": f"Integration {name}", "email": f"{tag}-{name}@example.test", "phone": "+919876543210", "password": password}
    user, headers = client.call("/api/users/signup", "POST", profile, expected=201)
    assert "password" not in json.dumps(user).lower()
    cookie_headers = "; ".join(headers.get_all("Set-Cookie", []))
    assert "httponly" in cookie_headers.lower() and "samesite=lax" in cookie_headers.lower()
    current, _ = client.call("/api/users/me")
    assert current["id"] == user["id"]
    return user, profile

user_a, profile_a = register(alice, "alice")
user_b, _ = register(bob, "bob")
car, _ = alice.call("/api/cars", "POST", {"title": "Integration test car", "brand": "Tata", "model": "Nexon", "price": 700000, "location": "Test city", "category": "Cars24 owned", "specs": {"year": 2022, "km": 12000, "fuel": "Petrol", "transmission": "Manual"}}, expected=201)
assert car["category"] == "Direct seller" and "sellerId" not in car
listed, _ = anonymous.call("/api/cars")
listed_car = next(row for row in listed if row["id"] == car["id"])
assert listed_car["maintenance"]["status"] == "available"
detail, _ = anonymous.call(f'/api/cars/{car["id"]}/maintenance-estimate')
assert detail["summary"] == listed_car["maintenance"]
assert detail["annualTotal"] == detail["annualService"] + detail["annualWearAndRepairReserve"]
assert detail["sources"] and detail["researchedAt"]
anonymous.call("/api/cars/not-an-id/maintenance-estimate", expected=400)
anonymous.call("/api/cars/507f1f77bcf86cd799439011/maintenance-estimate", expected=404)
mine, _ = alice.call("/api/cars/mine")
assert car["id"] in [row["id"] for row in mine]
other, _ = bob.call("/api/cars/mine")
assert car["id"] not in [row["id"] for row in other]
when = (datetime.now(timezone.utc) + timedelta(days=2)).isoformat().replace("+00:00", "Z")
booking, _ = alice.call("/api/bookings", "POST", {"userId": user_b["id"], "carId": car["id"], "name": "Test", "phone": "+919876543210", "email": profile_a["email"], "address": "Test address", "preferredAtUtc": when, "paymentMethod": "Discuss with seller"}, expected=201)
assert booking["userId"] == user_a["id"]
appointment, _ = alice.call("/api/appointments", "POST", {"userId": user_b["id"], "carId": car["id"], "scheduledAtUtc": when, "location": "Test city", "appointmentType": "Test drive"}, expected=201)
assert appointment["userId"] == user_a["id"]
alice.call(f'/api/bookings/{booking["id"]}')
alice.call(f'/api/appointments/{appointment["id"]}')
for route in [f'/api/users/{user_a["id"]}', f'/api/bookings/{booking["id"]}', f'/api/appointments/{appointment["id"]}', f'/api/bookings/user/{user_a["id"]}', f'/api/appointments/user/{user_a["id"]}']:
    bob.call(route, expected=404)
alice.call("/api/cars", "POST", {"title": "Invalid"}, expected=400)
alice.call("/api/appointments", "POST", {"carId": car["id"], "scheduledAtUtc": "2000-01-01T00:00:00Z", "location": "Test city", "appointmentType": "Test drive"}, expected=400)
print("PASS: signup, private sessions, listings, bookings, appointments, ownership enforcement and validation")
alice.call("/api/users/logout", "POST", expected=204)
alice.call("/api/users/me", expected=401)
alice.call("/api/users/login", "POST", {"email": profile_a["email"], "password": password})
alice.call("/api/users/me")
alice.call("/api/users/logout", "POST", expected=204)
print("PASS: logout clears browser session; login restores authenticated access")

# Run last: the auth policy is shared by clients at the same IP.
limited = False
for _ in range(12):
    try:
        anonymous.call("/api/users/login", "POST", {"email": "missing@example.test", "password": password}, expected=401)
    except AssertionError as error:
        if "got 429" not in str(error):
            raise
        limited = True
        break
assert limited, "Auth requests should be rate-limited"
print("PASS: authentication rate limit")
print("All integration/security checks passed. Records are retained only in the test database.")
