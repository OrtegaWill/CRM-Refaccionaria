import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { formatearMoneda } from '@nucleo';
import type {
  DatosDePrecioDeSucursal,
  ErrorDeApi,
  ListaDePrecios,
  RangoDePrecio,
  RespuestaDePrecioDeSucursal,
  ResultadoApi,
} from '@nucleo/catalogo';
import { CatalogoServicio } from '@nucleo/catalogo';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
  operacionEnDialogo,
} from '@ui';
import { OpcionSelector, Selector } from '@ui/pesados';
import { confirmar } from '../administracion/compartido/confirmacion';
import { aFechaIso, aImporte } from '../ter-cat/comun';
import { SelectorConcepto } from './selector-concepto';

export interface DatosDeFormularioDePrecioDeSucursal {
  readonly listas: readonly ListaDePrecios[];
  readonly listaPrecioId: string | null;
  readonly conceptoId: string | null;
  /** Etiqueta del concepto ya puesto (desde una fila), para que se vea sin buscarlo. */
  readonly concepto?: OpcionSelector | null;
}

/** El rango que manda el servidor con `fuera_de_politica`; `null` si no viene completo. */
export function rangoDelError(e: ErrorDeApi | null): RangoDePrecio | null {
  const r = e?.cuerpo?.['rango'] as { minimo?: unknown; maximo?: unknown } | undefined;
  return typeof r?.minimo === 'number' && typeof r.maximo === 'number'
    ? { minimo: r.minimo, maximo: r.maximo }
    : null;
}

/**
 * Precio nuevo de la sucursal de la sesión (IT-600; SPEC-CAT-002 §5, §7 y §8). El cuerpo no lleva `sucursalId`: sale
 * de la sesión (regla dura 4). El importe debe caer en el rango de la política de la empresa; el rango no se conoce
 * antes de teclear (D2): llega con el error `fuera_de_politica` y con la respuesta. Bajo el costo responde 428 y el
 * interceptor autoriza y reenvía con la misma clave. Sin respuesta, el envío queda congelado y se repite igual, con la
 * misma clave, antes de editar nada.
 */
import { CampoFecha } from '../administracion/compartido/campo-fecha';

@Component({
  selector: 'app-precio-sucursal-formulario',
  imports: [CampoFecha, Aviso, Boton, Campo, SelectorConcepto, Selector],
  template: `
    @if (resultado(); as r) {
      <div class="formulario" data-resultado>
        <ui-aviso tono="correcto"
          >Precio de sucursal guardado: {{ dinero(r.precio.importe) }}.</ui-aviso
        >
        <p class="texto" data-precio-empresa>Precio de la empresa: {{ dinero(r.precioEmpresa) }}</p>
        <p class="texto" data-rango>
          Rango de la política: {{ dinero(r.rango.minimo) }} a {{ dinero(r.rango.maximo) }}
        </p>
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
        @if (sinConfirmar()) {
          <ui-aviso tono="advertencia" data-sin-confirmar>
            No sabemos si el precio quedó guardado. «Reintentar» repite el mismo envío; no se guarda
            dos veces.
          </ui-aviso>
        }
        @if (error(); as e) {
          <ui-aviso [tono]="e.clase === 'autorizacion' ? 'advertencia' : 'peligro'" data-error>
            {{ e.mensaje }}
            @if (rango(); as r) {
              <span data-rango-error>
                Rango permitido: {{ dinero(r.minimo) }} a {{ dinero(r.maximo) }}.</span
              >
            }
          </ui-aviso>
        }
        <ui-selector
          etiqueta="Lista de precios"
          [opciones]="opcionesListas"
          [buscable]="true"
          [deshabilitado]="congelado()"
          [(valor)]="listaPrecioId"
          [error]="errorLista()"
        />
        <app-selector-concepto
          [error]="errorConcepto()"
          [semilla]="semillaConcepto"
          [(valor)]="conceptoId"
        />
        <ui-campo
          etiqueta="Importe"
          [(valor)]="importe"
          [error]="errorImporte()"
          [deshabilitado]="congelado()"
        />
        <app-campo-fecha
          etiqueta="Vigente desde (AAAA-MM-DD, vacío: desde ahora)"
          [(valor)]="vigenteDesde"
          [error]="errorFecha()"
          [deshabilitado]="congelado()"
        />
        <ui-campo
          etiqueta="Motivo"
          [(valor)]="motivo"
          [error]="errorMotivo()"
          [deshabilitado]="congelado()"
        />
        <div class="acciones">
          <button uiBoton type="button" variante="fantasma" (click)="ref.intentarCerrar()">
            Cancelar
          </button>
          <button uiBoton type="submit" variante="primario" [disabled]="operacion.enVuelo()">
            {{ sinConfirmar() ? 'Reintentar' : 'Guardar precio' }}
          </button>
        </div>
      </form>
    }
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PrecioSucursalFormulario {
  private readonly api = inject(CatalogoServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeFormularioDePrecioDeSucursal;
  private readonly envio = new EnvioCongelado<null, ResultadoApi<RespuestaDePrecioDeSucursal>>();

  protected readonly operacion = operacionEnDialogo(this.ref, {
    confirmarCierre: () =>
      confirmar(this.superposicion, {
        titulo: 'Cerrar sin confirmar',
        mensaje:
          'El precio pudo quedar guardado. Antes de repetirlo, revisa el historial de precios de sucursal.',
        textoConfirmar: 'Cerrar',
        destructiva: true,
      }),
    sinRespuesta: () => this.envio.porConfirmar(),
  });

  protected readonly opcionesListas: OpcionSelector[] = this.datos.listas
    .filter((l) => l.activa)
    .map((l) => ({ valor: l.id, etiqueta: l.nombre }));
  protected readonly listaPrecioId = signal<string | null>(this.datos.listaPrecioId);
  protected readonly conceptoId = signal<string | null>(this.datos.conceptoId);
  protected readonly semillaConcepto = this.datos.concepto ?? null;
  protected readonly importe = signal('');
  protected readonly vigenteDesde = signal('');
  protected readonly motivo = signal('');
  protected readonly errorLista = signal<string | null>(null);
  protected readonly errorConcepto = signal<string | null>(null);
  protected readonly errorImporte = signal<string | null>(null);
  protected readonly errorFecha = signal<string | null>(null);
  protected readonly errorMotivo = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly rango = computed(() => rangoDelError(this.error()));
  protected readonly resultado = signal<RespuestaDePrecioDeSucursal | null>(null);
  protected readonly sinConfirmar = this.envio.porConfirmar;
  protected readonly congelado = computed(
    () => this.operacion.enVuelo() || this.envio.porConfirmar(),
  );
  protected dinero = (n: number) => formatearMoneda(n);

  /** El cuerpo exacto del alta, o `null` si falta algo (los errores quedan en su campo). */
  private armar(): DatosDePrecioDeSucursal | null {
    this.errorLista.set(this.listaPrecioId() ? null : 'Elige la lista.');
    this.errorConcepto.set(this.conceptoId() ? null : 'Elige el concepto.');
    const importe = aImporte(this.importe());
    this.errorImporte.set(
      importe === null ? 'Escribe un importe con punto decimal y hasta dos decimales.' : null,
    );
    const desde =
      this.vigenteDesde().trim() === '' ? undefined : (aFechaIso(this.vigenteDesde()) ?? 'mal');
    this.errorFecha.set(desde === 'mal' ? 'Usa AAAA-MM-DD o AAAA-MM-DD HH:mm.' : null);
    const motivo = this.motivo().trim();
    this.errorMotivo.set(motivo ? null : 'Escribe el motivo.');
    if (this.errorLista() || this.errorConcepto() || importe === null || desde === 'mal' || !motivo)
      return null;
    return {
      conceptoId: this.conceptoId() as string,
      listaPrecioId: this.listaPrecioId() as string,
      importe,
      ...(desde ? { vigenteDesde: desde } : {}),
      motivo,
    };
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.operacion.enVuelo()) return;
    let escritura;
    if (this.envio.porConfirmar()) {
      escritura = () => this.envio.reintentar();
    } else {
      this.error.set(null);
      const cuerpo = this.armar();
      if (!cuerpo) return;
      escritura = () => this.envio.enviar(null, (k) => this.api.crearPrecioDeSucursal(cuerpo, k));
    }
    const envio = await this.operacion.enviar(escritura);
    if (!envio) return;
    const r = envio.resultado;
    if (this.operacion.soltada()) {
      this.notificaciones.mostrar(
        r.ok
          ? 'El precio de sucursal quedó guardado.'
          : envio.destino === 'por-confirmar'
            ? 'No sabemos si el precio de sucursal quedó guardado: revisa el historial antes de repetirlo.'
            : `El precio de sucursal no se guardó. ${r.error.mensaje}`,
      );
      return;
    }
    if (this.ref.cerrada) return;
    if (r.ok) {
      this.notificaciones.mostrar('Precio de sucursal guardado');
      this.resultado.set(r.valor);
      return;
    }
    if (envio.destino === 'por-confirmar') {
      this.error.set(r.error);
      return;
    }
    this.error.set(
      r.error.clase === 'version'
        ? {
            ...r.error,
            mensaje:
              'Otra persona registró un precio de este concepto al mismo tiempo. Revisa el historial antes de repetirlo.',
          }
        : r.error,
    );
  }
}
