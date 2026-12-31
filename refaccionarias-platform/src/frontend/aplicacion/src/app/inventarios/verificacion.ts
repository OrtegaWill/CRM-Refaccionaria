import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { SesionServicio, tienePermiso } from '@nucleo';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import { esIgual } from '@nucleo/comun/decimal';
import { InventariosServicio } from '@nucleo/inventarios';
import type {
  CifrasDeVerificacion,
  DiferenciaDeSaldo,
  ErrorDeApi,
  LineaRecalculada,
  Recalculo,
  ResultadoApi,
  VerificacionConsultada,
} from '@nucleo/inventarios';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  EstadoVacio,
  Insignia,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { operacionEnDialogo } from '@ui/superposicion/operacion-en-dialogo';
import { confirmar } from '../administracion/compartido/confirmacion';
import { mostrarFecha } from '../ter-cat/comun';
import { capturaDeLaSesion } from './captura-sesion';
import { cantidad, concepto } from './comun-inv';
import { PERMISOS_INV } from './permisos';

const MOTIVO_MAXIMO = 200;
const clave = (d: { conceptoId: string; almacenId: string }) => `${d.conceptoId}|${d.almacenId}`;
const nombre = (d: { codigo: string; nombre: string; conceptoId: string }) => concepto(d);

interface Medida {
  readonly titulo: string;
  readonly segun: string;
  readonly guardado: (c: CifrasDeVerificacion) => number;
  readonly origen: (c: CifrasDeVerificacion) => number;
}

const MEDIDAS: readonly Medida[] = [
  {
    titulo: 'Existencia',
    segun: 'según movimientos',
    guardado: (c) => c.existencia,
    origen: (c) => c.sumaDeMovimientos,
  },
  {
    titulo: 'Reservado',
    segun: 'según reservas',
    guardado: (c) => c.reservado,
    origen: (c) => c.sumaDeReservas,
  },
  {
    titulo: 'En tránsito',
    segun: 'según traspasos',
    guardado: (c) => c.enTransito,
    origen: (c) => c.sumaDeTransito,
  },
];

/** «guardado 12, según movimientos 10», o la cifra sola si coinciden. */
function comparacion(m: Medida, c: CifrasDeVerificacion): string {
  const g = m.guardado(c);
  const o = m.origen(c);
  return esIgual(g, o)
    ? `${cantidad(g)} (coincide)`
    : `guardado ${cantidad(g)}, ${m.segun} ${cantidad(o)}`;
}

/**
 * Confirmación del recálculo (IT-377): antes y después de cada línea y el motivo. Es el diálogo quien escribe: sin
 * respuesta, el envío queda congelado y solo se repite igual (L27); cerrarlo en vuelo pide confirmar (IT-365).
 */
@Component({
  selector: 'app-recalculo',
  imports: [Aviso, Boton, Campo],
  template: `
    <form class="formulario" novalidate (submit)="recalcular($event)">
      <p class="texto">
        El saldo guardado se cambia por el valor según su origen. No se edita ningún movimiento,
        reserva ni traspaso. El servidor vuelve a sumar al recalcular.
      </p>
      <table class="tabla-simple" aria-label="Saldos por recalcular">
        <thead>
          <tr>
            <th scope="col">Producto y almacén</th>
            @for (m of medidas; track m.titulo) {
              <th scope="col">{{ m.titulo }}: antes y después</th>
            }
          </tr>
        </thead>
        <tbody>
          @for (d of lineas; track claveDe(d)) {
            <tr>
              <th scope="row">{{ nombre(d) }} · {{ d.almacenNombre }}</th>
              @for (m of medidas; track m.titulo) {
                <td>
                  antes {{ cant(m.guardado(d.vigente)) }}, después {{ cant(m.origen(d.vigente)) }}
                </td>
              }
            </tr>
          }
        </tbody>
      </table>
      <ui-campo
        etiqueta="Motivo"
        [(valor)]="motivo"
        [error]="errorMotivo()"
        [deshabilitado]="operacion.enVuelo() || envio.porConfirmar()"
      />
      @if (envio.porConfirmar()) {
        <ui-aviso tono="advertencia" data-sin-respuesta>
          No hubo respuesta: no sabemos si el recálculo quedó aplicado. Reintente el mismo envío; no
          se aplica dos veces.
        </ui-aviso>
      }
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          @if (conteo(); as c) {
            <span data-conteo>
              Conteo {{ c.folio }} ({{ c.estado }}).
              @if (puedeVerConteo()) {
                <a [href]="'/existencias/conteos/' + c.id" (click)="irAlConteo($event, c.id)"
                  >Abrir el conteo {{ c.folio }}</a
                >
              }
            </span>
          }
        </ui-aviso>
      }
      <p role="status" class="ayuda">{{ operacion.enVuelo() ? 'Recalculando…' : '' }}</p>
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.intentarCerrar()">
          Cancelar
        </button>
        <button uiBoton type="submit" variante="primario">
          {{ envio.porConfirmar() ? 'Reintentar el mismo envío' : 'Recalcular' }}
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ConfirmacionDeRecalculo {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly router = inject(Router);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  protected readonly lineas = inject(DATOS_SUPERPOSICION) as readonly DiferenciaDeSaldo[];
  protected readonly ref = inject<RefSuperposicion<Recalculo>>(RefSuperposicion);
  private readonly usuario = this.sesion.usuario();

  protected readonly medidas = MEDIDAS;
  protected readonly claveDe = clave;
  protected readonly nombre = nombre;
  protected readonly cant = cantidad;
  protected readonly motivo = signal('');
  protected readonly errorMotivo = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly envio = new EnvioCongelado<null, ResultadoApi<Recalculo>>();
  protected readonly operacion = operacionEnDialogo(this.ref, {
    confirmarCierre: () =>
      confirmar(this.superposicion, {
        titulo: 'Recálculo sin confirmar',
        mensaje:
          'El recálculo pudo quedar aplicado. Si cierra, revise la lista de diferencias antes de repetirlo.',
        textoConfirmar: 'Cerrar sin confirmar',
      }),
    sinRespuesta: () => this.envio.porConfirmar(),
  });

  protected readonly puedeVerConteo = computed(() =>
    [PERMISOS_INV.contar, PERMISOS_INV.autorizarAjuste].some((p) =>
      tienePermiso(this.sesion.permisos(), p),
    ),
  );
  protected readonly conteo = computed(() => {
    const c = this.error()?.cuerpo;
    const id = c?.['conteoId'];
    if (typeof id !== 'string') return null;
    return { id, folio: String(c?.['folio'] ?? ''), estado: String(c?.['estado'] ?? '') };
  });

  protected irAlConteo(evento: Event, id: string): void {
    evento.preventDefault();
    this.ref.cerrar();
    void this.router.navigate(['/existencias/conteos', id]);
  }

  protected async recalcular(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.operacion.enVuelo()) return;
    const reintento = this.envio.porConfirmar();
    const motivo = this.motivo().trim();
    if (!reintento) {
      const falta = !motivo
        ? 'Escriba el motivo.'
        : motivo.length > MOTIVO_MAXIMO
          ? `El motivo admite hasta ${MOTIVO_MAXIMO} caracteres.`
          : null;
      this.errorMotivo.set(falta);
      if (falta) return;
    }
    this.error.set(null);
    const lineas = this.lineas.map(({ conceptoId, almacenId }) => ({ conceptoId, almacenId }));
    const r = await this.operacion.enviar(() =>
      reintento
        ? this.envio.reintentar()
        : this.envio.enviar(null, (k) => this.api.recalcularSaldos(lineas, motivo, k)),
    );
    if (!r) return;
    const res = r.resultado;
    if (this.operacion.soltada()) {
      this.avisarTarde(r.destino);
      return;
    }
    if (r.destino === 'aplicado' && res.ok) this.ref.cerrar(res.valor);
    else if (!res.ok) this.error.set(res.error);
  }

  /** Se cerró en vuelo: solo se avisa, y nunca a quien ya no es la misma sesión (IT-029). */
  private avisarTarde(destino: 'aplicado' | 'no-aplicado' | 'por-confirmar'): void {
    const estado = this.sesion.estado();
    if (estado === 'sin-sesion' || estado === 'terminal-no-autorizada') return;
    if (this.sesion.usuario() !== this.usuario) return;
    this.notificaciones.mostrar(
      destino === 'aplicado'
        ? 'El recálculo que usted cerró sí quedó aplicado.'
        : destino === 'no-aplicado'
          ? 'El recálculo que usted cerró no se aplicó.'
          : 'No sabemos si el recálculo que usted cerró quedó aplicado: revise la lista.',
    );
  }
}

/**
 * Verificación de saldos (IT-377; SPEC-INV-001 §5.1 y §12, FR-INV-005, AC-INV-11, CP-INV-89). Muestra la última
 * verificación y sus diferencias. Verificar ahora y recalcular piden `inv.saldo.recalcular`. Ninguna cantidad se
 * escribe: el recálculo la toma del origen (BR-INV-002).
 */
@Component({
  selector: 'app-verificacion',
  imports: [Aviso, Boton, EstadoVacio, Insignia],
  template: `
    <section class="pagina" aria-labelledby="titulo-verificacion">
      <header class="encabezado">
        <h2 id="titulo-verificacion">Verificación de saldos</h2>
        @if (puedeRecalcular()) {
          <button uiBoton type="button" data-verificar (click)="verificar()">
            {{ envio.porConfirmar() ? 'Reintentar la verificación' : 'Verificar ahora' }}
          </button>
        }
      </header>
      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tiene permiso para consultar las existencias">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        <p role="status" class="ayuda">{{ progreso() }}</p>
        @if (envio.porConfirmar()) {
          <ui-aviso tono="advertencia" data-sin-respuesta>
            No hubo respuesta: no sabemos si la verificación se hizo. Reinténtela; no se duplica.
          </ui-aviso>
        }
        @if (errorDeAccion(); as e) {
          <ui-aviso tono="peligro" data-error-accion>{{ e.mensaje }}</ui-aviso>
        }
        @if (resultado(); as lineas) {
          <section
            #seccionResultado
            tabindex="-1"
            aria-label="Resultado del recálculo"
            data-resultado
          >
            <h3>Resultado del recálculo</h3>
            <ul class="coincidencias">
              @for (l of lineas; track claveDe(l)) {
                <li>
                  <span>{{ textoDeResultado(l) }}</span>
                  @if (l.disponibleNegativo) {
                    <ui-insignia tono="peligro" texto="Disponible negativo" />
                  }
                </li>
              }
            </ul>
          </section>
        }
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            @if (consulta()) {
              Se muestra lo último que se cargó; puede estar desactualizado.
            }
            <button uiBoton type="button" (click)="cargar()">Reintentar</button>
          </ui-aviso>
        }
        @if (consulta(); as c) {
          @if (c.verificacion; as v) {
            <p data-resumen>
              Última verificación: {{ fecha(v.terminadaEn) }}. Saldos revisados:
              {{ v.saldosRevisados }}. Diferencias halladas: {{ v.diferencias }}.
            </p>
            @if (v.diferencias > c.datos.length) {
              <ui-aviso tono="informacion" data-recortada>
                Se muestran {{ c.datos.length }} de {{ v.diferencias }} diferencias. Recalcule estas
                y verifique otra vez para ver las demás.
              </ui-aviso>
            }
            @if (v.diferencias === 0) {
              <ui-estado-vacio
                variante="sin-datos"
                titulo="Sin diferencias"
                descripcion="Todos los saldos revisados coinciden con su origen."
              >
                <button uiBoton accion type="button" (click)="cargar()">Actualizar</button>
              </ui-estado-vacio>
            } @else {
              <div class="marco-tabla">
                <table class="tabla-simple" aria-label="Diferencias de saldo">
                  <thead>
                    <tr>
                      @if (puedeRecalcular()) {
                        <th scope="col">
                          <input
                            class="casilla"
                            type="checkbox"
                            data-todas
                            aria-label="Marcar todas las que siguen con diferencia"
                            [checked]="todasMarcadas()"
                            [disabled]="!persistentes().length"
                            (change)="marcarTodas($any($event.target).checked)"
                          />
                        </th>
                      }
                      <th scope="col">Producto</th>
                      <th scope="col">Almacén</th>
                      @for (m of medidas; track m.titulo) {
                        <th scope="col">{{ m.titulo }}</th>
                      }
                      <th scope="col">Estado</th>
                    </tr>
                  </thead>
                  <tbody>
                    @for (d of c.datos; track claveDe(d)) {
                      <tr>
                        @if (puedeRecalcular()) {
                          <td>
                            @if (d.persiste) {
                              <input
                                class="casilla"
                                type="checkbox"
                                data-marca
                                [attr.aria-label]="'Marcar ' + nombre(d) + ' en ' + d.almacenNombre"
                                [checked]="marcadas().has(claveDe(d))"
                                (change)="marcar(d, $any($event.target).checked)"
                              />
                            }
                          </td>
                        }
                        <th scope="row">{{ nombre(d) }}</th>
                        <td>{{ d.almacenNombre }}</td>
                        @for (m of medidas; track m.titulo) {
                          <td>
                            {{ compara(m, d.vigente) }}
                            @if (cambio(m, d)) {
                              <span class="ayuda">Al verificar: {{ compara(m, d.detectado) }}</span>
                            }
                          </td>
                        }
                        <td>
                          <ui-insignia
                            [tono]="d.persiste ? 'advertencia' : 'correcto'"
                            [texto]="d.persiste ? 'Con diferencia' : 'Ya coincide'"
                          />
                        </td>
                      </tr>
                    }
                  </tbody>
                </table>
              </div>
              @if (puedeRecalcular() && persistentes().length) {
                @if (faltaMarcar()) {
                  <p class="ayuda" role="alert" data-falta-marcar>Marque al menos una línea.</p>
                }
                <div class="acciones">
                  <button
                    uiBoton
                    type="button"
                    variante="primario"
                    data-recalcular
                    (click)="recalcular()"
                  >
                    Recalcular marcadas ({{ elegidas().length }})
                  </button>
                </div>
              }
            }
          } @else {
            <ui-estado-vacio
              variante="sin-datos"
              titulo="Nunca verificada"
              descripcion="Esta sucursal todavía no tiene ninguna verificación de saldos."
            >
              <button uiBoton accion type="button" (click)="cargar()">Actualizar</button>
            </ui-estado-vacio>
          }
        }
      }
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Verificacion {
  private readonly api = inject(InventariosServicio);
  private readonly router = inject(Router);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly injector = inject(Injector);
  private readonly seccionResultado = viewChild<ElementRef<HTMLElement>>('seccionResultado');

  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.consultar),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly puedeRecalcular = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.recalcularSaldos),
  );

  protected readonly medidas = MEDIDAS;
  protected readonly claveDe = clave;
  protected readonly nombre = nombre;
  protected readonly fecha = mostrarFecha;
  protected readonly compara = comparacion;
  protected readonly consulta = signal<VerificacionConsultada | null>(null);
  protected readonly cargando = signal(false);
  protected readonly verificando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly errorDeAccion = signal<ErrorDeApi | null>(null);
  protected readonly resultado = signal<readonly LineaRecalculada[] | null>(null);
  protected readonly marcadas = signal<ReadonlySet<string>>(new Set());
  protected readonly faltaMarcar = signal(false);
  protected readonly envio = new EnvioCongelado<null, ResultadoApi<VerificacionConsultada>>();
  private lectura = 0;

  protected readonly persistentes = computed(
    () => this.consulta()?.datos.filter((d) => d.persiste) ?? [],
  );
  protected readonly elegidas = computed(() =>
    this.persistentes().filter((d) => this.marcadas().has(clave(d))),
  );
  protected readonly todasMarcadas = computed(
    () => !!this.persistentes().length && this.elegidas().length === this.persistentes().length,
  );
  protected readonly progreso = computed(() =>
    this.verificando()
      ? 'Verificando los saldos…'
      : this.cargando()
        ? 'Cargando la verificación…'
        : '',
  );

  constructor() {
    capturaDeLaSesion(
      () => false,
      () => {
        this.lectura++;
        this.envio.descartar();
        this.consulta.set(null);
        this.cargando.set(false);
        this.error.set(null);
        this.errorDeAccion.set(null);
        this.resultado.set(null);
        this.marcadas.set(new Set());
      },
    );
    afterNextRender(() => {
      if (this.puedeVer()) void this.cargar();
    });
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.lectura;
    this.cargando.set(true);
    const r = await this.api.ultimaVerificacion();
    if (mia !== this.lectura) return;
    this.cargando.set(false);
    if (r.ok) {
      this.error.set(null);
      this.consulta.set(r.valor);
    } else {
      if (['sesion', 'permiso', 'no-existe'].includes(r.error.clase)) this.consulta.set(null);
      this.error.set(r.error);
    }
  }

  protected async verificar(): Promise<void> {
    if (!this.puedeRecalcular() || this.verificando()) return;
    this.verificando.set(true);
    this.errorDeAccion.set(null);
    const r = this.envio.porConfirmar()
      ? await this.envio.reintentar()
      : await this.envio.enviar(null, (k) => this.api.verificarSaldos(k));
    this.verificando.set(false);
    if (!r || r.destino === 'por-confirmar') return;
    const res = r.resultado;
    if (!res.ok) {
      this.errorDeAccion.set(res.error);
      return;
    }
    // Lo que se estuviera leyendo es anterior a esta verificación.
    this.lectura++;
    this.cargando.set(false);
    this.error.set(null);
    this.resultado.set(null);
    this.marcadas.set(new Set());
    this.faltaMarcar.set(false);
    this.consulta.set(res.valor);
    this.notificaciones.mostrar('Verificación terminada');
  }

  protected marcar(d: DiferenciaDeSaldo, si: boolean): void {
    this.faltaMarcar.set(false);
    this.marcadas.update((s) => {
      const n = new Set(s);
      if (si) n.add(clave(d));
      else n.delete(clave(d));
      return n;
    });
  }

  protected marcarTodas(si: boolean): void {
    this.faltaMarcar.set(false);
    this.marcadas.set(new Set(si ? this.persistentes().map(clave) : []));
  }

  /** Lo que estaba mal al verificar ya no es lo de ahora: se muestran ambos. */
  protected cambio(m: Medida, d: DiferenciaDeSaldo): boolean {
    return (
      !esIgual(m.guardado(d.detectado), m.guardado(d.vigente)) ||
      !esIgual(m.origen(d.detectado), m.origen(d.vigente))
    );
  }

  protected textoDeResultado(l: LineaRecalculada): string {
    const almacen =
      this.consulta()?.datos.find((d) => clave(d) === clave(l))?.almacenNombre ?? l.almacenId;
    const titulo = `${nombre(l)} · ${almacen}`;
    if (!l.recalculado) return `${titulo}: ya coincidía, no se cambió.`;
    const par = (a: number, d: number) => `antes ${cantidad(a)}, después ${cantidad(d)}`;
    return (
      `${titulo}: existencia ${par(l.antes.existencia, l.despues.existencia)}; ` +
      `reservado ${par(l.antes.reservado, l.despues.reservado)}; ` +
      `en tránsito ${par(l.antes.enTransito, l.despues.enTransito)}.`
    );
  }

  protected async recalcular(): Promise<void> {
    if (!this.puedeRecalcular()) return;
    const lineas = this.elegidas();
    if (!lineas.length) {
      this.faltaMarcar.set(true);
      return;
    }
    this.errorDeAccion.set(null);
    this.resultado.set(null);
    const ref = this.superposicion.abrirDialogo<Recalculo, readonly DiferenciaDeSaldo[]>(
      ConfirmacionDeRecalculo,
      {
        titulo: 'Recalcular saldos',
        datos: lineas,
        ancho: 'amplio',
        releer: () => void this.cargar(),
      },
    );
    const r = await firstValueFrom(ref.cerrado);
    if (!r) return;
    this.marcadas.set(new Set());
    this.resultado.set(r.lineas);
    this.notificaciones.mostrar('Recálculo terminado');
    // El botón que abrió puede desaparecer: el foco va al resultado.
    afterNextRender(() => this.seccionResultado()?.nativeElement.focus(), {
      injector: this.injector,
    });
  }
}
