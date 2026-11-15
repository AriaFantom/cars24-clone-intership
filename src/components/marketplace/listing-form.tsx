"use client";

import { useEffect, useId, useRef, useState, type ComponentProps } from "react";
import Link from "next/link";
import { ArrowLeft, ArrowRight, Check, CheckCircle2 } from "lucide-react";
import { api, ApiError, errorMessage, type City, type CityCatalog, type RegionalPrice, type User } from "@/lib/api";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Accordion, AccordionContent, AccordionItem, AccordionTrigger } from "@/components/ui/accordion";
import { Field, FieldDescription, FieldError, FieldGroup, FieldLabel, FieldLegend, FieldSet } from "@/components/ui/field";
import { NativeSelect, NativeSelectOption } from "@/components/ui/native-select";
import { Checkbox } from "@/components/ui/checkbox";
import { Switch } from "@/components/ui/switch";
import { Separator } from "@/components/ui/separator";
import { Skeleton } from "@/components/ui/skeleton";
import { AccountPanel } from "./account-panel";
import { RegionalPricePanel } from "./regional-price-panel";
import { cn } from "@/lib/utils";

const maximumPrice = 1_000_000_000;
const steps = [
  { label: "Vehicle", title: "Vehicle details" },
  { label: "Specifications", title: "Specifications" },
  { label: "Price & location", title: "Price and location" },
] as const;

function ListingInput({ label, ...props }: ComponentProps<typeof Input> & { label: string }) {
  const id = useId();
  return (
    <Field className="min-w-0">
      <FieldLabel htmlFor={id}>{label}</FieldLabel>
      <Input id={id} {...props} />
    </Field>
  );
}

function ListingSelect({ label, options, placeholder, ...props }: ComponentProps<typeof NativeSelect> & {
  label: string;
  options: (string | { label: string; value: string })[];
  placeholder?: string;
}) {
  const id = useId();
  return (
    <Field className="min-w-0">
      <FieldLabel htmlFor={id}>{label}</FieldLabel>
      <NativeSelect id={id} className="w-full" {...props}>
        {placeholder && <NativeSelectOption value="">{placeholder}</NativeSelectOption>}
        {options.map((option) => typeof option === "string"
          ? <NativeSelectOption key={option}>{option}</NativeSelectOption>
          : <NativeSelectOption key={option.value} value={option.value}>{option.label}</NativeSelectOption>)}
      </NativeSelect>
    </Field>
  );
}

export function ListingForm() {
  const [user, setUser] = useState<User | null>(null);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [previewBusy, setPreviewBusy] = useState(false);
  const [error, setError] = useState("");
  const [previewError, setPreviewError] = useState("");
  const [created, setCreated] = useState(false);
  const [step, setStep] = useState(0);
  const [automaticPricing, setAutomaticPricing] = useState(false);
  const [minimum, setMinimum] = useState("");
  const [maximum, setMaximum] = useState("");
  const [cities, setCities] = useState<City[] | null>(null);
  const [cityError, setCityError] = useState("");
  const [cityRetry, setCityRetry] = useState(0);
  const [preview, setPreview] = useState<RegionalPrice | null>(null);
  const formRef = useRef<HTMLFormElement>(null);
  const stepTitleRef = useRef<HTMLLegendElement>(null);
  const previewRevision = useRef(0);

  useEffect(() => {
    let active = true;
    api<User>("/api/users/me")
      .then((account) => { if (active) setUser(account); })
      .catch((reason) => {
        if (active && !(reason instanceof ApiError && reason.status === 401)) setError(errorMessage(reason));
      })
      .finally(() => { if (active) setLoading(false); });
    return () => { active = false; };
  }, []);

  useEffect(() => {
    const controller = new AbortController();
    api<CityCatalog>("/api/locations/cities", {
      signal: AbortSignal.any([controller.signal, AbortSignal.timeout(15000)]),
    })
      .then((result) => {
        if (controller.signal.aborted) return;
        setCities(result.cities);
        if (!result.cities.length) setCityError("No listing cities are available. Try again shortly.");
      })
      .catch(() => {
        if (!controller.signal.aborted) setCityError("Couldn’t load the listing cities.");
      });
    return () => controller.abort();
  }, [cityRetry]);

  function invalidatePreview() {
    previewRevision.current++;
    setPreview(null);
    setPreviewError("");
  }

  function readListing(form: HTMLFormElement) {
    const values = new FormData(form);
    const text = (name: string) => String(values.get(name) ?? "").trim();
    const price = Number(text("price"));
    const city = cities?.find((item) => item.id === text("cityId"));
    const limits = {
      minimumPrice: minimum ? Number(minimum) : Math.max(1, Math.round(price * 0.9)),
      maximumPrice: maximum ? Number(maximum) : Math.min(maximumPrice, Math.round(price * 1.1)),
    };
    return { text, price, city, limits };
  }

  function validLimits({ minimumPrice, maximumPrice: upper }: ReturnType<typeof readListing>["limits"]) {
    return Number.isInteger(minimumPrice) && Number.isInteger(upper) &&
      minimumPrice >= 1 && upper <= maximumPrice && minimumPrice <= upper;
  }

  async function previewPrice() {
    if (!formRef.current) return;
    const { text, price, city, limits } = readListing(formRef.current);
    if (!Number.isInteger(price) || price < 1 || price > maximumPrice) {
      setPreviewError("Enter a valid asking price to preview your recommendation.");
      return;
    }
    if (!city) {
      setPreviewError("Choose the listing city to preview your recommendation.");
      return;
    }
    if (automaticPricing && !validLimits(limits)) {
      setPreviewError("Enter valid price limits. The minimum must be at or below the maximum.");
      return;
    }

    const revision = ++previewRevision.current;
    setPreviewBusy(true);
    setPreviewError("");
    try {
      const result = await api<RegionalPrice>("/api/pricing/preview", {
        method: "POST",
        body: JSON.stringify({
          basePrice: price, brand: text("brand"), model: text("model"), location: city.name,
          bodyType: text("bodyType"), isOffRoad: text("isOffRoad") === "on", regionId: city.pricingRegionId,
          automationEnabled: automaticPricing,
          minimumPrice: automaticPricing ? limits.minimumPrice : null,
          maximumPrice: automaticPricing ? limits.maximumPrice : null,
        }),
      });
      if (revision === previewRevision.current) setPreview(result);
    } catch (reason) {
      if (revision === previewRevision.current) setPreviewError(errorMessage(reason));
    } finally {
      setPreviewBusy(false);
    }
  }

  function goToStep(next: number) {
    setError("");
    setStep(next);
    requestAnimationFrame(() => stepTitleRef.current?.focus());
  }

  async function submit(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (busy) return;
    const controls = event.currentTarget.querySelectorAll<HTMLInputElement | HTMLSelectElement>(
      "[data-listing-step]:not([hidden]) :is(input, select)",
    );
    for (const control of controls) {
      if (control.willValidate && !control.reportValidity()) return;
    }
    if (step < steps.length - 1) {
      goToStep(step + 1);
      return;
    }
    const { text, price, city, limits } = readListing(event.currentTarget);
    if (!city) { setError("Choose the city where the car is listed."); return; }
    if (automaticPricing && !validLimits(limits)) {
      setError("Check your regional price limits. The minimum must be at or below the maximum.");
      return;
    }
    setBusy(true);
    setError("");
    try {
      const brand = text("brand");
      const model = text("model");
      await api("/api/cars", {
        method: "POST",
        body: JSON.stringify({
          title: [text("year"), brand, model].join(" "),
          brand,
          model,
          variant: text("variant"),
          price,
          location: city.name,
          cityId: city.id,
          bodyType: text("bodyType"),
          isOffRoad: text("isOffRoad") === "on",
          pricingSettings: automaticPricing ? { enabled: true, ...limits } : { enabled: false },
          specs: {
            year: Number(text("year")),
            km: Number(text("km")),
            fuel: text("fuel"),
            transmission: text("transmission"),
            owner: text("owner"),
          },
        }),
      });
      setCreated(true);
    } catch (reason) {
      setError(errorMessage(reason));
      if (reason instanceof ApiError && reason.status === 401) {
        setStep(0);
        setUser(null);
      }
    } finally {
      setBusy(false);
    }
  }

  if (loading) {
    return (
      <Card aria-label="Loading your account" aria-busy="true">
        <CardHeader><Skeleton className="h-7 w-44" /><Skeleton className="h-5 w-56 max-w-full" /></CardHeader>
        <CardContent><Skeleton className="h-56 w-full" /></CardContent>
      </Card>
    );
  }
  if (!user) {
    return (
      <div className="flex min-w-0 flex-col gap-4">
        {error && <FieldError>{error}</FieldError>}
        <AccountPanel
          className="max-w-none"
          description="Sign in to create and manage your car listing."
          onSignedIn={(account) => { setError(""); setUser(account); }}
        />
      </div>
    );
  }

  return (
    <Card className="min-w-0 gap-6">
      <CardHeader>
        <CardTitle className="flex items-center gap-2">
          {created && <CheckCircle2 className="size-5 text-primary" aria-hidden="true" />}
          {created ? "Your listing is live" : "Create your listing"}
        </CardTitle>
        <CardDescription>
          {created ? "Buyers in your selected city can now find your car." : "Add the details buyers will see on your listing."}
        </CardDescription>
      </CardHeader>
      <CardContent>
        {created ? (
          <div className="flex flex-wrap gap-3" role="status">
            <Button asChild><Link href="/dashboard?section=listings">View your listing</Link></Button>
            <Button variant="outline" onClick={() => {
              setStep(0);
              setAutomaticPricing(false);
              setMinimum("");
              setMaximum("");
              invalidatePreview();
              setCreated(false);
            }}>List another car</Button>
          </div>
        ) : (
          <form ref={formRef} onSubmit={submit} onChange={invalidatePreview} noValidate>
            <ol aria-label="Listing progress" className="mb-6 grid grid-cols-3 gap-2 sm:gap-3">
              {steps.map(({ label }, index) => (
                <li key={label} aria-current={index === step ? "step" : undefined}
                  className={cn(
                    "flex min-w-0 flex-col gap-1 border-t-2 pt-2 text-xs leading-snug sm:flex-row sm:items-center sm:gap-2 sm:text-sm",
                    index <= step ? "border-primary text-foreground" : "text-muted-foreground",
                    index === step && "font-semibold",
                  )}>
                  {index < step ? <><Check className="size-3.5 shrink-0 text-primary" aria-hidden="true" /><span className="sr-only">Completed </span></> : <span aria-hidden="true">{index + 1}</span>}
                  {label}
                </li>
              ))}
            </ol>
            <FieldGroup className="gap-5 lg:[&>[data-listing-step]]:min-h-67">
              <div data-listing-step hidden={step !== 0}>
                <FieldSet className="gap-4" disabled={busy}>
                  <FieldLegend ref={step === 0 ? stepTitleRef : undefined} tabIndex={-1}>{steps[0].title}</FieldLegend>
                  <FieldGroup className="grid grid-cols-1 gap-4 min-[420px]:grid-cols-2">
                    <ListingInput label="Brand" name="brand" required pattern=".*\S.*" maxLength={80} placeholder="Hyundai" />
                    <ListingInput label="Model" name="model" required pattern=".*\S.*" maxLength={80} placeholder="i20" />
                    <ListingInput label="Variant (optional)" name="variant" maxLength={100} placeholder="Sportz" />
                    <ListingSelect label="Body type" name="bodyType" placeholder="Detect from model"
                      options={["Hatchback", "Sedan", "SUV", "MUV", "Coupe", "Other"]} />
                    <ListingInput label="Manufacture year" name="year" type="number" inputMode="numeric" required min={1886} max={new Date().getFullYear() + 1} placeholder="2021" />
                    <Field orientation="horizontal" className="self-end">
                      <Checkbox id="listing-off-road" name="isOffRoad" />
                      <FieldLabel htmlFor="listing-off-road" className="cursor-pointer">Off-road vehicle</FieldLabel>
                    </Field>
                  </FieldGroup>
                </FieldSet>
              </div>
              <div data-listing-step hidden={step !== 1}>
                <FieldSet className="gap-4" disabled={busy}>
                  <FieldLegend ref={step === 1 ? stepTitleRef : undefined} tabIndex={-1}>{steps[1].title}</FieldLegend>
                  <FieldGroup className="grid grid-cols-1 gap-4 min-[420px]:grid-cols-2">
                    <ListingInput label="Kilometres driven" name="km" type="number" inputMode="numeric" required min={0} max={2147483647} placeholder="45000" />
                    <ListingSelect label="Fuel type" name="fuel" options={["Petrol", "Diesel", "Electric", "Hybrid", "CNG"]} />
                    <ListingSelect label="Transmission" name="transmission" options={["Manual", "Automatic"]} />
                    <ListingSelect label="Ownership" name="owner" options={["First owner", "Second owner", "Third or later owner"]} />
                  </FieldGroup>
                </FieldSet>
              </div>
              <div data-listing-step hidden={step !== 2}>
                <FieldSet className="gap-3" disabled={busy}>
                  <FieldLegend ref={step === 2 ? stepTitleRef : undefined} tabIndex={-1}>{steps[2].title}</FieldLegend>
                  <FieldGroup className="grid grid-cols-1 gap-4 min-[420px]:grid-cols-2">
                    <ListingInput label="Asking price (₹)" name="price" type="number" inputMode="numeric" required min={1} max={maximumPrice} placeholder="550000" />
                    <ListingSelect label="Listing city" name="cityId" placeholder={cities ? "Choose a city" : "Loading cities…"}
                      disabled={!cities?.length} required aria-describedby="listing-city-help"
                      options={(cities ?? []).map((city) => ({ value: city.id, label: [city.name, city.state].join(", ") }))} />
                  </FieldGroup>
                  <FieldDescription id="listing-city-help">Buyers see the city you select.</FieldDescription>
                  {cityError && <div className="flex flex-wrap items-center gap-2">
                    <FieldError>{cityError}</FieldError>
                    <Button type="button" variant="outline" onClick={() => { setCityError(""); setCityRetry((value) => value + 1); }}>Retry</Button>
                  </div>}
                  <Accordion type="single" collapsible>
                    <AccordionItem value="pricing">
                      <AccordionTrigger>Regional pricing (optional){automaticPricing && <span className="text-xs text-primary">On</span>}</AccordionTrigger>
                      <AccordionContent className="flex flex-col gap-4">
                        <Field orientation="horizontal" className="justify-between gap-3">
                          <FieldLabel htmlFor="listing-automatic" className="cursor-pointer">Use automatic regional pricing</FieldLabel>
                          <Switch id="listing-automatic" checked={automaticPricing} onCheckedChange={(checked) => {
                            setAutomaticPricing(checked);
                            invalidatePreview();
                          }} />
                        </Field>
                        <FieldDescription>Set the range buyers can be shown. The recommendation uses seasonal pricing rules.</FieldDescription>
                        {automaticPricing && (
                          <FieldGroup className="grid grid-cols-1 gap-4 min-[420px]:grid-cols-2">
                            <ListingInput label="Minimum price (₹)" name="minimumPrice" type="number" inputMode="numeric" min={1} max={maximumPrice}
                              placeholder="90% of asking price" value={minimum} onChange={(event) => setMinimum(event.target.value)} />
                            <ListingInput label="Maximum price (₹)" name="maximumPrice" type="number" inputMode="numeric" min={1} max={maximumPrice}
                              placeholder="110% of asking price" value={maximum} onChange={(event) => setMaximum(event.target.value)} />
                          </FieldGroup>
                        )}
                        <Button type="button" variant="outline" className="self-start" disabled={previewBusy || busy} onClick={() => void previewPrice()}>
                          {previewBusy ? "Calculating…" : "Preview recommended price"}
                        </Button>
                        <FieldError>{previewError}</FieldError>
                        {preview && <RegionalPricePanel pricing={preview} />}
                      </AccordionContent>
                    </AccordionItem>
                  </Accordion>
                </FieldSet>
              </div>
              <Separator />
              <FieldError>{error}</FieldError>
              <div className="flex flex-wrap items-center justify-end gap-2">
                {step > 0 && <Button type="button" variant="outline" disabled={busy} onClick={() => goToStep(step - 1)}>
                  <ArrowLeft data-icon="inline-start" aria-hidden="true" /> Back
                </Button>}
                <Button type="submit" disabled={busy || (step === steps.length - 1 && !cities?.length)}>
                  {step < steps.length - 1 ? <>Continue <ArrowRight data-icon="inline-end" aria-hidden="true" /></> : busy ? "Publishing…" : "Publish listing"}
                </Button>
              </div>
            </FieldGroup>
          </form>
        )}
      </CardContent>
    </Card>
  );
}
