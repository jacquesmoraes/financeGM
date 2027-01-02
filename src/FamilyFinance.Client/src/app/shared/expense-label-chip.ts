import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { ExpenseLabelDto } from '../core/models';

let nextTooltip = 0;

@Component({
  selector: 'app-expense-label-chip',
  template: `
    <button type="button" class="label-chip" [attr.aria-describedby]="tooltipId"
      (pointerenter)="$event.pointerType === 'mouse' && show(chip, tip)"
      (pointerleave)="$event.pointerType === 'mouse' && tip.hidePopover()"
      (focus)="show(chip, tip)" (blur)="tip.hidePopover()"
      (click)="$event.stopPropagation(); show(chip, tip)"
      (keydown.escape)="tip.hidePopover()" #chip>
      {{ label().name }}
    </button>
    <span #tip popover="auto" role="tooltip" [id]="tooltipId">{{ label().description }}</span>
  `,
  styles: `
    :host { min-width: 0; }
    .label-chip { max-width: 100%; overflow-wrap: anywhere; }
    [popover] {
      position: fixed;
      inset: auto;
      margin: 0;
      width: max-content;
      max-width: min(18rem, 90vw);
      max-height: 40vh;
      overflow-wrap: anywhere;
      padding: .6rem .75rem;
      border: 1px solid var(--line);
      border-radius: var(--radius-sm);
      background: var(--bg-elevated);
      color: var(--text);
      font: 500 .82rem/1.45 var(--font);
      box-shadow: 0 6px 20px rgb(0 0 0 / 14%);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ExpenseLabelChip {
  readonly label = input.required<ExpenseLabelDto>();
  readonly tooltipId = 'expense-tip-' + nextTooltip++;

  show(chip: HTMLElement, tip: HTMLElement): void {
    if (!this.label().description) return;
    tip.showPopover();
    const rect = chip.getBoundingClientRect();
    tip.style.left = Math.max(6, Math.min(rect.left, innerWidth - tip.offsetWidth - 10)) + 'px';
    tip.style.top = (rect.bottom + tip.offsetHeight + 10 > innerHeight
      ? rect.top - tip.offsetHeight - 6 : rect.bottom + 6) + 'px';
  }
}
