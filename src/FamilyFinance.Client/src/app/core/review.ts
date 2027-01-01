import { TransactionDto, TransactionKind } from './models';

const KINDS_WITHOUT_CATEGORY: TransactionKind[] = ['Income', 'Transfer', 'InvoicePayment', 'Investment'];

export function needsCategory(kind: TransactionKind): boolean {
  return !KINDS_WITHOUT_CATEGORY.includes(kind);
}

export function needsReview(item: TransactionDto): boolean {
  if (item.kind === 'Other' || item.reviewStatus === 'Pending') {
    return true;
  }

  return needsCategory(item.kind) && !item.categoryId;
}
