"use client";

import { useCallback, useEffect, useState } from "react";
import { api, ApiError, errorMessage, type DealCompletion, type ServiceVoucher, type StaffCapabilities } from "@/lib/api";
import { MarketplaceNav } from "./marketplace-nav";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { Badge } from "@/components/ui/badge";

export function StaffRewardsDashboard() {
  const [capability, setCapability] = useState<StaffCapabilities | null>(null);
  const [deals, setDeals] = useState<DealCompletion[]>([]);
  const [vouchers, setVouchers] = useState<ServiceVoucher[]>([]);
  const [selected, setSelected] = useState<{ kind: "deal" | "voucher"; id: string; action: string } | null>(null);
  const [note, setNote] = useState("");
  const [reference, setReference] = useState("");
  const [status, setStatus] = useState("");
  const [busy, setBusy] = useState(false);
  const load = useCallback(async () => {
    try {
      const access = await api<StaffCapabilities>("/api/staff/capabilities"); setCapability(access);
      if (!access.isStaff) return;
      const [reviewDeals, pendingVouchers] = await Promise.all([
        api<DealCompletion[]>("/api/staff/deals"), api<ServiceVoucher[]>("/api/staff/vouchers"),
      ]); setDeals(reviewDeals); setVouchers(pendingVouchers);
    } catch (error) { if (error instanceof ApiError && error.status === 401) setStatus("Sign in with a staff-enabled account."); else setStatus(errorMessage(error)); }
  }, []);
  useEffect(() => { const timer = window.setTimeout(() => void load(), 0); return () => window.clearTimeout(timer); }, [load]);
  async function submit() {
    if (!selected || note.trim().length < 3 || (selected.kind === "deal" && reference.trim().length < 3)) return;
    setBusy(true); setStatus("");
    try {
      const path = selected.kind === "deal" ? `/api/staff/deals/${selected.id}/${selected.action}` : `/api/staff/vouchers/${selected.id}/${selected.action}`;
      await api(path, { method: "POST", body: JSON.stringify(selected.kind === "deal" ? { note, externalReference: reference } : { note }) });
      setSelected(null); setNote(""); setReference(""); setStatus("Staff action recorded in the audit trail."); await load();
    } catch (error) { setStatus(errorMessage(error)); } finally { setBusy(false); }
  }
  return <><MarketplaceNav active="/staff"/><main className="mx-auto max-w-6xl space-y-6 px-4 py-9 sm:px-6 lg:px-8">
    <header><p className="text-sm font-semibold text-primary">STAFF OPERATIONS</p><h1 className="mt-1 text-3xl font-bold">Rewards review desk</h1><p className="mt-2 text-muted-foreground">Review mutually confirmed deals and fulfill service vouchers. Every decision is recorded.</p></header>
    {!capability && <p role="status">Checking staff access…</p>}
    {capability && !capability.isStaff && <Card><CardContent><h2 className="font-semibold">Access not available</h2><p className="mt-2 text-sm text-muted-foreground">This account is not listed in the backend staff configuration.</p></CardContent></Card>}
    {capability?.isStaff && <>
      {!capability.rewardsTransactionsAvailable && <div role="alert" className="rounded-xl border border-red-300 bg-red-50 p-4 text-sm text-red-950">Approval, reversal, and voucher actions are safely disabled until MongoDB replica-set transactions are available.</div>}
      <section><h2 className="mb-3 text-xl font-semibold">Deal reviews</h2><div className="space-y-3">{deals.map((deal) => <Card key={deal.id}><CardContent className="flex flex-wrap items-center justify-between gap-4"><div><div className="flex items-center gap-2"><Badge>{deal.status}</Badge><strong>{deal.sourceType} completion</strong></div><p className="mt-2 text-xs text-muted-foreground">Listing {deal.carId} · buyer {deal.buyerConfirmedAtUtc ? "confirmed" : "pending"} · seller {deal.sellerConfirmedAtUtc ? "confirmed" : "pending"}</p></div><div className="flex gap-2">{deal.status === "AwaitingReview" && <><Button size="sm" disabled={!capability.rewardsTransactionsAvailable} onClick={() => setSelected({ kind: "deal", id: deal.id, action: "approve" })}>Approve</Button><Button size="sm" variant="outline" disabled={!capability.rewardsTransactionsAvailable} onClick={() => setSelected({ kind: "deal", id: deal.id, action: "reject" })}>Reject</Button></>}{deal.status === "Approved" && <Button size="sm" variant="outline" disabled={!capability.rewardsTransactionsAvailable} onClick={() => setSelected({ kind: "deal", id: deal.id, action: "reverse" })}>Reverse</Button>}</div></CardContent></Card>)}{!deals.length && <p className="text-sm text-muted-foreground">No deal submissions.</p>}</div></section>
      <section><h2 className="mb-3 text-xl font-semibold">Voucher fulfillment</h2><div className="space-y-3">{vouchers.map((voucher) => <Card key={voucher.id}><CardContent className="flex flex-wrap items-center justify-between gap-4"><div><div className="flex items-center gap-2"><Badge>{voucher.status}</Badge><strong>{voucher.nameSnapshot}</strong></div><p className="mt-2 text-xs text-muted-foreground">{voucher.pointsCost} points · terms frozen at request time</p></div>{voucher.status === "Pending" && <div className="flex gap-2"><Button size="sm" disabled={!capability.rewardsTransactionsAvailable} onClick={() => setSelected({ kind: "voucher", id: voucher.id, action: "fulfill" })}>Mark fulfilled</Button><Button size="sm" variant="outline" disabled={!capability.rewardsTransactionsAvailable} onClick={() => setSelected({ kind: "voucher", id: voucher.id, action: "cancel" })}>Cancel and refund</Button></div>}</CardContent></Card>)}{!vouchers.length && <p className="text-sm text-muted-foreground">No voucher requests.</p>}</div></section>
      {selected && <Card><CardContent className="space-y-4"><h2 className="font-semibold capitalize">{selected.action} {selected.kind}</h2><label className="block text-sm font-medium">Required review note<Input value={note} minLength={3} maxLength={1000} onChange={(event) => setNote(event.target.value)} /></label>{selected.kind === "deal" && <label className="block text-sm font-medium">External verification reference<Input value={reference} minLength={3} maxLength={200} onChange={(event) => setReference(event.target.value)} /></label>}<div className="flex gap-2"><Button disabled={busy || note.trim().length < 3 || (selected.kind === "deal" && reference.trim().length < 3)} onClick={() => void submit()}>Confirm audited action</Button><Button variant="outline" onClick={() => setSelected(null)}>Back</Button></div></CardContent></Card>}
    </>}
    {status && <p role="status" className="text-sm">{status}</p>}
  </main></>;
}
