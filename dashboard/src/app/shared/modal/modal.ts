import { ChangeDetectionStrategy, Component, HostListener, input, output } from '@angular/core';
import { IconComponent } from '../icon/icon';

@Component({
  selector: 'app-modal',
  imports: [IconComponent],
  template: `
    @if (open()) {
      <div class="modal-backdrop" (click)="close.emit()">
        <div
          class="modal"
          role="dialog"
          aria-modal="true"
          [attr.aria-label]="title()"
          (click)="$event.stopPropagation()"
        >
          <div class="modal__head">
            <div>
              <h3>{{ title() }}</h3>
              @if (description()) {
                <p>{{ description() }}</p>
              }
            </div>
            <button class="icon-btn" type="button" aria-label="Close dialog" (click)="close.emit()">
              <app-icon name="x" [size]="16" />
            </button>
          </div>
          <div class="modal__body">
            <ng-content />
          </div>
          <div class="modal__foot">
            <ng-content select="[modalFooter]" />
          </div>
        </div>
      </div>
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ModalComponent {
  readonly open = input(false);
  readonly title = input.required<string>();
  readonly description = input('');
  readonly close = output<void>();

  @HostListener('document:keydown.escape')
  onEscape(): void {
    if (this.open()) this.close.emit();
  }
}
