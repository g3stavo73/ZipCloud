import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { IconComponent } from '../icon/icon';

@Component({
  selector: 'app-stat-card',
  imports: [IconComponent],
  template: `
    <article class="stat">
      <div class="stat__top">
        <span class="stat__label">{{ label() }}</span>
        <span [class]="'stat__icon stat__icon--' + tone()">
          <app-icon [name]="icon()" />
        </span>
      </div>
      <div class="stat__value">
        {{ value() }}
        @if (unit()) {
          <small>{{ unit() }}</small>
        }
      </div>
      <div class="stat__meta">
        @if (delta()) {
          <span class="delta" [class]="'delta delta--' + deltaTone()">{{ delta() }}</span>
        }
        <span>{{ meta() }}</span>
      </div>
    </article>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class StatCardComponent {
  readonly label = input.required<string>();
  readonly value = input.required<string>();
  readonly meta = input('');
  readonly icon = input('activity');
  readonly tone = input<'accent' | 'blue' | 'purple'>('accent');
  readonly delta = input('');
  readonly deltaTone = input<'up' | 'down' | 'flat'>('flat');
  readonly unit = input('');
}
