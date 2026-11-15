"use client";

import { useState } from "react";
import Link from "next/link";
import { api, ApiError, errorMessage, type Car, type PricingQuote } from "@/lib/api";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Card, CardContent } from "@/components/ui/card";
import { NativeSelect } from "@/components/ui/native-select";

export function BookingForm({
  car,
  onClose,
  regionId,
  regionConfirmed,
}: {
  car: Car;
  onClose: () => void;
  regionId: string;
  regionConfirmed: boolean;
}) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [signIn, setSignIn] = useState(false);
  const [success, setSuccess] = useState(false);
  const [kind, setKind] = useState("booking");
  async function submit(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const values = Object.fromEntries(new FormData(event.currentTarget));
    const when = new Date(String(values.when));
    if (Number.isNaN(when.getTime()) || when <= new Date()) {
      setError("Choose a future date and time.");
      return;
    }
    setBusy(true);
    setError("");
    setSignIn(false);
    try {
      if (!regionId || !regionConfirmed) throw new Error("Confirm your pricing region before continuing.");
      const quote = kind === "booking" ? await api<PricingQuote>(`/api/cars/${car.id}/pricing-quote`, {
        method: "POST", body: JSON.stringify({ regionId, regionConfirmed: true }),
      }) : null;
      const body =
        kind === "booking"
          ? {
              carId: car.id,
              name: values.name,
              email: values.email,
              phone: values.phone,
              address: values.address,
              preferredAtUtc: when.toISOString(),
              paymentMethod: "Discuss with seller",
              loanRequired: false,
              quoteToken: quote!.token,
            }
          : {
              carId: car.id,
              scheduledAtUtc: when.toISOString(),
              location: car.location,
              appointmentType: "Test drive",
              notes: "",
            };
      await api(kind === "booking" ? "/api/bookings" : "/api/appointments", {
        method: "POST",
        body: JSON.stringify(body),
      });
      setSuccess(true);
    } catch (error) {
      setError(errorMessage(error));
      setSignIn(error instanceof ApiError && error.status === 401);
    } finally {
      setBusy(false);
    }
  }
  return (
    <Card className="rounded-2xl">
      <CardContent>
        <div className="flex items-start justify-between gap-4">
          <h2 className="text-xl font-bold">{car.title}</h2>
          <Button variant="outline" size="sm" onClick={onClose} disabled={busy}>
            Close
          </Button>
        </div>
        {success ? (
          <div className="mt-4 space-y-3">
            <p role="status">
              Your request has been saved. No payment has been taken.
            </p>
            <Button asChild>
              <Link href="/dashboard">View your dashboard</Link>
            </Button>
          </div>
        ) : (
          <form onSubmit={submit} className="mt-4 space-y-4">
            <label className="block text-sm font-medium">
              Request type
              <NativeSelect
                value={kind}
                onChange={(event) => setKind(event.target.value)}
                className="mt-1 w-full"
              >
                <option value="booking">Book this car</option>
                <option value="appointment">Request a test drive</option>
              </NativeSelect>
            </label>
            {kind === "booking" && (
              <div className="grid gap-4 sm:grid-cols-2">
                <label className="text-sm font-medium">
                  Name
                  <Input
                    name="name"
                    required
                    maxLength={100}
                    autoComplete="name"
                  />
                </label>
                <label className="text-sm font-medium">
                  Email
                  <Input
                    name="email"
                    type="email"
                    required
                    maxLength={254}
                    autoComplete="email"
                  />
                </label>
                <label className="text-sm font-medium">
                  Phone
                  <Input
                    name="phone"
                    type="tel"
                    required
                    maxLength={30}
                    autoComplete="tel"
                  />
                </label>
                <label className="text-sm font-medium">
                  Address
                  <Input
                    name="address"
                    required
                    maxLength={500}
                    autoComplete="street-address"
                  />
                </label>
              </div>
            )}
            <label className="block text-sm font-medium">
              Preferred date and time (your local time)
              <Input name="when" type="datetime-local" required />
            </label>
            <p className="text-sm text-muted-foreground">
              Visit location: {car.location}. This sends a request; confirmation
              is arranged separately.
            </p>
            {error && (
              <p role="alert" className="text-sm text-destructive">
                {error}
              </p>
            )}
            {signIn && (
              <Button asChild variant="outline">
                <Link href="/dashboard">Sign in or create an account</Link>
              </Button>
            )}
            <Button type="submit" disabled={busy}>
              {busy ? "Sending…" : "Send request"}
            </Button>
          </form>
        )}
      </CardContent>
    </Card>
  );
}
