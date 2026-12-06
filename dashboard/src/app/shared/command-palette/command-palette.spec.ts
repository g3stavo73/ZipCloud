import { TestBed } from '@angular/core/testing';
import { beforeEach, describe, expect, it } from 'vitest';
import { CommandPaletteComponent, type PaletteCommand } from './command-palette';

const COMMANDS: PaletteCommand[] = [
  {
    id: 'nav-overview',
    label: 'Overview',
    hint: 'Fleet health',
    icon: 'grid',
    group: 'Navigate',
    path: '/',
  },
  {
    id: 'nav-billing',
    label: 'Billing',
    hint: 'Spend and budget',
    icon: 'card',
    group: 'Navigate',
    path: '/billing',
    keywords: 'invoice cost',
  },
  {
    id: 'action-theme',
    label: 'Switch to light theme',
    hint: 'Appearance',
    icon: 'sun',
    group: 'Actions',
  },
];

describe('CommandPaletteComponent', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [CommandPaletteComponent],
    }).compileComponents();
  });

  it('filters commands and selects the highlighted result', async () => {
    const fixture = TestBed.createComponent(CommandPaletteComponent);
    fixture.componentRef.setInput('open', true);
    fixture.componentRef.setInput('commands', COMMANDS);
    fixture.detectChanges();
    await fixture.whenStable();

    const selected: PaletteCommand[] = [];
    fixture.componentInstance.selected.subscribe((command) => selected.push(command));

    const input = fixture.nativeElement.querySelector('.palette__search input') as HTMLInputElement;
    input.value = 'invoice';
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();

    const items = fixture.nativeElement.querySelectorAll('.palette__item');
    expect(items).toHaveLength(1);
    expect(items[0].textContent).toContain('Billing');

    const palette = fixture.nativeElement.querySelector('.palette') as HTMLElement;
    palette.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true }));

    expect(selected).toHaveLength(1);
    expect(selected[0].id).toBe('nav-billing');
  });

  it('moves the highlight with arrow keys and closes on escape', () => {
    const fixture = TestBed.createComponent(CommandPaletteComponent);
    fixture.componentRef.setInput('open', true);
    fixture.componentRef.setInput('commands', COMMANDS);
    fixture.detectChanges();

    const closed: boolean[] = [];
    fixture.componentInstance.closed.subscribe(() => closed.push(true));
    const palette = fixture.nativeElement.querySelector('.palette') as HTMLElement;

    palette.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown', bubbles: true }));
    fixture.detectChanges();
    expect(fixture.componentInstance.activeIndex()).toBe(1);

    palette.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    expect(closed).toHaveLength(1);
  });

  it('shows an empty state when nothing matches', async () => {
    const fixture = TestBed.createComponent(CommandPaletteComponent);
    fixture.componentRef.setInput('open', true);
    fixture.componentRef.setInput('commands', COMMANDS);
    fixture.detectChanges();
    await fixture.whenStable();

    const input = fixture.nativeElement.querySelector('.palette__search input') as HTMLInputElement;
    input.value = 'no-such-command';
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelector('.palette__empty')).not.toBeNull();
    expect(fixture.nativeElement.querySelectorAll('.palette__item')).toHaveLength(0);
  });
});
