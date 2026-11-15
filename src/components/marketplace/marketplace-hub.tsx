"use client";

import { useCallback, useEffect, useState } from "react";
import { Button } from "@/components/ui/button";
import { Card, CardContent } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { NativeSelect } from "@/components/ui/native-select";
import { Textarea } from "@/components/ui/textarea";
import { Checkbox } from "@/components/ui/checkbox";
import {
  api, apiBaseUrl, errorMessage,
  type Appointment, type Car, type ChatMessage, type Conversation, type Offer, type User,
} from "@/lib/api";
import { formatRupees } from "@/lib/demo-cars";
import { NotificationSettings } from "./notification-settings";
import { RegionalPricePanel } from "./regional-price-panel";

type ConversationRow = { conversation: Conversation; unread: number };

export function MarketplaceHub({ user, myCars, section }: { user: User; myCars: Car[]; section: string }) {
  const [sellerCars, setSellerCars] = useState(myCars);
  const [offers, setOffers] = useState<Offer[]>([]);
  const [sellerAppointments, setSellerAppointments] = useState<Appointment[]>([]);
  const [conversations, setConversations] = useState<ConversationRow[]>([]);
  const [allCars, setAllCars] = useState<Car[]>([]);
  const [selected, setSelected] = useState<string | null>(null);
  const [messages, setMessages] = useState<ChatMessage[]>([]);
  const [messageCursor, setMessageCursor] = useState<string | null>(null);
  const [text, setText] = useState("");
  const [attachments, setAttachments] = useState<File[]>([]);
  const [prices, setPrices] = useState<Record<string, string>>({});
  const [revision, setRevision] = useState<Record<string, string>>({});
  const [pricingDrafts, setPricingDrafts] = useState<Record<string, { enabled: boolean; minimum: string; maximum: string; bodyType: string; isOffRoad: boolean }>>(
    Object.fromEntries(myCars.map((car) => [car.id, {
      enabled: car.pricingSettings?.enabled ?? false,
      minimum: String(car.pricingSettings?.minimumPrice ?? Math.round(car.price * .9)),
      maximum: String(car.pricingSettings?.maximumPrice ?? Math.round(car.price * 1.1)),
      bodyType: car.bodyType ?? "",
      isOffRoad: car.isOffRoad ?? false,
    }])));
  const [busy, setBusy] = useState(false);
  const [status, setStatus] = useState("");
  const refresh = useCallback(async () => {
    try {
      const [offerRows, visits, chats, cars] = await Promise.all([
        api<Offer[]>("/api/marketplace/offers"),
        api<Appointment[]>("/api/appointments/seller"),
        api<ConversationRow[]>("/api/conversations"),
        api<Car[]>("/api/cars"),
      ]);
      setOffers(offerRows); setSellerAppointments(visits); setConversations(chats); setAllCars(cars);
    } catch (error) { setStatus(errorMessage(error)); }
  }, []);
  const loadMessages = useCallback(async (conversationId: string) => {
    try {
      const page = await api<{ items: ChatMessage[]; nextCursor: string | null }>(
        `/api/conversations/${conversationId}/messages`);
      setMessages([...page.items].reverse()); setMessageCursor(page.nextCursor);
      await api(`/api/conversations/${conversationId}/read`, { method: "POST" });
    } catch (error) { setStatus(errorMessage(error)); }
  }, []);
  useEffect(() => {
    const initial = new URLSearchParams(window.location.search).get("conversation");
    if (initial) queueMicrotask(() => setSelected(initial));
    queueMicrotask(() => void refresh());
    const timer = window.setInterval(() => { if (document.visibilityState === "visible") void refresh(); }, 15000);
    const update = () => { void refresh(); if (selected) void loadMessages(selected); };
    window.addEventListener("cars24:update", update);
    return () => { window.clearInterval(timer); window.removeEventListener("cars24:update", update); };
  }, [refresh, selected, loadMessages]);
  useEffect(() => { if (selected) queueMicrotask(() => void loadMessages(selected)); }, [selected, loadMessages]);
  const carName = (id: string) => allCars.find((car) => car.id === id)?.title ?? "Car";
  async function act(path: string) {
    setBusy(true); setStatus("");
    try { await api(path, { method: "POST" }); await refresh(); setStatus("Updated."); }
    catch (error) { setStatus(errorMessage(error)); }
    finally { setBusy(false); }
  }
  async function updatePrice(carId: string) {
    const amount = Number(prices[carId]);
    if (amount < 1) return;
    setBusy(true);
    try {
      await api<Car>(`/api/marketplace/cars/${carId}/price`, { method: "POST", body: JSON.stringify({ price: amount }) });
      const changed = await api<Car>(`/api/cars/${carId}`);
      setSellerCars((cars) => cars.map((car) => car.id === carId ? changed : car));
      setStatus("Listing price updated."); await refresh();
    } catch (error) { setStatus(errorMessage(error)); }
    finally { setBusy(false); }
  }
  async function updatePricingSettings(carId: string) {
    const draft = pricingDrafts[carId];
    if (!draft) return;
    setBusy(true);
    try {
      await api<Car>(`/api/marketplace/cars/${carId}/pricing-settings`, {
        method: "POST", body: JSON.stringify({ enabled: draft.enabled,
          minimumPrice: draft.enabled ? Number(draft.minimum) : null,
          maximumPrice: draft.enabled ? Number(draft.maximum) : null,
          bodyType: draft.bodyType, isOffRoad: draft.isOffRoad }),
      });
      const changed = await api<Car>(`/api/cars/${carId}`);
      setSellerCars((cars) => cars.map((car) => car.id === carId ? changed : car));
      setStatus(draft.enabled ? "Automatic regional pricing enabled." : "Automatic regional pricing paused.");
      await refresh();
    } catch (error) { setStatus(errorMessage(error)); }
    finally { setBusy(false); }
  }
  async function revise(id: string) {
    const amount = Number(revision[id]);
    if (amount < 1) return;
    setBusy(true);
    try {
      await api(`/api/marketplace/offers/${id}/revise`, { method: "POST", body: JSON.stringify({ amount }) });
      await refresh(); setStatus("Offer revised.");
    } catch (error) { setStatus(errorMessage(error)); }
    finally { setBusy(false); }
  }
  async function sendMessage() {
    if (!selected || (!text.trim() && attachments.length === 0)) return;
    setBusy(true); setStatus("");
    try {
      const clientMessageId = crypto.randomUUID();
      const ids: string[] = [];
      for (const file of attachments) {
        const body = new FormData();
        body.set("clientMessageId", clientMessageId);
        body.set("file", file);
        const uploaded = await api<{ id: string }>(`/api/conversations/${selected}/attachments`, { method: "POST", body });
        ids.push(uploaded.id);
      }
      await api(`/api/conversations/${selected}/messages`, {
        method: "POST", body: JSON.stringify({ clientMessageId, text, attachmentIds: ids }),
      });
      setText(""); setAttachments([]); await loadMessages(selected); await refresh();
    } catch (error) { setStatus(errorMessage(error)); }
    finally { setBusy(false); }
  }
  const active = conversations.find((item) => item.conversation.id === selected)?.conversation;
  return (
    <>
      {status && <p role="status" className="rounded-lg border p-3 text-sm">{status}</p>}
      <section hidden={section !== "appointments"} className="space-y-3">
        <h2 className="text-xl font-semibold">Seller appointment requests ({sellerAppointments.length})</h2>
        {sellerAppointments.map((appointment) => (
          <Card key={appointment.id}><CardContent className="space-y-2">
            <p className="font-medium">{carName(appointment.carId)} · {new Date(appointment.scheduledAtUtc).toLocaleString()}</p>
            <p className="text-sm">Status: {appointment.status}</p>
            {appointment.status === "Pending" && <div className="flex gap-2">
              <Button size="sm" disabled={busy} onClick={() => void act(`/api/appointments/${appointment.id}/confirm`)}>Confirm</Button>
              <Button size="sm" variant="outline" disabled={busy} onClick={() => void act(`/api/appointments/${appointment.id}/decline`)}>Decline</Button>
            </div>}
          </CardContent></Card>
        ))}
        {!sellerAppointments.length && <p className="text-sm text-muted-foreground">No seller appointment requests yet.</p>}
      </section>
      <section id="offers" hidden={section !== "offers"} className="space-y-3">
        <h2 className="text-xl font-semibold">Private offers ({offers.length})</h2>
        {offers.map((offer) => (
          <Card key={offer.id}><CardContent className="space-y-2">
            <p className="font-medium">{carName(offer.carId)} · {formatRupees(offer.amount)} · {offer.status}</p>
            {offer.status === "Accepted" && <p className="text-xs text-muted-foreground">Accepted for discussion; this car is not reserved or sold.</p>}
            {offer.status === "Pending" && (offer.sellerId === user.id
              ? <div className="flex gap-2">
                  <Button size="sm" disabled={busy} onClick={() => void act(`/api/marketplace/offers/${offer.id}/accept`)}>Accept</Button>
                  <Button size="sm" variant="outline" disabled={busy} onClick={() => void act(`/api/marketplace/offers/${offer.id}/reject`)}>Reject</Button>
                </div>
              : <div className="flex flex-wrap gap-2">
                  <Input className="w-36" type="number" min="1" aria-label="Revised offer amount" placeholder="New amount"
                    value={revision[offer.id] ?? ""} onChange={(event) => setRevision({ ...revision, [offer.id]: event.target.value })} />
                  <Button size="sm" disabled={busy || Number(revision[offer.id]) < 1} onClick={() => void revise(offer.id)}>Revise</Button>
                  <Button size="sm" variant="outline" disabled={busy} onClick={() => void act(`/api/marketplace/offers/${offer.id}/withdraw`)}>Withdraw</Button>
                </div>)}
          </CardContent></Card>
        ))}
        {!offers.length && <p className="text-sm text-muted-foreground">No private offers yet.</p>}
      </section>
      <section hidden={section !== "listings"} className="space-y-3">
        <h2 className="text-xl font-semibold">Edit your listing prices</h2>
        {sellerCars.map((car) => {
          const draft = pricingDrafts[car.id] ?? { enabled: false, minimum: String(Math.round(car.price * .9)), maximum: String(Math.round(car.price * 1.1)), bodyType: car.bodyType ?? "", isOffRoad: car.isOffRoad ?? false };
          return <div key={car.id} className="space-y-3 rounded-lg border p-3 text-sm">
            <div className="flex flex-wrap items-center gap-2">
              <span className="min-w-36 flex-1">{car.title} · base {formatRupees(car.price)}</span>
              <Input className="w-36" type="number" min="1" aria-label={`New price for ${car.title}`} placeholder="New base price"
                value={prices[car.id] ?? ""} onChange={(event) => setPrices({ ...prices, [car.id]: event.target.value })} />
              <Button size="sm" disabled={busy || Number(prices[car.id]) < 1} onClick={() => void updatePrice(car.id)}>Update base price</Button>
            </div>
            <label className="flex items-center gap-2"><Checkbox checked={draft.enabled}
              onCheckedChange={(checked) => setPricingDrafts({ ...pricingDrafts, [car.id]: { ...draft, enabled: checked === true } })} />
              Automatically use regional recommended prices</label>
            <div className="flex flex-wrap items-end gap-3">
              <label className="text-xs">Vehicle body type
                <NativeSelect className="mt-1" value={draft.bodyType}
                  onChange={(event) => setPricingDrafts({ ...pricingDrafts, [car.id]: { ...draft, bodyType: event.target.value } })}>
                  <option value="">Infer when known</option><option>Hatchback</option><option>Sedan</option><option>SUV</option>
                  <option>MUV</option><option>Coupe</option><option>Other</option>
                </NativeSelect>
              </label>
              <label className="flex h-10 items-center gap-2 text-xs"><Checkbox checked={draft.isOffRoad}
                onCheckedChange={(checked) => setPricingDrafts({ ...pricingDrafts, [car.id]: { ...draft, isOffRoad: checked === true } })} /> Off-road vehicle</label>
            </div>
            {draft.enabled && <div className="flex flex-wrap gap-2">
              <Input className="w-40" type="number" min="1" aria-label={`Minimum automatic price for ${car.title}`} value={draft.minimum}
                onChange={(event) => setPricingDrafts({ ...pricingDrafts, [car.id]: { ...draft, minimum: event.target.value } })} />
              <Input className="w-40" type="number" min="1" aria-label={`Maximum automatic price for ${car.title}`} value={draft.maximum}
                onChange={(event) => setPricingDrafts({ ...pricingDrafts, [car.id]: { ...draft, maximum: event.target.value } })} />
            </div>}
            <RegionalPricePanel pricing={car.pricing} />
            <Button size="sm" variant="outline" disabled={busy || draft.enabled &&
              (Number(draft.minimum) < 1 || Number(draft.maximum) < Number(draft.minimum))}
              onClick={() => void updatePricingSettings(car.id)}>Save pricing settings</Button>
          </div>;
        })}
      </section>
      <section id="messages" hidden={section !== "messages"} className="space-y-3">
        <h2 className="text-xl font-semibold">Messages</h2>
        <div className="grid gap-4 md:grid-cols-[240px_minmax(0,1fr)]">
          <div className="space-y-2">
            {conversations.map(({ conversation, unread }) => <Button type="button" variant="outline" key={conversation.id}
              className={`h-auto w-full justify-start whitespace-normal p-3 text-left text-sm ${selected === conversation.id ? "bg-muted" : ""}`}
              onClick={() => setSelected(conversation.id)}>
              {carName(conversation.carId)} {unread > 0 && <strong>({unread} new)</strong>}
              {conversation.blockedBy && <span className="block text-xs">Blocked</span>}
            </Button>)}
            {!conversations.length && <p className="text-sm text-muted-foreground">No conversations yet.</p>}
          </div>
          {active && <Card><CardContent className="space-y-3">
            <div className="flex items-center justify-between gap-2">
              <h3 className="font-semibold">{carName(active.carId)}</h3>
              <Button size="sm" variant="outline" disabled={busy || !!active.blockedBy && active.blockedBy !== user.id}
                onClick={() => void act(`/api/conversations/${active.id}/${active.blockedBy ? "unblock" : "block"}`)}>
                {active.blockedBy ? "Unblock" : "Block"}
              </Button>
            </div>
            {messageCursor && <Button size="sm" variant="ghost" onClick={async () => {
              const page = await api<{ items: ChatMessage[]; nextCursor: string | null }>(`/api/conversations/${active.id}/messages?before=${messageCursor}`);
              setMessages((current) => [...page.items.reverse(), ...current]); setMessageCursor(page.nextCursor);
            }}>Older messages</Button>}
            <ol className="max-h-80 space-y-2 overflow-y-auto" aria-label="Conversation messages">
              {messages.map((message) => <li key={message.id}
                className={`rounded-lg p-2 text-sm ${message.senderId === user.id ? "bg-primary/10" : "bg-muted"}`}>
                <p>{message.text}</p>
                {message.attachmentIds.map((fileId) => <a key={fileId} target="_blank" rel="noopener noreferrer"
                  className="block underline" href={`${apiBaseUrl}/api/conversations/${active.id}/attachments/${fileId}`}>View attachment</a>)}
                <time className="text-xs text-muted-foreground" dateTime={message.createdAtUtc}>{new Date(message.createdAtUtc).toLocaleString()}</time>
              </li>)}
            </ol>
            {active.blockedBy ? <p className="text-sm">This conversation is blocked.</p> : <>
              <label className="block text-sm" htmlFor="chat-message">Message</label>
              <Textarea id="chat-message" maxLength={2000} className="min-h-20" value={text}
                onChange={(event) => setText(event.target.value)} />
              <label className="block text-sm">Attach images or PDFs (up to five, 10 MB each)
                <Input type="file" className="mt-1" multiple accept="image/jpeg,image/png,image/webp,application/pdf"
                  onChange={(event) => {
                    const files = [...(event.target.files ?? [])];
                    if (files.length > 5 || files.some((file) => file.size > 10 * 1024 * 1024)) {
                      setStatus("Choose up to five files, each under 10 MB."); return;
                    }
                    setAttachments(files);
                  }} />
              </label>
              <Button disabled={busy || (!text.trim() && !attachments.length)} onClick={() => void sendMessage()}>Send message</Button>
            </>}
          </CardContent></Card>}
        </div>
      </section>
      <div hidden={section !== "settings"}><NotificationSettings /></div>
    </>
  );
}
