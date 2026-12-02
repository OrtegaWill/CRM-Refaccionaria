import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { IntentoLogico } from '@nucleo';
import { AutomotrizServicio } from '@nucleo/automotriz';
import type { ErrorDeApi, ReferenciaCruzada, TipoDeCruce } from '@nucleo/automotriz';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { OpcionSelector, Selector } from '@ui/pesados';
import { o_null, soloCambios } from '../ter-cat/comun';
import { detalleDeError } from './valores';

const TIPOS: OpcionSelector<TipoDeCruce>[] = [
  { valor: 'equivalente', etiqueta: 'Equivalente (vale en los dos sentidos)' },
  { valor: 'sustitucion', etiqueta: 'Sustitución (el destino sustituye al origen)' },
];

/**
 * Alta y edición de una referencia cruzada (SPEC-AUT-001 §5.1, FR-AUT-005; BR-AUT-004). La equivalencia es siempre
 * bidireccional; en una sustitución **el destino sustituye al origen** y el origen no sustituye al destino. Los extremos
 * y el tipo no se editan: se retira y se crea otra. Los números se escriben como vienen: el servidor los normaliza.
 */
@Component({
  selector: 'app-referencia-formulario',
  imports: [Aviso, Boton, Campo, Selector],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          @for (d of detalle(); track d) {
            <span class="ayuda" data-detalle>{{ d }}</span>
          }
        </ui-aviso>
      }
      <ui-campo
        etiqueta="Número de origen"
        [(valor)]="origen"
        [error]="errorOrigen()"
        [deshabilitado]="!!r"
      />
      <ui-campo
        etiqueta="Número de destino"
        [(valor)]="destino"
        [error]="errorDestino()"
        [deshabilitado]="!!r"
      />
      <ui-selector etiqueta="Tipo" [opciones]="tipos" [(valor)]="tipo" [deshabilitado]="!!r" />
      @if (tipo() === 'sustitucion') {
        <p class="ayuda" data-direccion>
          {{ destino() || 'El destino' }} sustituye a {{ origen() || 'el origen' }}. Buscar el
          origen ofrece el destino como sustituto; buscar el destino encuentra el origen, pero no lo
          ofrece.
        </p>
      }
      <ui-campo etiqueta="Nota" [(valor)]="nota" />
      <ui-campo etiqueta="Fuente" [(valor)]="fuente" [error]="errorFuente()" />
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(false)">
          Cancelar
        </button>
        <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
          {{ r ? 'Guardar cambios' : 'Crear referencia' }}
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ReferenciaFormulario {
  private readonly api = inject(AutomotrizServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  protected readonly r = (inject(DATOS_SUPERPOSICION) as { referencia: ReferenciaCruzada | null })
    .referencia;
  private readonly intento = new IntentoLogico();

  protected readonly tipos = TIPOS;
  protected readonly origen = signal(this.r?.numeroOrigen ?? '');
  protected readonly destino = signal(this.r?.numeroDestino ?? '');
  protected readonly tipo = signal<TipoDeCruce | null>(this.r?.tipo ?? 'equivalente');
  protected readonly nota = signal(this.r?.nota ?? '');
  protected readonly fuente = signal(this.r?.fuente ?? '');
  protected readonly errorOrigen = signal<string | null>(null);
  protected readonly errorDestino = signal<string | null>(null);
  protected readonly errorFuente = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly detalle = signal<string[]>([]);
  protected readonly ocupado = signal(false);

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.error.set(null);
    this.detalle.set([]);
    this.errorOrigen.set(this.r || this.origen().trim() ? null : 'Escribe el número de origen.');
    this.errorDestino.set(this.r || this.destino().trim() ? null : 'Escribe el número de destino.');
    this.errorFuente.set(this.fuente().trim() ? null : 'Escribe la fuente de la referencia.');
    const tipo = this.tipo();
    if (this.errorOrigen() || this.errorDestino() || this.errorFuente() || !tipo) return;

    this.ocupado.set(true);
    let res;
    if (!this.r) {
      const cuerpo = {
        numeroOrigen: this.origen().trim(),
        numeroDestino: this.destino().trim(),
        tipo,
        ...(this.nota().trim() ? { nota: this.nota().trim() } : {}),
        fuente: this.fuente().trim(),
      };
      res = await this.intento.ejecutar(cuerpo, (k) => this.api.crearReferenciaCruzada(cuerpo, k));
    } else {
      const r = this.r;
      const cuerpo = {
        ...soloCambios({ nota: o_null(this.nota()), fuente: o_null(this.fuente()) }, r),
        version: r.version,
      };
      res = await this.intento.ejecutar(cuerpo, (k) =>
        this.api.editarReferenciaCruzada(r.id, cuerpo, k),
      );
    }
    this.ocupado.set(false);
    if (!res.ok) {
      this.error.set(res.error);
      this.detalle.set(detalleDeError(res.error.cuerpo));
      return;
    }
    this.notificaciones.mostrar(this.r ? 'Cambios guardados' : 'Referencia creada');
    this.ref.cerrar(true);
  }
}
