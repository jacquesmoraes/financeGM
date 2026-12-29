import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { readApiError } from '../../core/api-error';
import { FinanceApiService } from '../../core/finance-api.service';
import { CategorizationRuleDto, CategoryDto, RuleMatchType } from '../../core/models';

@Component({
  selector: 'app-categories-page',
  imports: [ReactiveFormsModule],
  templateUrl: './categories-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CategoriesPage implements OnInit {
  private readonly api = inject(FinanceApiService);
  private readonly fb = inject(FormBuilder);

  readonly categories = signal<CategoryDto[]>([]);
  readonly rules = signal<CategorizationRuleDto[]>([]);
  readonly error = signal<string | null>(null);
  readonly saving = signal(false);

  readonly categoryForm = this.fb.nonNullable.group({
    name: ['', Validators.required],
    parentId: [''],
  });

  readonly ruleForm = this.fb.nonNullable.group({
    pattern: ['', Validators.required],
    categoryId: ['', Validators.required],
    matchType: ['Contains' as RuleMatchType, Validators.required],
    priority: [50, Validators.required],
  });

  async ngOnInit(): Promise<void> {
    await this.reload();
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
        }),
      );
      this.ruleForm.reset({ pattern: '', categoryId: '', matchType: 'Contains', priority: 50 });
      await this.reload();
      this.error.set(null);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível salvar a regra.'));
    } finally {
      this.saving.set(false);
    }
  }

  async toggleRule(rule: CategorizationRuleDto): Promise<void> {
    this.saving.set(true);
    try {
      await firstValueFrom(
        this.api.saveCategorizationRule(
          {
            categoryId: rule.categoryId,
            pattern: rule.pattern,
            matchType: rule.matchType,
            priority: rule.priority,
            isActive: !rule.isActive,
          },
          rule.id,
        ),
      );
      await this.reload();
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível atualizar a regra.'));
    } finally {
      this.saving.set(false);
    }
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

  private async reload(): Promise<void> {
    const [categories, rules] = await Promise.all([
      firstValueFrom(this.api.categories()),
      firstValueFrom(this.api.categorizationRules()),
    ]);
    this.categories.set(categories);
    this.rules.set(rules);
  }
}
