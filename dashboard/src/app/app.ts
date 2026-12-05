import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Title } from '@angular/platform-browser';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, map } from 'rxjs';
import { AuthService } from './core/auth.service';
import { ThemeService } from './core/theme.service';
import { ZipCloudApi } from './core/zipcloud-api.service';
import { IconComponent } from './shared/icon/icon';
import { ToastHostComponent } from './shared/toast-host/toast-host';

interface NavItem {
  label: string;
  path: string;
  icon: string;
  exact: boolean;
}

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, IconComponent, ToastHostComponent],
  templateUrl: './app.html',
  styleUrl: './app.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class App {
  readonly api = inject(ZipCloudApi);
  readonly auth = inject(AuthService);
  readonly theme = inject(ThemeService);
  private readonly router = inject(Router);
  private readonly title = inject(Title);

  readonly navOpen = signal(false);
  readonly navItems: NavItem[] = [
    { label: 'Overview', path: '/', icon: 'grid', exact: true },
    { label: 'Machines', path: '/machines', icon: 'server', exact: false },
    { label: 'Jobs', path: '/jobs', icon: 'layers', exact: false },
    { label: 'Billing', path: '/billing', icon: 'card', exact: false },
    { label: 'Settings', path: '/settings', icon: 'settings', exact: false },
  ];

  private readonly url = toSignal(
    this.router.events.pipe(
      filter((event): event is NavigationEnd => event instanceof NavigationEnd),
      map((event) => event.urlAfterRedirects),
    ),
    { initialValue: this.router.url },
  );

  readonly pageTitle = computed(() => {
    const url = this.url();
    if (url.startsWith('/login')) return 'Sign in';
    if (url.startsWith('/auth/callback')) return 'Signing in';
    if (url.startsWith('/machines')) return 'Machines';
    if (url.startsWith('/jobs')) return 'Jobs';
    if (url.startsWith('/billing')) return 'Billing';
    if (url.startsWith('/settings')) return 'Settings';
    return 'Overview';
  });

  constructor() {
    this.updateTitle();
    this.router.events
      .pipe(filter((event): event is NavigationEnd => event instanceof NavigationEnd))
      .subscribe(() => this.updateTitle());
  }

  readonly isAuthRoute = computed(
    () => this.url().startsWith('/login') || this.url().startsWith('/auth/callback'),
  );

  readonly userInitials = computed(() => {
    const label = this.auth.user()?.name || this.auth.user()?.email || 'OP';
    return label
      .split(/\s+/)
      .filter(Boolean)
      .slice(0, 2)
      .map((part) => part[0])
      .join('')
      .toUpperCase();
  });

  readonly userLabel = computed(
    () => this.auth.user()?.name ?? (this.api.forceDemo() ? 'Demo operator' : 'Operator'),
  );

  readonly userDetail = computed(
    () => this.auth.user()?.email ?? (this.api.forceDemo() ? 'Demo workspace' : 'Local workspace'),
  );

  readonly connectionLabel = computed(() => {
    if (this.api.status() === 'live') return 'Live';
    if (this.api.status() === 'connecting') return 'Connecting';
    return 'Demo';
  });

  private updateTitle(): void {
    this.title.setTitle(`${this.pageTitle()} · ZipCloud`);
  }

  toggleNav(): void {
    this.navOpen.update((open) => !open);
  }

  closeNav(): void {
    this.navOpen.set(false);
  }

  async signOut(): Promise<void> {
    await this.auth.logout();
    await this.router.navigate(['/login']);
  }
}
