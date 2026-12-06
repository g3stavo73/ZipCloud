import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  computed,
  effect,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { IconComponent } from '../icon/icon';

export interface PaletteCommand {
  id: string;
  label: string;
  hint: string;
  icon: string;
  group: 'Navigate' | 'Actions';
  path?: string;
  keywords?: string;
}

@Component({
  selector: 'app-command-palette',
  imports: [IconComponent],
  templateUrl: './command-palette.html',
  styleUrl: './command-palette.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CommandPaletteComponent {
  readonly open = input(false);
  readonly commands = input<readonly PaletteCommand[]>([]);
  readonly closed = output<void>();
  readonly selected = output<PaletteCommand>();

  readonly query = signal('');
  readonly activeIndex = signal(0);
  private readonly searchInput = viewChild<ElementRef<HTMLInputElement>>('search');

  readonly filtered = computed(() => {
    const term = this.query().trim().toLowerCase();
    if (!term) return this.commands();
    return this.commands().filter((command) =>
      [command.label, command.hint, command.group, command.keywords ?? '']
        .join(' ')
        .toLowerCase()
        .includes(term),
    );
  });

  constructor() {
    effect(() => {
      if (!this.open()) return;
      queueMicrotask(() => {
        this.query.set('');
        this.activeIndex.set(0);
        this.searchInput()?.nativeElement.focus();
      });
    });
  }

  close(): void {
    this.closed.emit();
  }

  onQuery(event: Event): void {
    this.query.set((event.target as HTMLInputElement).value);
    this.activeIndex.set(0);
  }

  setActive(index: number): void {
    this.activeIndex.set(index);
  }

  choose(command: PaletteCommand | undefined): void {
    if (!command) return;
    this.selected.emit(command);
    this.closed.emit();
  }

  onKeydown(event: KeyboardEvent): void {
    const results = this.filtered();
    if (event.key === 'Escape') {
      event.preventDefault();
      this.close();
      return;
    }
    if (event.key === 'ArrowDown') {
      event.preventDefault();
      if (results.length) this.activeIndex.update((index) => (index + 1) % results.length);
      return;
    }
    if (event.key === 'ArrowUp') {
      event.preventDefault();
      if (results.length) {
        this.activeIndex.update((index) => (index - 1 + results.length) % results.length);
      }
      return;
    }
    if (event.key === 'Enter') {
      event.preventDefault();
      this.choose(results[this.activeIndex()]);
    }
  }
}
