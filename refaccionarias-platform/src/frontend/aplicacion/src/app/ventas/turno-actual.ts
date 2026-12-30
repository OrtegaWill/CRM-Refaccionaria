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
  FranjaIndicadores,
  Insignia,
  NotificacionServicio,
  SuperposicionServicio,
  TarjetaIndicador,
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

/** Tope de páginas (200 movimientos cada una) que se leen de un turno. */
const MAXIMO_DE_PAGINAS = 50;
const ETIQUETA_DE_MOVIMIENTO = { entrada: 'Entrada', salida: 'Salida', retiro: 'Retiro' } as const;

/**
 * Mi turno (IT-033; SPEC-POS-001 §5.1): abrir con fondo, ver el turno, movimientos, arqueo y corte. **Corte a ciegas**
 * (criterio 5): con el turno abierto la pantalla solo sabe cuántos cobros hizo; el esperado no llega ni se guarda (el servicio
 * lo quita aunque el servidor lo mande) y solo se ve al cerrar. Sin cajas configuradas la pantalla lo dice; la persona ve
 * únicamente su turno.
 */
@Component({
  selector: 'app-turno-actual',
  imports: [
    Aviso,
    Boton,
    Campo,
    EstadoVacio,
    Esqueleto,
    FranjaIndicadores,
    Insignia,
    RouterLink,
    Selector,
    TarjetaIndicador,
  ],
  template: `
    <section class="pagina" aria-labelledby="titulo-turno">
      <header class="encabezado">
        <h2 id="titulo-turno">Mi turno</h2>
      </header>
      @if (sinPermiso()) {
        <ui-estado-vacio
          variante="error"
          titulo="No tiene permiso para abrir ni cerrar un turno"
          descripcion="Pídalo al administrador."
        >
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else if (cargando()) {
        <ui-esqueleto tipo="lineas" [cantidad]="4" texto="Cargando su turno" />
      } @else if (errorDeLectura(); as e) {
        <ui-aviso tono="peligro" data-error-turno>
          {{ e.mensaje }} <button uiBoton type="button" (click)="cargar()">Reintentar</button>
        </ui-aviso>
      } @else if (turno(); as t) {
        <!-- Diseño 2026-12 (prototipo): tarjeta del turno, indicadores y movimientos en tabla. Mismos datos y acciones. -->
        <div class="formulario turno-diseno" data-turno-abierto>
          <div class="cabecera-turno">
            <div class="tarjeta-turno" [class.vencido]="t.deDiaAnterior">
              <p class="estado-turno">
                <span class="punto" aria-hidden="true"></span>
                <strong class="titulo-turno">{{
                  t.deDiaAnterior ? 'Turno de un día anterior' : 'Turno abierto'
                }}</strong>
                <span class="caja-turno">{{ t.caja.clave }} · {{ t.caja.nombre }}</span>
              </p>
              @if (t.deDiaAnterior) {
                <ui-aviso
                  tono="advertencia"
                  titulo="Su turno es de un día anterior"
                  data-dia-anterior
                >
                  No puede cobrar con él. Haga el corte y abra uno nuevo.
                </ui-aviso>
              }
              <dl class="resumen">
                <dt>Abierto</dt>
                <dd>{{ fecha(t.abiertoEn) }}</dd>
                <dt>Fondo inicial</dt>
                <dd data-fondo>{{ importe(t.fondoInicial) }}</dd>
              </dl>
              <div class="fila-acciones">
                @if (puedeMovimiento()) {
                  <button uiBoton type="button" data-movimiento (click)="movimiento(t)">
                    Registrar movimiento
                  </button>
                }
                @if (puedeCorte()) {
                  <button uiBoton type="button" data-arqueo (click)="arqueo(t)">Arqueo</button>
                  <button
                    uiBoton
                    type="button"
                    variante="destructivo"
                    data-corte
                    (click)="corte(t)"
                  >
                    Cerrar turno (corte)
                  </button>
                }
                <a routerLink="../pendientes">Pendientes de cobro</a>
              </div>
            </div>
            <ui-indicadores etiqueta="Resumen del turno">
              <ui-indicador data-indicador="cobros" titulo="Cobros del turno">
                <span data-cobros>{{ t.resumen.cobros }}</span>
              </ui-indicador>
              <ui-indicador
                data-indicador="pendientes"
                titulo="Pendientes de cobro que usted dejó"
                [cifra]="'' + t.resumen.pendientesCapturados"
              />
              <ui-indicador
                data-indicador="entradas"
                titulo="Entradas"
                [nota]="totales().nEntradas + ' movimientos'"
              >
                <span data-total-entradas>{{ importe(totales().entradas) }}</span>
              </ui-indicador>
              <ui-indicador
                data-indicador="salidas"
                titulo="Salidas y retiros"
                [nota]="totales().nSalidas + ' movimientos'"
              >
                <span data-total-salidas>{{ importe(totales().salidas) }}</span>
              </ui-indicador>
            </ui-indicadores>
          </div>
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
                  Vaya a «Venta», consulte si quedó registrado o repítalo, y vuelva aquí.
                </span>
              }
              @if (b.anticipo) {
                <span data-ir-anticipos>
                  Hay un anticipo sin confirmar: resuélvalo en
                  <a routerLink="../anticipos">Anticipos</a> y vuelva aquí.
                </span>
              }
              @if (b.devolucion) {
                <span data-ir-devolucion-anticipo>
                  Hay una devolución de anticipo sin confirmar: ábrala en
                  <a routerLink="../anticipos">Anticipos</a> para consultarla y vuelva aquí.
                </span>
              }
              @if (b.movimiento) {
                <span data-ir-movimiento>
                  Hay un movimiento de caja sin confirmar: abra «Registrar movimiento» para
                  consultarlo y vuelva aquí.
                </span>
              }
            </ui-aviso>
          }
          @if (aviso(); as a) {
            <ui-aviso tono="correcto" data-aviso-turno>{{ a }}</ui-aviso>
          }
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
            <div class="envoltura-movimientos">
              <table
                class="tabla-simple tabla-movimientos"
                aria-label="Movimientos de caja del turno"
                data-movimientos
              >
                <thead>
                  <tr>
                    <th scope="col">Tipo</th>
                    <th scope="col">Motivo</th>
                    <th scope="col" class="cifra">Monto</th>
                    <th scope="col">Hora</th>
                  </tr>
                </thead>
                <tbody>
                  @for (m of movimientos(); track m.id) {
                    <tr>
                      <td>
                        <ui-insignia
                          [tono]="m.tipo === 'entrada' ? 'correcto' : 'neutra'"
                          [texto]="etiqueta(m.tipo)"
                        />
                      </td>
                      <td>{{ m.motivo.descripcion }}</td>
                      <td class="cifra">
                        {{ m.tipo === 'entrada' ? '' : '−' }}{{ importe(m.importe) }}
                      </td>
                      <td>{{ fecha(m.creadoEn) }}</td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          }
        </div>
      } @else {
        <form class="formulario" novalidate (submit)="abrir($event)" data-abrir-turno>
          <p class="texto">
            No tiene un turno abierto. Elija su caja y declare el fondo con el que empieza.
          </p>
          @if (!puedeAbrir()) {
            <ui-aviso tono="advertencia" data-sin-permiso-de-abrir>
              No tiene permiso para abrir un turno. Pídalo al administrador.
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
              Todavía no hay cajas configuradas. Pida al administrador que las dé de alta en Caja,
              Cajas. Sin una caja no se puede abrir un turno.
            </ui-aviso>
          } @else {
            <ui-selector
              etiqueta="Caja"
              marcador="Elija su caja"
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
    './caja-diseno.css',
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
  /** Totales del turno para los indicadores (diseño 2026-12): solo suma lo que ya se lista abajo. */
  protected readonly totales = computed(() => {
    const ms = this.movimientos();
    const ent = ms.filter((m) => m.tipo === 'entrada');
    const sal = ms.filter((m) => m.tipo !== 'entrada');
    const suma = (l: typeof ms) =>
      Math.round(l.reduce((a, m) => a + Number(m.importe), 0) * 100) / 100;
    return { entradas: suma(ent), salidas: suma(sal), nEntradas: ent.length, nSalidas: sal.length };
  });
  protected readonly etiqueta = (t: keyof typeof ETIQUETA_DE_MOVIMIENTO) =>
    ETIQUETA_DE_MOVIMIENTO[t];
  private readonly intento = new IntentoLogico();

  constructor() {
    void this.cargar();
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }

  /**
   * Todas las páginas de movimientos del turno: los totales de Entradas y Salidas (dinero) no pueden ser parciales cuando el
   * turno pasa de una página. Un fallo en cualquier página es un error de lectura, no una lista corta.
   */
  private async leerMovimientos(
    turnoId: string,
  ): Promise<{ ok: true; valor: MovimientoDeCaja[] } | { ok: false; error: ErrorDeApi }> {
    const todos: MovimientoDeCaja[] = [];
    for (let pagina = 1; pagina <= MAXIMO_DE_PAGINAS; pagina++) {
      const r = await this.api.listarMovimientos(turnoId, pagina);
      if (!r.ok) return r;
      todos.push(...r.valor.datos);
      if (r.valor.datos.length === 0 || todos.length >= r.valor.total) break;
    }
    return { ok: true, valor: todos };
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
      const m = await this.leerMovimientos(r.valor.id);
      this.movimientos.set(m.ok ? m.valor : []);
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
    if (!this.cajaId()) e['caja'] = 'Elija la caja.';
    const fondo = leerImporte(this.fondo());
    if (fondo === null)
      e['fondo'] = this.fondo().includes(',')
        ? MENSAJE_COMA
        : 'Escriba el fondo con punto decimal y dos decimales como máximo (puede ser 0).';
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
