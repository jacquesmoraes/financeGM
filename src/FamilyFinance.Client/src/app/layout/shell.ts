import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from '../core/auth.service';
import { ThemeService } from '../core/theme.service';

@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  templateUrl: './shell.html',
  styleUrl: './shell.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Shell {
  readonly auth = inject(AuthService);
  readonly theme = inject(ThemeService);
  readonly menuOpen = signal(false);

  readonly modules = [
    { path: '/', label: 'Visão geral', exact: true },
    { path: '/importacoes', label: 'Importações', exact: false },
    { path: '/movimentacoes', label: 'Movimentações', exact: false },
    { path: '/pendencias', label: 'Pendências', exact: false },
    { path: '/categorias', label: 'Categorias', exact: false },
    { path: '/conciliacao', label: 'Conciliação', exact: false },
    { path: '/despesas', label: 'Despesas', exact: false },
    { path: '/fechamento', label: 'Fechamento mensal', exact: false },
    { path: '/cartoes', label: 'Cartões de crédito', exact: false },
    { path: '/orcamento', label: 'Orçamento', exact: false },
    { path: '/investimentos', label: 'Investimentos', exact: false },
    { path: '/patrimonio', label: 'Patrimônio', exact: false },
    { path: '/metas', label: 'Metas financeiras', exact: false },
    { path: '/relatorios', label: 'Relatórios', exact: false },
    { path: '/configuracoes', label: 'Configurações', exact: false },
  ];

  toggleMenu(): void {
    this.menuOpen.update((open) => !open);
  }

  closeMenu(): void {
    this.menuOpen.set(false);
  }
}
