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
    { label: 'Compute', path: '/compute', icon: 'chip', exact: false },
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

  readonly pageTitle = computed(() => this.titleFor(this.url()));

  constructor() {
    this.updateTitle();
    this.router.events
      .pipe(filter((event): event is NavigationEnd => event instanceof NavigationEnd))
      .subscribe((event) => this.updateTitle(event.urlAfterRedirects));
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

  private updateTitle(url = this.url()): void {
    this.title.setTitle(`${this.titleFor(url)} · ZipCloud`);
  }

  private titleFor(url: string): string {
    if (url.startsWith('/login')) return 'Sign in';
    if (url.startsWith('/auth/callback')) return 'Signing in';
    if (url.startsWith('/compute')) return 'Compute';
    if (url.startsWith('/machines')) return 'Machines';
    if (url.startsWith('/jobs')) return 'Jobs';
    if (url.startsWith('/billing')) return 'Billing';
    if (url.startsWith('/settings')) return 'Settings';
    return 'Overview';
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
