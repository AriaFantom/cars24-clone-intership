"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { api, ApiError, errorMessage, type User } from "@/lib/api";
import { AccountPanel } from "./account-panel";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Card, CardContent } from "@/components/ui/card";

export function ListingForm() {
  const [user, setUser] = useState<User | null>(null);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [created, setCreated] = useState(false);
  useEffect(() => {
    let active = true;
    api<User>("/api/users/me")
      .then((user) => {
        if (active) setUser(user);
      })
      .catch((error) => {
        if (active && !(error instanceof ApiError && error.status === 401))
          setError(errorMessage(error));
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, []);
  async function submit(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const values = Object.fromEntries(new FormData(event.currentTarget));
    setBusy(true);
    setError("");
    try {
      await api("/api/cars", {
        method: "POST",
        body: JSON.stringify({
          title: `${values.year} ${values.brand} ${values.model}`,
          brand: values.brand,
          model: values.model,
          variant: values.variant,
          price: Number(values.price),
          location: values.location,
          specs: {
            year: Number(values.year),
            km: Number(values.km),
            fuel: values.fuel,
            transmission: values.transmission,
            owner: values.owner,
          },
        }),
      });
      setCreated(true);
    } catch (error) {
      setError(errorMessage(error));
      if (error instanceof ApiError && error.status === 401) setUser(null);
    } finally {
      setBusy(false);
    }
  }
  if (loading) return <p role="status">Loading your account…</p>;
  if (!user)
    return (
      <div className="text-foreground">
        {error && (
          <p role="alert" className="mb-3 rounded-md bg-background p-3">
            {error}
          </p>
        )}
        <AccountPanel onSignedIn={setUser} />
      </div>
    );
  return (
    <Card className="rounded-2xl text-foreground">
      <CardContent>
        <h2 className="text-xl font-bold">
          {created ? "Your listing is live" : "List your car"}
        </h2>
        {created ? (
          <div className="mt-4 space-y-4">
            <p role="status">
              Your car has been saved and is available for buyers to browse.
            </p>
            <Button asChild>
              <Link href="/dashboard">View your dashboard</Link>
            </Button>
            <Button variant="outline" onClick={() => setCreated(false)}>
              List another car
            </Button>
          </div>
        ) : (
          <form onSubmit={submit} className="mt-4 space-y-3">
            <div className="grid grid-cols-2 gap-3">
              <label className="text-sm font-medium">
                Brand
                <Input
                  name="brand"
                  required
                  maxLength={80}
                  placeholder="Hyundai"
                />
              </label>
              <label className="text-sm font-medium">
                Model
                <Input name="model" required maxLength={80} placeholder="i20" />
              </label>
            </div>
            <label className="block text-sm font-medium">
              Variant
              <Input name="variant" maxLength={100} placeholder="Sportz" />
            </label>
            <div className="grid grid-cols-2 gap-3">
              <label className="text-sm font-medium">
                Year
                <Input
                  name="year"
                  type="number"
                  required
                  min={1886}
                  max={new Date().getFullYear() + 1}
                />
              </label>
              <label className="text-sm font-medium">
                Kilometres
                <Input
                  name="km"
                  type="number"
                  required
                  min={0}
                  max={2147483647}
                />
              </label>
            </div>
            <div className="grid grid-cols-2 gap-3">
              <label className="text-sm font-medium">
                Fuel
                <select
                  name="fuel"
                  className="mt-1 h-10 w-full rounded-md border bg-background px-2"
                >
                  <option>Petrol</option>
                  <option>Diesel</option>
                  <option>Electric</option>
                  <option>Hybrid</option>
                  <option>CNG</option>
                </select>
              </label>
              <label className="text-sm font-medium">
                Transmission
                <select
                  name="transmission"
                  className="mt-1 h-10 w-full rounded-md border bg-background px-2"
                >
                  <option>Manual</option>
                  <option>Automatic</option>
                </select>
              </label>
            </div>
            <label className="block text-sm font-medium">
              Asking price (₹)
              <Input
                name="price"
                type="number"
                required
                min={1}
                max={1000000000}
              />
            </label>
            <label className="block text-sm font-medium">
              Ownership
              <select
                name="owner"
                className="mt-1 h-10 w-full rounded-md border bg-background px-2"
              >
                <option>First owner</option>
                <option>Second owner</option>
                <option>Third or later owner</option>
              </select>
            </label>
            <label className="block text-sm font-medium">
              City / locality
              <Input name="location" required maxLength={200} />
            </label>
            {error && (
              <p role="alert" className="text-sm text-destructive">
                {error}
              </p>
            )}
            <Button type="submit" className="w-full" disabled={busy}>
              {busy ? "Saving…" : "Publish listing"}
            </Button>
          </form>
        )}
      </CardContent>
    </Card>
  );
}
