import { registerLocaleData } from '@angular/common';
import localePt from '@angular/common/locales/pt';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of, Subject } from 'rxjs';
import { vi } from 'vitest';
import { FinanceApiService } from '../../core/finance-api.service';
import { TransactionTraceDto } from '../../core/models';
import { MovementsPage } from './movements-page';

describe('Movimentações', () => {
  registerLocaleData(localePt);
  const labels = ['Casa', 'Viagem', 'Praia'].map(name => ({ id: name, name, description: name }));
  const empty = () => of([]);
  const api = {
    accounts: empty, creditCards: empty, members: empty, institutions: empty,
    expenseLabels: () => of(labels),
    categories: () => of([{ id: 'cat', displayName: 'Compras' }]),
    transactions: vi.fn(() => of(['Mercado', 'Farmácia'].map(id => ({
      id, originalDescription: id, direction: 'Outflow', kind: 'Expense',
      amount: 15, transactionDate: '2027-01-12', labels,
    })))),
    transactionTrace: vi.fn(),
    assignTransactionCategory: vi.fn(() => of(null)),
  };

  async function setup() {
    TestBed.configureTestingModule({
      imports: [MovementsPage],
      providers: [provideRouter([]), { provide: FinanceApiService, useValue: api }],
    });
    const fixture = TestBed.createComponent(MovementsPage);
    fixture.detectChanges();
    await vi.waitFor(() => expect(fixture.componentInstance.transactions()).toHaveLength(2));
    fixture.detectChanges();
    return { fixture, page: fixture.componentInstance, root: fixture.nativeElement as HTMLElement };
  }

  it('expande somente as etiquetas da linha escolhida', async () => {
    const { fixture, root } = await setup();
    expect(root.querySelectorAll('app-expense-label-chip')).toHaveLength(4);
    root.querySelector<HTMLButtonElement>('.label-row > button')!.click();
    fixture.detectChanges();
    expect(root.querySelectorAll('app-expense-label-chip')).toHaveLength(5);
  });

  it('aplica o mês inteiro e permite remover apenas o filtro de competência', async () => {
    const { page } = await setup();
    page.form.patchValue({ competenceMonth: '2028-03' });
    page.setMonth('2028-02');
    await Promise.resolve();
    expect(page.periodMonth()).toBe('2028-02');
    expect(page.applied().to).toBe('2028-02-29');
    page.removeFilter('competenceMonth');
    await Promise.resolve();
    expect(page.applied().competenceMonth).toBe('');
    expect(page.applied().from).toBe('2028-02-01');
  });

  it('salva a categoria com regra somente após confirmação', async () => {
    const { page, fixture, root } = await setup();
    const item = page.transactions()[0];
    root.querySelector<HTMLButtonElement>('.category')!.click();
    fixture.detectChanges();
    page.chooseCategory(item.id, 'cat');
    page.toggleRule(item.id, true);
    expect(api.assignTransactionCategory).not.toHaveBeenCalled();
    fixture.detectChanges();
    root.querySelector<HTMLButtonElement>('.classification .btn-primary')!.click();
    await fixture.whenStable();
    expect(api.assignTransactionCategory).toHaveBeenCalledWith(item.id, 'cat', true, false);
  });

  it('ignora detalhes atrasados de outra movimentação', async () => {
    const { page, root } = await setup();
    const [first, second] = page.transactions();
    const delayed = new Subject<TransactionTraceDto>();
    api.transactionTrace.mockReturnValueOnce(delayed).mockReturnValueOnce(of({ originalFileName: 'novo.ofx' }));
    const drawer = root.querySelector('dialog')!;
    drawer.showModal = vi.fn();
    const previous = page.showTrace(first, drawer);
    await page.showTrace(second, drawer);
    delayed.next({ originalFileName: 'antigo.ofx' } as TransactionTraceDto);
    await previous;
    expect(page.trace()?.originalFileName).toBe('novo.ofx');
  });
});
