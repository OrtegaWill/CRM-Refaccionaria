import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { EnvioCongelado, EnvioResuelto } from '@nucleo/comun/envio-congelado';
import { InventariosServicio } from '@nucleo/inventarios';
import type { ErrorDeApi, Traspaso } from '@nucleo/inventarios';
import {
  Aviso,
  Boton,
  DATOS_SUPERPOSICION,
  Insignia,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { mostrarFecha } from '../ter-cat/comun';
import { pedirMotivo } from '../ter-cat/motivo';
import { AlmacenesDeInv } from './almacenes.servicio';
import { cantidad, conMensajeDeConflicto, persona } from './comun-inv';
import { PERMISOS_INV } from './permisos';
import { SucursalesDeRed } from './solicitud-red-sucursales';
import { ETIQUETA_DE_TRASPASO, TONO_DE_TRASPASO } from './traspaso-detalle';
import { TraspasoRedImpresion } from './traspaso-red-impresion';

type ResultadoDeTraspaso = Awaited<ReturnType<InventariosServicio['autorizarTraspaso']>>;

/**
 * Seguimiento del traspaso a otra sucursal desde el origen (SPEC-INV-003 §5.1, US-INV-020; IT-456): **autorizar** y
 * **rechazar** (`inv.traspaso.autorizar`) no mueven ni apartan; **enviar** (`inv.traspaso.solicitar`) saca del origen lo
 * solicitado (sin disponible, 422 `cantidad_mayor_disponible`). Recibir y cerrar son de la siguiente iteración (PI2) y
 * aquí no aparecen. Nunca se muestran costos. Un envío sin respuesta queda congelado y se repite igual (L27).
 * «Vista de impresión» deja la hoja de envío lista; «Imprimir» arma su propia hoja en Tamaño Carta (IT-1248), no la pantalla.
 */
@Component({
  selector: 'app-traspaso-red-detalle',
  imports: [Aviso, Boton, Insignia],
  template: `
    <div class="formulario">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      @if (traspaso(); as t) {
        <p class="insignias">
          <ui-insignia [tono]="tono(t.estado)" [texto]="etiqueta(t.estado)" />
        </p>
        <dl class="datos" data-datos>
          <dt>Folio</dt>
          <dd>{{ t.folio }}</dd>
          <dt>Almacén de origen</dt>
          <dd>{{ almacenes.nombre(t.almacenOrigenId) }}</dd>
          <dt>Sucursal de destino</dt>
          <dd>{{ sucursales.nombre(t.sucursalDestinoId) }}</dd>
          @if (t.motivo) {
            <dt>Motivo</dt>
            <dd>{{ t.motivo }}</dd>
          }
          <dt>Solicitó</dt>
          <dd>{{ persona(t.solicitadoPor) }}</dd>
          @if (t.enviadoEn) {
            <dt>Enviado</dt>
            <dd>{{ persona(t.enviadoPor) }} · {{ fecha(t.enviadoEn) }}</dd>
          }
        </dl>
        <table
          class="tabla-simple"
          [attr.aria-label]="impresion() ? 'Hoja de envío' : 'Productos del traspaso'"
          data-lineas
        >
          <thead>
            <tr>
              <th scope="col">Producto</th>
              <th scope="col" class="cifra">Solicitado</th>
              <th scope="col" class="cifra">Enviado</th>
            </tr>
          </thead>
          <tbody>
            @for (l of t.lineas; track l.id) {
              <tr data-linea>
                <td>{{ l.codigo }} · {{ l.nombre }}</td>
                <td class="cifra">{{ cant(l.cantidadSolicitada) }}</td>
                <td class="cifra">{{ cant(l.cantidadEnviada) }}</td>
              </tr>
            }
          </tbody>
        </table>
        @if (impresion()) {
          <p class="texto" data-vista-impresion>
            Vista de impresión: use «Imprimir» y entregue la hoja con la mercancía.
          </p>
        }
        @if (porConfirmar()) {
          <ui-aviso tono="advertencia" data-por-confirmar>
            No sabemos si se guardó. Reintente: se vuelve a enviar exactamente lo mismo. Mientras no
            se confirme no se puede autorizar ni enviar.
            <button
              uiBoton
              type="button"
              data-reintentar
              [disabled]="ocupado()"
              (click)="reintentar()"
            >
              Reintentar
            </button>
          </ui-aviso>
        }
        <div class="acciones">
          <button
            uiBoton
            type="button"
            variante="fantasma"
            (click)="ref.intentarCerrar(huboCambio())"
          >
            Cerrar
          </button>
          <button uiBoton type="button" data-vista (click)="impresion.set(!impresion())">
            {{ impresion() ? 'Volver al detalle' : 'Vista de impresión' }}
          </button>
          @if (impresion()) {
            <button uiBoton type="button" variante="primario" data-imprimir (click)="imprimir()">
              Imprimir
            </button>
          }
          @if (t.estado === 'solicitado' && puedeAutorizar()) {
            <button
              uiBoton
              type="button"
              variante="destructivo"
              data-rechazar
              [disabled]="ocupado() || porConfirmar()"
              (click)="rechazar()"
            >
              Rechazar
            </button>
            <button
              uiBoton
              type="button"
              variante="primario"
              data-autorizar
              [disabled]="ocupado() || porConfirmar()"
              (click)="autorizar()"
            >
              Autorizar
            </button>
          }
          @if (t.estado === 'autorizado' && puedeEnviar()) {
            <button
              uiBoton
              type="button"
              variante="primario"
              data-enviar
              [disabled]="ocupado() || porConfirmar()"
              (click)="enviar()"
            >
              Enviar
            </button>
          }
        </div>
      } @else if (!error()) {
        <p class="texto" role="status">Cargando traspaso…</p>
      }
    </div>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TraspasoRedDetalle {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly hoja = inject(TraspasoRedImpresion);
  protected readonly almacenes = inject(AlmacenesDeInv);
  protected readonly sucursales = inject(SucursalesDeRed);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly datos = inject(DATOS_SUPERPOSICION) as { id: string };
  private readonly congelado = new EnvioCongelado<string, ResultadoDeTraspaso>();
  protected readonly porConfirmar = this.congelado.porConfirmar;

  protected readonly traspaso = signal<Traspaso | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly huboCambio = signal(false);
  protected readonly impresion = signal(false);

  private permiso = (p: string) => computed(() => tienePermiso(this.sesion.permisos(), p));
  protected readonly puedeAutorizar = this.permiso(PERMISOS_INV.autorizarTraspaso);
  /** Enviar pide `inv.traspaso.solicitar` (DEC-129, punto 7). */
  protected readonly puedeEnviar = this.permiso(PERMISOS_INV.solicitarTraspaso);

  protected etiqueta = (e: Traspaso['estado']) => ETIQUETA_DE_TRASPASO[e];
  protected tono = (e: Traspaso['estado']) => TONO_DE_TRASPASO[e];
  protected persona = persona;
  protected fecha = mostrarFecha;
  protected cant = cantidad;

  constructor() {
    void this.almacenes.asegurar();
    void this.sucursales.asegurar();
    void this.cargar();
  }

  private async cargar(): Promise<void> {
    const r = await this.api.obtenerTraspaso(this.datos.id);
    if (r.ok) this.traspaso.set(r.valor);
    else this.error.set(r.error);
  }

  /** Una falla al imprimir nunca afecta al traspaso ya registrado. */
  protected imprimir(): void {
    const t = this.traspaso();
    if (!t) return;
    const origen = this.almacenes.nombre(t.almacenOrigenId);
    const destino = this.sucursales.nombre(t.sucursalDestinoId);
    if (!this.hoja.imprimir(t, origen, destino))
      this.notificaciones.mostrar('No se pudo abrir la impresión. El traspaso no cambió.');
  }

  private async aplicar(
    llamada: (clave: string) => Promise<ResultadoDeTraspaso>,
    exito: string,
  ): Promise<void> {
    if (this.porConfirmar() || this.ocupado()) return;
    this.error.set(null);
    this.ocupado.set(true);
    await this.alResolver(await this.congelado.enviar(exito, llamada));
  }

  protected async reintentar(): Promise<void> {
    if (this.ocupado() || !this.porConfirmar()) return;
    this.error.set(null);
    this.ocupado.set(true);
    await this.alResolver(await this.congelado.reintentar());
  }

  private async alResolver(e: EnvioResuelto<string, ResultadoDeTraspaso> | null): Promise<void> {
    if (!e || e.destino === 'por-confirmar') {
      this.ocupado.set(false);
      return;
    }
    const r = e.resultado;
    if (!r.ok) {
      // Otra persona lo cambió: se vuelve a leer y nada se reenvía solo.
      if (r.error.codigo === 'core.version_obsoleta') await this.cargar();
      this.ocupado.set(false);
      this.error.set(
        conMensajeDeConflicto(
          r.error,
          'Otra persona cambió este traspaso mientras usted trabajaba. Ya se volvió a leer: revise lo que ve y confirme de nuevo.',
        ),
      );
      return;
    }
    this.ocupado.set(false);
    this.notificaciones.mostrar(e.datos);
    this.traspaso.set(r.valor);
    this.huboCambio.set(true);
  }

  protected async autorizar(): Promise<void> {
    const t = this.traspaso();
    if (!t) return;
    await this.aplicar(
      (k) => this.api.autorizarTraspaso(t.id, t.version, k),
      'Traspaso autorizado',
    );
  }

  protected async rechazar(): Promise<void> {
    const t = this.traspaso();
    if (!t || this.ocupado()) return;
    const motivo = await pedirMotivo(this.superposicion, {
      titulo: 'Rechazar traspaso',
      mensaje: 'Un traspaso rechazado no mueve nada.',
      textoConfirmar: 'Rechazar traspaso',
      obligatorio: true,
      destructiva: true,
    });
    if (!motivo) return;
    await this.aplicar(
      (k) => this.api.rechazarTraspaso(t.id, motivo, t.version, k),
      'Traspaso rechazado',
    );
  }

  /** Sin `lineas` se envía lo solicitado: el servidor valida el disponible, sin excepción de negativo. */
  protected async enviar(): Promise<void> {
    const t = this.traspaso();
    if (!t) return;
    await this.aplicar(
      (k) => this.api.enviarTraspaso(t.id, { version: t.version }, k),
      'Traspaso enviado',
    );
  }
}
