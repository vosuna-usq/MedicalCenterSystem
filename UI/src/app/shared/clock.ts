import { DestroyRef, Signal, inject, signal } from '@angular/core';

/**
 * The current time as a signal that ticks every `periodMs`, so computeds such as "can still be cancelled" update
 * while a page stays open. Call it in an injection context; the timer stops with the component.
 */
export function clock(periodMs = 30_000): Signal<number> {
  const now = signal(Date.now());
  const timer = setInterval(() => {
    now.set(Date.now());
  }, periodMs);
  inject(DestroyRef).onDestroy(() => {
    clearInterval(timer);
  });
  return now.asReadonly();
}
