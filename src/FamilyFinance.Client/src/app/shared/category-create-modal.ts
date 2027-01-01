import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { readApiError } from '../core/api-error';
import { FinanceApiService } from '../core/finance-api.service';
import { CategoryDto } from '../core/models';
import { sortByLabel } from '../core/sort-pt-br';

@Component({
  selector: 'app-category-create-modal',
  imports: [ReactiveFormsModule],
  template: `
    @if (open()) {
      <div class="modal-backdrop" (click)="close()">
        <div
          class="modal card stack"
          role="dialog"
          aria-modal="true"
          aria-labelledby="category-create-title"
          (click)="$event.stopPropagation()"
          (keydown.escape)="close()">
          <h2 id="category-create-title">Nova categoria</h2>
          <form class="stack" [formGroup]="form" (ngSubmit)="save()">
            <label>Nome
              <input formControlName="name" placeholder="Nome da categoria" autocomplete="off">
            </label>
            <label>Dentro de
              <select formControlName="parentId">
                <option value="">Nenhuma</option>
                @for (category of parents(); track category.id) {
                  <option [value]="category.id">{{ category.name }}</option>
                }
              </select>
            </label>
            @if (error()) {
              <p class="error">{{ error() }}</p>
            }
            <div class="modal-actions">
              <button class="btn btn-ghost" type="button" (click)="close()">Cancelar</button>
              <button class="btn btn-primary" type="submit" [disabled]="saving() || form.invalid">Criar</button>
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

    .modal h2 {
      margin: 0;
      font-size: 1.15rem;
    }

    .modal-actions {
      display: flex;
      justify-content: flex-end;
      gap: 0.5rem;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CategoryCreateModal {
  private readonly api = inject(FinanceApiService);
  private readonly fb = inject(FormBuilder);

  readonly open = input(false);
  readonly categories = input.required<CategoryDto[]>();
  readonly closed = output<void>();
  readonly created = output<CategoryDto>();

  readonly saving = signal(false);
  readonly error = signal<string | null>(null);
  readonly form = this.fb.nonNullable.group({
    name: ['', Validators.required],
    parentId: [''],
  });

  readonly parents = computed(() =>
    sortByLabel(
      this.categories().filter((category) => !category.parentId && category.isActive),
      (category) => category.name,
    ),
  );

  constructor() {
    effect(() => {
      if (this.open()) {
        this.form.reset({ name: '', parentId: '' });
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
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const value = this.form.getRawValue();
    this.saving.set(true);
    try {
      const category = await firstValueFrom(
        this.api.saveCategory({ name: value.name.trim(), parentId: value.parentId || null, isActive: true }),
      );
      this.error.set(null);
      this.created.emit(category);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível criar a categoria.'));
    } finally {
      this.saving.set(false);
    }
  }
}
