import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import type { ResultadoApi } from '@nucleo/comun/llamar-api';
import { ComprasServicio } from '@nucleo/compras';
import {
  Aviso,
  Boton,
  DATOS_SUPERPOSICION,
  Insignia,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { Selector } from '@ui/pesados';
import { operacionEnDialogo } from '@ui/superposicion/operacion-en-dialogo';
import { confirmar } from '../administracion/compartido/confirmacion';
import { cantidad, costoUnitario, importe } from '../inventarios/comun-inv';
import { mostrarFecha } from '../ter-cat/comun';
import { MENSAJE_SIN_MOTIVOS } from './comun-com';
import { MotivosDeCompras } from './motivos';
import {
  ETIQUETA_DE_ORDEN,
  ETIQUETA_DE_RECEPCION,
  TIPO_DE_MOTIVO_CANCELACION_ORDEN,
  TIPO_DE_MOTIVO_CIERRE_ORDEN,
  TONO_DE_ORDEN,
} from './orden-comun';
import { OrdenImpresion } from './orden-impresion';
import { OrdenesServicio } from './orden.servicio';
import type { Orden } from './orden.servicio';
import { PERMISOS_COM } from './permisos';

type Accion = 'confirmar' | 'enviar' | 'cancelar' | 'cerrar';
type Respuesta = ResultadoApi<Orden>;

const TITULO: Readonly<Record<Accion, string>> = {
  confirmar: 'Confirmar la orden',
  enviar: 'Enviar la orden',
  cancelar: 'Cancelar la orden',
  cerrar: 'Cerrar la orden',
};
const EXPLICACION: Readonly<Partial<Record<Accion, string>>> = {
  confirmar:
    'Si el importe pasa de su límite de autorización se pedirá la autorización de otra persona; mientras tanto la orden sigue en borrador.',
  enviar:
    'Al enviar, la orden queda enviada y nace su compra registrada, contra la que el almacén recibe. No mueve inventario.',
};

/**
 * Detalle de una orden de compra y sus salidas (IT-409; SPEC-COM-002 §5.3). Confirmar (con el 428 que atiende el
 * interceptor), enviar, cancelar y cerrar con motivo del catálogo (sus valores son del negocio y no se siembran) e imprimir.
 * Con la respuesta perdida el envío queda congelado y se repite igual (L27). Un 409 de versión o un 422 de estado se
 * vuelve a leer: nunca se reenvía solo. Costos solo con `cat.costo.consultar`.
 */
@Component({
  selector: 'app-orden-detalle',
  imports: [Aviso, Boton, Insignia, Selector],
  template: `
    @if (cargando()) {
      <p role="status" data-cargando>Cargando…</p>
    } @else if (orden(); as o) {
      <section class="formulario" aria-label="Datos de la orden">
        @if (aviso(); as a) {
          <ui-aviso tono="advertencia" data-releido>{{ a }}</ui-aviso>
        }
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
        }
        <p data-estado>
          <ui-insignia [tono]="tono(o.estado)" [texto]="etiqueta(o.estado)" />
          @if (o.estadoRecepcion; as r) {
            <ui-insignia tono="informacion" [texto]="recepcion(r)" />
          }
        </p>
        <dl class="datos">
          <dt>Folio</dt>
          <dd data-folio>{{ o.folio }}</dd>
          <dt>Proveedor</dt>
          <dd>{{ o.proveedor.nombre }}</dd>
          <dt>Creada</dt>
          <dd>{{ fecha(o.creadoEn) }} por {{ o.creadoPor.nombre }}</dd>
          @if (o.fechaEntregaEsperada) {
            <dt>Entrega esperada</dt>
            <dd>{{ o.fechaEntregaEsperada }}</dd>
          }
          @if (o.autorizacion; as a) {
            <dt>Autorizada por</dt>
            <dd data-autorizacion>{{ a.autorizadoPor.nombre }} · {{ fecha(a.fecha) }}</dd>
          }
          @if (o.compraFolio) {
            <dt>Compra</dt>
            <dd data-compra>{{ o.compraFolio }}</dd>
          }
          @if (o.observaciones) {
            <dt>Observaciones</dt>
            <dd>{{ o.observaciones }}</dd>
          }
          @if (o.motivo) {
            <dt>Motivo</dt>
            <dd data-motivo>{{ o.motivo }}</dd>
          }
          @if (o.importeTotal !== undefined) {
            <dt>Importe total sin impuestos</dt>
            <dd data-total>{{ imp(o.importeTotal) }}</dd>
          }
        </dl>
        <table class="tabla-simple" aria-label="Productos de la orden" data-lineas>
          <thead>
            <tr>
              <th scope="col">Producto</th>
              <th scope="col" class="cifra">Pedida</th>
              <th scope="col" class="cifra">Recibida</th>
              <th scope="col" class="cifra">Pendiente</th>
              @if (o.importeTotal !== undefined) {
                <th scope="col" class="cifra">Costo unitario</th>
                <th scope="col" class="cifra">Importe</th>
              }
            </tr>
          </thead>
          <tbody>
            @for (l of o.lineas; track l.id) {
              <tr data-linea>
                <td>{{ l.codigo }} · {{ l.nombre }}</td>
                <td class="cifra">{{ cant(l.cantidad) }}</td>
                <td class="cifra">{{ cant(l.recibida) }}</td>
                <td class="cifra">{{ cant(l.pendiente) }}</td>
                @if (o.importeTotal !== undefined) {
                  <td class="cifra">{{ costo(l.costoUnitario) }}</td>
                  <td class="cifra">{{ imp(l.importe) }}</td>
                }
              </tr>
            }
          </tbody>
        </table>
        <p class="ayuda" data-formato-pendiente>
          El formato impreso es provisional: pendiente de dato del negocio (DN-06).
        </p>
        @if (accion() === null) {
          <div class="acciones">
            <button uiBoton type="button" variante="fantasma" data-imprimir (click)="imprimir()">
              Imprimir
            </button>
            @for (a of acciones(); track a) {
              <button uiBoton type="button" [attr.data-accion]="a" (click)="elegir(a)">
                {{ titulo[a] }}
              </button>
            }
          </div>
        }
      </section>
      @if (accion(); as a) {
        <form class="formulario" novalidate (submit)="confirmarAccion($event)">
          <h3>{{ titulo[a] }}</h3>
          @if (explicacion[a]; as x) {
            <p data-explicacion>{{ x }}</p>
          }
          @if (envio.porConfirmar()) {
            <ui-aviso tono="advertencia" titulo="No sabemos si se aplicó" data-por-confirmar>
              No se recibió respuesta. Reintente: se repite el mismo envío y no se duplica.
            </ui-aviso>
          }
          @if (motivos(); as m) {
            @if (m.sinMotivos()) {
              <ui-aviso tono="advertencia" data-sin-motivos>{{ sinMotivos }}</ui-aviso>
            } @else if (m.error(); as e) {
              <ui-aviso tono="peligro" data-error-motivos>{{ e.mensaje }}</ui-aviso>
            }
            <ui-selector
              etiqueta="Motivo"
              marcador="Elija el motivo"
              [opciones]="m.opciones()"
              [error]="errorMotivo()"
              [deshabilitado]="envio.porConfirmar() || operacion.enVuelo()"
              [(valor)]="motivoId"
            />
          }
          <div class="acciones">
            <button
              uiBoton
              type="button"
              variante="fantasma"
              data-volver
              [disabled]="operacion.enVuelo() || envio.porConfirmar()"
              (click)="accion.set(null)"
            >
              Volver
            </button>
            <button
              uiBoton
              type="submit"
              [variante]="a === 'cancelar' || a === 'cerrar' ? 'destructivo' : 'primario'"
              data-confirmar
              [disabled]="operacion.enVuelo()"
            >
              {{ envio.porConfirmar() ? 'Reintentar' : titulo[a] }}
            </button>
          </div>
        </form>
      }
    } @else if (error(); as e) {
      <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
    }
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './estilos.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class OrdenDetalle {
  private readonly api = inject(OrdenesServicio);
  private readonly apiCompras = inject(ComprasServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly impresion = inject(OrdenImpresion);
  private readonly datos = inject(DATOS_SUPERPOSICION) as { id: string };
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);

  protected readonly orden = signal<Orden | null>(null);
  protected readonly cargando = signal(true);
  protected readonly error = signal<{ mensaje: string } | null>(null);
  protected readonly aviso = signal<string | null>(null);
  protected readonly accion = signal<Accion | null>(null);
  protected readonly motivoId = signal<string | null>(null);
  protected readonly errorMotivo = signal<string | null>(null);
  protected readonly motivos = signal<MotivosDeCompras | null>(null);
  protected readonly sinMotivos = MENSAJE_SIN_MOTIVOS;
  protected readonly titulo = TITULO;
  protected readonly explicacion = EXPLICACION;
  protected readonly envio = new EnvioCongelado<null, Respuesta>();
  protected readonly operacion = operacionEnDialogo(this.ref, {
    confirmarCierre: () =>
      confirmar(this.superposicion, {
        titulo: 'Operación sin confirmar',
        mensaje:
          'La orden pudo quedar confirmada, enviada, cancelada o cerrada. Si cierra, revise la lista antes de repetirlo.',
        textoConfirmar: 'Cerrar sin confirmar',
      }),
    sinRespuesta: () => this.envio.porConfirmar(),
  });

  protected cant = cantidad;
  protected costo = costoUnitario;
  protected imp = importe;
  protected fecha = mostrarFecha;
  protected etiqueta = (e: Orden['estado']) => ETIQUETA_DE_ORDEN[e];
  protected tono = (e: Orden['estado']) => TONO_DE_ORDEN[e];
  protected recepcion = (r: NonNullable<Orden['estadoRecepcion']>) => ETIQUETA_DE_RECEPCION[r];

  /** Cada salida con su estado y su permiso. Confirmar pide además el costo (el servidor lo exige antes de leer el cuerpo). */
  protected readonly acciones = computed<Accion[]>(() => {
    const o = this.orden();
    if (!o) return [];
    const p = this.sesion.permisos();
    if (!tienePermiso(p, PERMISOS_COM.compra)) return [];
    const sinRecibir = o.estadoRecepcion === null || o.estadoRecepcion === 'sinRecibir';
    return [
      ...(o.estado === 'borrador' && tienePermiso(p, PERMISOS_COM.costo)
        ? (['confirmar'] as const)
        : []),
      ...(o.estado === 'autorizada' ? (['enviar'] as const) : []),
      ...(o.estado === 'borrador' ||
      o.estado === 'autorizada' ||
      (o.estado === 'enviada' && sinRecibir)
        ? (['cancelar'] as const)
        : []),
      ...(o.estado === 'enviada' && o.estadoRecepcion === 'parcial' ? (['cerrar'] as const) : []),
    ];
  });

  constructor() {
    void this.leer();
  }

  private async leer(): Promise<void> {
    const r = await this.api.obtener(this.datos.id);
    this.cargando.set(false);
    if (r.ok) {
      this.orden.set(r.valor);
      this.error.set(null);
    } else this.error.set(r.error);
  }

  protected imprimir(): void {
    const o = this.orden();
    if (!o) return;
    if (!this.impresion.imprimir(o))
      this.notificaciones.mostrar('No se pudo abrir la impresión. La orden no cambió.');
  }

  protected elegir(a: Accion): void {
    this.motivoId.set(null);
    this.errorMotivo.set(null);
    this.error.set(null);
    this.aviso.set(null);
    this.motivos.set(
      a === 'cancelar' || a === 'cerrar'
        ? new MotivosDeCompras(
            this.apiCompras,
            a === 'cancelar' ? TIPO_DE_MOTIVO_CANCELACION_ORDEN : TIPO_DE_MOTIVO_CIERRE_ORDEN,
          )
        : null,
    );
    this.accion.set(a);
  }

  protected async confirmarAccion(evento: Event): Promise<void> {
    evento.preventDefault();
    const a = this.accion();
    const o = this.orden();
    if (!a || !o || this.operacion.enVuelo()) return;
    const reintento = this.envio.porConfirmar();
    const motivoId = this.motivoId();
    const pideMotivo = a === 'cancelar' || a === 'cerrar';
    if (!reintento && pideMotivo) {
      this.errorMotivo.set(motivoId ? null : 'Elija el motivo.');
      if (!motivoId) return;
    }
    this.error.set(null);
    const e = await this.operacion.enviar(() =>
      reintento
        ? this.envio.reintentar()
        : this.envio.enviar(null, (k) => this.llamar(a, o, motivoId, k)),
    );
    if (!e) return;
    if (this.operacion.soltada()) {
      this.notificaciones.mostrar(
        e.destino === 'aplicado'
          ? 'La operación que usted cerró sí quedó aplicada.'
          : 'Revise la lista: no sabemos si la operación que usted cerró quedó aplicada.',
      );
      return;
    }
    // Terminó la sesión: no se hace ni se avisa nada (IT-029).
    if (this.ref.cerrada || e.destino === 'por-confirmar') return;
    if (e.resultado.ok) {
      this.terminar(a, e.resultado.valor);
      return;
    }
    const err = e.resultado.error;
    this.error.set(err);
    // Otra persona la cambió: se vuelve a leer y se confirma sobre lo nuevo; no se reenvía solo.
    if (err.clase === 'version' || err.codigo === 'com.orden.estado_no_valido') {
      this.accion.set(null);
      await this.leer();
      this.error.set(err);
      this.aviso.set('Se volvió a leer la orden: revise su estado antes de continuar.');
    }
  }

  private llamar(a: Accion, o: Orden, motivoId: string | null, clave: string): Promise<Respuesta> {
    switch (a) {
      case 'confirmar':
        return this.api.confirmar(o.id, o.version, clave);
      case 'enviar':
        return this.api.enviar(o.id, o.version, clave);
      case 'cancelar':
        return this.api.cancelar(o.id, { motivoId: motivoId as string, version: o.version }, clave);
      case 'cerrar':
        return this.api.cerrar(o.id, { motivoId: motivoId as string, version: o.version }, clave);
    }
  }

  private terminar(a: Accion, nueva: Orden): void {
    this.orden.set(nueva);
    this.accion.set(null);
    this.aviso.set(null);
    this.envio.descartar();
    this.notificaciones.mostrar(
      a === 'confirmar'
        ? 'Orden autorizada'
        : a === 'enviar'
          ? `Orden enviada${nueva.compraFolio ? `: nació la compra ${nueva.compraFolio}` : ''}`
          : a === 'cancelar'
            ? 'Orden cancelada'
            : 'Orden cerrada',
    );
    if (a === 'cancelar' || a === 'cerrar') this.ref.cerrar(true);
  }
}
