import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { SesionServicio, tienePermiso } from '@nucleo';
import { MENSAJE_COMA, formatearImporte, leerImporte } from '@nucleo/comun/importe';
import { IntentoLogico } from '@nucleo/idempotencia/idempotencia';
import { PosServicio, cobrosPendientesDe } from '@nucleo/pos';
import { devolucionesDeAnticipoPendientes } from '@nucleo/ventas/diario-de-dinero';
import type { Caja, ErrorDeApi, MovimientoDeCaja, RespuestaDeCorte, Turno } from '@nucleo/pos';
import {
  Aviso,
  Boton,
  Campo,
  EstadoVacio,
  Esqueleto,
  Insignia,
  NotificacionServicio,
  SuperposicionServicio,
} from '@ui';
import { Selector } from '@ui/pesados';
import type { OpcionSelector } from '@ui/pesados';
import { mostrarFecha } from '../ter-cat/comun';
import {
  ArqueoDialogo,
  CorteDialogo,
  DatosDeCorteDialogo,
  MovimientoDialogo,
  movimientosPendientesDe,
} from './turno-dialogos';
import { PERMISOS_VEN } from './permisos';

const ETIQUETA_DE_MOVIMIENTO = { entrada: 'Entrada', salida: 'Salida', retiro: 'Retiro' } as const;

/**
 * Mi turno (IT-033; SPEC-POS-001 §5.1): abrir con fondo, ver el turno, movimientos, arqueo y corte. **Corte a ciegas**
 * (criterio 5): con el turno abierto la pantalla solo sabe cuántos cobros hizo; el esperado no llega ni se guarda (el servicio
 * lo quita aunque el servidor lo mande) y solo se ve al cerrar. Sin cajas configuradas la pantalla lo dice; la persona ve
 * únicamente su turno.
 */
@Component({
  selector: 'app-turno-actual',
  imports: [Aviso, Boton, Campo, EstadoVacio, Esqueleto, Insignia, RouterLink, Selector],
  template: `
    <section class="pagina" aria-labelledby="titulo-turno">
      <header class="encabezado">
        <h2 id="titulo-turno">Mi turno</h2>
      </header>
      @if (sinPermiso()) {
        <ui-estado-vacio
          variante="error"
          titulo="No tienes permiso para abrir ni cerrar un turno"
          descripcion="Pídelo al administrador."
        >
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else if (cargando()) {
        <ui-esqueleto tipo="lineas" [cantidad]="4" texto="Cargando tu turno" />
      } @else if (errorDeLectura(); as e) {
        <ui-aviso tono="peligro" data-error-turno>
          {{ e.mensaje }} <button uiBoton type="button" (click)="cargar()">Reintentar</button>
        </ui-aviso>
      } @else if (turno(); as t) {
        <div class="formulario" data-turno-abierto>
          <p class="fila-acciones">
            <ui-insignia tono="correcto" texto="Turno abierto" />
            <span>{{ t.caja.clave }} · {{ t.caja.nombre }}</span>
          </p>
          @if (t.deDiaAnterior) {
            <ui-aviso tono="advertencia" titulo="Tu turno es de un día anterior" data-dia-anterior>
              No puedes cobrar con él. Haz el corte y abre uno nuevo.
            </ui-aviso>
          }
          <dl class="resumen">
            <dt>Abierto</dt>
            <dd>{{ fecha(t.abiertoEn) }}</dd>
            <dt>Fondo inicial</dt>
            <dd data-fondo>{{ importe(t.fondoInicial) }}</dd>
            <dt>Cobros</dt>
            <dd data-cobros>{{ t.resumen.cobros }}</dd>
            <dt>Pendientes de cobro que dejaste</dt>
            <dd>{{ t.resumen.pendientesCapturados }}</dd>
          </dl>
          @if (corteBloqueado(); as b) {
            <ui-aviso
              tono="advertencia"
              [titulo]="
                b.cobro || b.anticipo
                  ? 'Hay un cobro sin confirmar'
                  : b.devolucion
                    ? 'Hay una devolución de anticipo sin confirmar'
                    : 'Hay un movimiento de caja sin confirmar'
              "
              data-corte-bloqueado
            >
              No se puede cerrar el turno mientras una operación de dinero no esté confirmada:
              podría registrarse después del corte.
              @if (b.cobro) {
                <span data-ir-venta>
                  Ve a «Venta», consulta si quedó registrado o repítelo, y vuelve aquí.
                </span>
              }
              @if (b.anticipo) {
                <span data-ir-anticipos>
                  Hay un anticipo sin confirmar: resuélvelo en
                  <a routerLink="../anticipos">Anticipos</a> y vuelve aquí.
                </span>
              }
              @if (b.devolucion) {
                <span data-ir-devolucion-anticipo>
                  Hay una devolución de anticipo sin confirmar: ábrela en
                  <a routerLink="../anticipos">Anticipos</a> para consultarla y vuelve aquí.
                </span>
              }
              @if (b.movimiento) {
                <span data-ir-movimiento>
                  Hay un movimiento de caja sin confirmar: abre «Registrar movimiento» para
                  consultarlo y vuelve aquí.
                </span>
              }
            </ui-aviso>
          }
          @if (aviso(); as a) {
            <ui-aviso tono="correcto" data-aviso-turno>{{ a }}</ui-aviso>
          }
          <div class="fila-acciones">
            @if (puedeMovimiento()) {
              <button uiBoton type="button" data-movimiento (click)="movimiento(t)">
                Registrar movimiento
              </button>
            }
            @if (puedeCorte()) {
              <button uiBoton type="button" data-arqueo (click)="arqueo(t)">Arqueo</button>
              <button uiBoton type="button" variante="destructivo" data-corte (click)="corte(t)">
                Cerrar turno (corte)
              </button>
            }
            <a routerLink="../pendientes">Pendientes de cobro</a>
          </div>
          <h3 class="titulo-seccion">Movimientos de caja</h3>
          @if (errorDeMovimientos(); as e) {
            <ui-aviso tono="peligro" data-error-movimientos>
              No se pudieron leer los movimientos. {{ e.mensaje }}
              <button uiBoton type="button" data-reintentar-movimientos (click)="cargar()">
                Reintentar
              </button>
            </ui-aviso>
          } @else if (movimientos().length === 0) {
            <p class="texto" data-sin-movimientos>No hay movimientos en este turno.</p>
          } @else {
            <ul class="lista" data-movimientos>
              @for (m of movimientos(); track m.id) {
                <li>
                  <span
                    >{{ etiqueta(m.tipo) }} · {{ m.motivo.descripcion }} ·
                    {{ fecha(m.creadoEn) }}</span
                  >
                  <strong>{{ importe(m.importe) }}</strong>
                </li>
              }
            </ul>
          }
        </div>
      } @else {
        <form class="formulario" novalidate (submit)="abrir($event)" data-abrir-turno>
          <p class="texto">
            No tienes un turno abierto. Elige tu caja y declara el fondo con el que empiezas.
          </p>
          @if (!puedeAbrir()) {
            <ui-aviso tono="advertencia" data-sin-permiso-de-abrir>
              No tienes permiso para abrir un turno. Pídelo al administrador.
            </ui-aviso>
          }
          @if (errorDeAccion(); as e) {
            <ui-aviso tono="peligro" data-error-abrir>{{ e.mensaje }}</ui-aviso>
          }
          @if (errorDeCajas(); as e) {
            <ui-aviso tono="peligro" data-error-cajas>
              No se pudieron leer las cajas. {{ e.mensaje }}
              <button uiBoton type="button" data-reintentar-cajas (click)="cargar()">
                Reintentar
              </button>
            </ui-aviso>
          } @else if (cajas().length === 0) {
            <ui-aviso tono="advertencia" data-sin-cajas>
              Todavía no hay cajas configuradas. Pide al administrador que las dé de alta en Caja,
              Cajas. Sin una caja no se puede abrir un turno.
            </ui-aviso>
          } @else {
            <ui-selector
              etiqueta="Caja"
              marcador="Elige tu caja"
              [opciones]="cajas()"
              [error]="errores()['caja'] ?? null"
              [(valor)]="cajaId"
            />
            <ui-campo
              etiqueta="Fondo inicial"
              [(valor)]="fondo"
              [error]="errores()['fondo'] ?? null"
            />
          }
          <div class="acciones">
            <button
              uiBoton
              type="submit"
              variante="primario"
              data-abrir
              [disabled]="abriendo() || cajas().length === 0 || !puedeAbrir()"
            >
              Abrir turno
            </button>
          </div>
        </form>
      }
    </section>
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './estilos.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TurnoActual {
  private readonly api = inject(PosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly router = inject(Router);

  protected readonly puedeAbrir = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_VEN.abrirTurno),
  );
  protected readonly puedeMovimiento = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_VEN.movimiento),
  );
  protected readonly puedeCorte = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_VEN.corte),
  );
  protected readonly sinPermiso = computed(
    () =>
      this.sesion.permisosListos() &&
      !this.puedeAbrir() &&
      !this.puedeMovimiento() &&
      !this.puedeCorte(),
  );

  protected readonly cargando = signal(true);
  protected readonly errorDeLectura = signal<ErrorDeApi | null>(null);
  protected readonly errorDeAccion = signal<ErrorDeApi | null>(null);
  protected readonly turno = signal<Turno | null>(null);
  protected readonly movimientos = signal<readonly MovimientoDeCaja[]>([]);
  protected readonly cajas = signal<readonly OpcionSelector[]>([]);
  protected readonly errorDeMovimientos = signal<ErrorDeApi | null>(null);
  protected readonly errorDeCajas = signal<ErrorDeApi | null>(null);
  protected readonly cajaId = signal<string | null>(null);
  protected readonly fondo = signal('');
  protected readonly errores = signal<Readonly<Record<string, string>>>({});
  protected readonly abriendo = signal(false);
  protected readonly aviso = signal<string | null>(null);
  /** Qué clase de cobro sin confirmar impide el corte: cada una se resuelve en su pantalla. */
  protected readonly corteBloqueado = signal<{
    cobro: boolean;
    anticipo: boolean;
    devolucion: boolean;
    movimiento: boolean;
  } | null>(null);
  protected readonly importe = (n: number) => formatearImporte(n);
  protected readonly fecha = mostrarFecha;
  protected readonly etiqueta = (t: keyof typeof ETIQUETA_DE_MOVIMIENTO) =>
    ETIQUETA_DE_MOVIMIENTO[t];
  private readonly intento = new IntentoLogico();

  constructor() {
    void this.cargar();
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }

  protected async cargar(): Promise<void> {
    this.cargando.set(true);
    this.errorDeLectura.set(null);
    const r = await this.api.turnoActual();
    if (!r.ok) {
      this.errorDeLectura.set(r.error);
      this.cargando.set(false);
      return;
    }
    this.turno.set(r.valor);
    if (r.valor) {
      const m = await this.api.listarMovimientos(r.valor.id);
      this.movimientos.set(m.ok ? m.valor.datos : []);
      this.errorDeMovimientos.set(m.ok ? null : m.error);
    } else {
      this.movimientos.set([]);
      const c = await this.api.listarCajas({ pagina: 1, tamano: 200, activa: true });
      this.errorDeCajas.set(c.ok ? null : c.error);
      this.cajas.set(
        c.ok
          ? c.valor.datos
              .filter((x: Caja) => !x.turnoAbierto)
              .map((x: Caja) => ({ valor: x.id, etiqueta: `${x.clave} · ${x.nombre}` }))
          : [],
      );
    }
    this.cargando.set(false);
  }

  protected async abrir(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.abriendo() || !this.puedeAbrir()) return;
    const e: Record<string, string> = {};
    if (!this.cajaId()) e['caja'] = 'Elige la caja.';
    const fondo = leerImporte(this.fondo());
    if (fondo === null)
      e['fondo'] = this.fondo().includes(',')
        ? MENSAJE_COMA
        : 'Escribe el fondo con punto decimal y dos decimales como máximo (puede ser 0).';
    this.errores.set(e);
    if (Object.keys(e).length) return;
    this.abriendo.set(true);
    this.errorDeAccion.set(null);
    const cuerpo = { cajaId: this.cajaId() as string, fondoInicial: fondo as number };
    const r = await this.intento.ejecutar(cuerpo, (k) => this.api.abrirTurno(cuerpo, k));
    this.abriendo.set(false);
    if (!r.ok) {
      this.errorDeAccion.set(r.error);
      return;
    }
    this.turno.set(r.valor);
    this.movimientos.set([]);
    this.errorDeMovimientos.set(null);
    this.notificaciones.mostrar('Turno abierto');
  }

  protected async movimiento(t: Turno): Promise<void> {
    const ref = this.superposicion.abrirPanel<boolean, { turnoId: string }>(MovimientoDialogo, {
      titulo: 'Movimiento de caja',
      datos: { turnoId: t.id },
    });
    if (await firstValueFrom(ref.cerrado)) {
      this.aviso.set('Movimiento registrado.');
      await this.cargar();
    }
  }

  protected async arqueo(t: Turno): Promise<void> {
    const ref = this.superposicion.abrirDialogo<boolean, { turnoId: string }>(ArqueoDialogo, {
      titulo: 'Arqueo a ciegas',
      datos: { turnoId: t.id },
    });
    await firstValueFrom(ref.cerrado);
  }

  protected async corte(t: Turno): Promise<void> {
    // Un cobro sin respuesta (de esta u otra pestaña) puede caer después del corte: antes se resuelve.
    const usuario = this.sesion.usuario();
    const pendientes = usuario === null ? [] : cobrosPendientesDe(usuario);
    const devolucion = usuario !== null && devolucionesDeAnticipoPendientes(usuario).length > 0;
    const movimiento = usuario !== null && movimientosPendientesDe(usuario);
    this.corteBloqueado.set(
      pendientes.length === 0 && !devolucion && !movimiento
        ? null
        : {
            cobro: pendientes.some((e) => e.tipo !== 'anticipo'),
            anticipo: pendientes.some((e) => e.tipo === 'anticipo'),
            devolucion,
            movimiento,
          },
    );
    if (this.corteBloqueado()) return;
    let dudoso = false;
    const ref = this.superposicion.abrirDialogo<RespuestaDeCorte, DatosDeCorteDialogo>(
      CorteDialogo,
      {
        titulo: 'Cerrar turno',
        datos: { turno: t, alQuedarEnDuda: () => (dudoso = true) },
        ancho: 'amplio',
      },
    );
    const r = await firstValueFrom(ref.cerrado);
    if (r || dudoso) {
      this.aviso.set(null);
      await this.cargar();
    }
  }
}
