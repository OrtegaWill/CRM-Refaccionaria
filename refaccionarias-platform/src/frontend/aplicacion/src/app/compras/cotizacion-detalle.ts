import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import type { ResultadoApi } from '@nucleo/comun/llamar-api';
import {
  Aviso,
  Boton,
  DATOS_SUPERPOSICION,
  Insignia,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { operacionEnDialogo } from '@ui/superposicion/operacion-en-dialogo';
import { confirmar } from '../administracion/compartido/confirmacion';
import { cantidad, costoUnitario } from '../inventarios/comun-inv';
import { mostrarFecha } from '../ter-cat/comun';
import { plazo } from './cotizacion-comun';
import { CotizacionesServicio } from './cotizacion.servicio';
import type { Cotizacion } from './cotizacion.servicio';
import { PERMISOS_COM } from './permisos';

type Respuesta = ResultadoApi<Cotizacion>;

/**
 * Detalle de una cotización y su descarte (IT-402; SPEC-COM-002 §5.2). Una cotización no se edita: se descarta y se registra
 * otra. Descartar pide `com.compra.registrar`; los costos salen solo con `cat.costo.consultar` (el campo viene omitido sin
 * él y no se pinta). Con la respuesta perdida el envío queda congelado y se repite igual (L27); un 409 de versión se vuelve a
 * leer, nunca se reenvía solo.
 */
@Component({
  selector: 'app-cotizacion-detalle',
  imports: [Aviso, Boton, Insignia],
  template: `
    @if (cargando()) {
      <p role="status" data-cargando>Cargando…</p>
    } @else if (cotizacion(); as c) {
      <section class="formulario" aria-label="Datos de la cotización">
        @if (aviso(); as a) {
          <ui-aviso tono="advertencia" data-releido>{{ a }}</ui-aviso>
        }
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
        }
        @if (envio.porConfirmar()) {
          <ui-aviso tono="advertencia" titulo="No sabemos si se descartó" data-por-confirmar>
            No se recibió respuesta. Reintente: se repite el mismo envío y no se duplica.
          </ui-aviso>
        }
        <p data-estado>
          @if (c.descartada) {
            <ui-insignia tono="neutra" texto="Descartada" />
          } @else if (c.vencida) {
            <ui-insignia tono="advertencia" texto="Vencida" />
          } @else {
            <ui-insignia tono="correcto" texto="Vigente" />
          }
        </p>
        <dl class="datos">
          <dt>Proveedor</dt>
          <dd>{{ c.proveedor.nombre }}</dd>
          <dt>Referencia del proveedor</dt>
          <dd>{{ c.referenciaProveedor ?? 'Sin referencia' }}</dd>
          <dt>Fecha</dt>
          <dd>{{ c.fecha }}</dd>
          <dt>Vigente hasta</dt>
          <dd>{{ c.vigenteHasta ?? 'Sin vigencia' }}</dd>
          <dt>Plazo de entrega</dt>
          <dd>{{ plazo(c.plazoEntregaDias) }}</dd>
          <dt>Registrada</dt>
          <dd>{{ fecha(c.creadoEn) }} por {{ c.registro.nombre }}</dd>
        </dl>
        <table class="tabla-simple" aria-label="Productos de la cotización" data-lineas>
          <thead>
            <tr>
              <th scope="col">Producto</th>
              <th scope="col" class="cifra">Cantidad</th>
              @if (veCosto()) {
                <th scope="col" class="cifra">Costo unitario sin IVA</th>
              }
            </tr>
          </thead>
          <tbody>
            @for (l of c.lineas; track l.id) {
              <tr data-linea>
                <td>{{ l.codigo }} · {{ l.nombre }}</td>
                <td class="cifra">{{ cant(l.cantidad) }}</td>
                @if (veCosto()) {
                  <td class="cifra">{{ costo(l.costoUnitario) }}</td>
                }
              </tr>
            }
          </tbody>
        </table>
        @if (puedeDescartar() && !c.descartada) {
          <div class="acciones">
            <button
              uiBoton
              type="button"
              variante="destructivo"
              data-descartar
              [disabled]="operacion.enVuelo()"
              (click)="descartar()"
            >
              {{ envio.porConfirmar() ? 'Reintentar el descarte' : 'Descartar cotización' }}
            </button>
          </div>
        }
      </section>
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
export class CotizacionDetalle {
  private readonly api = inject(CotizacionesServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly datos = inject(DATOS_SUPERPOSICION) as { id: string };
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);

  protected readonly cotizacion = signal<Cotizacion | null>(null);
  protected readonly cargando = signal(true);
  protected readonly error = signal<{ mensaje: string } | null>(null);
  protected readonly aviso = signal<string | null>(null);
  protected readonly envio = new EnvioCongelado<null, Respuesta>();
  protected readonly operacion = operacionEnDialogo(this.ref, {
    confirmarCierre: () =>
      confirmar(this.superposicion, {
        titulo: 'Descarte sin confirmar',
        mensaje:
          'La cotización pudo quedar descartada. Si cierra, revise la lista antes de repetirlo.',
        textoConfirmar: 'Cerrar sin confirmar',
      }),
    sinRespuesta: () => this.envio.porConfirmar(),
  });

  protected readonly puedeDescartar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_COM.compra),
  );
  protected readonly veCosto = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_COM.costo),
  );
  protected cant = cantidad;
  protected costo = costoUnitario;
  protected plazo = plazo;
  protected fecha = mostrarFecha;

  constructor() {
    void this.leer();
  }

  private async leer(): Promise<void> {
    const r = await this.api.obtener(this.datos.id);
    this.cargando.set(false);
    if (r.ok) {
      this.cotizacion.set(r.valor);
      this.error.set(null);
    } else this.error.set(r.error);
  }

  protected async descartar(): Promise<void> {
    const c = this.cotizacion();
    if (!c || this.operacion.enVuelo()) return;
    const reintento = this.envio.porConfirmar();
    this.error.set(null);
    const e = await this.operacion.enviar(() =>
      reintento
        ? this.envio.reintentar()
        : this.envio.enviar(null, (k) => this.api.descartar(c.id, c.version, k)),
    );
    if (!e) return;
    if (this.operacion.soltada()) {
      this.notificaciones.mostrar(
        e.destino === 'aplicado'
          ? 'La cotización que usted cerró sí quedó descartada.'
          : 'Revise la lista: no sabemos si el descarte que usted cerró quedó aplicado.',
      );
      return;
    }
    if (this.ref.cerrada || e.destino === 'por-confirmar') return;
    if (e.resultado.ok) {
      this.notificaciones.mostrar('Cotización descartada');
      this.ref.cerrar(true);
      return;
    }
    const err = e.resultado.error;
    if (err.clase === 'version' || err.codigo === 'com.cotizacion_proveedor.estado_no_valido') {
      await this.leer();
      this.aviso.set('Se volvió a leer la cotización: revise su estado antes de continuar.');
    }
    this.error.set(err);
  }
}
