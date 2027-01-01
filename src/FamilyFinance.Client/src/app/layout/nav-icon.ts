import { ChangeDetectionStrategy, Component, input } from '@angular/core';

@Component({
  selector: 'app-nav-icon',
  template: `
    <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">
      @switch (name()) {
        @case ('overview') {
          <rect x="3" y="3" width="7" height="7" rx="1.2" />
          <rect x="14" y="3" width="7" height="7" rx="1.2" />
          <rect x="3" y="14" width="7" height="7" rx="1.2" />
          <rect x="14" y="14" width="7" height="7" rx="1.2" />
        }
        @case ('imports') {
          <path d="M12 3v12" />
          <path d="m8 11 4 4 4-4" />
          <path d="M5 19h14" />
        }
        @case ('movements') {
          <path d="M4 7h16" />
          <path d="M4 12h16" />
          <path d="M4 17h10" />
        }
        @case ('pending') {
          <circle cx="12" cy="12" r="8" />
          <path d="M12 8v5" />
          <path d="M12 16h.01" />
        }
        @case ('reconcile') {
          <path d="M7 7h11" />
          <path d="m15 4 3 3-3 3" />
          <path d="M17 17H6" />
          <path d="m9 14-3 3 3 3" />
        }
        @case ('close') {
          <rect x="4" y="5" width="16" height="15" rx="2" />
          <path d="M8 3v4" />
          <path d="M16 3v4" />
          <path d="M4 10h16" />
        }
        @case ('expenses') {
          <path d="M4 19V9" />
          <path d="M10 19V5" />
          <path d="M16 19v-7" />
          <path d="M22 19H2" />
        }
        @case ('cards') {
          <rect x="3" y="6" width="18" height="12" rx="2" />
          <path d="M3 10h18" />
        }
        @case ('budget') {
          <path d="M4 19V5" />
          <path d="M4 19h16" />
          <path d="M8 15v-4" />
          <path d="M12 15V8" />
          <path d="M16 15v-6" />
        }
        @case ('investments') {
          <path d="m4 16 5-5 4 3 7-8" />
          <path d="M14 6h6v6" />
        }
        @case ('networth') {
          <path d="M4 19h16" />
          <path d="M7 19V9l5-4 5 4v10" />
        }
        @case ('goals') {
          <circle cx="12" cy="12" r="8" />
          <circle cx="12" cy="12" r="3" />
        }
        @case ('reports') {
          <path d="M7 4h7l5 5v11H7z" />
          <path d="M14 4v5h5" />
        }
        @case ('categories') {
          <path d="M4 7h7l9 9-7 7-9-9z" />
          <circle cx="8.5" cy="8.5" r="1" />
        }
        @case ('settings') {
          <circle cx="12" cy="12" r="3" />
          <path d="M12 3v2.2M12 18.8V21M4.9 6.5l1.6 1.6M17.5 15.9l1.6 1.6M3 12h2.2M18.8 12H21M4.9 17.5l1.6-1.6M17.5 8.1l1.6-1.6" />
        }
        @default {
          <circle cx="12" cy="12" r="3" />
        }
      }
    </svg>
  `,
  styles: `
    :host {
      display: inline-flex;
      width: 18px;
      height: 18px;
      flex: 0 0 18px;
    }

    svg {
      width: 18px;
      height: 18px;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class NavIcon {
  readonly name = input.required<string>();
}
