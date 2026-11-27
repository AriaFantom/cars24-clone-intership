"use client";

import { useEffect, useRef } from "react";
import "leaflet/dist/leaflet.css";
import type { City, Facility } from "@/lib/api";

export default function FacilityMap({ city, facilities }: { city: City; facilities: Facility[] }) {
  const element = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (!element.current) return;
    let disposed = false;
    let cleanup = () => {};
    void import("leaflet").then((module) => {
      if (disposed || !element.current) return;
      const L = module.default;
      const map = L.map(element.current, { scrollWheelZoom: false }).setView([city.center.latitude, city.center.longitude], 11);
      map.attributionControl.setPrefix(false);
      L.tileLayer(process.env.NEXT_PUBLIC_OSM_TILE_URL || "https://tile.openstreetmap.org/{z}/{x}/{y}.png", {
        maxZoom: 19,
        attribution: "© OpenStreetMap contributors · Open Database License (ODbL)",
      }).addTo(map);
      for (const facility of facilities) {
        const color = facility.platformVerified ? "#6d28d9" : "#0f766e";
        L.circleMarker([facility.latitude, facility.longitude], { radius: 8, color, fillColor: color, fillOpacity: .85, weight: 2 })
          .bindPopup(`<strong>${escapeHtml(facility.name)}</strong><br>${escapeHtml(facility.address)}<br>${facility.platformVerified ? "Verified platform location" : "Third-party service centre"}`)
          .bindTooltip(escapeHtml(facility.name), { direction: "top" }).addTo(map);
      }
      cleanup = () => map.remove();
    });
    return () => { disposed = true; cleanup(); };
  }, [city, facilities]);
  return <div ref={element} className="h-80 w-full rounded-xl border bg-muted font-sans!" role="application" aria-label={`Map of services and pickup points in ${city.name}`} />;
}

function escapeHtml(value: string) {
  return value.replace(/[&<>'"]/g, (character) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", "'": "&#39;", '"': "&quot;" })[character]!);
}
