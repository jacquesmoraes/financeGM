import { CurrencyPipe, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { EChartsCoreOption } from 'echarts/core';
import { firstValueFrom } from 'rxjs';
import { readApiError } from '../../core/api-error';
import { FinanceApiService } from '../../core/finance-api.service';
import {
  LiabilityDto,
  LiabilityKind,
  MemberDto,
  NetWorthOverviewDto,
  PatrimonialAssetDto,
  PatrimonialAssetKind,
} from '../../core/models';
import { ThemeService } from '../../core/theme.service';
import { ChartPanel } from '../shared/chart-panel';
import { chartPalette } from '../shared/chart-theme';

@Component({
  selector: 'app-net-worth-page',
  imports: [CurrencyPipe, DatePipe, ReactiveFormsModule, ChartPanel],
  templateUrl: './net-worth-page.html',
  styleUrl: './net-worth-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class NetWorthPage implements OnInit {
  private readonly api = inject(FinanceApiService);
  private readonly fb = inject(FormBuilder);
  private readonly theme = inject(ThemeService);

  readonly overview = signal<NetWorthOverviewDto | null>(null);
  readonly members = signal<MemberDto[]>([]);
  readonly error = signal<string | null>(null);
  readonly saving = signal(false);
  readonly editingAssetId = signal<string | null>(null);
  readonly editingLiabilityId = signal<string | null>(null);

  readonly assetKinds: { value: PatrimonialAssetKind; label: string }[] = [
    { value: 'RealEstate', label: 'Imóvel' },
    { value: 'Land', label: 'Terreno' },
    { value: 'Vehicle', label: 'Veículo' },
    { value: 'Other', label: 'Outro bem' },
  ];
  readonly liabilityKinds: { value: LiabilityKind; label: string }[] = [
    { value: 'Financing', label: 'Financiamento' },
    { value: 'Loan', label: 'Empréstimo' },
    { value: 'Other', label: 'Outra obrigação' },
  ];

  readonly filterForm = this.fb.nonNullable.group({
    asOf: [''],
  });

  readonly assetForm = this.fb.nonNullable.group({
    name: [''],
    kind: ['RealEstate' as PatrimonialAssetKind],
    ownerUserId: [''],
    amount: this.fb.control<number | null>(null),
    referenceDate: [this.today()],
    note: [''],
    isActive: [true],
  });

  readonly liabilityForm = this.fb.nonNullable.group({
    name: [''],
    kind: ['Financing' as LiabilityKind],
    ownerUserId: [''],
    amount: this.fb.control<number | null>(null),
    referenceDate: [this.today()],
    note: [''],
    isActive: [true],
  });

  readonly assetValuationForm = this.fb.nonNullable.group({
    assetId: [''],
    amount: this.fb.control<number | null>(null),
    referenceDate: [this.today()],
    note: [''],
  });

  readonly liabilityValuationForm = this.fb.nonNullable.group({
    liabilityId: [''],
    amount: this.fb.control<number | null>(null),
    referenceDate: [this.today()],
    note: [''],
  });

  readonly evolutionChart = computed<EChartsCoreOption>(() => {
    this.theme.theme();
    const data = this.overview()?.evolution ?? [];
    const palette = chartPalette();
    return {
      color: [palette.accent, palette.warning, palette.muted],
      tooltip: { trigger: 'axis' },
      legend: { data: ['Ativos', 'Passivos', 'Patrimônio líquido'], textStyle: { color: palette.muted } },
      grid: { left: 48, right: 16, top: 36, bottom: 28 },
      xAxis: {
        type: 'category',
        data: data.map((item) => item.referenceDate),
        axisLabel: { color: palette.muted },
      },
      yAxis: {
        type: 'value',
        axisLabel: { color: palette.muted },
        splitLine: { lineStyle: { color: palette.line } },
      },
      series: [
        { name: 'Ativos', type: 'line', data: data.map((item) => item.assets) },
        { name: 'Passivos', type: 'line', data: data.map((item) => item.liabilities) },
        { name: 'Patrimônio líquido', type: 'line', data: data.map((item) => item.netWorth) },
      ],
    };
  });

  async ngOnInit(): Promise<void> {
    this.members.set(await firstValueFrom(this.api.members()));
    await this.reload();
  }

  async reload(): Promise<void> {
    try {
      const asOf = this.filterForm.controls.asOf.value || undefined;
      this.overview.set(await firstValueFrom(this.api.netWorth(asOf)));
      this.error.set(null);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível carregar o patrimônio.'));
    }
  }

  async saveAsset(): Promise<void> {
    this.saving.set(true);
    try {
      const value = this.assetForm.getRawValue();
      const id = this.editingAssetId() ?? undefined;
      await firstValueFrom(
        this.api.saveAsset(
          {
            name: value.name,
            kind: value.kind,
            ownerUserId: value.ownerUserId || null,
            isActive: value.isActive,
            amount: id && value.amount === null ? null : this.toAmount(value.amount),
            referenceDate: id && value.amount === null ? null : value.referenceDate || null,
            note: value.note || null,
          },
          id,
        ),
      );
      this.resetAssetForm();
      await this.reload();
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível salvar o bem.'));
    } finally {
      this.saving.set(false);
    }
  }

  async saveLiability(): Promise<void> {
    this.saving.set(true);
    try {
      const value = this.liabilityForm.getRawValue();
      const id = this.editingLiabilityId() ?? undefined;
      await firstValueFrom(
        this.api.saveLiability(
          {
            name: value.name,
            kind: value.kind,
            ownerUserId: value.ownerUserId || null,
            isActive: value.isActive,
            amount: id && value.amount === null ? null : this.toAmount(value.amount),
            referenceDate: id && value.amount === null ? null : value.referenceDate || null,
            note: value.note || null,
          },
          id,
        ),
      );
      this.resetLiabilityForm();
      await this.reload();
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível salvar o passivo.'));
    } finally {
      this.saving.set(false);
    }
  }

  async addAssetValuation(): Promise<void> {
    const value = this.assetValuationForm.getRawValue();
    if (!value.assetId) {
      return;
    }

    this.saving.set(true);
    try {
      await firstValueFrom(
        this.api.addAssetValuation(value.assetId, {
          referenceDate: value.referenceDate,
          amount: this.toAmount(value.amount) ?? 0,
          note: value.note || null,
        }),
      );
      this.assetValuationForm.patchValue({ amount: null, note: '', referenceDate: this.today() });
      await this.reload();
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível registrar a avaliação.'));
    } finally {
      this.saving.set(false);
    }
  }

  async addLiabilityValuation(): Promise<void> {
    const value = this.liabilityValuationForm.getRawValue();
    if (!value.liabilityId) {
      return;
    }

    this.saving.set(true);
    try {
      await firstValueFrom(
        this.api.addLiabilityValuation(value.liabilityId, {
          referenceDate: value.referenceDate,
          amount: this.toAmount(value.amount) ?? 0,
          note: value.note || null,
        }),
      );
      this.liabilityValuationForm.patchValue({ amount: null, note: '', referenceDate: this.today() });
      await this.reload();
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível registrar o saldo do passivo.'));
    } finally {
      this.saving.set(false);
    }
  }

  editAsset(item: PatrimonialAssetDto): void {
    this.editingAssetId.set(item.id);
    this.assetForm.patchValue({
      name: item.name,
      kind: item.kind,
      ownerUserId: item.ownerUserId ?? '',
      amount: null,
      referenceDate: this.today(),
      note: '',
      isActive: item.isActive,
    });
  }

  editLiability(item: LiabilityDto): void {
    this.editingLiabilityId.set(item.id);
    this.liabilityForm.patchValue({
      name: item.name,
      kind: item.kind,
      ownerUserId: item.ownerUserId ?? '',
      amount: null,
      referenceDate: this.today(),
      note: '',
      isActive: item.isActive,
    });
  }

  resetAssetForm(): void {
    this.editingAssetId.set(null);
    this.assetForm.reset({
      name: '',
      kind: 'RealEstate',
      ownerUserId: '',
      amount: null,
      referenceDate: this.today(),
      note: '',
      isActive: true,
    });
  }

  resetLiabilityForm(): void {
    this.editingLiabilityId.set(null);
    this.liabilityForm.reset({
      name: '',
      kind: 'Financing',
      ownerUserId: '',
      amount: null,
      referenceDate: this.today(),
      note: '',
      isActive: true,
    });
  }

  assetKindLabel(kind: PatrimonialAssetKind): string {
    return this.assetKinds.find((item) => item.value === kind)?.label ?? kind;
  }

  liabilityKindLabel(kind: LiabilityKind): string {
    return this.liabilityKinds.find((item) => item.value === kind)?.label ?? kind;
  }

  private toAmount(value: number | string | null): number | null {
    if (value === null || value === undefined || value === '') {
      return null;
    }

    const amount = Number(value);
    return Number.isFinite(amount) ? amount : null;
  }

  private today(): string {
    const now = new Date();
    return `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, '0')}-${String(now.getDate()).padStart(2, '0')}`;
  }
}
