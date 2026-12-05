import { Injectable, signal } from '@angular/core';
import type { AuthUser } from './auth.models';

const ACCESS_TOKEN_KEY = 'zipcloud.accessToken';
const USER_KEY = 'zipcloud.authUser';

@Injectable({ providedIn: 'root' })
export class AuthTokenStore {
  readonly accessToken = signal<string | null>(this.read(ACCESS_TOKEN_KEY));
  readonly user = signal<AuthUser | null>(this.readUser());

  set(accessToken: string, user: AuthUser): void {
    this.accessToken.set(accessToken);
    this.user.set(user);
    sessionStorage.setItem(ACCESS_TOKEN_KEY, accessToken);
    sessionStorage.setItem(USER_KEY, JSON.stringify(user));
  }

  clear(): void {
    this.accessToken.set(null);
    this.user.set(null);
    sessionStorage.removeItem(ACCESS_TOKEN_KEY);
    sessionStorage.removeItem(USER_KEY);
  }

  private read(key: string): string | null {
    try {
      return sessionStorage.getItem(key);
    } catch {
      return null;
    }
  }

  private readUser(): AuthUser | null {
    const raw = this.read(USER_KEY);
    if (!raw) return null;
    try {
      return JSON.parse(raw) as AuthUser;
    } catch {
      return null;
    }
  }
}
