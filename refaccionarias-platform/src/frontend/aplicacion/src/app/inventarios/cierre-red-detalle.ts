import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { esMayor, esMenor, restar } from '@nucleo/comun/decimal';
import { EnvioCongelado, EnvioResuelto } from '@nucleo/comun/envio-congelado';
import { InventariosServicio } from '@nucleo/inventarios';
import type { ErrorDeApi, LineaDeTraspaso, Traspaso } from '@nucleo/inventarios';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  Insignia,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { operacionEnDialogo } from '@ui/superposicion/operacion-en-dialogo';
import { confirmar } from '../administracion/compartido/confirmacion';
import { mostrarFecha } from '../ter-cat/comun';
import { AlmacenesDeInv } from './almacenes.servicio';
import { aCantidad, cantidad, conMensajeDeConflicto, errorDeCantidad, persona } from './comun-inv';
import { PERMISOS_INV } from './permisos';
import { SucursalesDeRed } from './solicitud-red-sucursales';
import { ETIQUETA_DE_TRASPASO, TONO_DE_TRASPASO } from './traspaso-detalle';

type ResultadoDeTraspaso = Awaited<ReturnType<InventariosServicio['cerrarTraspaso']>>;

export const MOTIVO_MAXIMO = 500;

/**
 * Diferencia de una línea al cerrar: lo enviado menos lo recibido, que incluye lo dañado (SPEC-INV-003 §6.6-6.7;
 * IT-461). Nunca es negativa en pantalla: lo recibido de más no la compensa.
 */
export function diferenciaDeLinea(
  l: Pick<LineaDeTraspaso, 'cantidadEnviada' | 'cantidadRecibida'>,
): number {
  const d = restar(l.cantidadEnviada, l.cantidadRecibida);
  return esMenor(d, 0) ? 0 : d;
}

/** ¿Alguna línea queda con diferencia? Con diferencia el cierre exige motivo y crea un ajuste de merma. */
export const hayDiferencia = (lineas: readonly LineaDeTraspaso[]): boolean =>
  lineas.some((l) => esMayor(diferenciaDeLinea(l), 0));

/**
 * Seguimiento de un traspaso a otra sucursal desde el origen (SPEC-INV-003 §5.1, §6.6-6.7, AC-INV-12; IT-465).
 * **Enviar parcial** (`inv.traspaso.solicitar`, traspaso autorizado): una cantidad por línea, de cero a lo solicitado.
 * **Cerrar** (`inv.traspaso.autorizar`, traspaso enviado o recibido parcial o total): muestra la diferencia por línea;
 * con diferencia el motivo es obligatorio y nace un ajuste de merma pendiente de autorizar (no mueve inventario solo).
 * Nunca se muestran costos. Un envío sin respuesta queda congelado y se repite igual, con la misma clave (L27).
 */
@Component({
  selector: 'app-cierre-red-detalle',
  imports: [Aviso, Boton, Campo, Insignia],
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
          @if (t.enviadoEn) {
            <dt>Enviado</dt>
            <dd>{{ persona(t.enviadoPor) }} · {{ fecha(t.enviadoEn) }}</dd>
          }
          @if (t.cerradoEn) {
            <dt>Cerrado el</dt>
            <dd>{{ fecha(t.cerradoEn) }}</dd>
          }
        </dl>
        @if (porConfirmar()) {
          <ui-aviso tono="advertencia" data-por-confirmar>
            No sabemos si se guardó. Reintente: se vuelve a enviar exactamente lo mismo y no se
            duplica. Mientras no se confirme no se puede hacer otra cosa.
            <button
              uiBoton
              type="button"
              data-reintentar
              [disabled]="operacion.enVuelo()"
              (click)="reintentar()"
            >
              Reintentar
            </button>
          </ui-aviso>
        }
        @if (t.estado === 'cerrado' && t.ajusteId) {
          <ui-aviso tono="informacion" data-ajuste>
            El cierre dejó diferencia: se creó un ajuste de merma pendiente de autorizar en «Ajustes
            y mermas». Si después del cierre llega una recepción, ese ajuste no se podrá autorizar:
            se rechaza y se concilia la diferencia.
          </ui-aviso>
        }
        <table class="tabla-simple" aria-label="Productos del traspaso" data-lineas>
          <thead>
            <tr>
              <th scope="col">Producto</th>
              <th scope="col" class="cifra">Solicitado</th>
              <th scope="col" class="cifra">Enviado</th>
              <th scope="col" class="cifra">Recibido</th>
              <th scope="col" class="cifra">Dañado</th>
              <th scope="col" class="cifra">Diferencia</th>
              @if (puedeEnviarAhora()) {
                <th scope="col">Enviar</th>
              }
            </tr>
          </thead>
          <tbody>
            @for (l of t.lineas; track l.id) {
              <tr data-linea>
                <td class="parte">{{ l.codigo }} · {{ l.nombre }}</td>
                <td class="cifra">{{ cant(l.cantidadSolicitada) }}</td>
                <td class="cifra">{{ cant(l.cantidadEnviada) }}</td>
                <td class="cifra">{{ cant(l.cantidadRecibida) }}</td>
                <td class="cifra">{{ cant(l.cantidadDanada) }}</td>
                <td class="cifra" data-diferencia>{{ cant(diferencia(l)) }}</td>
                @if (puedeEnviarAhora()) {
                  <td class="parte">
                    <ui-campo
                      [etiqueta]="'Cantidad a enviar de ' + l.codigo"
                      [valor]="aEnviar()[l.id] ?? cant(l.cantidadSolicitada)"
                      [error]="erroresEnvio()[l.id] ?? null"
                      [deshabilitado]="bloqueada()"
                      (valorChange)="cambiarEnvio(l.id, $event)"
                    />
                  </td>
                }
              </tr>
            }
          </tbody>
        </table>
        @if (errorLineas()) {
          <p class="ayuda" role="alert" data-error-lineas>{{ errorLineas() }}</p>
        }
        @if (puedeCerrarAhora()) {
          @if (conDiferencia()) {
            <ui-aviso tono="advertencia" data-con-diferencia>
              Hay diferencia entre lo enviado y lo recibido. Al cerrar se crea un ajuste de merma
              pendiente de autorización; el motivo es obligatorio.
            </ui-aviso>
            <ui-campo
              etiqueta="Motivo del cierre"
              [error]="errorMotivo()"
              [deshabilitado]="bloqueada()"
              [(valor)]="motivo"
            />
          } @else {
            <p class="texto" data-sin-diferencia>
              Lo enviado y lo recibido coinciden: se cierra sin ajuste.
            </p>
          }
        }
        <div class="acciones">
          <button
            uiBoton
            type="button"
            variante="fantasma"
            (click)="ref.intentarCerrar(huboCambio())"
          >
            Cerrar ventana
          </button>
          @if (puedeEnviarAhora()) {
            <button
              uiBoton
              type="button"
              variante="primario"
              data-enviar-parcial
              [disabled]="bloqueada()"
              (click)="enviar()"
            >
              Enviar
            </button>
          }
          @if (puedeCerrarAhora()) {
            <button
              uiBoton
              type="button"
              variante="primario"
              data-cerrar-traspaso
              [disabled]="bloqueada()"
              (click)="cerrarTraspaso()"
            >
              Cerrar traspaso
            </button>
          }
        </div>
      } @else if (!error()) {
        <p class="texto" role="status">Cargando traspaso…</p>
      }
    </div>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  styles: [
    `
      /*
       * Que la tabla quepa en el panel amplio sin desplazar a lo ancho, aun con la columna «Enviar» (IT-1332): relleno
       * compacto, como el de las tablas del panel lateral, y el producto y la etiqueta de la cantidad parten un código largo.
       */
      .tabla-simple th,
      .tabla-simple td {
        padding-inline: var(--space-2);
      }
      .tabla-simple td.parte {
        overflow-wrap: anywhere;
      }
    `,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CierreRedDetalle {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly almacenes = inject(AlmacenesDeInv);
  protected readonly sucursales = inject(SucursalesDeRed);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly datos = inject(DATOS_SUPERPOSICION) as { id: string };
  private readonly usuario = this.sesion.usuario();
  private readonly congelado = new EnvioCongelado<string, ResultadoDeTraspaso>();
  protected readonly porConfirmar = this.congelado.porConfirmar;
  protected readonly operacion = operacionEnDialogo(this.ref, {
    confirmarCierre: () =>
      confirmar(this.superposicion, {
        titulo: 'Operación sin confirmar',
        mensaje:
          'Lo que envió pudo quedar guardado. Si cierra, revise el estado del traspaso en la lista antes de repetirlo.',
        textoConfirmar: 'Cerrar sin confirmar',
      }),
    sinRespuesta: () => this.congelado.porConfirmar(),
  });

  protected readonly traspaso = signal<Traspaso | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly huboCambio = signal(false);
  protected readonly motivo = signal('');
  protected readonly errorMotivo = signal<string | null>(null);
  protected readonly errorLineas = signal<string | null>(null);
  protected readonly aEnviar = signal<Readonly<Record<string, string>>>({});
  protected readonly erroresEnvio = signal<Readonly<Record<string, string>>>({});

  protected readonly bloqueada = computed(() => this.operacion.enVuelo() || this.porConfirmar());
  private permiso = (p: string) => computed(() => tienePermiso(this.sesion.permisos(), p));
  /** Enviar pide `inv.traspaso.solicitar`; cerrar un traspaso a otra sucursal, `inv.traspaso.autorizar`. */
  private readonly puedeEnviar = this.permiso(PERMISOS_INV.solicitarTraspaso);
  private readonly puedeCerrar = this.permiso(PERMISOS_INV.autorizarTraspaso);
  protected readonly puedeEnviarAhora = computed(
    () => this.puedeEnviar() && this.traspaso()?.estado === 'autorizado',
  );
  protected readonly puedeCerrarAhora = computed(() => {
    const e = this.traspaso()?.estado;
    return this.puedeCerrar() && (e === 'enviado' || e === 'recibidoParcial' || e === 'recibido');
  });
  protected readonly conDiferencia = computed(() => hayDiferencia(this.traspaso()?.lineas ?? []));

  protected etiqueta = (e: Traspaso['estado']) => ETIQUETA_DE_TRASPASO[e];
  protected tono = (e: Traspaso['estado']) => TONO_DE_TRASPASO[e];
  protected persona = persona;
  protected fecha = mostrarFecha;
  protected cant = cantidad;
  protected diferencia = diferenciaDeLinea;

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

  protected cambiarEnvio(lineaId: string, texto: string): void {
    this.aEnviar.update((e) => ({ ...e, [lineaId]: texto }));
  }

  protected async enviar(): Promise<void> {
    const t = this.traspaso();
    if (!t || this.bloqueada()) return;
    this.error.set(null);
    this.errorLineas.set(null);
    const errores: Record<string, string> = {};
    const lineas: { lineaId: string; cantidad: number }[] = [];
    for (const l of t.lineas) {
      const texto = (this.aEnviar()[l.id] ?? cantidad(l.cantidadSolicitada)).trim();
      const n = texto ? aCantidad(texto) : 0;
      if (n === null || esMenor(n, 0)) {
        errores[l.id] = errorDeCantidad(texto, 'Escriba una cantidad válida (cero o más).');
      } else if (esMayor(n, l.cantidadSolicitada)) {
        errores[l.id] = 'No se puede enviar más de lo solicitado.';
      } else if (esMayor(n, 0)) {
        lineas.push({ lineaId: l.id, cantidad: n });
      }
    }
    this.erroresEnvio.set(errores);
    if (Object.keys(errores).length > 0) return;
    if (lineas.length === 0) {
      this.errorLineas.set(
        'No hay nada que enviar: escriba una cantidad mayor que cero en alguna línea.',
      );
      return;
    }
    await this.aplicar('Traspaso enviado', (k) =>
      this.api.enviarTraspaso(t.id, { lineas, version: t.version }, k),
    );
  }

  protected async cerrarTraspaso(): Promise<void> {
    const t = this.traspaso();
    if (!t || this.bloqueada()) return;
    this.error.set(null);
    this.errorMotivo.set(null);
    const motivo = this.motivo().trim();
    if (this.conDiferencia()) {
      const falta = !motivo
        ? 'Con diferencia, escriba el motivo del cierre.'
        : motivo.length > MOTIVO_MAXIMO
          ? `El motivo admite hasta ${MOTIVO_MAXIMO} caracteres.`
          : null;
      this.errorMotivo.set(falta);
      if (falta) return;
    }
    const enviado = this.conDiferencia() ? motivo : undefined;
    await this.aplicar('Traspaso cerrado', (k) =>
      this.api.cerrarTraspaso(t.id, t.version, k, enviado),
    );
  }

  private async aplicar(
    exito: string,
    llamada: (clave: string) => Promise<ResultadoDeTraspaso>,
  ): Promise<void> {
    await this.alResolver(await this.operacion.enviar(() => this.congelado.enviar(exito, llamada)));
  }

  protected async reintentar(): Promise<void> {
    if (this.operacion.enVuelo() || !this.porConfirmar()) return;
    this.error.set(null);
    await this.alResolver(await this.operacion.enviar(() => this.congelado.reintentar()));
  }

  private async alResolver(e: EnvioResuelto<string, ResultadoDeTraspaso> | null): Promise<void> {
    if (!e || e.destino === 'por-confirmar') return;
    if (this.operacion.soltada()) {
      this.avisarTarde();
      return;
    }
    if (this.ref.cerrada) return;
    const r = e.resultado;
    if (!r.ok) {
      // Otra persona lo cambió: se vuelve a leer y nada se reenvía solo.
      if (r.error.codigo === 'core.version_obsoleta') await this.cargar();
      if (r.error.codigo === 'inv.traspaso.motivo_requerido')
        this.errorMotivo.set('Con diferencia, escriba el motivo del cierre.');
      this.error.set(
        conMensajeDeConflicto(
          r.error,
          'Otra persona cambió este traspaso mientras usted trabajaba. Ya se volvió a leer: revise lo que ve y confirme de nuevo.',
        ),
      );
      return;
    }
    this.notificaciones.mostrar(e.datos);
    this.traspaso.set(r.valor);
    this.huboCambio.set(true);
    this.aEnviar.set({});
  }

  /** Se cerró en vuelo: solo se avisa, y nunca a quien ya no es la misma sesión (IT-029). */
  private avisarTarde(): void {
    const estado = this.sesion.estado();
    if (estado === 'sin-sesion' || estado === 'terminal-no-autorizada') return;
    if (this.sesion.usuario() !== this.usuario) return;
    this.notificaciones.mostrar(
      'Lo que cerró pudo quedar guardado: revise el traspaso en la lista.',
    );
  }
}
