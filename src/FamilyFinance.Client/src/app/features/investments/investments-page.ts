import { CurrencyPipe, DatePipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { EChartsCoreOption } from 'echarts/core';
import { firstValueFrom } from 'rxjs';
import { readApiError } from '../../core/api-error';
import { FinanceApiService } from '../../core/finance-api.service';
import { InvestmentMovementKind, InvestmentOverviewDto, PositionSnapshotHistoryDto } from '../../core/models';
import { ThemeService } from '../../core/theme.service';
import { ChartPanel } from '../shared/chart-panel';
import { chartPalette } from '../shared/chart-theme';

@Component({
  selector: 'app-investments-page',
  imports: [CurrencyPipe, DatePipe, DecimalPipe, ReactiveFormsModule, ChartPanel],
  templateUrl: './investments-page.html',
  styleUrl: './investments-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class InvestmentsPage implements OnInit {
  private readonly api = inject(FinanceApiService);
  private readonly fb = inject(FormBuilder);
  private readonly theme = inject(ThemeService);

  readonly overview = signal<InvestmentOverviewDto | null>(null);
  readonly history = signal<PositionSnapshotHistoryDto[]>([]);
  readonly error = signal<string | null>(null);

  readonly form = this.fb.nonNullable.group({
    asOf: [''],
  });

  readonly evolutionChart = computed<EChartsCoreOption>(() => {
    this.theme.theme();
    const data = this.overview()?.evolution ?? [];
    const palette = chartPalette();
    return {
      color: [palette.accent, palette.warning],
      tooltip: { trigger: 'axis' },
      legend: { data: ['Patrimônio financeiro', 'Capital aportado'], textStyle: { color: palette.muted } },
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
        { name: 'Patrimônio financeiro', type: 'line', data: data.map((item) => item.marketValue) },
        { name: 'Capital aportado', type: 'line', data: data.map((item) => item.contributedCapital) },
      ],
    };
  });

  readonly classChart = computed<EChartsCoreOption>(() => this.sliceChart(this.overview()?.byClass ?? []));
  readonly institutionChart = computed<EChartsCoreOption>(() => this.sliceChart(this.overview()?.byInstitution ?? []));

  async ngOnInit(): Promise<void> {
    await this.reload();
  }

  async reload(): Promise<void> {
    try {
      const asOf = this.form.controls.asOf.value || undefined;
      this.overview.set(await firstValueFrom(this.api.investments(asOf)));
      this.history.set(await firstValueFrom(this.api.investmentPositionHistory()));
      this.error.set(null);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível carregar os investimentos.'));
    }
  }

  async validateCompleteness(snapshotId: string): Promise<void> {
    const reason = window.prompt('Informe a justificativa da validação da posição.');
    if (!reason?.trim()) {
      return;
    }

    const evidence = window.prompt('Informe a evidência usada para validar a posição.');
    if (!evidence?.trim()) {
      return;
    }

    try {
      await firstValueFrom(this.api.validatePositionCompleteness(snapshotId, {
        reason: reason.trim(),
        evidence: evidence.trim(),
      }));
      await this.reload();
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível registrar a validação da posição.'));
    }
  }

  completenessLabel(completeness: string): string {
    switch (completeness) {
      case 'IncompleteUnrecognizedSection':
        return 'Incompleta: seção não reconhecida';
      case 'ManuallyValidated':
        return 'Validada manualmente';
      default:
        return 'Conferida';
    }
  }

  movementLabel(kind: InvestmentMovementKind): string {
    switch (kind) {
      case 'Contribution':
        return 'Aporte';
      case 'ExternalRedemption':
        return 'Resgate externo';
      case 'Application':
        return 'Aplicação';
      case 'InternalRedemption':
        return 'Resgate interno';
      case 'Yield':
        return 'Rendimento';
      case 'Dividend':
        return 'Dividendo';
      case 'Maturity':
        return 'Vencimento';
      case 'Transfer':
        return 'Transferência';
      default:
        return 'Outro';
    }
  }

  private sliceChart(data: { name: string; amount: number }[]): EChartsCoreOption {
    this.theme.theme();
    const palette = chartPalette();
    return {
      tooltip: { trigger: 'item' },
      legend: { bottom: 0, textStyle: { color: palette.muted } },
      series: [
        {
          type: 'pie',
          radius: ['46%', '70%'],
          data: data.map((item) => ({ name: item.name, value: item.amount })),
          label: { color: palette.text },
        },
      ],
    };
  }
}
