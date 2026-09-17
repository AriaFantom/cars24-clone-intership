"use client"

import { useState } from "react"
import Link from "next/link"
import { ArrowRight, CarFront, CheckCircle2, ClipboardCheck, IndianRupee, KeyRound } from "lucide-react"
import { Button } from "@/components/ui/button"
import { Card, CardContent } from "@/components/ui/card"
import { Input } from "@/components/ui/input"
import { ImagePlaceholder } from "@/components/landing/image-placeholder"
import { MarketplaceNav } from "./marketplace-nav"

const brands = ["Maruti Suzuki", "Hyundai", "Mahindra", "Tata", "Honda", "Renault", "Kia", "Toyota"]
const steps = [
  { title: "Tell us about your car", description: "Start with your registration number or choose its make.", icon: CarFront },
  { title: "Get a clear valuation", description: "Review the details that shape your estimated price.", icon: IndianRupee },
  { title: "Move ahead with ease", description: "Keep track of your listing from your dashboard.", icon: KeyRound },
]

export function SellCarExperience() {
  const [plate, setPlate] = useState("")
  const [selectedBrand, setSelectedBrand] = useState("")
  const [showAllBrands, setShowAllBrands] = useState(false)
  const [message, setMessage] = useState("")

  function handleSubmit(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const normalized = plate.replace(/\s/g, "").toUpperCase()
    if (!/^[A-Z]{2}\d{2}[A-Z]{1,3}\d{4}$/.test(normalized)) {
      setMessage("Enter a registration number like DL 03 AB 1234 to continue.")
      return
    }
    setMessage("Registration number noted. Choose the car brand to continue this preview.")
  }

  return (
    <>
      <MarketplaceNav active="/sell-car" brand />
      <main>
        <section className="bg-primary text-primary-foreground">
          <div className="mx-auto grid w-full max-w-7xl gap-8 px-4 py-10 sm:px-6 lg:min-h-[570px] lg:grid-cols-[minmax(0,1fr)_minmax(0,0.85fr)_350px] lg:items-center lg:gap-6 lg:px-8">
            <div className="lg:py-10"><p className="mb-4 text-sm font-semibold uppercase tracking-[0.16em] text-primary-foreground/70">Sell your car</p><h1 className="max-w-xl text-4xl font-bold leading-tight tracking-tight sm:text-5xl">Sell your car online at the best price.</h1><p className="mt-6 text-lg font-medium text-primary-foreground/85">A simple start to your next journey.</p><div className="mt-8 flex items-center gap-3 text-sm text-primary-foreground/80"><CheckCircle2 className="size-5" /> Easy details, clear next steps</div></div>
            <ImagePlaceholder label="Car handover photo" icon={KeyRound} className="h-60 border-primary-foreground/30 bg-primary-foreground/10 text-primary-foreground lg:h-[440px] [&_svg]:text-primary-foreground/70" />
            <Card className="rounded-2xl py-0 text-foreground shadow-xl"><CardContent className="p-5 sm:p-6"><h2 className="text-xl font-bold">Unlock your car’s best price</h2><p className="mt-1 text-sm text-muted-foreground">Start with your registration number.</p>
              <form className="mt-6 space-y-3" onSubmit={handleSubmit}><label htmlFor="registration" className="text-sm font-medium">Enter your car plate number</label><div className="flex overflow-hidden rounded-lg border border-input focus-within:border-ring focus-within:ring-3 focus-within:ring-ring/50"><span className="flex w-14 shrink-0 flex-col items-center justify-center bg-primary text-xs font-semibold text-primary-foreground">IND</span><Input id="registration" value={plate} onChange={(event) => { setPlate(event.target.value.toUpperCase()); setMessage("") }} placeholder="DL 03 AB 1234" autoComplete="off" className="h-14 rounded-none border-0 text-center text-lg font-bold uppercase tracking-wider shadow-none focus-visible:ring-0" maxLength={15} /></div><p className="text-xs text-muted-foreground">This is the same as your registration number.</p><Button type="submit" className="mt-3 h-10 w-full">Get instant car price <ArrowRight className="size-4" /></Button></form>
              {message && <p role="status" className="mt-3 rounded-md bg-muted p-2 text-xs text-foreground">{message}</p>}
              <div className="my-6 flex items-center gap-3 text-xs font-semibold text-muted-foreground"><span className="h-px flex-1 bg-border" />OR<span className="h-px flex-1 bg-border" /></div>
              <div className="mb-3 flex items-center justify-between gap-2"><h3 className="text-sm font-semibold">Select your brand</h3><Button variant="link" size="sm" className="px-0" onClick={() => setShowAllBrands(!showAllBrands)}>{showAllBrands ? "Show less" : "View all brands"}</Button></div>
              <div className="grid grid-cols-2 gap-2">{brands.slice(0, showAllBrands ? brands.length : 4).map((name) => <Button key={name} variant={selectedBrand === name ? "default" : "outline"} className="h-12 whitespace-normal text-xs" aria-pressed={selectedBrand === name} onClick={() => setSelectedBrand(name)}>{name}</Button>)}</div>
              {selectedBrand && <p className="mt-3 text-xs text-muted-foreground">Selected brand: <strong className="text-foreground">{selectedBrand}</strong></p>}
            </CardContent></Card>
          </div>
        </section>
        <section className="mx-auto max-w-7xl px-4 py-16 sm:px-6 lg:px-8"><div className="mb-6 flex flex-wrap items-end justify-between gap-4"><div><p className="text-sm font-semibold text-primary">How it works</p><h2 className="mt-1 text-2xl font-bold tracking-tight sm:text-3xl">Three steps toward your next move</h2></div><Button variant="outline" asChild><Link href="/dashboard">See your dashboard <ArrowRight className="size-4" /></Link></Button></div><div className="grid gap-4 md:grid-cols-3">{steps.map(({ title, description, icon: Icon }, index) => <Card key={title} className="rounded-2xl shadow-none"><CardContent><div className="mb-5 flex items-center justify-between"><span className="flex size-10 items-center justify-center rounded-xl bg-muted text-primary"><Icon className="size-5" /></span><span className="text-sm font-semibold text-muted-foreground">0{index + 1}</span></div><h3 className="font-semibold">{title}</h3><p className="mt-2 text-sm leading-relaxed text-muted-foreground">{description}</p></CardContent></Card>)}</div></section>
        <section className="mx-auto max-w-7xl px-4 pb-16 sm:px-6 lg:px-8"><div className="flex flex-wrap items-center gap-3 rounded-2xl border bg-muted/50 p-5 text-sm"><ClipboardCheck className="size-5 text-primary" /><span className="flex-1">Already started selling? Your listed and sold cars appear in your dashboard.</span><Button variant="link" asChild><Link href="/dashboard">Open dashboard <ArrowRight className="size-4" /></Link></Button></div></section>
      </main>
    </>
  )
}
