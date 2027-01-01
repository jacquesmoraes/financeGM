import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { readApiError } from '../../core/api-error';
import { AuthService } from '../../core/auth.service';
import { FinanceApiService } from '../../core/finance-api.service';
import {
  AccountDto,
  AccountKind,
  AccountOwnership,
  BackupDto,
  CreditCardDto,
  InstitutionDto,
  InvitationDto,
  MemberDto,
} from '../../core/models';

@Component({
  selector: 'app-settings-page',
  imports: [ReactiveFormsModule],
  templateUrl: './settings-page.html',
  styleUrl: './settings-page.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SettingsPage implements OnInit {
  private readonly api = inject(FinanceApiService);
  private readonly fb = inject(FormBuilder);
  readonly auth = inject(AuthService);

  readonly members = signal<MemberDto[]>([]);
  readonly invitations = signal<InvitationDto[]>([]);
  readonly institutions = signal<InstitutionDto[]>([]);
  readonly accounts = signal<AccountDto[]>([]);
  readonly cards = signal<CreditCardDto[]>([]);
  readonly backups = signal<BackupDto[]>([]);
  readonly editingCardId = signal<string | null>(null);
  readonly inviteLink = signal<string | null>(null);
  readonly error = signal<string | null>(null);
  readonly saving = signal(false);
  readonly restoreConfirm = signal(false);
  readonly restoreFile = signal<File | null>(null);
  readonly restoreFileName = signal('Nenhum arquivo escolhido');

  readonly inviteForm = this.fb.nonNullable.group({
    email: ['', [Validators.required, Validators.email]],
  });

  readonly institutionForm = this.fb.nonNullable.group({
    name: ['', Validators.required],
    code: [''],
  });

  readonly accountForm = this.fb.nonNullable.group({
    institutionId: ['', Validators.required],
    name: ['', Validators.required],
    kind: ['Checking' as AccountKind, Validators.required],
    ownership: ['Joint' as AccountOwnership, Validators.required],
    ownerUserId: [''],
    validFromMonth: [''],
    validToMonth: [''],
  });

  readonly cardForm = this.fb.nonNullable.group({
    institutionId: ['', Validators.required],
    holderUserId: ['', Validators.required],
    name: ['', Validators.required],
    lastFourDigits: [''],
    creditLimit: [''],
    closingDay: [''],
    dueDay: [''],
    validFromMonth: [''],
    validToMonth: [''],
  });

  async ngOnInit(): Promise<void> {
    await this.reload();
  }

  async reload(): Promise<void> {
    const [members, invitations, institutions, accounts, cards] = await Promise.all([
      firstValueFrom(this.api.members()),
      firstValueFrom(this.api.invitations()),
      firstValueFrom(this.api.institutions()),
      firstValueFrom(this.api.accounts()),
      firstValueFrom(this.api.creditCards()),
    ]);
    this.members.set(members);
    this.invitations.set(invitations);
    this.institutions.set(institutions);
    this.accounts.set(accounts);
    this.cards.set(cards);

    if (this.auth.currentWorkspace()?.role === 'Owner') {
      try {
        this.backups.set(await firstValueFrom(this.api.backups()));
      } catch (err) {
        this.backups.set([]);
        this.error.set(readApiError(err, 'Não foi possível listar os backups da instalação.'));
      }
    } else {
      this.backups.set([]);
    }

    if (!this.accountForm.controls.institutionId.value && institutions[0]) {
      this.accountForm.patchValue({ institutionId: institutions[0].id });
    }
    if (!this.cardForm.controls.institutionId.value && institutions[0]) {
      this.cardForm.patchValue({
        institutionId: institutions[0].id,
        holderUserId: members[0]?.userId ?? '',
      });
    }
  }

  async invite(): Promise<void> {
    if (this.inviteForm.invalid) {
      this.inviteForm.markAllAsTouched();
      return;
    }

    if (this.saving()) {
      return;
    }

    this.saving.set(true);
    this.error.set(null);
    try {
      const invitation = await firstValueFrom(this.api.createInvitation(this.inviteForm.controls.email.value));
      this.inviteLink.set(`${window.location.origin}/convite?token=${encodeURIComponent(invitation.inviteToken ?? '')}`);
      this.inviteForm.reset({ email: '' });
      await this.reload();
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível criar o convite.'));
    } finally {
      this.saving.set(false);
    }
  }

  async saveInstitution(): Promise<void> {
    if (this.institutionForm.invalid) {
      this.institutionForm.markAllAsTouched();
      return;
    }

    const value = this.institutionForm.getRawValue();
    await this.runSave(async () => {
      await firstValueFrom(this.api.saveInstitution({ name: value.name, code: value.code || null, isActive: true }));
      this.institutionForm.reset({ name: '', code: '' });
    }, 'Não foi possível salvar a instituição.');
  }

  async saveAccount(): Promise<void> {
    if (this.accountForm.invalid) {
      this.accountForm.markAllAsTouched();
      return;
    }

    const value = this.accountForm.getRawValue();
    await this.runSave(async () => {
      await firstValueFrom(
        this.api.saveAccount({
          institutionId: value.institutionId,
          name: value.name,
          kind: value.kind,
          ownership: value.ownership,
          ownerUserId: value.ownership === 'Individual' ? value.ownerUserId : null,
          isActive: true,
          validFromMonth: value.validFromMonth || null,
          validToMonth: value.validToMonth || null,
        }),
      );
      this.accountForm.patchValue({ name: '', validFromMonth: '', validToMonth: '' });
    }, 'Não foi possível salvar a conta.');
  }

  editCard(card: CreditCardDto): void {
    this.editingCardId.set(card.id);
    this.cardForm.patchValue({
      institutionId: card.institutionId,
      holderUserId: card.holderUserId,
      name: card.name,
      lastFourDigits: card.lastFourDigits ?? '',
      creditLimit: card.creditLimit?.toString() ?? '',
      closingDay: card.closingDay?.toString() ?? '',
      dueDay: card.dueDay?.toString() ?? '',
      validFromMonth: card.validFromMonth ?? '',
      validToMonth: card.validToMonth ?? '',
    });
  }

  cancelCardEdit(): void {
    this.editingCardId.set(null);
    this.resetCardForm();
  }

  async saveCard(): Promise<void> {
    if (this.cardForm.invalid) {
      this.cardForm.markAllAsTouched();
      return;
    }

    const value = this.cardForm.getRawValue();
    const editingId = this.editingCardId();
    const current = this.cards().find((card) => card.id === editingId);
    await this.runSave(async () => {
      await firstValueFrom(
        this.api.saveCreditCard(
          {
            institutionId: value.institutionId,
            holderUserId: value.holderUserId,
            name: value.name,
            lastFourDigits: value.lastFourDigits || null,
            creditLimit: value.creditLimit ? Number(value.creditLimit) : null,
            closingDay: value.closingDay ? Number(value.closingDay) : null,
            dueDay: value.dueDay ? Number(value.dueDay) : null,
            isActive: current?.isActive ?? true,
            validFromMonth: value.validFromMonth || null,
            validToMonth: value.validToMonth || null,
          },
          editingId ?? undefined,
        ),
      );
      this.editingCardId.set(null);
      this.resetCardForm();
    }, 'Não foi possível salvar o cartão.');
  }

  private resetCardForm(): void {
    this.cardForm.patchValue({
      name: '',
      lastFourDigits: '',
      creditLimit: '',
      closingDay: '',
      dueDay: '',
      validFromMonth: '',
      validToMonth: '',
    });
  }

  private async runSave(action: () => Promise<void>, fallback: string): Promise<void> {
    if (this.saving()) {
      return;
    }

    this.saving.set(true);
    this.error.set(null);
    try {
      await action();
      await this.reload();
    } catch (err) {
      this.error.set(readApiError(err, fallback));
    } finally {
      this.saving.set(false);
    }
  }

  kindLabel(kind: AccountKind): string {
    return { Checking: 'Conta corrente', Savings: 'Poupança', Investment: 'Investimentos' }[kind];
  }

  formatBackupSize(bytes: number): string {
    if (bytes < 1024) {
      return `${bytes} B`;
    }
    if (bytes < 1024 * 1024) {
      return `${(bytes / 1024).toFixed(1)} KB`;
    }
    return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
  }

  formatBackupDate(value: string): string {
    return new Date(value).toLocaleString('pt-BR');
  }

  onRestoreFile(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0] ?? null;
    this.restoreFile.set(file);
    this.restoreFileName.set(file?.name ?? 'Nenhum arquivo escolhido');
  }

  async createBackup(): Promise<void> {
    await this.runSave(async () => {
      await firstValueFrom(this.api.createBackup());
    }, 'Não foi possível criar o backup.');
  }

  async downloadBackup(fileName: string): Promise<void> {
    this.error.set(null);
    try {
      const file = await firstValueFrom(this.api.downloadBackup(fileName));
      const url = URL.createObjectURL(file);
      const link = document.createElement('a');
      link.href = url;
      link.download = fileName;
      link.click();
      URL.revokeObjectURL(url);
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível baixar o backup.'));
    }
  }

  async deleteBackup(fileName: string): Promise<void> {
    await this.runSave(async () => {
      await firstValueFrom(this.api.deleteBackup(fileName));
    }, 'Não foi possível apagar o backup.');
  }

  async restoreBackup(): Promise<void> {
    const file = this.restoreFile();
    if (!file || !this.restoreConfirm()) {
      this.error.set('Selecione o arquivo e confirme que os dados atuais serão substituídos.');
      return;
    }

    if (this.saving()) {
      return;
    }

    this.saving.set(true);
    this.error.set(null);
    try {
      await firstValueFrom(this.api.restoreBackup(file, true));
      this.restoreFile.set(null);
      this.restoreFileName.set('Nenhum arquivo escolhido');
      this.restoreConfirm.set(false);
      window.location.reload();
    } catch (err) {
      this.error.set(readApiError(err, 'Não foi possível restaurar o backup.'));
      this.saving.set(false);
    }
  }
}
