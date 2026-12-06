import {
  ChangeDetectionStrategy,
  Component,
  HostListener,
  computed,
  inject,
  signal,
} from '@angular/core';
import { Title } from '@angular/platform-browser';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, map } from 'rxjs';
import { AuthService } from './core/auth.service';
import { ThemeService } from './core/theme.service';
import { ZipCloudApi } from './core/zipcloud-api.service';
import {
  CommandPaletteComponent,
  type PaletteCommand,
} from './shared/command-palette/command-palette';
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
  imports: [
    RouterOutlet,
    RouterLink,
    RouterLinkActive,
    IconComponent,
    ToastHostComponent,
    CommandPaletteComponent,
  ],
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
  readonly paletteOpen = signal(false);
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
      .subscribe((event) => {
        this.updateTitle(event.urlAfterRedirects);
        this.paletteOpen.set(false);
      });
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

  readonly paletteCommands = computed<PaletteCommand[]>(() => [
    {
      id: 'nav-overview',
      label: 'Overview',
      hint: 'Fleet health, spend and recent work',
      icon: 'grid',
      group: 'Navigate',
      path: '/',
      keywords: 'home dashboard console',
    },
    {
      id: 'nav-compute',
      label: 'Compute',
      hint: 'Measured AI fabric and planning',
      icon: 'chip',
      group: 'Navigate',
      path: '/compute',
      keywords: 'fabric capacity avant plan',
    },
    {
      id: 'nav-machines',
      label: 'Machines',
      hint: 'Allocations, sessions and cost',
      icon: 'server',
      group: 'Navigate',
      path: '/machines',
      keywords: 'gpu allocation fleet start stop',
    },
    {
      id: 'nav-jobs',
      label: 'Jobs',
      hint: 'Queue, dispatch and inspect workloads',
      icon: 'layers',
      group: 'Navigate',
      path: '/jobs',
      keywords: 'workloads training unreal build render',
    },
    {
      id: 'nav-billing',
      label: 'Billing',
      hint: 'Spend, budget and usage history',
      icon: 'card',
      group: 'Navigate',
      path: '/billing',
      keywords: 'cost invoice budget usage',
    },
    {
      id: 'nav-settings',
      label: 'Settings',
      hint: 'Workspace, API and appearance',
      icon: 'settings',
      group: 'Navigate',
      path: '/settings',
      keywords: 'configuration connection theme',
    },
    {
      id: 'action-theme',
      label: this.theme.resolved() === 'dark' ? 'Switch to light theme' : 'Switch to dark theme',
      hint: 'Change the console appearance',
      icon: this.theme.resolved() === 'dark' ? 'sun' : 'moon',
      group: 'Actions',
      keywords: 'appearance color dark light mode',
    },
    {
      id: 'action-reconnect',
      label: this.api.mode() === 'live' ? 'Refresh live data' : 'Reconnect control plane',
      hint:
        this.api.mode() === 'live'
          ? 'Reload the measured workspace snapshot'
          : 'Retry the control-plane connection',
      icon: 'refresh',
      group: 'Actions',
      keywords: 'sync connect api live demo',
    },
    {
      id: 'action-signout',
      label: 'Sign out',
      hint: 'End this console session',
      icon: 'logout',
      group: 'Actions',
      keywords: 'logout exit session',
    },
  ]);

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

  @HostListener('window:keydown', ['$event'])
  onGlobalKeydown(event: KeyboardEvent): void {
    if (this.isAuthRoute()) return;
    const isPaletteShortcut = (event.metaKey || event.ctrlKey) && event.key.toLowerCase() === 'k';
    if (!isPaletteShortcut) return;
    event.preventDefault();
    this.paletteOpen.update((open) => !open);
  }

  openPalette(): void {
    this.paletteOpen.set(true);
  }

  runCommand(command: PaletteCommand): void {
    this.paletteOpen.set(false);
    if (command.path) {
      void this.router.navigateByUrl(command.path);
      return;
    }
    if (command.id === 'action-theme') {
      this.theme.toggle();
      return;
    }
    if (command.id === 'action-reconnect') {
      void this.api.connect();
      return;
    }
    if (command.id === 'action-signout') {
      void this.signOut();
    }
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
