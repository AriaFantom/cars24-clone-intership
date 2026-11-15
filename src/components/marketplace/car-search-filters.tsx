"use client";

import { useId, useState, type FormEvent } from "react";
import { Accordion, AccordionContent, AccordionItem, AccordionTrigger } from "@/components/ui/accordion";
import { Button } from "@/components/ui/button";
import { Badge } from "@/components/ui/badge";
import { Checkbox } from "@/components/ui/checkbox";
import { Field, FieldError, FieldGroup, FieldLabel, FieldSet } from "@/components/ui/field";
import { Input } from "@/components/ui/input";
import type { CarSearchFacets } from "@/lib/api";

const choiceGroups = [
  ["brand", "Brand", "brands"],
  ["model", "Model", "models"],
  ["fuel", "Fuel type", "fuels"],
  ["transmission", "Transmission", "transmissions"],
  ["bodyType", "Body type", "bodyTypes"],
  ["owner", "Ownership", "owners"],
  ["category", "Category", "categories"],
] as const;

export const multiKeys = choiceGroups.map(([key]) => key);

export const ranges = [
  { title: "Budget", unit: "₹", from: "minPrice", to: "maxPrice", min: 0, max: 1_000_000_000, examples: ["300000", "800000"] },
  { title: "Manufacture year", from: "minYear", to: "maxYear", min: 1886, max: 2100, examples: ["2018", "2024"] },
  { title: "Distance driven", unit: "km", from: "minKm", to: "maxKm", min: 0, max: 2_147_483_647, examples: ["0", "80000"] },
] as const;

type Range = (typeof ranges)[number];
type RangeKey = Range["from"] | Range["to"];
export type FilterValues = Record<(typeof multiKeys)[number], string[]> & Record<RangeKey, string>;

export const emptyFilters: FilterValues = {
  brand: [], model: [], fuel: [], transmission: [], bodyType: [], owner: [], category: [],
  minPrice: "", maxPrice: "", minYear: "", maxYear: "", minKm: "", maxKm: "",
};

export function getFilters(values: FilterValues): FilterValues {
  const { brand, model, fuel, transmission, bodyType, owner, category, minPrice, maxPrice, minYear, maxYear, minKm, maxKm } = values;
  return { brand, model, fuel, transmission, bodyType, owner, category, minPrice, maxPrice, minYear, maxYear, minKm, maxKm };
}

function rangeError(range: Range, values: FilterValues) {
  const [from, to] = [values[range.from], values[range.to]];
  if ([from, to].some((value) => value !== "" &&
    (!/^\d+$/.test(value) || Number(value) < range.min || Number(value) > range.max))) {
    return "Enter a whole number between " + range.min.toLocaleString("en-IN") + " and " + range.max.toLocaleString("en-IN") + ".";
  }
  return from && to && Number(from) > Number(to) ? "Minimum must be less than or equal to maximum." : "";
}

export function CarSearchFilters({ applied, facets, onApply }: {
  applied: FilterValues;
  facets: CarSearchFacets | null;
  onApply: (values: FilterValues) => void;
}) {
  const [draft, setDraft] = useState(applied);
  const [checkedRanges, setCheckedRanges] = useState<RangeKey[]>([]);
  const [expanded, setExpanded] = useState<string[]>([
    "minPrice",
    ...ranges.filter(({ from, to }) => from !== "minPrice" && (applied[from] || applied[to])).map(({ from }) => from),
    ...multiKeys.filter((key) => applied[key].length > 0),
  ]);
  const id = useId();
  const active = Object.values(draft).some((value) => value.length > 0);
  const changed = JSON.stringify(draft) !== JSON.stringify(applied);
  const actions = (
    <>
      <Button type="button" variant="ghost" disabled={!active} onClick={() => {
        setDraft(emptyFilters);
        setCheckedRanges([]);
      }}>Reset</Button>
      <Button type="submit" disabled={!changed}>Apply filters</Button>
    </>
  );

  function apply(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const invalid = ranges.filter((range) => rangeError(range, draft));
    if (invalid.length) {
      setCheckedRanges(invalid.map(({ from }) => from));
      setExpanded((current) => [...new Set([...current, ...invalid.map(({ from }) => from)])]);
      const first = invalid[0].from;
      requestAnimationFrame(() => document.getElementById(id + first)?.focus());
      return;
    }
    onApply(draft);
  }

  return (
    <form className="flex min-h-0 flex-col" onSubmit={apply} noValidate>
      <div className="hidden shrink-0 items-center justify-end gap-2 border-b px-5 py-3 lg:flex">
        {actions}
      </div>
      <div className="min-h-0 overflow-y-auto overscroll-contain px-5">
        <Accordion type="multiple" value={expanded} onValueChange={setExpanded}>
          {ranges.map((range) => {
            const { title, from, to, examples } = range;
            const unit = "unit" in range ? range.unit : "";
            const error = checkedRanges.includes(from) ? rangeError(range, draft) : "";
            return (
              <AccordionItem key={from} value={from}>
                <AccordionTrigger className="items-center gap-2">
                  {title} {unit && <span className="text-muted-foreground">({unit})</span>}
                  {(draft[from] || draft[to]) && <Badge variant="secondary">Set</Badge>}
                </AccordionTrigger>
                <AccordionContent>
                  <FieldSet aria-label={title} className="gap-2">
                    <FieldGroup className="grid grid-cols-2 gap-3">
                      {[from, to].map((key, index) => (
                        <Field key={key} data-invalid={!!error} className="min-w-0 gap-2">
                          <FieldLabel htmlFor={id + key}>{index ? "Maximum" : "Minimum"}</FieldLabel>
                          <Input id={id + key} inputMode="numeric" maxLength={10}
                            placeholder={examples[index]} value={draft[key]} aria-invalid={!!error}
                            aria-describedby={error ? id + from + "-error" : undefined}
                            onChange={(event) => setDraft((current) => ({ ...current, [key]: event.target.value }))}
                            onBlur={() => setCheckedRanges((current) => current.includes(from) ? current : [...current, from])} />
                        </Field>
                      ))}
                    </FieldGroup>
                    {error && <FieldError id={id + from + "-error"}>{error}</FieldError>}
                  </FieldSet>
                </AccordionContent>
              </AccordionItem>
            );
          })}
          {choiceGroups.map(([key, title, facet]) => {
            const values = [...new Set([...(facets?.[facet] ?? []), ...draft[key]])];
            if (!values.length) return null;
            return (
              <AccordionItem key={key} value={key}>
                <AccordionTrigger className="items-center gap-2">
                  {title}
                  {draft[key].length > 0 && <Badge variant="secondary">{draft[key].length}</Badge>}
                </AccordionTrigger>
                <AccordionContent>
                  <FieldSet aria-label={title} className="max-h-56 gap-0 overflow-y-auto overscroll-contain px-1">
                    {values.map((value, index) => {
                      const optionId = id + key + index;
                      return (
                        <Field key={value} orientation="horizontal" className="gap-2">
                          <Checkbox id={optionId} checked={draft[key].includes(value)} onCheckedChange={(checked) =>
                            setDraft((current) => ({
                              ...current,
                              [key]: checked ? [...current[key], value] : current[key].filter((item) => item !== value),
                            }))} />
                          <FieldLabel htmlFor={optionId} className="min-w-0 cursor-pointer py-2">
                            <span className="wrap-anywhere">{value}</span>
                          </FieldLabel>
                        </Field>
                      );
                    })}
                  </FieldSet>
                </AccordionContent>
              </AccordionItem>
            );
          })}
        </Accordion>
        {facets && multiKeys.every((key) => !draft[key].length) && choiceGroups.every(([, , facet]) => !facets[facet].length) &&
          <p className="pb-4 text-sm text-muted-foreground">Brand, fuel and other options appear when this city has listings.</p>}
      </div>
      <div className="flex shrink-0 items-center justify-end gap-2 border-t p-4 pb-[max(1rem,env(safe-area-inset-bottom))] lg:hidden">
        {actions}
      </div>
    </form>
  );
}
