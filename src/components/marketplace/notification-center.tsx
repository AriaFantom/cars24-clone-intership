"use client";

import { useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { Bell } from "lucide-react";
import { api, apiBaseUrl, type NotificationItem, type NotificationPage } from "@/lib/api";

export function NotificationCenter() {
  const [items, setItems] = useState<NotificationItem[]>([]);
  const [unread, setUnread] = useState(0);
  const [cursor, setCursor] = useState<string | null>(null);
  const [open, setOpen] = useState(false);
  const [signedIn, setSignedIn] = useState(false);
  const [error, setError] = useState("");
  const refresh = useCallback(async () => {
    try {
      const page = await api<NotificationPage>("/api/notifications");
      setItems(page.items);
      setCursor(page.nextCursor);
      setUnread(page.unread);
      setSignedIn(true);
      setError("");
    } catch {
      setSignedIn(false);
    }
  }, []);
  useEffect(() => {
    if ("serviceWorker" in navigator && window.isSecureContext)
      void navigator.serviceWorker.register("/firebase-messaging-sw.js", { scope: "/" }).catch(() => {});
    queueMicrotask(() => void refresh());
    const timer = window.setInterval(() => {
      if (document.visibilityState === "visible") void refresh();
    }, 15000);
    const onFocus = () => void refresh();
    window.addEventListener("focus", onFocus);
    window.addEventListener("cars24:auth", onFocus);
    return () => { window.clearInterval(timer); window.removeEventListener("focus", onFocus); window.removeEventListener("cars24:auth", onFocus); };
  }, [refresh]);
  useEffect(() => {
    if (!signedIn || !apiBaseUrl) return;
    const stream = new EventSource(`${apiBaseUrl}/api/notifications/stream`, { withCredentials: true });
    stream.addEventListener("update", () => {
      void refresh();
      window.dispatchEvent(new Event("cars24:update"));
    });
    return () => stream.close();
  }, [signedIn, refresh]);
  if (!signedIn) return null;
  async function markRead(item: NotificationItem) {
    try {
      if (!item.readAtUtc) await api(`/api/notifications/${item.id}/read`, { method: "POST" });
      await refresh();
    } catch { setError("Could not mark this notification as read."); }
  }
  async function loadMore() {
    if (!cursor) return;
    try {
      const page = await api<NotificationPage>(`/api/notifications?before=${cursor}`);
      setItems((current) => [...current, ...page.items]);
      setCursor(page.nextCursor);
    } catch { setError("Could not load more notifications."); }
  }
  return (
    <div className="relative">
      <button type="button" aria-label={`Notifications, ${unread} unread`} aria-expanded={open}
        onClick={() => setOpen((value) => !value)}
        className="relative rounded-full border p-2 focus-visible:outline-2 focus-visible:outline-primary">
        <Bell className="size-5" />
        {unread > 0 && <span className="absolute -right-1 -top-1 rounded-full bg-primary px-1.5 text-xs text-primary-foreground">{unread}</span>}
      </button>
      {open && (
        <section aria-label="Notifications" className="absolute right-0 z-50 mt-2 w-[min(90vw,22rem)] rounded-xl border bg-background p-3 text-foreground shadow-xl">
          <div className="flex items-center justify-between">
            <h2 className="font-semibold">Notifications</h2>
            <button type="button" className="text-xs underline" onClick={async () => {
              try { await api("/api/notifications/read-all", { method: "POST" }); await refresh(); }
              catch { setError("Could not mark notifications as read."); }
            }}>Mark all read</button>
          </div>
          {error && <p role="alert" className="mt-2 text-xs text-destructive">{error}</p>}
          <ul className="mt-2 max-h-80 space-y-1 overflow-y-auto">
            {items.map((item) => (
              <li key={item.id} className={`rounded-md p-2 text-sm ${item.readAtUtc ? "" : "bg-muted"}`}>
                <Link href={item.url} onClick={() => { void markRead(item); setOpen(false); }} className="block underline-offset-2 hover:underline">
                  {item.title}
                </Link>
                <time className="text-xs text-muted-foreground" dateTime={item.createdAtUtc}>{new Date(item.createdAtUtc).toLocaleString()}</time>
              </li>
            ))}
          </ul>
          {!items.length && <p className="py-4 text-sm text-muted-foreground">No notifications yet.</p>}
          {cursor && <button type="button" className="mt-2 text-sm underline" onClick={() => void loadMore()}>Load more</button>}
          <Link href="/dashboard#notification-settings" onClick={() => setOpen(false)} className="mt-3 block border-t pt-2 text-xs underline">Notification settings</Link>
        </section>
      )}
    </div>
  );
}
