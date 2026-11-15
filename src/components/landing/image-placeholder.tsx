"use client";

import Image from "next/image";
import { CarFront, ImageIcon, type LucideIcon } from "lucide-react";
import { cn } from "@/lib/utils";

type ImagePlaceholderProps = {
  label: string;
  className?: string;
  icon?: LucideIcon;
  src?: string;
  alt?: string;
  fit?: "cover" | "contain";
  eager?: boolean;
  sizes?: string;
};

export function ImagePlaceholder({
  label,
  className,
  icon: Icon = CarFront,
  src,
  alt,
  fit = "cover",
  eager = false,
  sizes = "(max-width: 640px) 92vw, (max-width: 1024px) 45vw, 32vw",
}: ImagePlaceholderProps) {
  if (src) {
    return (
      <div className={cn("relative h-full min-h-32 w-full overflow-hidden rounded-xl bg-muted/40", className)}>
        <Image
          src={src}
          alt={alt ?? label}
          fill
          loading={eager ? "eager" : undefined}
          fetchPriority={eager ? "high" : undefined}
          sizes={sizes}
          className={cn(
            "transition-transform duration-500 hover:scale-[1.02]",
            fit === "contain" ? "object-contain p-2 sm:p-3" : "object-cover",
          )}
        />
      </div>
    );
  }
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
