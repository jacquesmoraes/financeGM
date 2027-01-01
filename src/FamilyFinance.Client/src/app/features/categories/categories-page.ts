import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { readApiError } from '../../core/api-error';
import { FinanceApiService } from '../../core/finance-api.service';
import { CategorizationRuleDto, CategoryDto, RuleMatchType, TransactionKind } from '../../core/models';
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
  readonly error = signal<string | null>(null);
  readonly saving = signal(false);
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

  async saveCategory(): Promise<void> {
    if (this.categoryForm.invalid) {
      this.categoryForm.markAllAsTouched();
      return;
    }

    const value = this.categoryForm.getRawValue();
    this.saving.set(true);
    try {
      await firstValueFrom(this.api.saveCategory({ name: value.name, parentId: value.parentId || null, isActive: true }));
      this.categoryForm.reset({ name: '', parentId: '' });
      await this.reload();
      this.error.set(null);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível salvar a categoria.'));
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
    const [categories, rules] = await Promise.all([
      firstValueFrom(this.api.categories()),
      firstValueFrom(this.api.categorizationRules()),
    ]);
    this.categories.set(categories);
    this.rules.set(rules);
  }
}
