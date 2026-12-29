import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';

@Component({
  selector: 'app-empty-module-page',
  imports: [RouterLink],
  template: `
    <section class="page">
      <header class="page-header">
        <div>
          <h1>{{ title }}</h1>
          <p class="muted">{{ description }}</p>
        </div>
      </header>
      <article class="card empty-state">
        <h2>Ainda não há dados reais</h2>
        <p class="muted">Nenhum valor fictício é exibido. Cadastre as contas da família e, na próxima fase, importe os extratos.</p>
        <a class="btn btn-primary" routerLink="/configuracoes">Ir para configurações</a>
      </article>
    </section>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class EmptyModulePage {
  private readonly route = inject(ActivatedRoute);
  readonly title = this.route.snapshot.data['title'] as string;
  readonly description = this.route.snapshot.data['description'] as string;
}
