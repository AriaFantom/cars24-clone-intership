"use client";

import { useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { Check, Copy, Gift, History, ShieldAlert, Users, WalletCards } from "lucide-react";
import { api, errorMessage, type DealCompletion, type EligibleDealSource, type ReferralDetails,
  type ServiceCatalog, type StaffCapabilities, type WalletSummary } from "@/lib/api";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { Badge } from "@/components/ui/badge";
import { NativeSelect } from "@/components/ui/native-select";

export function RewardsWallet({ userId }: { userId: string }) {
  const [referral, setReferral] = useState<ReferralDetails | null>(null);
  const [wallet, setWallet] = useState<WalletSummary | null>(null);
  const [catalog, setCatalog] = useState<ServiceCatalog | null>(null);
  const [sources, setSources] = useState<EligibleDealSource[]>([]);
  const [deals, setDeals] = useState<DealCompletion[]>([]);
  const [selected, setSelected] = useState("");
  const [status, setStatus] = useState("");
  const [busy, setBusy] = useState(false);
  const [copied, setCopied] = useState(false);
  const [isStaff, setIsStaff] = useState(false);

  const load = useCallback(async () => {
    try {
      const [ref, account, services, eligible, currentDeals] = await Promise.all([
        api<ReferralDetails>("/api/rewards/referral"), api<WalletSummary>("/api/rewards/wallet"),
        api<ServiceCatalog>("/api/rewards/catalog"), api<EligibleDealSource[]>("/api/rewards/deal-sources"),
        api<DealCompletion[]>("/api/rewards/deals"),
      ]);
      setReferral(ref); setWallet(account); setCatalog(services); setSources(eligible); setDeals(currentDeals);
      api<StaffCapabilities>("/api/staff/capabilities").then((access) => setIsStaff(access.isStaff)).catch(() => setIsStaff(false));
      if (eligible[0]) setSelected((current) => current || `${eligible[0].sourceType}:${eligible[0].sourceId}`);
    } catch (error) { setStatus(errorMessage(error)); }
  }, []);
  useEffect(() => { const timer = window.setTimeout(() => void load(), 0); return () => window.clearTimeout(timer); }, [load]);

  async function act(action: () => Promise<unknown>, message: string) {
    setBusy(true); setStatus("");
    try { await action(); setStatus(message); await load(); }
    catch (error) { setStatus(errorMessage(error)); }
    finally { setBusy(false); }
  }

  async function copyLink() {
    if (!referral) return;
    try { await navigator.clipboard.writeText(referral.link); setCopied(true); setTimeout(() => setCopied(false), 1800); }
    catch { setStatus("Copy was blocked. Select and copy the referral link manually."); }
  }

  if (!wallet || !referral || !catalog) return <section id="rewards"><p role="status">Loading rewards and wallet…</p></section>;
  return (
    <section id="rewards" className="space-y-5 scroll-mt-24">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
        <h2 className="text-2xl font-bold">Rewards and wallet</h2>
        <p className="mt-1 text-sm text-muted-foreground">Invite a friend. After their first eligible deal is confirmed and approved, you both receive 500 points.</p>
        </div>
        {isStaff && <Button asChild variant="outline"><Link href="/staff">Open staff review desk</Link></Button>}
      </div>
      <div className="grid gap-4 sm:grid-cols-3">
        <Metric icon={<WalletCards className="size-5" />} label="Spendable points" value={wallet.spendableBalance} />
        <Metric icon={<Gift className="size-5" />} label="Lifetime earned" value={wallet.lifetimeEarned} />
        <Metric icon={<ShieldAlert className="size-5" />} label="Recovery balance" value={wallet.recoveryBalance} warning={wallet.recoveryBalance > 0} />
      </div>
      {wallet.recoveryBalance > 0 && <div role="alert" className="rounded-xl border border-amber-300 bg-amber-50 p-4 text-sm text-amber-950">
        Redemption is paused until {wallet.recoveryBalance} recovery points are repaid by future earnings. Existing vouchers stay valid.
      </div>}
      <div className="grid gap-4 lg:grid-cols-2">
        <Card><CardContent className="space-y-4">
          <div className="flex items-center gap-2"><Users className="size-5 text-primary" /><h3 className="font-semibold">Your referral</h3></div>
          <div><p className="text-xs uppercase tracking-wide text-muted-foreground">Permanent code</p><p className="mt-1 text-2xl font-bold tracking-widest">{referral.code}</p></div>
          <div className="rounded-lg bg-muted p-3 text-sm break-all">{referral.link}</div>
          <Button type="button" variant="outline" onClick={() => void copyLink()}>{copied ? <Check className="size-4" /> : <Copy className="size-4" />}{copied ? "Copied" : "Copy referral link"}</Button>
          {referral.referredByCode && <p className="text-xs text-muted-foreground">You joined with referral code {referral.referredByCode}. Referral attribution is permanent.</p>}
        </CardContent></Card>
        <Card><CardContent className="space-y-4">
          <h3 className="font-semibold">Confirm a completed deal</h3>
          <p className="text-sm text-muted-foreground">Choose a booking, accepted offer, or conversation. The other participant must confirm before staff can review it.</p>
          {sources.length ? <>
            <label className="block text-sm font-medium">Eligible activity
              <NativeSelect className="mt-1 w-full" value={selected} onChange={(event) => setSelected(event.target.value)}>
                {sources.map((source) => <option key={`${source.sourceType}:${source.sourceId}`} value={`${source.sourceType}:${source.sourceId}`}>{source.carTitle} · {source.description} · {source.role}</option>)}
              </NativeSelect>
            </label>
            <Button disabled={busy || !selected} onClick={() => { const [sourceType, sourceId] = selected.split(":"); void act(() => api("/api/rewards/deals", { method: "POST", body: JSON.stringify({ sourceType, sourceId }) }), "Completion proposed."); }}>Propose completion</Button>
          </> : <p className="rounded-lg bg-muted p-3 text-sm">No eligible activity yet. An accepted offer, booking, or buyer–seller conversation is required.</p>}
          <p className="text-xs text-muted-foreground">Approval marks the listing sold. Referral rewards are excluded for direct deals between a referrer and the person they referred.</p>
        </CardContent></Card>
      </div>
      <Card><CardContent>
        <h3 className="font-semibold">Deal confirmations</h3>
        <div className="mt-3 space-y-3">
          {deals.map((deal) => { const confirmed = deal.buyerId === userId ? deal.buyerConfirmedAtUtc : deal.sellerConfirmedAtUtc; return <div key={deal.id} className="flex flex-wrap items-center justify-between gap-3 rounded-lg border p-3">
            <div><div className="flex items-center gap-2"><Badge>{deal.status}</Badge><span className="text-sm capitalize">{deal.sourceType}</span></div>
              <p className="mt-1 text-xs text-muted-foreground">Buyer {deal.buyerConfirmedAtUtc ? "confirmed" : "pending"} · Seller {deal.sellerConfirmedAtUtc ? "confirmed" : "pending"}</p></div>
            <div className="flex gap-2">{deal.status === "PendingConfirmations" && !confirmed && <Button size="sm" disabled={busy} onClick={() => void act(() => api(`/api/rewards/deals/${deal.id}/confirm`, { method: "POST" }), "Deal confirmed.")}>Confirm</Button>}
              {["PendingConfirmations", "AwaitingReview"].includes(deal.status) && <Button size="sm" variant="outline" disabled={busy} onClick={() => void act(() => api(`/api/rewards/deals/${deal.id}/cancel`, { method: "POST" }), "Submission cancelled.")}>Cancel</Button>}</div>
          </div>; })}
          {!deals.length && <p className="text-sm text-muted-foreground">No deal completion submissions yet.</p>}
        </div>
      </CardContent></Card>
      <div className="grid gap-4 lg:grid-cols-2">
        <Card><CardContent><div className="flex items-center gap-2"><History className="size-5 text-primary"/><h3 className="font-semibold">Points history</h3></div>
          <div className="mt-3 divide-y">{wallet.entries.map((entry) => <div key={entry.id} className="flex justify-between gap-3 py-3 text-sm"><div><p>{entry.reason}</p><p className="text-xs text-muted-foreground">{new Date(entry.createdAtUtc).toLocaleString()} · balance {entry.balanceAfter}</p></div><strong className={entry.amount >= 0 ? "text-emerald-700" : "text-destructive"}>{entry.amount > 0 ? "+" : ""}{entry.amount}</strong></div>)}{!wallet.entries.length && <p className="py-3 text-sm text-muted-foreground">Your points activity will appear here.</p>}</div>
        </CardContent></Card>
        <Card><CardContent><h3 className="font-semibold">Service vouchers</h3>
          {!catalog.redemptionEnabled && <p className="mt-3 rounded-lg bg-muted p-3 text-sm">Redemption is not open yet. Real platform services and point costs must be reviewed and enabled first.</p>}
          {catalog.services.map((service) => <div key={service.id} className="mt-3 rounded-lg border p-3"><div className="flex justify-between"><strong>{service.name}</strong><span>{service.pointCost} points</span></div><p className="mt-1 text-sm text-muted-foreground">{service.description}</p><Button className="mt-3" size="sm" disabled={busy || wallet.recoveryBalance > 0 || wallet.spendableBalance < service.pointCost} onClick={() => void act(() => api("/api/rewards/vouchers", { method: "POST", body: JSON.stringify({ serviceId: service.id, idempotencyKey: crypto.randomUUID() }) }), "Voucher requested.")}>Redeem</Button></div>)}
          <div className="mt-3 space-y-2">{wallet.vouchers.map((voucher) => <div key={voucher.id} className="flex items-center justify-between rounded-lg border p-3 text-sm"><div><p className="font-medium">{voucher.nameSnapshot}</p><p className="text-xs text-muted-foreground">{voucher.pointsCost} points · {voucher.status}</p></div>{voucher.status === "Pending" && <Button size="sm" variant="outline" disabled={busy} onClick={() => void act(() => api(`/api/rewards/vouchers/${voucher.id}/cancel`, { method: "POST", body: JSON.stringify({ note: "Cancelled by user" }) }), "Voucher cancelled and points refunded.")}>Cancel</Button>}</div>)}</div>
        </CardContent></Card>
      </div>
      {status && <p role="status" className="text-sm">{status}</p>}
    </section>
  );
}

function Metric({ icon, label, value, warning = false }: { icon: React.ReactNode; label: string; value: number; warning?: boolean }) {
  return <Card className={warning ? "border-amber-300" : ""}><CardContent className="flex items-center gap-3"><span className={warning ? "text-amber-700" : "text-primary"}>{icon}</span><div><p className="text-xs uppercase tracking-wide text-muted-foreground">{label}</p><p className="text-2xl font-bold">{value}</p></div></CardContent></Card>;
}
