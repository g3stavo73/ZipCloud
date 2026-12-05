import { beforeEach, describe, expect, it } from 'vitest';
import { AuthTokenStore } from './auth-token.store';
import type { AuthUser } from './auth.models';

const user: AuthUser = {
  id: 'user-1',
  email: 'operator@example.com',
  name: 'Operator',
  provider: 'development',
  tenantId: 'default',
};

describe('AuthTokenStore', () => {
  beforeEach(() => sessionStorage.clear());

  it('persists the access token and user in session storage', () => {
    const store = new AuthTokenStore();
    store.set('token-123', user);

    expect(store.accessToken()).toBe('token-123');
    expect(store.user()).toEqual(user);
    expect(sessionStorage.getItem('zipcloud.accessToken')).toBe('token-123');

    const restored = new AuthTokenStore();
    expect(restored.accessToken()).toBe('token-123');
    expect(restored.user()).toEqual(user);
  });

  it('clears both the signal and session storage', () => {
    const store = new AuthTokenStore();
    store.set('token-123', user);
    store.clear();

    expect(store.accessToken()).toBeNull();
    expect(store.user()).toBeNull();
    expect(sessionStorage.getItem('zipcloud.accessToken')).toBeNull();
    expect(sessionStorage.getItem('zipcloud.authUser')).toBeNull();
  });

  it('ignores malformed cached user data', () => {
    sessionStorage.setItem('zipcloud.authUser', '{not-json');

    expect(new AuthTokenStore().user()).toBeNull();
  });
});
