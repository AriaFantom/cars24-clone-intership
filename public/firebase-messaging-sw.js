self.addEventListener("push", (event) => {
  let payload = {};
  try { payload = event.data ? event.data.json() : {}; } catch {}
  const target = payload?.fcmMessage?.webpush?.fcm_options?.link || payload?.data?.url || "/dashboard";
  let path = "/dashboard";
  try {
    const url = new URL(target, self.location.origin);
    if (url.origin === self.location.origin) path = url.pathname + url.search + url.hash;
  } catch {}
  event.waitUntil(self.registration.showNotification("Cars24 update", {
    body: "Open the app to see your update.",
    icon: "/icon-192.png",
    tag: payload?.data?.eventId || "cars24-update",
    data: { path }
  }));
});
self.addEventListener("notificationclick", (event) => {
  event.notification.close();
  const path = event.notification.data?.path || "/dashboard";
  event.waitUntil(self.clients.openWindow(path));
});
