"use client";

import { useEffect, useState } from "react";
import { api, errorMessage, type Car, type City, type CityCatalog } from "@/lib/api";
import { Button } from "@/components/ui/button";
import { NativeSelect } from "@/components/ui/native-select";

export function ListingCityControl({ car, onChanged }: { car: Car; onChanged: (car: Car) => void }) {
  const [cities, setCities] = useState<City[]>([]);
  const [cityId, setCityId] = useState(car.cityId ?? "");
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState("");
  useEffect(() => { api<CityCatalog>("/api/locations/cities").then((result) => setCities(result.cities)).catch(() => {}); }, []);
  return <div className="mt-3 flex flex-wrap items-end gap-2"><label className="text-xs font-medium">Listing city
    <NativeSelect className="mt-1" value={cityId} onChange={(event) => setCityId(event.target.value)}>
      <option value="">Needs correction</option>{cities.map((city) => <option key={city.id} value={city.id}>{city.name}</option>)}
    </NativeSelect></label>
    <Button size="sm" variant="outline" disabled={busy || !cityId || cityId === car.cityId} onClick={async () => { setBusy(true); setMessage(""); try { const changed = await api<Car>(`/api/marketplace/cars/${car.id}/location`, { method: "POST", body: JSON.stringify({ cityId }) }); onChanged(changed); setMessage("City updated."); } catch (reason) { setMessage(errorMessage(reason)); } finally { setBusy(false); } }}>{busy ? "Saving…" : "Update city"}</Button>
    {message && <span role="status" className="w-full text-xs">{message}</span>}
  </div>;
}
