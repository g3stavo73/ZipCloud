import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import type { ThemeMode } from '../../core/models';
import { ThemeService } from '../../core/theme.service';
import { ToastService } from '../../core/toast.service';
import { ZipCloudApi } from '../../core/zipcloud-api.service';
import { IconComponent } from '../../shared/icon/icon';
import { StatusPillComponent } from '../../shared/status-pill/status-pill';

@Component({
  selector: 'app-settings',
  imports: [DatePipe, FormsModule, IconComponent, StatusPillComponent],
  templateUrl: './settings.html',
  styleUrl: './settings.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SettingsPage {
  private readonly toast = inject(ToastService);
  readonly api = inject(ZipCloudApi);
  readonly theme = inject(ThemeService);

  readonly endpoint = signal(this.api.apiBase());
  readonly budget = signal(this.api.monthlyBudget());
  readonly testing = signal(false);
  readonly testResult = signal<{ ok: boolean; message: string } | null>(null);

  readonly themes: Array<{ id: ThemeMode; label: string }> = [
    { id: 'dark', label: 'Dark' },
    { id: 'light', label: 'Light' },
    { id: 'system', label: 'System' },
  ];

  readonly about = [
    { label: 'Console version', value: '0.4.0' },
    { label: 'Frontend', value: 'Angular 22 · TypeScript' },
    { label: 'Reusable widgets', value: 'React 19 · @zipcloud/ui' },
    { label: 'Control plane', value: '.NET 8 minimal API' },
    { label: 'Core agent', value: 'Rust · zipcloud CLI' },
    { label: 'Native modules', value: 'C++17 · Unreal hooks' },
    { label: 'License', value: 'MIT' },
  ];

  onEndpoint(event: Event): void {
    this.endpoint.set((event.target as HTMLInputElement).value);
  }

  onBudget(event: Event): void {
    this.budget.set(Number((event.target as HTMLInputElement).value));
  }

  async saveEndpoint(): Promise<void> {
    this.api.setApiBase(this.endpoint());
    await this.testConnection();
  }

  async refreshProviders(): Promise<void> {
    await this.api.refreshProviders();
  }

  async testConnection(): Promise<void> {
    this.testing.set(true);
    const connected = await this.api.connect();
    this.testing.set(false);
    if (connected) {
      this.testResult.set({ ok: true, message: 'Connected. Live machine data is now in use.' });
      this.toast.push(
        'success',
        'Control plane connected',
        'Live data is flowing into the console.',
      );
    } else {
      this.testResult.set({
        ok: false,
        message: this.api.forceDemo()
          ? 'Demo mode is pinned on. Turn it off below and test again.'
          : 'Could not reach the control plane. Demo data stays on.',
      });
      this.toast.push(
        'error',
        'Connection failed',
        'Check that the C# API is running and reachable.',
      );
    }
  }

  saveBudget(): void {
    this.api.setBudget(this.budget());
    this.budget.set(this.api.monthlyBudget());
    this.toast.push(
      'success',
      'Budget updated',
      `Monthly budget set to $${this.api.monthlyBudget()}.`,
    );
  }

  setTheme(mode: ThemeMode): void {
    this.theme.setMode(mode);
  }

  toggleDemo(): void {
    const next = !this.api.forceDemo();
    this.api.setForceDemo(next);
    this.toast.push(
      'info',
      next ? 'Demo mode enabled' : 'Demo mode disabled',
      next ? 'Actions are simulated locally.' : 'Trying the control plane now.',
    );
  }

  exportSnapshot(): void {
    const content = JSON.stringify(this.api.snapshot(), null, 2);
    this.download('zipcloud-workspace.json', content, 'application/json');
    this.toast.push(
      'success',
      'Workspace exported',
      'A JSON snapshot is in your downloads folder.',
    );
  }

  resetDemo(): void {
    this.api.resetDemo();
    this.testResult.set(null);
  }

  private download(filename: string, content: string, type: string): void {
    const blob = new Blob([content], { type: `${type};charset=utf-8` });
    const url = URL.createObjectURL(blob);
    const anchor = document.createElement('a');
    anchor.href = url;
    anchor.download = filename;
    anchor.click();
    URL.revokeObjectURL(url);
  }
}
