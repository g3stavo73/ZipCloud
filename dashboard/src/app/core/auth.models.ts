export interface AuthUser {
  id: string;
  email: string;
  name: string;
  provider: string;
  tenantId: string;
}

export interface AuthProvider {
  id: 'microsoft' | 'google' | string;
  label: string;
  enabled: boolean;
}

export interface AuthConfig {
  providers: AuthProvider[];
  devLoginEnabled: boolean;
}

export interface AuthResponse {
  accessToken: string;
  expiresIn: number;
  user: AuthUser;
}
