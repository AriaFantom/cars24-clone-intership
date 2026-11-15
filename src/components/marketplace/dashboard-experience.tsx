"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { MarketplaceNav } from "./marketplace-nav";
import { AccountPanel } from "./account-panel";
import {
  api,
  ApiError,
  errorMessage,
  type User,
  type Car,
  type Booking,
  type Appointment,
} from "@/lib/api";
import { formatRupees } from "@/lib/demo-cars";
import { MarketplaceHub } from "./marketplace-hub";
import { revokeThisDevice } from "@/lib/push-client";
import { ListingCityControl } from "./listing-city-control";
import { RewardsWallet } from "./rewards-wallet";

export function DashboardExperience() {
  const [user, setUser] = useState<User | null>(null);
  const [cars, setCars] = useState<Car[]>([]);
  const [bookings, setBookings] = useState<
    { booking: Booking; car: Car | null }[]
  >([]);
  const [appointments, setAppointments] = useState<
    { appointment: Appointment; car: Car | null }[]
  >([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [refresh, setRefresh] = useState(0);
  useEffect(() => {
    let active = true;
    async function load() {
      setLoading(true);
      setError("");
      try {
        const current = await api<User>("/api/users/me");
        if (!active) return;
        setUser(current);
        const [listings, reservations, visits] = await Promise.all([
          api<Car[]>("/api/cars/mine"),
          api<{ booking: Booking; car: Car | null }[]>(
            `/api/bookings/user/${current.id}`,
          ),
          api<{ appointment: Appointment; car: Car | null }[]>(
            `/api/appointments/user/${current.id}`,
          ),
        ]);
        if (active) {
          setCars(listings);
          setBookings(reservations);
          setAppointments(visits);
        }
      } catch (error) {
        if (active) {
          if (error instanceof ApiError && error.status === 401) setUser(null);
          else setError(errorMessage(error));
        }
      } finally {
        if (active) setLoading(false);
      }
    }
    void load();
    return () => {
      active = false;
    };
  }, [refresh]);
  async function logout() {
    setError("");
    try {
      await revokeThisDevice().catch(() => {});
      await api("/api/users/logout", { method: "POST" });
      window.dispatchEvent(new Event("cars24:auth"));
      setUser(null);
      setCars([]);
      setBookings([]);
      setAppointments([]);
    } catch (error) {
      setError(errorMessage(error));
    }
  }
  return (
    <>
      <MarketplaceNav active="/dashboard" />
      <main className="mx-auto max-w-7xl space-y-7 px-4 py-9 sm:px-6 lg:px-8">
        <header className="flex flex-wrap items-center justify-between gap-4">
          <div>
            <h1 className="text-3xl font-bold">Your car dashboard</h1>
            {user && (
              <p className="mt-2 text-muted-foreground">
                Welcome, {user.fullName}
              </p>
            )}
          </div>
          <div className="flex gap-2">
            <Button asChild variant="outline">
              <Link href="/buy-car">Browse cars</Link>
            </Button>
            {user && (
              <Button variant="outline" onClick={logout}>
                Sign out
              </Button>
            )}
          </div>
        </header>
        {error && (
          <div role="alert" className="rounded-lg border p-4">
            <p>{error}</p>
            <Button
              className="mt-2"
              variant="outline"
              onClick={() => setRefresh(refresh + 1)}
            >
              Try again
            </Button>
          </div>
        )}
        {loading ? (
          <p role="status">Loading your account…</p>
        ) : !user ? (
          <AccountPanel
            onSignedIn={(current) => {
              setUser(current);
              setRefresh(refresh + 1);
              window.dispatchEvent(new Event("cars24:auth"));
            }}
          />
        ) : (
          <>
            <section>
              <div className="mb-4 flex items-center justify-between">
                <h2 className="text-xl font-semibold">
                  Your listings ({cars.length})
                </h2>
                <Button asChild>
                  <Link href="/sell-car">Sell a car</Link>
                </Button>
              </div>
              <div className="grid gap-4 sm:grid-cols-2">
                {cars.map((car) => (
                  <Card key={car.id}>
                    <CardContent>
                      <h3 className="font-semibold">{car.title}</h3>
                      <p>
                        {formatRupees(car.price)} · {car.location}
                      </p>
                      <p className="mt-2 text-sm text-muted-foreground">
                        Your listing is live
                      </p>
                      <ListingCityControl car={car} onChanged={(changed) => setCars((current) => current.map((item) => item.id === changed.id ? changed : item))} />
                    </CardContent>
                  </Card>
                ))}
              </div>
              {!cars.length && (
                <p className="text-muted-foreground">
                  You have no listings yet.
                </p>
              )}
            </section>
            <section>
              <h2 className="mb-4 text-xl font-semibold">
                Your bookings ({bookings.length})
              </h2>
              <div className="grid gap-4 sm:grid-cols-2">
                {bookings.map(({ booking, car }) => (
                  <Card key={booking.id}>
                    <CardContent>
                      <h3 className="font-semibold">
                        {car?.title ?? "Car unavailable"}
                      </h3>
                      <p className="mt-2 text-sm">
                        Preferred visit:{" "}
                        {new Date(booking.preferredAtUtc).toLocaleString()}
                      </p>
                      <p className="mt-2 text-sm text-muted-foreground">
                        Booking request received. No payment has been taken.
                      </p>
                    </CardContent>
                  </Card>
                ))}
              </div>
              {!bookings.length && (
                <p className="text-muted-foreground">
                  Book a car from the browsing page to get started.
                </p>
              )}
            </section>
            <section id="appointments">
              <h2 className="mb-4 text-xl font-semibold">
                Your appointments ({appointments.length})
              </h2>
              <div className="grid gap-4 sm:grid-cols-2">
                {appointments.map(({ appointment, car }) => (
                  <Card key={appointment.id}>
                    <CardContent>
                      <h3 className="font-semibold">
                        {car?.title ?? "Car unavailable"}
                      </h3>
                      <p className="mt-2 text-sm">
                        {new Date(appointment.scheduledAtUtc).toLocaleString()}{" "}
                        · {appointment.location}
                      </p>
                      <p className="mt-2 text-sm text-muted-foreground">
                        {appointment.status}
                      </p>
                      {["Pending", "Confirmed"].includes(appointment.status) && (
                        <Button size="sm" variant="outline" className="mt-2" onClick={async () => {
                          try {
                            await api(`/api/appointments/${appointment.id}/cancel`, { method: "POST" });
                            setRefresh((value) => value + 1);
                          } catch (error) { setError(errorMessage(error)); }
                        }}>Cancel appointment</Button>
                      )}
                    </CardContent>
                  </Card>
                ))}
              </div>
              {!appointments.length && (
                <p className="text-muted-foreground">
                  No appointments scheduled yet.
                </p>
              )}
            </section>
            <MarketplaceHub user={user} myCars={cars} />
            <RewardsWallet userId={user.id} />
          </>
        )}
      </main>
    </>
  );
}
