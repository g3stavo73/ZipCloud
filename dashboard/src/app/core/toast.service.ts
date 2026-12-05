import { Injectable, OnDestroy, signal } from '@angular/core';
import type { Toast } from './models';

@Injectable({ providedIn: 'root' })
export class ToastService implements OnDestroy {
  private sequence = 0;
  private readonly timers = new Map<number, ReturnType<typeof setTimeout>>();

  readonly items = signal<Toast[]>([]);

  push(tone: Toast['tone'], title: string, message?: string): void {
    const id = ++this.sequence;
    this.items.update((items) => [...items.slice(-3), { id, tone, title, message }]);
    this.timers.set(
      id,
      setTimeout(() => this.dismiss(id), 4800),
    );
  }

  dismiss(id: number): void {
    const timer = this.timers.get(id);
    if (timer) {
      clearTimeout(timer);
      this.timers.delete(id);
    }
    this.items.update((items) => items.filter((item) => item.id !== id));
  }

  ngOnDestroy(): void {
    this.timers.forEach((timer) => clearTimeout(timer));
    this.timers.clear();
  }
}
