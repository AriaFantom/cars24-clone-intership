"use client";

import { FormEvent, KeyboardEvent, useEffect, useId, useRef, useState } from "react";
import { Search, X } from "lucide-react";
import { api, type CarSuggestion, type CarSuggestionsResponse } from "@/lib/api";
import { cn } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";

export function PredictiveCarSearch({
  value,
  onValueChange,
  onSubmit,
  placeholder = "Search by brand, model, variant, or year",
  label = "Search used cars",
  className,
  inputClassName,
  submitOnSelect = false,
  cityId,
}: {
  value: string;
  onValueChange: (value: string) => void;
  onSubmit?: (value: string) => void;
  placeholder?: string;
  label?: string;
  className?: string;
  inputClassName?: string;
  submitOnSelect?: boolean;
  cityId?: string;
}) {
  const listId = useId();
  const requestSequence = useRef(0);
  const [suggestions, setSuggestions] = useState<CarSuggestion[]>([]);
  const [open, setOpen] = useState(false);
  const [activeIndex, setActiveIndex] = useState(-1);
  const [loading, setLoading] = useState(false);

  useEffect(() => {
    const text = value.trim();
    const sequence = ++requestSequence.current;
    if (text.length < 2 || !cityId) {
      return;
    }
    const controller = new AbortController();
    const timer = window.setTimeout(() => {
      setLoading(true);
      api<CarSuggestionsResponse>(`/api/cars/suggestions?query=${encodeURIComponent(text)}&cityId=${encodeURIComponent(cityId)}`, {
        signal: controller.signal,
      })
        .then((response) => {
          if (sequence !== requestSequence.current) return;
          setSuggestions(response.suggestions);
          setOpen(response.suggestions.length > 0);
          setActiveIndex(-1);
        })
        .catch(() => {
          if (sequence !== requestSequence.current || controller.signal.aborted) return;
          setSuggestions([]);
          setOpen(false);
        })
        .finally(() => {
          if (sequence === requestSequence.current) setLoading(false);
        });
    }, 250);
    return () => {
      window.clearTimeout(timer);
      controller.abort();
    };
  }, [value, cityId]);

  const showingSuggestions = value.trim().length >= 2 ? suggestions : [];
  const isOpen = open && showingSuggestions.length > 0;

  const choose = (suggestion: CarSuggestion) => {
    onValueChange(suggestion.text);
    setOpen(false);
    setActiveIndex(-1);
    if (submitOnSelect) onSubmit?.(suggestion.text);
  };

  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (isOpen && activeIndex >= 0) choose(showingSuggestions[activeIndex]);
    else {
      setOpen(false);
      onSubmit?.(value.trim());
    }
  };

  const keyDown = (event: KeyboardEvent<HTMLInputElement>) => {
    if (event.key === "ArrowDown" && showingSuggestions.length) {
      event.preventDefault();
      setOpen(true);
      setActiveIndex((current) => (current + 1) % showingSuggestions.length);
    } else if (event.key === "ArrowUp" && showingSuggestions.length) {
      event.preventDefault();
      setOpen(true);
      setActiveIndex((current) => (current <= 0 ? showingSuggestions.length - 1 : current - 1));
    } else if (event.key === "Escape") {
      setOpen(false);
      setActiveIndex(-1);
    }
  };

  return (
    <form className={cn("relative", className)} role="search" onSubmit={submit}
      onBlur={(event) => { if (!event.currentTarget.contains(event.relatedTarget)) setOpen(false); }}>
      <Search className="pointer-events-none absolute left-4 top-1/2 z-10 size-5 -translate-y-1/2 text-muted-foreground" aria-hidden="true" />
      <Input
        value={value}
        onChange={(event) => onValueChange(event.target.value.slice(0, 120))}
        onKeyDown={keyDown}
        onFocus={() => { if (showingSuggestions.length) setOpen(true); }}
        placeholder={placeholder}
        aria-label={label}
        role="combobox"
        aria-autocomplete="list"
        aria-expanded={isOpen}
        aria-controls={listId}
        aria-activedescendant={isOpen && activeIndex >= 0 ? `${listId}-${activeIndex}` : undefined}
        autoComplete="off"
        disabled={!cityId}
        className={cn("h-12 rounded-xl pl-12 pr-11 shadow-sm", inputClassName)}
      />
      {value && (
        <Button
          type="button"
          variant="ghost"
          size="icon-sm"
          className="absolute right-2 top-1/2 z-10 -translate-y-1/2"
          aria-label="Clear search"
          onClick={() => {
            onValueChange("");
            setSuggestions([]);
            setOpen(false);
          }}
        >
          <X aria-hidden="true" />
        </Button>
      )}
      {isOpen && (
        <div
          id={listId}
          role="listbox"
          aria-label="Car search suggestions"
          className="absolute z-50 mt-2 max-h-80 w-full overflow-y-auto rounded-xl border bg-popover p-1.5 text-popover-foreground shadow-lg"
        >
          {showingSuggestions.map((suggestion, index) => (
            <button
              key={`${suggestion.type}-${suggestion.text}`}
              id={`${listId}-${index}`}
              type="button"
              role="option"
              aria-selected={activeIndex === index}
              className={cn(
                "flex min-h-11 w-full items-center justify-between gap-3 rounded-lg px-3 py-2 text-left text-sm outline-none",
                activeIndex === index ? "bg-accent text-accent-foreground" : "hover:bg-accent focus-visible:bg-accent",
              )}
              onMouseDown={(event) => event.preventDefault()}
              onMouseEnter={() => setActiveIndex(index)}
              onClick={() => choose(suggestion)}
            >
              <span className="truncate font-medium">{suggestion.text}</span>
              <span className="shrink-0 rounded-full bg-muted px-2 py-0.5 text-xs capitalize text-muted-foreground">
                {suggestion.type}
              </span>
            </button>
          ))}
        </div>
      )}
      <span className="sr-only" aria-live="polite">
        {loading && value.trim().length >= 2 ? "Loading suggestions" : value.trim().length >= 2 ? `${showingSuggestions.length} suggestions available` : ""}
      </span>
    </form>
  );
}

