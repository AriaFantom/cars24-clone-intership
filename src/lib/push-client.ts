import { api } from "@/lib/api";

export type PushConfig = {
  mode: "fcm" | "simulated";
  apiKey: string | null;
  authDomain: string | null;
  projectId: string | null;
  appId: string | null;
  messagingSenderId: string | null;
  vapidPublicKey: string | null;
};
type FirebaseCompat = {
  apps: unknown[];
  initializeApp: (config: Record<string, string | null>) => unknown;
  messaging: () => {
    getToken: (options: { vapidKey: string; serviceWorkerRegistration: ServiceWorkerRegistration }) => Promise<string>;
  };
};
declare global { interface Window { firebase?: FirebaseCompat } }

function loadScript(src: string): Promise<void> {
  return new Promise((resolve, reject) => {
    const existing = document.querySelector<HTMLScriptElement>(`script[src="${src}"]`);
    if (existing?.dataset.loaded === "true") { resolve(); return; }
    const script = existing ?? document.createElement("script");
    script.src = src;
    script.onload = () => { script.dataset.loaded = "true"; resolve(); };
    script.onerror = () => reject(new Error("Firebase could not load."));
    if (!existing) document.head.appendChild(script);
  });
}

export async function enablePush(): Promise<string> {
  if (!("serviceWorker" in navigator) || !("Notification" in window) || !window.isSecureContext)
    throw new Error("Push is unavailable in this browser. The in-app inbox still works.");
  const config = await api<PushConfig>("/api/notifications/push-config");
  if (config.mode !== "fcm" || !config.vapidPublicKey)
    throw new Error("Push is not configured yet. The in-app inbox still works.");
  const permission = await Notification.requestPermission();
  if (permission !== "granted") throw new Error("Browser notification permission was not granted.");
  const version = "11.10.0";
  await loadScript(`https://www.gstatic.com/firebasejs/${version}/firebase-app-compat.js`);
  await loadScript(`https://www.gstatic.com/firebasejs/${version}/firebase-messaging-compat.js`);
  if (!window.firebase) throw new Error("Firebase could not initialize.");
  if (!window.firebase.apps.length) window.firebase.initializeApp({
    apiKey: config.apiKey, authDomain: config.authDomain, projectId: config.projectId,
    appId: config.appId, messagingSenderId: config.messagingSenderId,
  });
  const worker = await navigator.serviceWorker.register("/firebase-messaging-sw.js", { scope: "/" });
  const installationId = await window.firebase.messaging().getToken({
    vapidKey: config.vapidPublicKey, serviceWorkerRegistration: worker,
  });
  if (!installationId) throw new Error("The browser could not register for push.");
  const previous = localStorage.getItem("cars24.pushInstallation");
  if (previous && previous !== installationId) {
    await api("/api/notifications/devices/revoke", {
      method: "POST", body: JSON.stringify({ installationId: previous }),
    });
  }
  await api("/api/notifications/devices", {
    method: "POST", body: JSON.stringify({ installationId }),
  });
  localStorage.setItem("cars24.pushInstallation", installationId);
  return installationId;
}

export async function revokeThisDevice(): Promise<void> {
  const installationId = localStorage.getItem("cars24.pushInstallation");
  if (!installationId) return;
  await api("/api/notifications/devices/revoke", {
    method: "POST", body: JSON.stringify({ installationId }),
  });
  localStorage.removeItem("cars24.pushInstallation");
}
