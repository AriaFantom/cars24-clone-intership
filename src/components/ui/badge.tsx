import * as React from "react";

import { cn } from "@/lib/utils";

function Badge({ className, variant = "default", ...props }: React.ComponentProps<"span"> & {
  variant?: "default" | "secondary";
}) {
  return (
    <span
      data-slot="badge"
      className={cn(
        "inline-flex items-center justify-center rounded-md border border-transparent px-2 py-0.5 text-xs font-medium",
        variant === "secondary" ? "bg-secondary text-secondary-foreground" : "bg-primary text-primary-foreground",
        className,
      )}
      {...props}
    />
  );
}

export { Badge };
