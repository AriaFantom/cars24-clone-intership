"use client";

import { useEffect, useRef, useState } from "react";
import Link from "next/link";
import { api, ApiError, errorMessage, type City, type CityCatalog, type RegionalPrice, type User } from "@/lib/api";
import { AccountPanel } from "./account-panel";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Card, CardContent } from "@/components/ui/card";
import { RegionalPricePanel } from "./regional-price-panel";

export function ListingForm() {
  const [user, setUser] = useState<User | null>(null);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [created, setCreated] = useState(false);
  const [automaticPricing, setAutomaticPricing] = useState(false);
  const [cities, setCities] = useState<City[]>([]);
  const [cityId, setCityId] = useState("");
  const [preview, setPreview] = useState<RegionalPrice | null>(null);
  const formRef = useRef<HTMLFormElement>(null);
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
  useEffect(() => {
    api<CityCatalog>("/api/locations/cities").then((result) => setCities(result.cities)).catch(() => {});
  }, []);
  async function previewPrice() {
    if (!formRef.current) return;
    const values = Object.fromEntries(new FormData(formRef.current));
    const price = Number(values.price); const city = cities.find((item) => item.id === cityId);
    if (price < 1) { setError("Enter a base price before previewing."); return; }
    if (!city) { setError("Choose the listing city before previewing."); return; }
    setBusy(true); setError("");
    try {
      setPreview(await api<RegionalPrice>("/api/pricing/preview", { method: "POST", body: JSON.stringify({
        basePrice: price, brand: values.brand ?? "", model: values.model ?? "", location: city.name,
        bodyType: values.bodyType ?? "", isOffRoad: values.isOffRoad === "on", regionId: city.pricingRegionId,
        automationEnabled: automaticPricing,
        minimumPrice: automaticPricing ? Number(values.minimumPrice) || Math.round(price * .9) : null,
        maximumPrice: automaticPricing ? Number(values.maximumPrice) || Math.round(price * 1.1) : null,
      }) }));
    } catch (error) { setError(errorMessage(error)); }
    finally { setBusy(false); }
  }
  async function submit(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const values = Object.fromEntries(new FormData(event.currentTarget));
    setBusy(true);
    setError("");
    try {
      const price = Number(values.price);
      await api("/api/cars", {
        method: "POST",
        body: JSON.stringify({
          title: `${values.year} ${values.brand} ${values.model}`,
          brand: values.brand,
          model: values.model,
          variant: values.variant,
          price,
          location: cities.find((city) => city.id === cityId)?.name ?? "",
          cityId,
          bodyType: values.bodyType,
          isOffRoad: values.isOffRoad === "on",
          pricingSettings: automaticPricing ? {
            enabled: true,
            minimumPrice: Number(values.minimumPrice) || Math.round(price * .9),
            maximumPrice: Number(values.maximumPrice) || Math.round(price * 1.1),
          } : { enabled: false },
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
          <form ref={formRef} onSubmit={submit} className="mt-4 space-y-3">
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
            <div className="grid grid-cols-2 gap-3">
              <label className="text-sm font-medium">Body type
                <select name="bodyType" className="mt-1 h-10 w-full rounded-md border bg-background px-2">
                  <option value="">Infer when known</option><option>Hatchback</option><option>Sedan</option>
                  <option>SUV</option><option>MUV</option><option>Coupe</option><option>Other</option>
                </select>
              </label>
              <label className="flex items-center gap-2 self-end pb-2 text-sm font-medium">
                <input name="isOffRoad" type="checkbox" /> Off-road vehicle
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
            <label className="block text-sm font-medium">Listing city
              <select value={cityId} onChange={(event) => { setCityId(event.target.value); setPreview(null); }} required className="mt-1 h-10 w-full rounded-md border bg-background px-2">
                <option value="">Choose a supported city</option>{cities.map((city) => <option key={city.id} value={city.id}>{city.name}, {city.state}</option>)}
              </select>
              <span className="mt-1 block text-xs font-normal text-muted-foreground">Only the city is shown. Do not enter a private address.</span>
            </label>
            <fieldset className="space-y-3 rounded-lg border p-3">
              <label className="flex items-center gap-2 text-sm font-medium">
                <input type="checkbox" checked={automaticPricing} onChange={(event) => setAutomaticPricing(event.target.checked)} />
                Enable automatic regional pricing
              </label>
              <p className="text-xs text-muted-foreground">Recommended prices use platform seasonal assumptions. Your base price remains unchanged.</p>
              {automaticPricing && <div className="grid grid-cols-2 gap-3">
                <label className="text-sm">Minimum price (₹)<Input name="minimumPrice" type="number" min={1} max={1000000000} placeholder="90% of base" /></label>
                <label className="text-sm">Maximum price (₹)<Input name="maximumPrice" type="number" min={1} max={1000000000} placeholder="110% of base" /></label>
              </div>}
              <p className="text-sm">Preview region: <strong>{cities.find((city) => city.id === cityId)?.name ?? "Choose a listing city"}</strong></p>
              <Button type="button" variant="outline" disabled={busy} onClick={() => void previewPrice()}>Preview recommended price</Button>
              <RegionalPricePanel pricing={preview} />
            </fieldset>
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
