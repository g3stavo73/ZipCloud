import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import type { Toast } from '../../core/models';
import { ToastService } from '../../core/toast.service';
import { IconComponent } from '../icon/icon';

@Component({
  selector: 'app-toast-host',
  imports: [IconComponent],
  template: `
    <div class="toast-host" aria-live="polite" aria-atomic="false">
      @for (toast of toasts.items(); track toast.id) {
        <div [class]="'toast toast--' + toast.tone">
          <span class="toast__icon">
            <app-icon [name]="iconFor(toast)" />
          </span>
          <div class="toast__text">
            <strong>{{ toast.title }}</strong>
            @if (toast.message) {
              <span>{{ toast.message }}</span>
            }
          </div>
          <button
            class="toast__close"
            type="button"
            aria-label="Dismiss notification"
            (click)="toasts.dismiss(toast.id)"
          >
            <app-icon name="x" [size]="14" />
          </button>
        </div>
      }
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ToastHostComponent {
  readonly toasts = inject(ToastService);

  iconFor(toast: Toast): string {
    if (toast.tone === 'error') return 'alert';
    if (toast.tone === 'info') return 'bolt';
    return 'check';
  }
}
