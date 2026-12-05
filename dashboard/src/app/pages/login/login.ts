import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth.service';
import { ZipCloudApi } from '../../core/zipcloud-api.service';
import { ThemeService } from '../../core/theme.service';
import { IconComponent } from '../../shared/icon/icon';

@Component({
  selector: 'app-login-page',
  imports: [FormsModule, RouterLink, IconComponent],
  templateUrl: './login.html',
  styleUrl: './login.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LoginPage {
  readonly auth = inject(AuthService);
  readonly theme = inject(ThemeService);
  private readonly api = inject(ZipCloudApi);
  private readonly router = inject(Router);

  readonly email = signal('operator@example.com');
  readonly name = signal('Operator');
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly microsoft = computed(() =>
    this.auth.config().providers.find((provider) => provider.id === 'microsoft'),
  );
  readonly google = computed(() =>
    this.auth.config().providers.find((provider) => provider.id === 'google'),
  );
  readonly anyOauth = computed(
    () => Boolean(this.microsoft()?.enabled) || Boolean(this.google()?.enabled),
  );

  constructor() {
    const params = new URLSearchParams(window.location.search);
    const error = params.get('error');
    if (error) this.error.set(this.describeError(error));
    void this.auth.ready.then(() => {
      if (this.auth.isAuthenticated()) void this.router.navigate(['/']);
    });
  }

  signIn(provider: string): void {
    this.error.set(null);
    this.auth.login(provider);
  }

  async devLogin(): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set(null);
    try {
      await this.auth.devLogin(this.email().trim(), this.name().trim());
      await this.router.navigate(['/']);
    } catch {
      this.error.set('Development sign-in failed. Check that the control plane is running.');
    } finally {
      this.busy.set(false);
    }
  }

  exploreDemo(): void {
    this.api.setForceDemo(true);
    void this.router.navigate(['/']);
  }

  private describeError(error: string): string {
    if (error.includes('access_denied')) return 'Sign-in was cancelled.';
    if (error.includes('missing_email')) return 'The provider did not return an email address.';
    return 'Sign-in could not be completed. Please try again.';
  }
}
