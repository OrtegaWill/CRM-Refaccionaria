import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { TipoDispositivo } from '@nucleo';
import {
  Dispositivo,
  DispositivosServicio,
  ETIQUETA_TIPO_DISPOSITIVO,
  TIPOS_DE_DISPOSITIVO,
} from '@nucleo/dispositivo';
import { Aviso, Boton, Campo, RefSuperposicion } from '@ui';
import { OpcionSelector, Selector } from '@ui/pesados';

/**
 * Registrar PC (IT-017, alcance 4; `POST /syn/dispositivos`): nombre y tipo. La PC queda `pendiente`
 * hasta que se active con su código. El nombre es único por sucursal: si el servidor lo rechaza, se dice.
 */
@Component({
  selector: 'app-pc-nueva',
  imports: [Aviso, Boton, Campo, Selector],
  template: `
    <form class="formulario" novalidate (submit)="registrar($event)">
      @if (error(); as texto) {
        <ui-aviso tono="peligro" data-error>{{ texto }}</ui-aviso>
      }
      <ui-campo etiqueta="Nombre de la PC" [(valor)]="nombre" [error]="errorNombre()" />
      <ui-selector
        etiqueta="Tipo de PC"
        [opciones]="opciones"
        [(valor)]="tipo"
        [error]="errorTipo()"
      />
      <p class="texto">
        Después de registrarla, genera su código y escríbelo en esa computadora para activarla.
      </p>
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar()">Cancelar</button>
        <button uiBoton type="submit" variante="primario" [disabled]="enviando()">
          Registrar PC
        </button>
      </div>
    </form>
  `,
  styleUrl: '../compartido/estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PcNueva {
  private readonly api = inject(DispositivosServicio);
  protected readonly ref = inject<RefSuperposicion<Dispositivo>>(RefSuperposicion);

  protected readonly opciones: readonly OpcionSelector<TipoDispositivo>[] =
    TIPOS_DE_DISPOSITIVO.map((t) => ({ valor: t, etiqueta: ETIQUETA_TIPO_DISPOSITIVO[t] }));
  protected readonly nombre = signal('');
  protected readonly tipo = signal<TipoDispositivo | null>(null);
  protected readonly enviando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly errorNombre = signal<string | null>(null);
  protected readonly errorTipo = signal<string | null>(null);

  protected async registrar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.enviando()) return;
    this.error.set(null);
    const tipo = this.tipo();
    this.errorNombre.set(this.nombre().trim() ? null : 'Escribe el nombre de la PC.');
    this.errorTipo.set(tipo ? null : 'Elige el tipo de PC.');
    if (this.errorNombre() || !tipo) return;

    this.enviando.set(true);
    const r = await this.api.registrar({ nombre: this.nombre().trim(), tipo });
    this.enviando.set(false);
    if (!r.ok) {
      this.error.set(r.error.mensaje);
      return;
    }
    this.ref.cerrar(r.valor);
  }
}
