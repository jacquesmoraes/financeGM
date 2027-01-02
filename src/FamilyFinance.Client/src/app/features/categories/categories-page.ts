import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { readApiError } from '../../core/api-error';
import { FinanceApiService } from '../../core/finance-api.service';
import { CategorizationRuleDto, CategoryDto, ExpenseLabelDto, RuleMatchType, TransactionKind } from '../../core/models';
import { sortByLabel } from '../../core/sort-pt-br';

@Component({
  selector: 'app-categories-page',
  imports: [FormsModule, ReactiveFormsModule],
  templateUrl: './categories-page.html',
  styleUrl: './categories-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CategoriesPage implements OnInit {
  private readonly api = inject(FinanceApiService);
  private readonly fb = inject(FormBuilder);

  readonly categories = signal<CategoryDto[]>([]);
  readonly parentCategories = computed(() =>
    sortByLabel(
      this.categories().filter((category) => !category.parentId),
      (category) => category.name,
    ),
  );
  readonly rules = signal<CategorizationRuleDto[]>([]);
  readonly labels = signal<ExpenseLabelDto[]>([]);
  readonly editingLabelId = signal<string | null>(null);
  readonly error = signal<string | null>(null);
  readonly saving = signal(false);
  readonly editingCategoryId = signal<string | null>(null);
  readonly confirmingDelete = signal(false);
  readonly editingCategoryHasChildren = computed(() => {
    const editingId = this.editingCategoryId();
    return !!editingId && this.categories().some((category) => category.parentId === editingId);
  });
  readonly editingCategory = computed(() => {
    const editingId = this.editingCategoryId();
    return this.categories().find((category) => category.id === editingId) ?? null;
  });
  readonly kinds: { value: TransactionKind | ''; label: string }[] = [
    { value: '', label: 'Como no documento' },
    { value: 'Income', label: 'Receita' },
    { value: 'Expense', label: 'Despesa' },
    { value: 'Transfer', label: 'Transferência' },
    { value: 'InvoicePayment', label: 'Pagamento de fatura' },
    { value: 'Investment', label: 'Investimento' },
    { value: 'Refund', label: 'Estorno' },
    { value: 'Fee', label: 'Tarifa' },
  ];

  readonly categoryForm = this.fb.nonNullable.group({
    name: ['', Validators.required],
    parentId: [''],
    isActive: [true],
  });

  readonly labelForm = this.fb.nonNullable.group({
    name: ['', [Validators.required, Validators.maxLength(40)]],
    description: ['', [Validators.required, Validators.maxLength(280)]],
  });

  readonly ruleForm = this.fb.nonNullable.group({
    pattern: ['', Validators.required],
    categoryId: ['', Validators.required],
    kindOverride: ['' as TransactionKind | ''],
    matchType: ['Contains' as RuleMatchType, Validators.required],
    priority: [50, Validators.required],
  });

  async ngOnInit(): Promise<void> {
    await this.reload();
  }

  kindLabel(kind: TransactionKind | null): string {
    if (!kind) {
      return 'Como no documento';
    }

    return this.kinds.find((item) => item.value === kind)?.label ?? kind;
  }

  startEditCategory(category: CategoryDto): void {
    this.editingCategoryId.set(category.id);
    this.confirmingDelete.set(false);
    this.categoryForm.reset({
      name: category.name,
      parentId: category.parentId ?? '',
      isActive: category.isActive,
    });
    this.error.set(null);
  }

  cancelEditCategory(): void {
    this.editingCategoryId.set(null);
    this.confirmingDelete.set(false);
    this.categoryForm.reset({ name: '', parentId: '', isActive: true });
  }

  deleteBlockReason(category: CategoryDto): string | null {
    if (this.categories().some((item) => item.parentId === category.id)) {
      return 'Não é possível excluir uma categoria que tem subcategorias.';
    }

    if (!category.canDelete) {
      return 'Não é possível excluir uma categoria com despesas associadas.';
    }

    return null;
  }

  askDeleteCategory(): void {
    const category = this.editingCategory();
    if (!category || this.deleteBlockReason(category)) {
      return;
    }

    this.confirmingDelete.set(true);
  }

  cancelDeleteCategory(): void {
    this.confirmingDelete.set(false);
  }

  async confirmDeleteCategory(): Promise<void> {
    const category = this.editingCategory();
    if (!category) {
      return;
    }

    this.saving.set(true);
    try {
      await firstValueFrom(this.api.deleteCategory(category.id));
      this.cancelEditCategory();
      await this.reload();
      this.error.set(null);
    } catch (err) {
      this.confirmingDelete.set(false);
      this.error.set(readApiError(err, 'Não foi possível excluir a categoria.'));
    } finally {
      this.saving.set(false);
    }
  }

  parentOptions(): CategoryDto[] {
    const editingId = this.editingCategoryId();
    return this.parentCategories().filter((category) => category.id !== editingId);
  }

  async saveCategory(): Promise<void> {
    if (this.categoryForm.invalid) {
      this.categoryForm.markAllAsTouched();
      return;
    }

    const value = this.categoryForm.getRawValue();
    const editingId = this.editingCategoryId();
    this.saving.set(true);
    try {
      await firstValueFrom(
        this.api.saveCategory(
          {
            name: value.name,
            parentId: this.editingCategoryHasChildren() ? null : value.parentId || null,
            isActive: editingId ? value.isActive : true,
          },
          editingId ?? undefined,
        ),
      );
      this.cancelEditCategory();
      await this.reload();
      this.error.set(null);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível salvar a categoria.'));
    } finally {
      this.saving.set(false);
    }
  }

  startEditLabel(label: ExpenseLabelDto): void {
    this.editingLabelId.set(label.id);
    this.labelForm.reset({ name: label.name, description: label.description });
  }

  cancelEditLabel(): void {
    this.editingLabelId.set(null);
    this.labelForm.reset({ name: '', description: '' });
  }

  async saveLabel(): Promise<void> {
    if (this.labelForm.invalid) {
      this.labelForm.markAllAsTouched();
      return;
    }

    const value = this.labelForm.getRawValue();
    this.saving.set(true);
    try {
      await firstValueFrom(
        this.api.saveExpenseLabel(
          { name: value.name.trim(), description: value.description.trim() },
          this.editingLabelId() ?? undefined,
        ),
      );
      this.cancelEditLabel();
      await this.reload();
      this.error.set(null);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível salvar a etiqueta.'));
    } finally {
      this.saving.set(false);
    }
  }

  async deleteLabel(label: ExpenseLabelDto): Promise<void> {
    this.saving.set(true);
    try {
      await firstValueFrom(this.api.deleteExpenseLabel(label.id));
      if (this.editingLabelId() === label.id) {
        this.cancelEditLabel();
      }
      await this.reload();
      this.error.set(null);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível excluir a etiqueta.'));
    } finally {
      this.saving.set(false);
    }
  }

  async saveRule(): Promise<void> {
    if (this.ruleForm.invalid) {
      this.ruleForm.markAllAsTouched();
      return;
    }

    const value = this.ruleForm.getRawValue();
    this.saving.set(true);
    try {
      await firstValueFrom(
        this.api.saveCategorizationRule({
          categoryId: value.categoryId,
          pattern: value.pattern,
          matchType: value.matchType,
          priority: Number(value.priority),
          isActive: true,
          kindOverride: value.kindOverride || null,
        }),
      );
      this.ruleForm.reset({ pattern: '', categoryId: '', kindOverride: '', matchType: 'Contains', priority: 50 });
      await this.reload();
      this.error.set(null);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível salvar a regra.'));
    } finally {
      this.saving.set(false);
    }
  }

  async toggleRule(rule: CategorizationRuleDto): Promise<void> {
    await this.saveExistingRule(rule, { isActive: !rule.isActive });
  }

  async setRuleKind(rule: CategorizationRuleDto, kindOverride: TransactionKind | ''): Promise<void> {
    await this.saveExistingRule(rule, { kindOverride: kindOverride || null });
  }

  async applyRule(rule: CategorizationRuleDto): Promise<void> {
    this.saving.set(true);
    try {
      await firstValueFrom(this.api.applyCategorizationRule(rule.id));
      this.error.set(null);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível aplicar a regra.'));
    } finally {
      this.saving.set(false);
    }
  }

  private async saveExistingRule(
    rule: CategorizationRuleDto,
    change: { isActive?: boolean; kindOverride?: TransactionKind | null },
  ): Promise<void> {
    this.saving.set(true);
    try {
      await firstValueFrom(
        this.api.saveCategorizationRule(
          {
            categoryId: rule.categoryId,
            pattern: rule.pattern,
            matchType: rule.matchType,
            priority: rule.priority,
            isActive: change.isActive ?? rule.isActive,
            institutionId: rule.institutionId,
            accountId: rule.accountId,
            creditCardId: rule.creditCardId,
            kindOverride: change.kindOverride === undefined ? rule.kindOverride : change.kindOverride,
          },
          rule.id,
        ),
      );
      await this.reload();
      this.error.set(null);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível atualizar a regra.'));
    } finally {
      this.saving.set(false);
    }
  }

  private async reload(): Promise<void> {
    const [categories, rules, labels] = await Promise.all([
      firstValueFrom(this.api.categories()),
      firstValueFrom(this.api.categorizationRules()),
      firstValueFrom(this.api.expenseLabels()),
    ]);
    this.categories.set(categories);
    this.rules.set(rules);
    this.labels.set(labels);
  }
}
