import { ChangeDetectionStrategy, Component, computed, input, signal } from '@angular/core';
import { ExpenseLabelDto } from '../core/models';
import { ExpenseLabelChip } from './expense-label-chip';

@Component({
  selector: 'app-expense-label-row',
  imports: [ExpenseLabelChip],
  template: `
    @if ((labels() ?? []).length > 0) {
      <div class="label-row">
        @for (label of visible(); track label.id) {
          <app-expense-label-chip [label]="label" />
        }
        @if (remaining() > 0) {
          <button type="button" class="label-chip" [attr.aria-expanded]="expanded()"
            (click)="expanded.set(!expanded())">{{ expanded() ? 'Menos' : '+' + remaining() }}</button>
        }
      </div>
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ExpenseLabelRow {
  readonly expanded = signal(false);
  readonly remaining = computed(() => (this.labels()?.length ?? 0) - 2);
  readonly visible = computed(() => this.expanded() ? this.labels() : this.labels()?.slice(0, 2));
  readonly labels = input<ExpenseLabelDto[] | null | undefined>([]);
}
