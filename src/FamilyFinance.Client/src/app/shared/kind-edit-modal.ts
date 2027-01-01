import { ChangeDetectionStrategy, Component, effect, inject, input, output, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { readApiError } from '../core/api-error';
import { FinanceApiService } from '../core/finance-api.service';
import { TransactionDto, TransactionKind } from '../core/models';

@Component({
  selector: 'app-kind-edit-modal',
  imports: [ReactiveFormsModule],
  template: `
    @if (open() && transaction(); as item) {
      <div class="modal-backdrop" (click)="close()">
        <div
          class="modal card stack"
          role="dialog"
          aria-modal="true"
          aria-labelledby="kind-edit-title"
          (click)="$event.stopPropagation()"
          (keydown.escape)="close()">
          <h2 id="kind-edit-title">Alterar natureza</h2>
          <p class="muted kind-target">{{ item.originalDescription }}</p>
          <form class="stack" [formGroup]="form" (ngSubmit)="save()">
            <label>Natureza
              <select formControlName="kind">
                @for (kind of kinds; track kind.value) {
                  <option [value]="kind.value">{{ kind.label }}</option>
                }
              </select>
            </label>
            <p class="muted">Se a nova natureza exigir categoria e o lançamento ainda não tiver uma, ele volta para Pendências.</p>
            @if (error()) {
              <p class="error">{{ error() }}</p>
            }
            <div class="modal-actions">
              <button class="btn btn-ghost" type="button" (click)="close()">Cancelar</button>
              <button class="btn btn-primary" type="submit" [disabled]="saving()">Salvar</button>
            </div>
          </form>
        </div>
      </div>
    }
  `,
  styles: `
    .modal-backdrop {
      position: fixed;
      inset: 0;
      z-index: 40;
      display: grid;
      place-items: center;
      padding: 1rem;
      background: rgb(25 25 25 / 0.35);
    }

    .modal {
      width: min(24rem, 100%);
    }

    .modal h2,
    .modal p {
      margin: 0;
    }

    .modal h2 {
      font-size: 1.15rem;
    }

    .kind-target {
      overflow-wrap: anywhere;
    }

    .modal-actions {
      display: flex;
      justify-content: flex-end;
      gap: 0.5rem;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class KindEditModal {
  private readonly api = inject(FinanceApiService);
  private readonly fb = inject(FormBuilder);

  readonly open = input(false);
  readonly transaction = input<TransactionDto | null>(null);
  readonly closed = output<void>();
  readonly saved = output<void>();

  readonly saving = signal(false);
  readonly error = signal<string | null>(null);
  readonly form = this.fb.nonNullable.group({
    kind: this.fb.nonNullable.control<TransactionKind>('Expense', Validators.required),
  });
  readonly kinds: { value: TransactionKind; label: string }[] = [
    { value: 'Income', label: 'Receita' },
    { value: 'Expense', label: 'Despesa' },
    { value: 'Fee', label: 'Tarifa' },
    { value: 'Refund', label: 'Estorno' },
    { value: 'Transfer', label: 'Transferência' },
    { value: 'InvoicePayment', label: 'Pagamento de fatura' },
    { value: 'Investment', label: 'Investimento' },
    { value: 'Other', label: 'Outro' },
  ];

  constructor() {
    effect(() => {
      const item = this.transaction();
      if (this.open() && item) {
        this.form.reset({ kind: item.kind });
        this.error.set(null);
      }
    });
  }

  close(): void {
    if (this.saving()) {
      return;
    }

    this.closed.emit();
  }

  async save(): Promise<void> {
    const item = this.transaction();
    if (!item) {
      return;
    }

    const kind = this.form.controls.kind.value;
    if (kind === item.kind) {
      this.closed.emit();
      return;
    }

    this.saving.set(true);
    try {
      await firstValueFrom(this.api.assignTransactionKind(item.id, kind));
      this.error.set(null);
      this.saved.emit();
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível atualizar a natureza.'));
    } finally {
      this.saving.set(false);
    }
  }
}
