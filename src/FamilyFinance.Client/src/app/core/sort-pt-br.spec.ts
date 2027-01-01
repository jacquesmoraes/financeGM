import { sortByLabel } from './sort-pt-br';

describe('sortByLabel', () => {
  it('orders labels in Brazilian Portuguese regardless of case', () => {
    const items = [{ name: 'salario' }, { name: 'Alimentação' }, { name: 'apoio familiar' }, { name: 'Água' }];
    expect(sortByLabel(items, (item) => item.name).map((item) => item.name)).toEqual([
      'Água',
      'Alimentação',
      'apoio familiar',
      'salario',
    ]);
  });

  it('keeps parent categories next to their children when sorting display names', () => {
    const items = [
      { displayName: 'Saúde / Academia' },
      { displayName: 'Alimentação / Delivery' },
      { displayName: 'Alimentação' },
      { displayName: 'Saúde' },
    ];
    expect(sortByLabel(items, (item) => item.displayName).map((item) => item.displayName)).toEqual([
      'Alimentação',
      'Alimentação / Delivery',
      'Saúde',
      'Saúde / Academia',
    ]);
  });
});
