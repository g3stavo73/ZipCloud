import { provideHttpClient } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { provideRouter, withDisabledInitialNavigation } from '@angular/router';
import { beforeEach, describe, expect, it } from 'vitest';
import { App } from './app';

describe('App shell', () => {
  beforeEach(async () => {
    localStorage.clear();
    localStorage.setItem('zipcloud.forceDemo', 'true');
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [provideRouter([], withDisabledInitialNavigation()), provideHttpClient()],
    }).compileComponents();
  });

  it('renders the brand and every navigation entry', async () => {
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('.brand__name')?.textContent).toContain('ZipCloud');
    expect(element.querySelectorAll('.nav__item')).toHaveLength(6);
    expect(element.textContent).toContain('Demo');
  });

  it('shows the page title in the top bar', async () => {
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    expect(element.querySelector('.topbar h1')?.textContent).toContain('Overview');
  });

  it('opens the command palette from the keyboard shortcut', async () => {
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    window.dispatchEvent(new KeyboardEvent('keydown', { key: 'k', ctrlKey: true }));
    fixture.detectChanges();

    expect(element.querySelector('.palette')).not.toBeNull();
    expect(element.querySelectorAll('.palette__item').length).toBeGreaterThan(0);
    expect(element.textContent).toContain('Reconnect control plane');
  });
});
