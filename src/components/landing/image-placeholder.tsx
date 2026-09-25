"use client";

import { CarFront, ImageIcon, type LucideIcon } from "lucide-react";
import { cn } from "@/lib/utils";

type ImagePlaceholderProps = {
  label: string;
  className?: string;
  icon?: LucideIcon;
};

export function ImagePlaceholder({
  label,
  className,
  icon: Icon = CarFront,
}: ImagePlaceholderProps) {
  return (
    <div
      className={cn(
        "relative flex h-full min-h-32 w-full flex-col items-center justify-center overflow-hidden rounded-xl border border-dashed border-border bg-muted/50 text-muted-foreground",
        className,
      )}
      role="img"
      aria-label={`${label} image placeholder`}
    >
      <div
        className="absolute -right-8 -top-10 size-32 rounded-full border border-border/60"
        aria-hidden="true"
      />
      <div
        className="absolute -bottom-12 -left-8 size-40 rounded-full border border-border/60"
        aria-hidden="true"
      />
      <Icon
        className="relative mb-2 size-12 stroke-[1.25] text-primary/60"
        aria-hidden="true"
      />
      <span className="relative flex items-center gap-1 text-center text-xs font-medium">
        <ImageIcon className="size-3" aria-hidden="true" /> {label}
      </span>
    </div>
  );
}
