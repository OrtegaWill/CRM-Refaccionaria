import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { tienePermiso } from '@nucleo/sesion/permisos';
import type { ErrorDeApi } from '@nucleo/taller';
import { Aviso, Boton, FranjaIndicadores, TarjetaIndicador, Insignia } from '@ui';
import { OpcionSelector, Selector } from '@ui/pesados';
import { alertaLegible, estadoLegible, fechaHora } from './etiquetas';
import { FaltaConfigurarTaller } from './falta-configurar-taller';
import { PERMISOS_TAL } from './permisos';
import { TableroServicio } from './tablero.servicio';
import type { BahiaDeTarjeta, Referencia, Tablero as DatosDeTablero } from './tablero.tipos';

export const MILISEGUNDOS_DE_REFRESCO = 30_000;

/**
 * Tablero del taller (SPEC-TAL-001 §6.1 punto 8). El orden de columnas y tarjetas es el del servidor. Bajo 1024 px se ve
 * una columna a la vez, con selector y contador. Se relee cada 30 s mientras está visible y al volver a verse.
 */
@Component({
  selector: 'app-taller-tablero',
  imports: [
    Aviso,
    Boton,
    FaltaConfigurarTaller,
    FranjaIndicadores,
    TarjetaIndicador,
    Insignia,
    RouterLink,
    Selector,
  ],
  template: `
    <section class="pagina" aria-labelledby="titulo-tablero">
      <header class="encabezado">
        <h2 id="titulo-tablero">Tablero</h2>
      </header>
      @if (!puede()) {
        <ui-aviso tono="peligro" data-sin-permiso>No tiene permiso para ver el tablero.</ui-aviso>
      } @else {
        <!-- IT-1361: qué falta configurar (vigencia del presupuesto y mano de obra libre); se revisa con cada relectura. -->
        <app-taller-falta-configurar [relectura]="lecturas()" />
        <p class="solo-lector" role="status" data-anuncio>{{ anuncio() }}</p>
        @if (indicadores().length > 0) {
          <!-- Diseño 2026-12 (prototipo): cifras del tablero, contadas de lo que ya trajo el servidor. -->
          <ui-indicadores etiqueta="Indicadores del taller" data-indicadores-taller>
            @for (k of indicadores(); track k.id) {
              <ui-indicador
                [titulo]="k.titulo"
                [cifra]="k.cifra"
                [nota]="k.nota"
                [acento]="!!k.acento"
                [attr.data-indicador]="k.id"
              />
            }
          </ui-indicadores>
        }
        <div class="rejilla" role="group" aria-label="Filtros del tablero">
          <!-- Diseño 2026-12: combos del sistema, con «Todos» primero para quitar el filtro. -->
          <ui-selector
            etiqueta="Técnico"
            data-filtro-tecnico
            [opciones]="opcionesTecnico()"
            [valor]="tecnicoId()"
            (valorChange)="elegirTecnico($event)"
          />
          <ui-selector
            etiqueta="Bahía"
            data-filtro-bahia
            [opciones]="opcionesBahia()"
            [valor]="bahiaId()"
            (valorChange)="elegirBahia($event)"
          />
          <label class="opcion">
            <input
              type="checkbox"
              data-filtro-retrasadas
              [checked]="soloRetrasadas()"
              (change)="elegirRetrasadas($event)"
            />
            Solo retrasadas
          </label>
        </div>
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            @if (datos()) {
              Se muestra la última lectura.
            }
            <button uiBoton type="button" data-reintentar (click)="cargar()">Reintentar</button>
          </ui-aviso>
        }
        @if (datos(); as d) {
          @if (d.truncado) {
            <ui-aviso tono="advertencia" data-truncado>
              No caben todas las órdenes en el tablero. Use los filtros para ver las demás.
            </ui-aviso>
          }
          @if (total() === 0) {
            <p data-vacio>
              {{ filtrado() ? 'Nada coincide con los filtros.' : 'No hay órdenes abiertas.' }}
            </p>
            @if (filtrado()) {
              <button uiBoton type="button" data-quitar-filtros (click)="quitarFiltros()">
                Quitar filtros
              </button>
            }
          } @else {
            <label class="campo-nativo selector-columna">
              Columna
              <select data-selector-columna (change)="elegirColumna($event)">
                @for (c of d.columnas; track c.estado) {
                  <option [value]="c.estado" [selected]="c.estado === elegida()">
                    {{ estado(c.estado) }} ({{ c.total }})
                  </option>
                }
              </select>
            </label>
            <div class="columnas" role="region" aria-label="Órdenes por estado" tabindex="0">
              @for (c of d.columnas; track c.estado) {
                <section
                  class="columna"
                  [class.elegida]="c.estado === elegida()"
                  [attr.data-columna]="c.estado"
                  [attr.aria-label]="estado(c.estado) + ', ' + c.total + ' órdenes'"
                >
                  <h3>
                    {{ estado(c.estado) }} <span data-total>({{ c.total }})</span>
                  </h3>
                  <ul class="lista tarjetas">
                    @for (t of c.tarjetas; track t.ordenId) {
                      <li class="tarjeta" data-tarjeta>
                        <a class="enlace-accion" [routerLink]="['/taller/ordenes', t.ordenId]">
                          {{ t.folio }}
                        </a>
                        <p>
                          {{ t.unidad.identificador }}
                          @if (t.unidad.descripcion) {
                            · {{ t.unidad.descripcion }}
                          }
                          @if (t.unidad.placa) {
                            · Placa {{ t.unidad.placa }}
                          }
                        </p>
                        @if (t.vehiculo) {
                          <p>{{ t.vehiculo }}</p>
                        }
                        <p>{{ t.cliente.nombre }}</p>
                        <p>Técnico: {{ t.tecnico?.nombre || 'Sin asignar' }}</p>
                        @if (t.bahia) {
                          <p>Bahía {{ t.bahia.codigo }} · {{ t.bahia.nombre }}</p>
                        }
                        @if (t.fechaPrometida) {
                          <p>Prometida: {{ fecha(t.fechaPrometida) }}</p>
                        }
                        <p>Días en este estado: {{ t.diasEnEstado }}</p>
                        @if (t.alertas.length) {
                          <p class="acciones">
                            @for (a of t.alertas; track a) {
                              <ui-insignia tono="advertencia" [texto]="alerta(a)" />
                            }
                          </p>
                        }
                      </li>
                    } @empty {
                      <li data-columna-vacia>Sin órdenes.</li>
                    }
                  </ul>
                  @if (c.total > c.tarjetas.length) {
                    <p data-faltan>{{ c.total - c.tarjetas.length }} más sin mostrar.</p>
                  }
                </section>
              }
            </div>
          }
        } @else if (!error()) {
          <p data-cargando>Cargando el tablero…</p>
        }
      }
    </section>
  `,
  styleUrls: ['./estilos.css', './tablero.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Tablero {
  private readonly api = inject(TableroServicio);
  private readonly sesion = inject(SesionServicio);

  protected readonly puede = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_TAL.consultarTodas),
  );
  protected readonly datos = signal<DatosDeTablero | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly tecnicoId = signal('');
  protected readonly bahiaId = signal('');
  protected readonly soloRetrasadas = signal(false);
  /** Las opciones salen de las tarjetas vistas: un filtro aplicado no vacía su propia lista. */
  protected readonly tecnicos = signal<readonly Referencia[]>([]);
  protected readonly bahias = signal<readonly BahiaDeTarjeta[]>([]);
  private readonly columna = signal('');
  /** La que se enseñó sin elegirla a mano: un refresco no la cambia; otros filtros, sí. */
  private readonly fijada = signal('');
  protected readonly elegida = computed(() => {
    const columnas = this.datos()?.columnas ?? [];
    return (
      columnas.find((c) => c.estado === this.columna())?.estado ??
      columnas.find((c) => c.estado === this.fijada())?.estado ??
      columnas.find((c) => c.total > 0)?.estado ??
      columnas[0]?.estado ??
      ''
    );
  });
  protected readonly total = computed(() =>
    (this.datos()?.columnas ?? []).reduce((suma, c) => suma + c.total, 0),
  );
  protected readonly opcionesTecnico = computed<OpcionSelector[]>(() => [
    { valor: '', etiqueta: 'Todos' },
    ...this.tecnicos().map((t) => ({ valor: t.id, etiqueta: t.nombre })),
  ]);
  protected readonly opcionesBahia = computed<OpcionSelector[]>(() => [
    { valor: '', etiqueta: 'Todas' },
    ...this.bahias().map((b) => ({ valor: b.id, etiqueta: `${b.codigo} · ${b.nombre}` })),
  ]);

  /**
   * Diseño 2026-12 (prototipo): órdenes abiertas, retrasadas, esperando al cliente (presupuestadas) y listas para entregar,
   * contadas de lo que ya trajo el tablero (con los filtros puestos, de lo filtrado). Sin datos, no se pintan.
   */
  protected readonly indicadores = computed(() => {
    const d = this.datos();
    if (!d) return [];
    const de = (estado: string) => d.columnas.find((c) => c.estado === estado)?.total ?? 0;
    const retrasadas = d.columnas
      .flatMap((c) => c.tarjetas)
      .filter((t) => t.alertas.includes('retraso')).length;
    const n = this.total();
    return [
      {
        id: 'abiertas',
        titulo: 'Órdenes abiertas',
        cifra: String(n),
        nota: 'en el taller',
        acento: true,
      },
      {
        id: 'retrasadas',
        titulo: 'Retrasadas',
        cifra: String(retrasadas),
        nota: 'fecha prometida vencida',
      },
      {
        id: 'cliente',
        titulo: 'Esperando al cliente',
        cifra: String(de('presupuestada')),
        nota: 'presupuesto por autorizar',
      },
      {
        id: 'entrega',
        titulo: 'Listas para entregar',
        cifra: String(de('listaEntrega')),
        nota: 'avisar al cliente',
      },
    ];
  });

  protected readonly filtrado = computed(
    () => !!this.tecnicoId() || !!this.bahiaId() || this.soloRetrasadas(),
  );
  /** Región viva: el total tras cada lectura o filtro (IT-670). El fallo lo anuncia su aviso `alert`. */
  protected readonly anuncio = computed(() => {
    if (!this.datos() || this.error()) return '';
    const n = this.total();
    return n === 1 ? '1 orden en el tablero.' : `${n} órdenes en el tablero.`;
  });
  protected readonly estado = estadoLegible;
  protected readonly alerta = alertaLegible;
  protected readonly fecha = fechaHora;

  /** Cuenta las lecturas del tablero: el aviso de configuración vuelve a revisar con cada una (IT-1361). */
  protected readonly lecturas = signal(0);
  private consulta = 0;
  private enVuelo = false;

  constructor() {
    effect(() => {
      if (this.puede()) untracked(() => void this.cargar());
    });
    const releer = () => {
      if (document.visibilityState === 'visible' && this.puede() && !this.enVuelo)
        void this.cargar();
    };
    const reloj = setInterval(releer, MILISEGUNDOS_DE_REFRESCO);
    document.addEventListener('visibilitychange', releer);
    inject(DestroyRef).onDestroy(() => {
      clearInterval(reloj);
      document.removeEventListener('visibilitychange', releer);
    });
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.consulta;
    this.enVuelo = true;
    this.lecturas.update((n) => n + 1);
    const r = await this.api.tablero({
      tecnicoId: this.tecnicoId(),
      bahiaId: this.bahiaId(),
      soloRetrasadas: this.soloRetrasadas(),
    });
    if (mia !== this.consulta) return;
    this.enVuelo = false;
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.error.set(null);
    this.datos.set(r.valor);
    if (this.total() > 0) this.fijada.set(this.elegida());
    this.recordar(r.valor);
  }

  private recordar(d: DatosDeTablero): void {
    const tarjetas = d.columnas.flatMap((c) => c.tarjetas);
    this.tecnicos.update((antes) =>
      unir(
        antes,
        tarjetas.flatMap((t) => t.tecnico ?? []),
      ),
    );
    this.bahias.update((antes) =>
      unir(
        antes,
        tarjetas.flatMap((t) => t.bahia ?? []),
      ),
    );
  }

  /** Lo leído con otros filtros no se enseña como si fuera de los nuevos. */
  private filtrar(): void {
    this.datos.set(null);
    this.fijada.set('');
    this.error.set(null);
    void this.cargar();
  }

  protected elegirTecnico(v: string | null): void {
    if ((v ?? '') === this.tecnicoId()) return;
    this.tecnicoId.set(v ?? '');
    this.filtrar();
  }

  protected elegirBahia(v: string | null): void {
    if ((v ?? '') === this.bahiaId()) return;
    this.bahiaId.set(v ?? '');
    this.filtrar();
  }

  protected elegirRetrasadas(e: Event): void {
    this.soloRetrasadas.set((e.target as HTMLInputElement).checked);
    this.filtrar();
  }

  protected quitarFiltros(): void {
    this.tecnicoId.set('');
    this.bahiaId.set('');
    this.soloRetrasadas.set(false);
    this.filtrar();
  }

  protected elegirColumna(e: Event): void {
    this.columna.set((e.target as HTMLSelectElement).value);
  }
}

function unir<T extends Referencia>(antes: readonly T[], nuevos: readonly T[]): readonly T[] {
  const mapa = new Map(antes.map((x) => [x.id, x]));
  for (const n of nuevos) mapa.set(n.id, n);
  return [...mapa.values()].sort((a, b) => a.nombre.localeCompare(b.nombre, 'es'));
}
