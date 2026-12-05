import { TestBed } from '@angular/core/testing';
import { beforeEach, describe, expect, it } from 'vitest';
import { ThemeService } from './theme.service';

describe('ThemeService', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({});
  });

  it('resolves explicit themes and persists the choice', () => {
    const theme = TestBed.inject(ThemeService);

    theme.setMode('light');
    expect(theme.resolved()).toBe('light');
    expect(localStorage.getItem('zipcloud.theme')).toBe('light');

    theme.setMode('dark');
    expect(theme.resolved()).toBe('dark');
  });

  it('toggles between dark and light', () => {
    const theme = TestBed.inject(ThemeService);
    theme.setMode('dark');
    theme.toggle();
    expect(theme.resolved()).toBe('light');
    theme.toggle();
    expect(theme.resolved()).toBe('dark');
  });
});
