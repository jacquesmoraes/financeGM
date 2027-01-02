import { ChangeDetectionStrategy, Component, effect, inject, input, output, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { readApiError } from '../core/api-error';
import { FinanceApiService } from '../core/finance-api.service';
import { ExpenseLabelDto, TransactionDto } from '../core/models';
import { sortByLabel } from '../core/sort-pt-br';

@Component({
  selector: 'app-expense-label-modal',
  imports: [ReactiveFormsModule],
  template: `
    @if (open() && transaction(); as item) {
      <div class="modal-backdrop" (click)="close()">
        <div
          class="modal card stack"
          role="dialog"
          aria-modal="true"
          aria-labelledby="expense-label-title"
          (click)="$event.stopPropagation()"
          (keydown.escape)="close()">
          <h2 id="expense-label-title">Etiquetas da despesa</h2>
          <p class="muted label-target">{{ item.originalDescription }}</p>
          @if (labels().length === 0) {
            <p class="muted">Crie uma etiqueta com um nome curto e a descrição que você quer lembrar.</p>
          } @else {
            <div class="label-options">
              @for (label of labels(); track label.id) {
                <label class="check">
                  <input
                    type="checkbox"
                    [checked]="selectedIds().includes(label.id)"
                    (change)="toggleLabel(label.id, $event)">
                  <span>
                    <strong>{{ label.name }}</strong>
                    <span class="muted">{{ label.description }}</span>
                  </span>
                </label>
              }
            </div>
          }
          <form class="stack" [formGroup]="form" (ngSubmit)="createLabel()">
            <label>Nova etiqueta
              <input formControlName="name" maxlength="40" placeholder="Nome curto" autocomplete="off">
            </label>
            <label>Descrição
              <textarea formControlName="description" maxlength="280" rows="3" placeholder="O que você quer lembrar desta despesa"></textarea>
            </label>
            <button class="btn btn-ghost" type="submit" [disabled]="saving() || form.invalid">Criar etiqueta</button>
          </form>
          @if (similarCount() > 0) {
            <label class="check">
              <input type="checkbox" [checked]="applyToSimilar()" (change)="setApplyToSimilar($event)">
              Aplicar também aos {{ similarCount() }} lançamentos semelhantes
            </label>
          }
          @if (error()) {
            <p class="error">{{ error() }}</p>
          }
          <div class="modal-actions">
            <button class="btn btn-ghost" type="button" [disabled]="saving()" (click)="close()">Cancelar</button>
            <button class="btn btn-primary" type="button" [disabled]="saving()" (click)="save()">Salvar</button>
          </div>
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
      width: min(28rem, 100%);
      max-height: min(90vh, 40rem);
      overflow: auto;
    }

    .modal h2,
    .modal p {
      margin: 0;
    }

    .modal h2 {
      font-size: 1.15rem;
    }

    .label-target {
      overflow-wrap: anywhere;
    }

    .label-options {
      display: grid;
      gap: 0.55rem;
    }

    .check {
      display: flex;
      align-items: flex-start;
      gap: 0.5rem;
      font-weight: 600;
    }

    .check span {
      display: grid;
      gap: 0.15rem;
    }

    .check input {
      width: auto;
      margin-top: 0.2rem;
    }

    .modal textarea {
      width: 100%;
      resize: vertical;
    }

    .modal-actions {
      display: flex;
      justify-content: flex-end;
      gap: 0.5rem;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ExpenseLabelModal {
  private readonly api = inject(FinanceApiService);
  private readonly fb = inject(FormBuilder);

  readonly open = input(false);
  readonly transaction = input<TransactionDto | null>(null);
  readonly labels = input<ExpenseLabelDto[]>([]);
  readonly closed = output<void>();
  readonly labelsChanged = output<ExpenseLabelDto[]>();
  readonly assigned = output<void>();

  readonly saving = signal(false);
  readonly error = signal<string | null>(null);
  readonly selectedIds = signal<string[]>([]);
  readonly similarCount = signal(0);
  readonly applyToSimilar = signal(false);
  readonly form = this.fb.nonNullable.group({
    name: ['', [Validators.required, Validators.maxLength(40)]],
    description: ['', [Validators.required, Validators.maxLength(280)]],
  });

  constructor() {
    effect(() => {
      const item = this.transaction();
      if (this.open() && item) {
        this.selectedIds.set((item.labels ?? []).map((label) => label.id));
        this.applyToSimilar.set(false);
        this.error.set(null);
        this.form.reset({ name: '', description: '' });
        void this.loadSimilar(item.id);
      }
    });
  }

  close(): void {
    if (this.saving()) {
      return;
    }

    this.closed.emit();
  }

  setApplyToSimilar(event: Event): void {
    this.applyToSimilar.set((event.target as HTMLInputElement).checked);
  }

  toggleLabel(id: string, event: Event): void {
    const checked = (event.target as HTMLInputElement).checked;
    this.selectedIds.update((current) =>
      checked ? [...current, id] : current.filter((item) => item !== id),
    );
  }

  async createLabel(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const value = this.form.getRawValue();
    this.saving.set(true);
    try {
      const created = await firstValueFrom(
        this.api.saveExpenseLabel({ name: value.name.trim(), description: value.description.trim() }),
      );
      this.selectedIds.update((current) => [...current, created.id]);
      this.labelsChanged.emit(sortByLabel([...this.labels(), created], (item) => item.name));
      this.form.reset({ name: '', description: '' });
      this.error.set(null);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível criar a etiqueta.'));
    } finally {
      this.saving.set(false);
    }
  }

  async save(): Promise<void> {
    const item = this.transaction();
    if (!item) {
      return;
    }

    this.saving.set(true);
    try {
      await firstValueFrom(this.api.assignTransactionLabels(item.id, this.selectedIds(), this.applyToSimilar()));
      this.error.set(null);
      this.assigned.emit();
      this.closed.emit();
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível salvar as etiquetas.'));
    } finally {
      this.saving.set(false);
    }
  }

  private async loadSimilar(id: string): Promise<void> {
    try {
      this.similarCount.set(await firstValueFrom(this.api.similarLabelCount(id)));
    } catch {
      this.similarCount.set(0);
    }
  }
}
