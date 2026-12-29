import { Routes } from '@angular/router';
import { authGuard, bootstrapGuard, guestGuard } from './core/auth.guard';

export const routes: Routes = [
  {
    path: 'inicio',
    canActivate: [bootstrapGuard],
    loadComponent: () => import('./features/auth/bootstrap-page').then((m) => m.BootstrapPage),
  },
  {
    path: 'entrar',
    canActivate: [guestGuard],
    loadComponent: () => import('./features/auth/login-page').then((m) => m.LoginPage),
  },
  {
    path: 'convite',
    loadComponent: () => import('./features/auth/invite-page').then((m) => m.InvitePage),
  },
  {
    path: '',
    canActivate: [authGuard],
    loadComponent: () => import('./layout/shell').then((m) => m.Shell),
    children: [
      { path: '', pathMatch: 'full', loadComponent: () => import('./features/overview/overview-page').then((m) => m.OverviewPage) },
      { path: 'importacoes', loadComponent: () => import('./features/imports/imports-page').then((m) => m.ImportsPage) },
      { path: 'importacoes/:id', loadComponent: () => import('./features/imports/import-preview-page').then((m) => m.ImportPreviewPage) },
      { path: 'movimentacoes', loadComponent: () => import('./features/movements/movements-page').then((m) => m.MovementsPage) },
      { path: 'categorias', loadComponent: () => import('./features/categories/categories-page').then((m) => m.CategoriesPage) },
      { path: 'pendencias', loadComponent: () => import('./features/pending/pending-page').then((m) => m.PendingPage) },
      { path: 'conciliacao', loadComponent: () => import('./features/reconciliation/reconciliation-page').then((m) => m.ReconciliationPage) },
      { path: 'despesas', loadComponent: () => import('./features/shared/empty-module-page').then((m) => m.EmptyModulePage), data: { title: 'Despesas', description: 'A análise de despesas por competência será exibida quando houver movimentações importadas.' } },
      { path: 'cartoes', loadComponent: () => import('./features/cards/cards-page').then((m) => m.CardsPage) },
      { path: 'orcamento', loadComponent: () => import('./features/shared/empty-module-page').then((m) => m.EmptyModulePage), data: { title: 'Orçamento', description: 'O limite mensal familiar e as metas de aporte serão configurados em uma fase posterior.' } },
      { path: 'investimentos', loadComponent: () => import('./features/shared/empty-module-page').then((m) => m.EmptyModulePage), data: { title: 'Investimentos', description: 'A posição da XP será acompanhada após a importação dos relatórios de investimentos.' } },
      { path: 'patrimonio', loadComponent: () => import('./features/shared/empty-module-page').then((m) => m.EmptyModulePage), data: { title: 'Patrimônio', description: 'Bens, passivos e patrimônio líquido serão registrados quando o módulo estiver disponível.' } },
      { path: 'metas', loadComponent: () => import('./features/shared/empty-module-page').then((m) => m.EmptyModulePage), data: { title: 'Metas financeiras', description: 'As metas de 2027 serão acompanhadas aqui, sem valores fictícios.' } },
      { path: 'relatorios', loadComponent: () => import('./features/shared/empty-module-page').then((m) => m.EmptyModulePage), data: { title: 'Relatórios', description: 'Os relatórios mensais e anuais serão gerados quando houver dados reais.' } },
      { path: 'configuracoes', loadComponent: () => import('./features/settings/settings-page').then((m) => m.SettingsPage) },
    ],
  },
  { path: '**', redirectTo: '' },
];
