import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

@Component({
  selector: 'app-status-pill',
  template: `
    <span [class]="'pill pill--' + status()">
      <span class="pill__dot"></span>
      {{ text() }}
    </span>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class StatusPillComponent {
  readonly status = input.required<string>();
  readonly label = input('');

  readonly text = computed(() => {
    const custom = this.label();
    if (custom) return custom;
    const value = this.status();
    return value.charAt(0).toUpperCase() + value.slice(1);
  });
}
