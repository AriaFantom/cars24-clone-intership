"use client";

import { useEffect, useState } from "react";
import { api, errorMessage, type User } from "@/lib/api";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Card, CardContent } from "@/components/ui/card";
import { cn } from "@/lib/utils";

export function AccountPanel({
  onSignedIn,
  description = "Manage your listings, bookings, and appointments.",
  className,
}: {
  onSignedIn: (user: User) => void;
  description?: string;
  className?: string;
}) {
  const [signup, setSignup] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [referralCode, setReferralCode] = useState("");
  useEffect(() => {
    const fromUrl = new URLSearchParams(window.location.search).get("ref")?.trim().toUpperCase();
    if (fromUrl) sessionStorage.setItem("cars24:referral", fromUrl);
    const candidate = fromUrl || sessionStorage.getItem("cars24:referral") || "";
    if (candidate) queueMicrotask(() => { setReferralCode(candidate); setSignup(true); });
  }, []);
  async function submit(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    setBusy(true);
    setError("");
    try {
      const user = await api<User>(
        `/api/users/${signup ? "signup" : "login"}`,
        { method: "POST", body: JSON.stringify(Object.fromEntries(form)) },
      );
      if (signup) sessionStorage.removeItem("cars24:referral");
      onSignedIn(user);
      window.dispatchEvent(new Event("cars24:auth"));
    } catch (error) {
      setError(errorMessage(error));
    } finally {
      setBusy(false);
    }
  }
  return (
    <Card className={cn("mx-auto w-full max-w-md", className)}>
      <CardContent>
        <h2 className="text-2xl font-bold">
          {signup ? "Create your account" : "Sign in"}
        </h2>
        <p className="mt-2 text-sm text-muted-foreground">
          {description}
        </p>
        <form onSubmit={submit} className="mt-6 space-y-4">
          {signup && (
            <>
              <label className="block text-sm font-medium">
                Full name
                <Input
                  name="fullName"
                  required
                  maxLength={100}
                  autoComplete="name"
                />
              </label>
              <label className="block text-sm font-medium">
                Referral code <span className="font-normal text-muted-foreground">(optional)</span>
                <Input name="referralCode" value={referralCode} maxLength={32}
                  onChange={(event) => setReferralCode(event.target.value.toUpperCase())}
                  autoComplete="off" aria-describedby="referral-help" />
              </label>
              <p id="referral-help" className="text-xs text-muted-foreground">
                You can edit or remove this code before signup. It cannot be added or changed afterward.
              </p>
              <label className="block text-sm font-medium">
                Phone
                <Input
                  name="phone"
                  type="tel"
                  required
                  maxLength={30}
                  autoComplete="tel"
                />
              </label>
            </>
          )}
          <label className="block text-sm font-medium">
            Email
            <Input
              name="email"
              type="email"
              required
              maxLength={254}
              autoComplete="email"
            />
          </label>
          <label className="block text-sm font-medium">
            Password
            <Input
              name="password"
              type="password"
              required
              minLength={signup ? 12 : 1}
              maxLength={128}
              autoComplete={signup ? "new-password" : "current-password"}
            />
          </label>
          {signup && (
            <p className="text-xs text-muted-foreground">
              Use at least 12 characters.
            </p>
          )}
          {error && (
            <p role="alert" className="text-sm text-destructive">
              {error}
            </p>
          )}
          <Button type="submit" className="w-full" disabled={busy}>
            {busy ? "Please wait…" : signup ? "Create account" : "Sign in"}
          </Button>
          <Button
            type="button"
            variant="link"
            disabled={busy}
            onClick={() => {
              setSignup(!signup);
              setError("");
            }}
          >
            {signup
              ? "Already registered? Sign in"
              : "New here? Create an account"}
          </Button>
        </form>
      </CardContent>
    </Card>
  );
}
