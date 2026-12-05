import { computed, effect, Injectable, signal } from '@angular/core';
import type { ThemeMode } from './models';

type ResolvedTheme = 'dark' | 'light';

@Injectable({ providedIn: 'root' })
export class ThemeService {
  private readonly media =
    typeof window !== 'undefined' && typeof window.matchMedia === 'function'
      ? window.matchMedia('(prefers-color-scheme: dark)')
      : null;

  private readonly systemDark = signal(this.media?.matches ?? true);
  readonly mode = signal<ThemeMode>(this.read());

  readonly resolved = computed<ResolvedTheme>(() => {
    const mode = this.mode();
    if (mode === 'system') return this.systemDark() ? 'dark' : 'light';
    return mode;
  });

  constructor() {
    this.media?.addEventListener('change', (event) => this.systemDark.set(event.matches));

    effect(() => {
      const theme = this.resolved();
      if (typeof document === 'undefined') return;
      document.documentElement.dataset['theme'] = theme;
      document.documentElement.style.colorScheme = theme;
    });
  }

  setMode(mode: ThemeMode): void {
    this.mode.set(mode);
    this.write(mode);
  }

  toggle(): void {
    this.setMode(this.resolved() === 'dark' ? 'light' : 'dark');
  }

  private read(): ThemeMode {
    try {
      const stored = globalThis.localStorage?.getItem('zipcloud.theme');
      return stored === 'light' || stored === 'dark' || stored === 'system' ? stored : 'dark';
    } catch {
      return 'dark';
    }
  }

  private write(mode: ThemeMode): void {
    try {
      globalThis.localStorage?.setItem('zipcloud.theme', mode);
    } catch {
      // Storage can be unavailable in private windows; the in-memory theme still applies.
    }
  }
}
