"use client";

import { useCallback, useEffect, useState } from "react";
import Link from "next/link";
import { Bell } from "lucide-react";
import { api, apiBaseUrl, type NotificationItem, type NotificationPage } from "@/lib/api";
import { Button } from "@/components/ui/button";
import { Badge } from "@/components/ui/badge";
import { Separator } from "@/components/ui/separator";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";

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
    <Popover open={open} onOpenChange={setOpen}>
      <PopoverTrigger asChild>
        <Button type="button" variant="outline" size="icon" aria-label={`Notifications, ${unread} unread`}
          className="relative">
          <Bell aria-hidden="true" />
          {unread > 0 && <Badge aria-hidden="true" className="absolute -right-1 -top-1">{unread > 99 ? "99+" : unread}</Badge>}
        </Button>
      </PopoverTrigger>
        <PopoverContent aria-label="Notifications" align="end" collisionPadding={12}>
          <div className="flex items-center justify-between">
            <h2 className="font-semibold">Notifications</h2>
            <Button type="button" variant="link" onClick={async () => {
              try { await api("/api/notifications/read-all", { method: "POST" }); await refresh(); }
              catch { setError("Could not mark notifications as read."); }
            }}>Mark all read</Button>
          </div>
          {error && <p role="alert" className="mt-2 text-xs text-destructive">{error}</p>}
          <ul className="mt-2 max-h-80 space-y-1 overflow-y-auto">
            {items.map((item) => (
              <li key={item.id} className={`rounded-md p-2 text-sm ${item.readAtUtc ? "" : "bg-muted"}`}>
                <Link href={item.url.startsWith("/") && !item.url.startsWith("//") && !item.url.includes("\\") ? item.url : "/dashboard"} onClick={() => { void markRead(item); setOpen(false); }} className="block underline-offset-2 hover:underline">
                  {item.title}
                </Link>
                <time className="text-xs text-muted-foreground" dateTime={item.createdAtUtc}>{new Date(item.createdAtUtc).toLocaleString()}</time>
              </li>
            ))}
          </ul>
          {!items.length && <p className="py-4 text-sm text-muted-foreground">No notifications yet.</p>}
          {cursor && <Button type="button" variant="link" onClick={() => void loadMore()}>Load more</Button>}
          <Separator />
          <Button asChild variant="link" className="justify-start"><Link href="/dashboard?section=settings" onClick={() => setOpen(false)}>Notification settings</Link></Button>
        </PopoverContent>
    </Popover>
  );
}
