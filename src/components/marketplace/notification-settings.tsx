"use client";

import { useEffect, useState } from "react";
import { api, errorMessage, type NotificationPreferences } from "@/lib/api";
import { enablePush, revokeThisDevice, type PushConfig } from "@/lib/push-client";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { Input } from "@/components/ui/input";
import { Skeleton } from "@/components/ui/skeleton";
import { Separator } from "@/components/ui/separator";

const categories = [
  { key: "appointment", label: "Appointments" },
  { key: "offer", label: "Private offers" },
  { key: "priceDrop", label: "Price drops" },
  { key: "message", label: "New messages" },
  { key: "rewards", label: "Rewards and wallet" },
];

export function NotificationSettings() {
  const [settings, setSettings] = useState<NotificationPreferences | null>(null);
  const [pushMode, setPushMode] = useState<"fcm" | "simulated">("simulated");
  const [status, setStatus] = useState("");
  const [busy, setBusy] = useState(false);
  useEffect(() => {
    let active = true;
    Promise.all([
      api<{ preferences: NotificationPreferences; isDefault: boolean }>("/api/notifications/preferences"),
      api<PushConfig>("/api/notifications/push-config"),
    ]).then(([result, config]) => {
      if (!active) return;
      setSettings({
        ...result.preferences,
        timeZone: result.isDefault ? Intl.DateTimeFormat().resolvedOptions().timeZone : result.preferences.timeZone,
      });
      setPushMode(config.mode);
    }).catch((error) => { if (active) setStatus(errorMessage(error)); });
    return () => { active = false; };
  }, []);
  async function save() {
    if (!settings) return;
    setBusy(true);
    try {
      await api("/api/notifications/preferences", { method: "POST", body: JSON.stringify(settings) });
      setStatus("Notification settings saved.");
    } catch (error) { setStatus(errorMessage(error)); }
    finally { setBusy(false); }
  }
  if (!settings) return <div role="status" aria-label="Loading notification settings" className="space-y-3"><Skeleton className="h-7 w-56" /><Skeleton className="h-40 w-full" /><Skeleton className="h-10 w-36" /></div>;
  return (
    <section id="notification-settings" className="space-y-4 rounded-xl border p-4">
      <div>
        <h2 className="text-xl font-semibold">Notification settings</h2>
        <p className="text-sm text-muted-foreground">Choose the updates you want in your inbox and on this device.</p>
      </div>
      <div className="grid grid-cols-[1fr_auto_auto] gap-x-4 gap-y-3 text-sm">
        <span />
        <strong>In-app</strong>
        <strong>Push</strong>
        {categories.map(({ key, label }) => (
          <div key={key} className="contents">
            <span>{label}</span>
            <Checkbox aria-label={`${label} in-app`} checked={settings.inApp[key] ?? false}
              onCheckedChange={(checked) => setSettings((value) => value && ({ ...value, inApp: { ...value.inApp, [key]: checked === true } }))} />
            <Checkbox aria-label={`${label} push`} checked={settings.push[key] ?? false}
              onCheckedChange={(checked) => setSettings((value) => value && ({ ...value, push: { ...value.push, [key]: checked === true } }))} />
          </div>
        ))}
      </div>
      <label className="flex items-center gap-2 text-sm">
        <Checkbox checked={settings.pushPaused}
          onCheckedChange={(checked) => setSettings({ ...settings, pushPaused: checked === true })} />
        Pause all push alerts
      </label>
      <Separator />
      <div className="space-y-2 pt-1">
        <label className="flex items-center gap-2 text-sm">
          <Checkbox checked={settings.quietHoursEnabled}
            onCheckedChange={(checked) => setSettings({ ...settings, quietHoursEnabled: checked === true })} />
          Use quiet hours for push alerts
        </label>
        {settings.quietHoursEnabled && (
          <div className="flex flex-wrap gap-3 text-sm">
            <label className="space-y-1">From <Input type="time" value={settings.quietStart}
              onChange={(event) => setSettings({ ...settings, quietStart: event.target.value })} /></label>
            <label className="space-y-1">Until <Input type="time" value={settings.quietEnd}
              onChange={(event) => setSettings({ ...settings, quietEnd: event.target.value })} /></label>
            <label className="space-y-1">Timezone <Input className="w-48" value={settings.timeZone}
              onChange={(event) => setSettings({ ...settings, timeZone: event.target.value })} /></label>
          </div>
        )}
      </div>
      <div className="flex flex-wrap gap-2">
        <Button onClick={() => void save()} disabled={busy}>Save settings</Button>
        {pushMode === "fcm" ? (
          <>
            <Button type="button" variant="outline" onClick={() => void enablePush().then(() => setStatus("Push enabled on this device."))
              .catch((error) => setStatus(errorMessage(error)))}>Enable push on this device</Button>
            <Button type="button" variant="outline" onClick={() => void revokeThisDevice().then(() => setStatus("Push disabled on this device."))
              .catch((error) => setStatus(errorMessage(error)))}>Disable this device</Button>
          </>
        ) : <p className="self-center text-sm text-muted-foreground">Push is not configured. In-app alerts are available.</p>}
      </div>
      <p className="text-xs text-muted-foreground">On supported iPhones and iPads, add this site to your Home Screen before enabling push. Browser permission is requested only when you select “Enable push.”</p>
      {status && <p role="status" className="text-sm">{status}</p>}
    </section>
  );
}
