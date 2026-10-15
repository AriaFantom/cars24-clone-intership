"""Integration/security checks against a development API; creates uniquely named test records.

Run against an isolated database: MongoSettings__DatabaseName=cars24_integration.
Usage: python scripts/smoke-test.py http://localhost:5036
"""
import http.cookiejar
import base64
import json
import secrets
import sys
import time
import uuid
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
        except (json.JSONDecodeError, UnicodeDecodeError):
            payload = None
        return payload, response.headers

    def upload(self, path, data, filename, expected=200):
        token, _ = self.call("/api/auth/csrf")
        boundary = "cars24-" + secrets.token_hex(12)
        body = (f"--{boundary}\r\nContent-Disposition: form-data; name=\"clientMessageId\"\r\n\r\n"
                f"{self.client_message_id}\r\n--{boundary}\r\n"
                f"Content-Disposition: form-data; name=\"file\"; filename=\"{filename}\"\r\n"
                "Content-Type: application/octet-stream\r\n\r\n").encode() + data + f"\r\n--{boundary}--\r\n".encode()
        request = urllib.request.Request(BASE + path, data=body, method="POST", headers={
            "Origin": ORIGIN, "X-CSRF-TOKEN": token["token"],
            "Content-Type": f"multipart/form-data; boundary={boundary}"
        })
        try:
            response = self.opener.open(request, timeout=20)
        except urllib.error.HTTPError as error:
            response = error
        raw = response.read()
        assert response.status == expected, f"upload {path}: expected {expected}, got {response.status}: {raw[:300]!r}"
        try:
            return json.loads(raw) if raw else None
        except (json.JSONDecodeError, UnicodeDecodeError):
            return None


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
car, _ = alice.call("/api/cars", "POST", {"title": "Integration test car", "brand": "Tata", "model": "Nexon", "price": 700000, "location": "Test city", "category": "Cars24 owned", "bodyType": "SUV", "isOffRoad": False, "pricingSettings": {"enabled": False}, "specs": {"year": 2022, "km": 12000, "fuel": "Petrol", "transmission": "Manual"}}, expected=201)
assert car["category"] == "Direct seller" and "sellerId" not in car
listed, _ = anonymous.call("/api/cars")
listed_car = next(row for row in listed if row["id"] == car["id"])
assert listed_car["maintenance"]["status"] == "available"
detail, _ = anonymous.call(f'/api/cars/{car["id"]}/maintenance-estimate')
assert detail["summary"] == listed_car["maintenance"]
assert detail["annualTotal"] == detail["annualService"] + detail["annualWearAndRepairReserve"]
assert detail["sources"] and detail["researchedAt"]
regions, _ = anonymous.call("/api/pricing/regions")
assert len(regions["regions"]) == 49 and len([row for row in regions["regions"] if not row["isCity"]]) == 36
assert any(row["id"] == "city-shimla" for row in regions["regions"])
regional, _ = anonymous.call(f'/api/cars/{car["id"]}/recommended-price?regionId=city-shimla')
assert regional["recommendedPrice"] > regional["basePrice"] and regional["effectivePrice"] == regional["basePrice"]
assert regional["bodyType"] == "SUV" and regional["sellerMinimumPrice"] is None
anonymous.call(f'/api/cars/{car["id"]}/recommended-price?regionId=invalid', expected=400)
anonymous.call("/api/cars/not-an-id/maintenance-estimate", expected=400)
anonymous.call("/api/cars/507f1f77bcf86cd799439011/maintenance-estimate", expected=404)
mine, _ = alice.call("/api/cars/mine")
assert car["id"] in [row["id"] for row in mine]
other, _ = bob.call("/api/cars/mine")
assert car["id"] not in [row["id"] for row in other]
when = (datetime.now(timezone.utc) + timedelta(days=2)).isoformat().replace("+00:00", "Z")
alice_quote, _ = alice.call(f'/api/cars/{car["id"]}/pricing-quote', "POST", {"regionId": "delhi", "regionConfirmed": True})
booking, _ = alice.call("/api/bookings", "POST", {"userId": user_b["id"], "carId": car["id"], "name": "Test", "phone": "+919876543210", "email": profile_a["email"], "address": "Test address", "preferredAtUtc": when, "paymentMethod": "Discuss with seller", "quoteToken": alice_quote["token"]}, expected=201)
assert booking["userId"] == user_a["id"]
assert booking["pricingRegionId"] == "delhi" and booking["quotedAskingPrice"] == 700000
appointment, _ = alice.call("/api/appointments", "POST", {"userId": user_b["id"], "carId": car["id"], "scheduledAtUtc": when, "location": "Test city", "appointmentType": "Test drive"}, expected=201)
assert appointment["userId"] == user_a["id"]
alice.call(f'/api/bookings/{booking["id"]}')
alice.call(f'/api/appointments/{appointment["id"]}')
for route in [f'/api/users/{user_a["id"]}', f'/api/bookings/{booking["id"]}', f'/api/appointments/{appointment["id"]}', f'/api/bookings/user/{user_a["id"]}', f'/api/appointments/user/{user_a["id"]}']:
    bob.call(route, expected=404)
alice.call("/api/cars", "POST", {"title": "Invalid"}, expected=400)
alice.call("/api/appointments", "POST", {"carId": car["id"], "scheduledAtUtc": "2000-01-01T00:00:00Z", "location": "Test city", "appointmentType": "Test drive"}, expected=400)
print("PASS: signup, private sessions, listings, bookings, appointments, ownership enforcement and validation")
anonymous.call("/api/notifications", expected=401)
prefs, _ = bob.call("/api/notifications/preferences")
assert prefs["isDefault"] and prefs["preferences"]["inApp"]["message"]
preview, _ = alice.call("/api/pricing/preview", "POST", {"basePrice": 700000, "brand": "Tata", "model": "Nexon", "location": "Shimla", "bodyType": "SUV", "isOffRoad": False, "regionId": "city-shimla", "automationEnabled": True, "minimumPrice": 600000, "maximumPrice": 800000})
assert preview["recommendedPrice"] > 700000 and preview["effectivePrice"] == preview["recommendedPrice"]
stale_quote, _ = bob.call(f'/api/cars/{car["id"]}/pricing-quote', "POST", {"regionId": "city-shimla", "regionConfirmed": True})
settings, _ = alice.call(f'/api/marketplace/cars/{car["id"]}/pricing-settings', "POST", {"enabled": True, "minimumPrice": 600000, "maximumPrice": 800000})
assert settings["pricingSettings"]["enabled"]
bob.call("/api/marketplace/offers", "POST", {"carId": car["id"], "amount": 650000, "quoteToken": stale_quote["token"]}, expected=409)
bob.call(f'/api/marketplace/saved-cars/{car["id"]}', "POST", {"regionId": "city-shimla"}, expected=204)
alice.call(f'/api/marketplace/cars/{car["id"]}/price', "POST", {"price": 690000})
saved, _ = bob.call("/api/marketplace/saved-cars")
assert car["id"] in saved
bob.call(f'/api/marketplace/cars/{car["id"]}/price', "POST", {"price": 680000}, expected=404)
bob_quote, _ = bob.call(f'/api/cars/{car["id"]}/pricing-quote', "POST", {"regionId": "city-shimla", "regionConfirmed": True})
bob.call("/api/marketplace/offers", "POST", {"carId": car["id"], "amount": 650000, "quoteToken": "x" + bob_quote["token"][1:]}, expected=409)
offer, _ = bob.call("/api/marketplace/offers", "POST", {"carId": car["id"], "amount": 650000, "quoteToken": bob_quote["token"]})
assert offer["pricingRegionId"] == "city-shimla" and offer["quotedAskingPrice"] == bob_quote["estimate"]["effectivePrice"]
bob.call("/api/marketplace/offers", "POST", {"carId": car["id"], "amount": 650000, "quoteToken": bob_quote["token"]}, expected=409)
bob.call(f'/api/marketplace/offers/{offer["id"]}/accept', "POST", expected=404)
accepted, _ = alice.call(f'/api/marketplace/offers/{offer["id"]}/accept', "POST")
assert accepted["status"] == "Accepted"
alice.call(f'/api/marketplace/offers/{offer["id"]}/accept', "POST", expected=409)
seller_appointment, _ = bob.call("/api/appointments", "POST", {
    "carId": car["id"], "scheduledAtUtc": when, "location": "Test city",
    "appointmentType": "Test drive"
}, expected=201)
confirmed, _ = alice.call(f'/api/appointments/{seller_appointment["id"]}/confirm', "POST")
assert confirmed["status"] == "Confirmed"
alice.call(f'/api/appointments/{seller_appointment["id"]}/confirm', "POST", expected=409)
conversation, _ = bob.call("/api/conversations", "POST", {"carId": car["id"]})
message, _ = bob.call(f'/api/conversations/{conversation["id"]}/messages', "POST", {
    "clientMessageId": str(uuid.uuid4()), "text": "Is this car available?", "attachmentIds": []
})
messages, _ = alice.call(f'/api/conversations/{conversation["id"]}/messages')
assert messages["items"][0]["id"] == message["id"]
anonymous.call(f'/api/conversations/{conversation["id"]}/messages', expected=401)
bob.client_message_id = str(uuid.uuid4())
png = base64.b64decode("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRZkAAAAASUVORK5CYII=")
file = bob.upload(f'/api/conversations/{conversation["id"]}/attachments', png, "car.png")
assert file["mime"] == "image/png"
attached, _ = bob.call(f'/api/conversations/{conversation["id"]}/messages', "POST", {
    "clientMessageId": bob.client_message_id, "text": "Car photo", "attachmentIds": [file["id"]]
})
assert attached["attachmentIds"] == [file["id"]]
alice.call(f'/api/conversations/{conversation["id"]}/attachments/{file["id"]}')
anonymous.call(f'/api/conversations/{conversation["id"]}/attachments/{file["id"]}', expected=401)
bob.client_message_id = str(uuid.uuid4())
bob.upload(f'/api/conversations/{conversation["id"]}/attachments', b"not an image", "fake.jpg", expected=400)
bob.upload(f'/api/conversations/{conversation["id"]}/attachments', b"%PDF-1.7\n/Encrypt", "locked.pdf", expected=400)
for _ in range(12):
    buyer_alerts, _ = bob.call("/api/notifications")
    seller_alerts, _ = alice.call("/api/notifications")
    if {"priceDrop", "offer", "appointment"} <= {item["category"] for item in buyer_alerts["items"]} and \
       {"offer", "appointment", "message"} <= {item["category"] for item in seller_alerts["items"]}:
        break
    time.sleep(1)
else:
    raise AssertionError("Expected marketplace alerts were not materialized")
print("PASS: offers, seller decisions, saved-car price drops, private chat, and notifications")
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
