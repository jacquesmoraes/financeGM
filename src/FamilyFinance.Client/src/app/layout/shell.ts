import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from '../core/auth.service';
import { ThemeService } from '../core/theme.service';
import { NavIcon } from './nav-icon';

@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, NavIcon],
  templateUrl: './shell.html',
  styleUrl: './shell.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Shell {
  readonly auth = inject(AuthService);
  readonly theme = inject(ThemeService);
  readonly menuOpen = signal(false);
  readonly collapsed = signal(false);

  readonly groups = [
    {
      label: 'Dia a dia',
      items: [
        { path: '/', label: 'Visão geral', exact: true, icon: 'overview' },
        { path: '/importacoes', label: 'Importações', exact: false, icon: 'imports' },
        { path: '/movimentacoes', label: 'Movimentações', exact: false, icon: 'movements' },
        { path: '/pendencias', label: 'Pendências', exact: false, icon: 'pending' },
        { path: '/cartoes', label: 'Cartões', exact: false, icon: 'cards' },
        { path: '/configuracoes', label: 'Configurações', exact: false, icon: 'settings' },
      ],
    },
    {
      label: 'Mais',
      items: [
        { path: '/despesas', label: 'Despesas', exact: false, icon: 'expenses' },
        { path: '/conciliacao', label: 'Conciliação', exact: false, icon: 'reconcile' },
        { path: '/fechamento', label: 'Fechamento', exact: false, icon: 'close' },
        { path: '/orcamento', label: 'Orçamento', exact: false, icon: 'budget' },
        { path: '/investimentos', label: 'Investimentos', exact: false, icon: 'investments' },
        { path: '/patrimonio', label: 'Patrimônio', exact: false, icon: 'networth' },
        { path: '/metas', label: 'Metas', exact: false, icon: 'goals' },
        { path: '/relatorios', label: 'Relatórios', exact: false, icon: 'reports' },
        { path: '/categorias', label: 'Categorias', exact: false, icon: 'categories' },
      ],
    },
  ];

  toggleMenu(): void {
    this.menuOpen.update((open) => !open);
  }

  closeMenu(): void {
    this.menuOpen.set(false);
  }

  toggleCollapsed(): void {
    this.collapsed.update((value) => !value);
  }
}
