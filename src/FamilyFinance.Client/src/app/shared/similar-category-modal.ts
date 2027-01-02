import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';

@Component({
  selector: 'app-similar-category-modal',
  template: `
    @if (open()) {
      <div class="modal-backdrop" (click)="cancelled.emit()">
        <div
          class="modal card stack"
          role="dialog"
          aria-modal="true"
          aria-labelledby="similar-category-title"
          (click)="$event.stopPropagation()"
          (keydown.escape)="cancelled.emit()">
          <h2 id="similar-category-title">Alterar semelhantes</h2>
          <p>
            Há {{ openCount() }} {{ openCount() === 1 ? 'lançamento semelhante' : 'lançamentos semelhantes' }}
            em meses abertos. A nova categoria pode ser aplicada a todos de uma vez.
          </p>
          @if (closedCount() > 0) {
            <p class="muted">
              {{ closedCount() }}
              {{ closedCount() === 1 ? 'lançamento semelhante está em mês fechado e permanece como está' : 'lançamentos semelhantes estão em mês fechado e permanecem como estão' }}.
            </p>
          }
          <div class="modal-actions">
            <button class="btn btn-ghost" type="button" (click)="cancelled.emit()">Cancelar</button>
            <button class="btn btn-ghost" type="button" (click)="onlyThis.emit()">Só este</button>
            <button class="btn btn-primary" type="button" (click)="allSimilar.emit()">Todos os semelhantes</button>
          </div>
        </div>
      </div>
    }
  `,
  styles: `
    .modal-backdrop {
      position: fixed;
      inset: 0;
      z-index: 40;
      display: grid;
      place-items: center;
      padding: 1rem;
      background: rgb(25 25 25 / 0.35);
    }

    .modal {
      width: min(28rem, 100%);
    }

    .modal h2,
    .modal p {
      margin: 0;
    }

    .modal h2 {
      font-size: 1.15rem;
    }

    .modal-actions {
      display: flex;
      flex-wrap: wrap;
      justify-content: flex-end;
      gap: 0.5rem;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SimilarCategoryModal {
  readonly open = input(false);
  readonly openCount = input(0);
  readonly closedCount = input(0);
  readonly onlyThis = output<void>();
  readonly allSimilar = output<void>();
  readonly cancelled = output<void>();
}
