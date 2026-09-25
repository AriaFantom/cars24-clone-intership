"use client";

import { useState } from "react";
import { api, errorMessage, type User } from "@/lib/api";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Card, CardContent } from "@/components/ui/card";

export function AccountPanel({
  onSignedIn,
}: {
  onSignedIn: (user: User) => void;
}) {
  const [signup, setSignup] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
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
      onSignedIn(user);
    } catch (error) {
      setError(errorMessage(error));
    } finally {
      setBusy(false);
    }
  }
  return (
    <Card className="mx-auto w-full max-w-md">
      <CardContent>
        <h2 className="text-2xl font-bold">
          {signup ? "Create your account" : "Sign in"}
        </h2>
        <p className="mt-2 text-sm text-muted-foreground">
          Manage your listings, bookings, and appointments.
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
