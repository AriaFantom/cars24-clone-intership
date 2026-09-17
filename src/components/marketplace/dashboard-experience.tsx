"use client"

import { useState } from "react"
import Link from "next/link"
import { ArrowRight, CarFront, CircleCheck, Clock3, MapPin, Plus, ShoppingBag, Tag } from "lucide-react"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Card, CardContent } from "@/components/ui/card"
import { ImagePlaceholder } from "@/components/landing/image-placeholder"
import { demoCars, formatRupees, type DemoCar } from "@/lib/demo-cars"
import { MarketplaceNav } from "./marketplace-nav"

type Status = "Listed" | "Sold" | "Bought"
type GarageCar = { car: DemoCar; status: Status; date: string; note: string }

const garage: GarageCar[] = [
  { car: demoCars[3], status: "Listed", date: "Listed 12 Sep 2026", note: "Your listing is live" },
  { car: demoCars[4], status: "Listed", date: "Listed 08 Sep 2026", note: "Buyers can discover this car" },
  { car: demoCars[1], status: "Sold", date: "Sold 22 Aug 2026", note: "Sale completed" },
  { car: demoCars[0], status: "Bought", date: "Bought 14 Jul 2026", note: "Ready for every drive" },
  { car: demoCars[5], status: "Bought", date: "Bought 04 Jun 2026", note: "In your garage" },
]

const tabs: Array<"All" | Status> = ["All", "Listed", "Sold", "Bought"]
const summary = [
  { label: "Listed cars", icon: Clock3, status: "Listed" as const },
  { label: "Sold cars", icon: CircleCheck, status: "Sold" as const },
  { label: "Bought cars", icon: ShoppingBag, status: "Bought" as const },
]

function GarageCard({ item }: { item: GarageCar }) {
  const { car } = item
  return <Card className="overflow-hidden rounded-2xl py-0 shadow-none"><CardContent className="grid gap-4 p-4 sm:grid-cols-[160px_minmax(0,1fr)_auto] sm:items-center"><ImagePlaceholder label={`${car.brand} ${car.model} photo`} className="h-32 sm:h-28" /><div className="min-w-0"><div className="mb-2 flex flex-wrap items-center gap-2"><Badge>{item.status}</Badge><span className="text-xs text-muted-foreground">{item.date}</span></div><h3 className="font-semibold">{car.year} {car.brand} {car.model}</h3><p className="mt-1 text-sm text-muted-foreground">{car.variant} · {car.distance} · {car.fuel}</p><p className="mt-2 flex items-center gap-1 text-xs text-muted-foreground"><MapPin className="size-3.5" />{car.location}</p></div><div className="sm:text-right"><strong className="text-lg">{formatRupees(car.price)}</strong><p className="mt-1 text-xs text-muted-foreground">{item.note}</p></div></CardContent></Card>
}

export function DashboardExperience() {
  const [tab, setTab] = useState<"All" | Status>("All")
  const visible = tab === "All" ? garage : garage.filter((item) => item.status === tab)

  return <>
    <MarketplaceNav active="/dashboard" />
    <main className="mx-auto w-full max-w-7xl space-y-9 px-4 py-9 sm:px-6 lg:px-8">
      <header className="flex flex-wrap items-end justify-between gap-5"><div><p className="mb-2 text-sm font-semibold text-primary">My Cars24</p><h1 className="text-3xl font-bold tracking-tight sm:text-4xl">Your car dashboard</h1><p className="mt-2 max-w-xl text-sm text-muted-foreground">See your listed cars, completed sales, and cars you have bought in one place.</p></div><div className="flex flex-wrap gap-2"><Button variant="outline" asChild><Link href="/buy-car"><CarFront className="size-4" /> Browse cars</Link></Button><Button asChild><Link href="/sell-car"><Plus className="size-4" /> Sell a car</Link></Button></div></header>
      <div className="rounded-lg border bg-muted/50 px-4 py-3 text-xs text-muted-foreground">Dashboard preview: the records below are sample data. Account and purchase data are not connected yet.</div>
      <section aria-label="Your car activity" className="grid gap-4 sm:grid-cols-3">{summary.map(({ label, icon: Icon, status }) => <Card key={label} className="rounded-2xl shadow-none"><CardContent className="flex items-center justify-between"><div><p className="text-sm text-muted-foreground">{label}</p><p className="mt-2 text-3xl font-bold">{garage.filter((item) => item.status === status).length}</p><Button variant="link" size="sm" className="mt-2 px-0" onClick={() => setTab(status)}>View cars <ArrowRight className="size-4" /></Button></div><span className="flex size-12 items-center justify-center rounded-xl bg-muted text-primary"><Icon className="size-6" /></span></CardContent></Card>)}</section>
      <section aria-labelledby="garage-heading"><div className="mb-5 flex flex-wrap items-end justify-between gap-4"><div><h2 id="garage-heading" className="text-2xl font-bold tracking-tight">Your garage</h2><p className="mt-1 text-sm text-muted-foreground">All your car activity at a glance.</p></div><span className="text-sm text-muted-foreground">{visible.length} {visible.length === 1 ? "car" : "cars"}</span></div><div role="tablist" aria-label="Filter your cars" className="mb-5 flex flex-wrap gap-2">{tabs.map((name) => <Button key={name} role="tab" aria-selected={tab === name} variant={tab === name ? "default" : "outline"} size="sm" onClick={() => setTab(name)}>{name}</Button>)}</div><div className="space-y-3">{visible.map((item) => <GarageCard key={`${item.status}-${item.car.id}`} item={item} />)}</div></section>
      <section className="grid gap-4 pb-8 md:grid-cols-2"><Card className="rounded-2xl bg-primary text-primary-foreground shadow-none"><CardContent className="flex h-full flex-col"><Tag className="size-7" /><h2 className="mt-5 text-xl font-bold">Ready to sell another car?</h2><p className="mt-2 flex-1 text-sm text-primary-foreground/80">Start with your registration number and take the next step.</p><Button variant="secondary" className="mt-5 self-start" asChild><Link href="/sell-car">Start selling <ArrowRight className="size-4" /></Link></Button></CardContent></Card><Card className="rounded-2xl shadow-none"><CardContent className="flex h-full flex-col"><CarFront className="size-7 text-primary" /><h2 className="mt-5 text-xl font-bold">Looking for your next drive?</h2><p className="mt-2 flex-1 text-sm text-muted-foreground">Explore more used cars and find one that fits your plans.</p><Button variant="outline" className="mt-5 self-start" asChild><Link href="/buy-car">Explore cars <ArrowRight className="size-4" /></Link></Button></CardContent></Card></section>
    </main>
  </>
}
