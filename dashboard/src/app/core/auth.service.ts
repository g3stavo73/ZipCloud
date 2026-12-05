import { HttpClient } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import { firstValueFrom, timeout } from 'rxjs';
import type { AuthConfig, AuthResponse, AuthUser } from './auth.models';
import { AuthTokenStore } from './auth-token.store';
import { ZipCloudApi } from './zipcloud-api.service';

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly api = inject(ZipCloudApi);
  private readonly store = inject(AuthTokenStore);
  private refreshPromise: Promise<AuthResponse> | null = null;
  private refreshTimer: ReturnType<typeof setTimeout> | null = null;

  readonly config = signal<AuthConfig>({ providers: [], devLoginEnabled: false });
  readonly configReady = signal(false);
  readonly user = this.store.user;
  readonly accessToken = this.store.accessToken;
  readonly isAuthenticated = computed(() => Boolean(this.accessToken()));
  readonly ready = this.bootstrap();

  async refresh(): Promise<AuthResponse> {
    if (this.refreshPromise) return this.refreshPromise;
    this.refreshPromise = firstValueFrom(
      this.http
        .post<AuthResponse>(this.endpoint('/auth/refresh'), {}, { withCredentials: true })
        .pipe(timeout(5000)),
    )
      .then((response) => {
        this.setSession(response);
        return response;
      })
      .finally(() => {
        this.refreshPromise = null;
      });
    return this.refreshPromise;
  }

  async devLogin(email: string, name: string): Promise<AuthResponse> {
    const response = await firstValueFrom(
      this.http
        .post<AuthResponse>(
          this.endpoint('/auth/dev-login'),
          { email, name },
          { withCredentials: true },
        )
        .pipe(timeout(5000)),
    );
    this.setSession(response);
    this.api.setForceDemo(false, false);
    await this.api.connect();
    return response;
  }

  login(provider: string): void {
    const returnUrl = encodeURIComponent('/');
    window.location.assign(
      `${this.endpoint('/auth/login')}/${encodeURIComponent(provider)}?returnUrl=${returnUrl}`,
    );
  }

  async completeLogin(): Promise<AuthResponse> {
    const response = await this.refresh();
    this.api.setForceDemo(false, false);
    await this.api.connect();
    return response;
  }

  async logout(): Promise<void> {
    try {
      await firstValueFrom(
        this.http
          .post(this.endpoint('/auth/logout'), {}, { withCredentials: true })
          .pipe(timeout(3000)),
      );
    } catch {
      // The local session is cleared even if the control plane is unreachable.
    } finally {
      this.clearSession();
    }
  }

  clearSession(): void {
    if (this.refreshTimer) {
      clearTimeout(this.refreshTimer);
      this.refreshTimer = null;
    }
    this.store.clear();
  }

  private async bootstrap(): Promise<void> {
    await this.loadConfig();
    try {
      await this.refresh();
      if (!this.api.forceDemo()) await this.api.connect();
    } catch {
      this.store.clear();
    }
  }

  private async loadConfig(): Promise<void> {
    try {
      this.config.set(
        await firstValueFrom(
          this.http.get<AuthConfig>(this.endpoint('/auth/config')).pipe(timeout(3000)),
        ),
      );
    } catch {
      this.config.set({ providers: [], devLoginEnabled: false });
    } finally {
      this.configReady.set(true);
    }
  }

  private setSession(response: AuthResponse): void {
    this.store.set(response.accessToken, response.user);
    if (this.refreshTimer) clearTimeout(this.refreshTimer);
    const delay = Math.max(30, Math.floor(response.expiresIn * 0.8)) * 1000;
    this.refreshTimer = setTimeout(() => {
      void this.refresh().catch(() => {
        this.clearSession();
        if (!this.api.forceDemo() && !window.location.pathname.startsWith('/login')) {
          window.location.assign('/login');
        }
      });
    }, delay);
  }

  private endpoint(path: string): string {
    return `${this.api.apiBase().replace(/\/$/, '')}${path}`;
  }
}
