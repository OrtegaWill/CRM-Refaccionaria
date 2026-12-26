import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { IntentoLogico } from '@nucleo';
import type {
  AdvertenciaDePrecio,
  DatosDePrecio,
  ErrorDeApi,
  ListaDePrecios,
} from '@nucleo/catalogo';
import { CatalogoServicio } from '@nucleo/catalogo';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { OpcionSelector, Selector } from '@ui/pesados';
import { aFechaIso, aImporte, sinVacio } from '../ter-cat/comun';
import { SelectorConcepto } from './selector-concepto';

export interface DatosDeFormularioDePrecio {
  readonly listas: readonly ListaDePrecios[];
  readonly listaPrecioId: string | null;
  readonly conceptoId: string | null;
  readonly semillaConcepto: OpcionSelector | null;
}

/**
 * Precio nuevo de un concepto en una lista (IT-024; SPEC-CAT-001 §5.1 y §6.1). Un precio no se edita: el nuevo
 * cierra la vigencia del anterior y no toca ningún documento (BR-CAT-002). Sin fecha rige desde ahora; con fecha
 * futura queda programado. Un precio **bajo el costo** exige autorización (DEC-116 CAT, decisión 3): el servidor
 * responde 428 y el interceptor abre el diálogo de autorización y reenvía la misma operación con su
 * `autorizacionId` y la misma clave de idempotencia. Si la persona espera o cancela, aquí se explica que la
 * solicitud quedó pendiente. Las advertencias (bajo el costo, bajo el margen mínimo) solo llegan a quien puede ver el costo.
 */
import { CampoFecha } from '../administracion/compartido/campo-fecha';

@Component({
  selector: 'app-precio-formulario',
  imports: [CampoFecha, Aviso, Boton, Campo, SelectorConcepto, Selector],
  template: `
    @if (resultado(); as r) {
      <div class="formulario" data-resultado>
        <ui-aviso tono="correcto">Precio guardado: {{ r.importe }}.</ui-aviso>
        @for (a of r.advertencias; track a.codigo) {
          <ui-aviso tono="advertencia" data-advertencia>{{ a.mensaje }}</ui-aviso>
        }
        <div class="acciones">
          <button uiBoton type="button" variante="primario" (click)="ref.cerrar(true)">
            Listo
          </button>
        </div>
      </div>
    } @else {
      <form class="formulario" novalidate (submit)="guardar($event)">
        @if (error(); as e) {
          <ui-aviso [tono]="e.clase === 'autorizacion' ? 'advertencia' : 'peligro'" data-error>
            {{ e.mensaje }}
          </ui-aviso>
        }
        <ui-selector
          etiqueta="Lista de precios"
          [opciones]="opcionesListas"
          [buscable]="true"
          [(valor)]="listaPrecioId"
          [error]="errorLista()"
        />
        <app-selector-concepto
          [semilla]="datos.semillaConcepto"
          [error]="errorConcepto()"
          [(valor)]="conceptoId"
        />
        <ui-campo etiqueta="Importe" [(valor)]="importe" [error]="errorImporte()" />
        <app-campo-fecha
          etiqueta="Vigente desde (AAAA-MM-DD, vacío: desde ahora)"
          [(valor)]="vigenteDesde"
          [error]="errorFecha()"
        />
        <ui-campo etiqueta="Motivo" [(valor)]="motivo" />
        <div class="acciones">
          <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(false)">
            Cancelar
          </button>
          <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
            Guardar precio
          </button>
        </div>
      </form>
    }
  `,
  styleUrl: '../administracion/compartido/estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PrecioFormulario {
  private readonly api = inject(CatalogoServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeFormularioDePrecio;
  private readonly intento = new IntentoLogico();

  protected readonly opcionesListas: OpcionSelector[] = this.datos.listas
    .filter((l) => l.activa)
    .map((l) => ({ valor: l.id, etiqueta: l.nombre }));
  protected readonly listaPrecioId = signal<string | null>(this.datos.listaPrecioId);
  protected readonly conceptoId = signal<string | null>(this.datos.conceptoId);
  protected readonly importe = signal('');
  protected readonly vigenteDesde = signal('');
  protected readonly motivo = signal('');
  protected readonly errorLista = signal<string | null>(null);
  protected readonly errorConcepto = signal<string | null>(null);
  protected readonly errorImporte = signal<string | null>(null);
  protected readonly errorFecha = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly resultado = signal<{
    importe: number;
    advertencias: readonly AdvertenciaDePrecio[];
  } | null>(null);

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.error.set(null);
    this.errorLista.set(this.listaPrecioId() ? null : 'Elige la lista.');
    this.errorConcepto.set(this.conceptoId() ? null : 'Elige el concepto.');
    const importe = aImporte(this.importe());
    this.errorImporte.set(importe === null ? 'Escribe un importe con hasta dos decimales.' : null);
    const desde =
      this.vigenteDesde().trim() === '' ? undefined : (aFechaIso(this.vigenteDesde()) ?? 'mal');
    this.errorFecha.set(desde === 'mal' ? 'Usa AAAA-MM-DD o AAAA-MM-DD HH:mm.' : null);
    if (this.errorLista() || this.errorConcepto() || importe === null || desde === 'mal') return;
    const cuerpo: DatosDePrecio = {
      conceptoId: this.conceptoId() as string,
      listaPrecioId: this.listaPrecioId() as string,
      importe,
      ...(desde ? { vigenteDesde: desde } : {}),
      motivo: sinVacio(this.motivo()),
    };
    this.ocupado.set(true);
    const r = await this.intento.ejecutar(cuerpo, (k) => this.api.crearPrecio(cuerpo, k));
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar('Precio guardado');
    if (r.valor.advertencias.length) {
      this.resultado.set({ importe: r.valor.precio.importe, advertencias: r.valor.advertencias });
      return;
    }
    this.ref.cerrar(true);
  }
}
