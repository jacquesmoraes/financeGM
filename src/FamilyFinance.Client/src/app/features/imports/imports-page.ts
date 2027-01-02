import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { readApiError } from '../../core/api-error';
import { FinanceApiService } from '../../core/finance-api.service';
import { AccountDto, CreditCardDto, ImportBatchSummaryDto } from '../../core/models';

@Component({
  selector: 'app-imports-page',
  imports: [ReactiveFormsModule, RouterLink, DatePipe],
  templateUrl: './imports-page.html',
  styleUrl: './imports-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ImportsPage implements OnInit {
  private readonly api = inject(FinanceApiService);
  private readonly fb = inject(FormBuilder);
  private readonly router = inject(Router);

  readonly batches = signal<ImportBatchSummaryDto[]>([]);
  readonly showConfirmed = signal(false);
  readonly visibleBatches = computed(() =>
    this.batches().filter((batch) => batch.status === 'Preview' || (this.showConfirmed() && batch.status === 'Confirmed')),
  );
  readonly previewCount = computed(() => this.batches().filter((batch) => batch.status === 'Preview').length);
  readonly confirmedCount = computed(() => this.batches().filter((batch) => batch.status === 'Confirmed').length);
  readonly accounts = signal<AccountDto[]>([]);
  readonly cards = signal<CreditCardDto[]>([]);
  readonly selectedFiles = signal<File[]>([]);
  readonly error = signal<string | null>(null);
  readonly uploading = signal(false);
  readonly fileSummary = computed(() => {
    const files = this.selectedFiles();
    if (files.length === 0) {
      return 'Nenhum arquivo escolhido';
    }
    if (files.length === 1) {
      return files[0].name;
    }
    return `${files.length} arquivos: ${files.map((file) => file.name).join(', ')}`;
  });

  readonly form = this.fb.nonNullable.group({
    target: [''],
  });

  async ngOnInit(): Promise<void> {
    const [batches, accounts, cards] = await Promise.all([
      firstValueFrom(this.api.imports()),
      firstValueFrom(this.api.accounts()),
      firstValueFrom(this.api.creditCards()),
    ]);
    this.batches.set(batches);
    this.accounts.set(accounts);
    this.cards.set(cards);
  }

  onFiles(event: Event): void {
    const input = event.target as HTMLInputElement;
    this.selectedFiles.set(Array.from(input.files ?? []));
  }

  async upload(): Promise<void> {
    if (this.selectedFiles().length === 0) {
      this.error.set('Selecione ao menos um arquivo PDF, OFX, CSV ou XLSX.');
      return;
    }

    this.uploading.set(true);
    this.error.set(null);
    try {
      const target = this.selectedFiles().length === 1 ? this.form.controls.target.value : '';
      const preview = await firstValueFrom(
        this.api.uploadImport(this.selectedFiles(), {
          accountId: target.startsWith('account:') ? target.slice(8) : undefined,
          creditCardId: target.startsWith('card:') ? target.slice(5) : undefined,
        }),
      );
      await this.router.navigate(['/importacoes', preview.id]);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível enviar os arquivos. Confira o formato e tente novamente.'));
    } finally {
      this.uploading.set(false);
    }
  }

  statusLabel(status: ImportBatchSummaryDto['status']): string {
    return status === 'Confirmed' ? 'Confirmada' : 'Prévia';
  }

  fileLabel(batch: ImportBatchSummaryDto): string {
    return (batch.fileNames ?? []).filter((name) => name.trim().length > 0).join(' · ');
  }

  checkboxChecked(event: Event): boolean {
    return (event.target as HTMLInputElement).checked;
  }
}
