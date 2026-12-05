import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth.service';
import { IconComponent } from '../../shared/icon/icon';

@Component({
  selector: 'app-auth-callback-page',
  imports: [RouterLink, IconComponent],
  templateUrl: './auth-callback.html',
  styleUrl: './auth-callback.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AuthCallbackPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  readonly failed = signal(false);

  constructor() {
    void this.complete();
  }

  private async complete(): Promise<void> {
    try {
      await this.auth.completeLogin();
      await this.router.navigate(['/']);
    } catch {
      this.failed.set(true);
    }
  }
}
