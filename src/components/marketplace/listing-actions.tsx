"use client";

import { useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { api, errorMessage, type Car, type PricingQuote } from "@/lib/api";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";

export function ListingActions({ car, regionId, regionConfirmed }: {
  car: Car; regionId: string; regionConfirmed: boolean;
}) {
  const router = useRouter();
  const [amount, setAmount] = useState("");
  const [open, setOpen] = useState(false);
  const [status, setStatus] = useState("");
  const [busy, setBusy] = useState(false);
  async function offer() {
    setBusy(true);
    try {
      if (!regionId || !regionConfirmed) throw new Error("Confirm your pricing region before making an offer.");
      const quote = await api<PricingQuote>(`/api/cars/${car.id}/pricing-quote`, {
        method: "POST", body: JSON.stringify({ regionId, regionConfirmed: true }),
      });
      await api("/api/marketplace/offers", { method: "POST", body: JSON.stringify({
        carId: car.id, amount: Number(amount), quoteToken: quote.token,
      }) });
      setStatus("Your private offer was sent. Acceptance is an agreement to discuss the price, not a reservation.");
      setOpen(false);
    } catch (error) { setStatus(errorMessage(error)); }
    finally { setBusy(false); }
  }
  async function messageSeller() {
    setBusy(true);
    try {
      const conversation = await api<{ id: string }>("/api/conversations", {
        method: "POST", body: JSON.stringify({ carId: car.id }),
      });
      router.push(`/dashboard?conversation=${encodeURIComponent(conversation.id)}#messages`);
    } catch (error) { setStatus(errorMessage(error)); setBusy(false); }
  }
  return (
    <div className="space-y-2">
      <div className="flex gap-2">
        <Button type="button" size="sm" variant="outline" className="flex-1" onClick={() => setOpen(!open)} aria-expanded={open}>
          Make offer
        </Button>
        <Button type="button" size="sm" variant="outline" className="flex-1" onClick={() => void messageSeller()} disabled={busy}>
          Message seller
        </Button>
      </div>
      {open && (
        <div className="space-y-2 rounded-lg border p-2">
          <label htmlFor={`offer-${car.id}`} className="text-xs font-medium">Your private offer (₹)</label>
          <Input id={`offer-${car.id}`} type="number" min="1" max="1000000000" value={amount}
            onChange={(event) => setAmount(event.target.value)} />
          <Button type="button" size="sm" disabled={busy || Number(amount) < 1} onClick={() => void offer()}>Send offer</Button>
        </div>
      )}
      {status && <p role="status" className="text-xs">{status} {status.includes("sign in") && <Link className="underline" href="/dashboard">Sign in</Link>}</p>}
    </div>
  );
}
