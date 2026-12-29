import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import {
  AccountDto,
  AccountKind,
  AccountOwnership,
  CreditCardDto,
  CsvColumnMappingDto,
  FinancialDocumentType,
  ImportBatchSummaryDto,
  ImportPreviewDto,
  InstitutionDto,
  InvitationDto,
  MemberDto,
  TransactionDto,
  TransactionKind,
} from './models';

@Injectable({ providedIn: 'root' })
export class FinanceApiService {
  private readonly http = inject(HttpClient);

  members() {
    return this.http.get<MemberDto[]>('/api/members');
  }

  invitations() {
    return this.http.get<InvitationDto[]>('/api/invitations');
  }

  createInvitation(email: string) {
    return this.http.post<InvitationDto>('/api/invitations', { email });
  }

  institutions() {
    return this.http.get<InstitutionDto[]>('/api/institutions');
  }

  saveInstitution(payload: { name: string; code: string | null; isActive: boolean }, id?: string) {
    return id
      ? this.http.put<InstitutionDto>(`/api/institutions/${id}`, payload)
      : this.http.post<InstitutionDto>('/api/institutions', payload);
  }

  accounts(filters?: {
    ownerUserId?: string;
    ownership?: AccountOwnership;
    institutionId?: string;
    kind?: AccountKind;
  }) {
    let params = new HttpParams();
    if (filters?.ownerUserId) params = params.set('ownerUserId', filters.ownerUserId);
    if (filters?.ownership) params = params.set('ownership', filters.ownership);
    if (filters?.institutionId) params = params.set('institutionId', filters.institutionId);
    if (filters?.kind) params = params.set('kind', filters.kind);
    return this.http.get<AccountDto[]>('/api/accounts', { params });
  }

  saveAccount(
    payload: {
      institutionId: string;
      name: string;
      kind: AccountKind;
      ownership: AccountOwnership;
      ownerUserId: string | null;
      isActive: boolean;
    },
    id?: string,
  ) {
    return id
      ? this.http.put<AccountDto>(`/api/accounts/${id}`, payload)
      : this.http.post<AccountDto>('/api/accounts', payload);
  }

  creditCards(filters?: { holderUserId?: string; institutionId?: string }) {
    let params = new HttpParams();
    if (filters?.holderUserId) params = params.set('holderUserId', filters.holderUserId);
    if (filters?.institutionId) params = params.set('institutionId', filters.institutionId);
    return this.http.get<CreditCardDto[]>('/api/credit-cards', { params });
  }

  saveCreditCard(
    payload: {
      institutionId: string;
      holderUserId: string;
      name: string;
      lastFourDigits: string | null;
      creditLimit: number | null;
      closingDay: number | null;
      dueDay: number | null;
      isActive: boolean;
    },
    id?: string,
  ) {
    return id
      ? this.http.put<CreditCardDto>(`/api/credit-cards/${id}`, payload)
      : this.http.post<CreditCardDto>('/api/credit-cards', payload);
  }

  imports() {
    return this.http.get<ImportBatchSummaryDto[]>('/api/imports');
  }

  importPreview(id: string) {
    return this.http.get<ImportPreviewDto>(`/api/imports/${id}`);
  }

  uploadImport(files: File[], target?: { accountId?: string; creditCardId?: string; institutionId?: string; documentType?: FinancialDocumentType }) {
    const form = new FormData();
    for (const file of files) {
      form.append('files', file);
    }
    if (target?.accountId) form.append('accountId', target.accountId);
    if (target?.creditCardId) form.append('creditCardId', target.creditCardId);
    if (target?.institutionId) form.append('institutionId', target.institutionId);
    if (target?.documentType) form.append('documentType', target.documentType);
    return this.http.post<ImportPreviewDto>('/api/imports', form);
  }

  selectImportTarget(
    batchId: string,
    documentId: string,
    payload: { institutionId: string | null; accountId: string | null; creditCardId: string | null; documentType: FinancialDocumentType },
  ) {
    return this.http.post<ImportPreviewDto>(`/api/imports/${batchId}/documents/${documentId}/target`, payload);
  }

  mapImportCsv(batchId: string, documentId: string, mapping: CsvColumnMappingDto) {
    return this.http.post<ImportPreviewDto>(`/api/imports/${batchId}/documents/${documentId}/csv-mapping`, mapping);
  }

  updateImportRecord(batchId: string, recordId: string, includeOnConfirm: boolean) {
    return this.http.patch<ImportPreviewDto>(`/api/imports/${batchId}/records/${recordId}`, { includeOnConfirm });
  }

  confirmImport(batchId: string) {
    return this.http.post<ImportPreviewDto>(`/api/imports/${batchId}/confirm`, {});
  }

  cancelImport(batchId: string) {
    return this.http.post<ImportPreviewDto>(`/api/imports/${batchId}/cancel`, {});
  }

  reverseImport(batchId: string) {
    return this.http.post<ImportPreviewDto>(`/api/imports/${batchId}/reverse`, {});
  }

  transactions(filters?: { from?: string; to?: string; accountId?: string; creditCardId?: string; kind?: TransactionKind }) {
    let params = new HttpParams();
    if (filters?.from) params = params.set('from', filters.from);
    if (filters?.to) params = params.set('to', filters.to);
    if (filters?.accountId) params = params.set('accountId', filters.accountId);
    if (filters?.creditCardId) params = params.set('creditCardId', filters.creditCardId);
    if (filters?.kind) params = params.set('kind', filters.kind);
    return this.http.get<TransactionDto[]>('/api/transactions', { params });
  }
}
