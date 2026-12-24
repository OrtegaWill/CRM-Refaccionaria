import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { InventariosServicio } from '@nucleo/inventarios';
import type { ErrorDeApi, Movimiento, Saldo } from '@nucleo/inventarios';
import { Aviso, Boton, DATOS_SUPERPOSICION, RefSuperposicion } from '@ui';
import { OpcionSelector, Selector } from '@ui/pesados';
import { CampoFecha, validarPeriodo } from '../administracion/compartido/campo-fecha';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import { aFechaIso, mostrarFecha } from '../ter-cat/comun';
import {
  TIPOS_PARA_FILTRAR,
  cantidad,
  costoUnitario,
  esFecha,
  etiquetaDeMovimiento,
  hoy,
  persona,
} from './comun-inv';
import { AlmacenesDeInv } from './almacenes.servicio';
import { PERMISOS_INV } from './permisos';

const TAMANO = 50;
const A_MEDIAS = 'Escribe una fecha real como AAAA-MM-DD o elígela en el calendario.';

/** «Hasta D» incluye todo el día D del equipo, al milisegundo que filtra el servidor (como DEC-218). */
function finDelDia(dia: string): string | undefined {
  const inicio = aFechaIso(dia);
  return inicio ? new Date(new Date(inicio).setHours(23, 59, 59, 999)).toISOString() : undefined;
}

/**
 * Kardex de un producto en un almacén (IT-030; SPEC-INV-001 §5.1, FR-INV-005): el libro de movimientos, del más antiguo
 * al más reciente (o al revés), con el saldo que dejó cada uno y su vínculo de compensación. Es solo lectura: un
 * movimiento no se edita ni se borra, se compensa (BR-INV-001). El costo unitario aparece solo con `cat.costo.consultar`.
 * El folio del documento de origen no viaja (INV no lee tablas ajenas): se muestra su tipo e identificador.
 */
@Component({
  selector: 'app-kardex',
  imports: [Aviso, Boton, CampoFecha, PiePaginacion, Selector],
  template: `
    <div class="formulario">
      <p class="texto" data-concepto>
        <strong>{{ datos.saldo.codigo }}</strong> · {{ datos.saldo.nombre }} ·
        {{ almacenes.nombre(datos.saldo.almacenId) }}
      </p>
      <form
        class="herramientas"
        novalidate
        (submit)="aplicar($event)"
        aria-label="Filtros del kardex"
      >
        <app-campo-fecha etiqueta="Desde (AAAA-MM-DD)" [(valor)]="desde" [error]="errorDesde()" />
        <app-campo-fecha etiqueta="Hasta (AAAA-MM-DD)" [(valor)]="hasta" [error]="errorHasta()" />
        <ui-selector etiqueta="Tipo" marcador="Todos" [opciones]="tipos" [(valor)]="tipo" />
        <label class="casilla-fila">
          <input
            class="casilla"
            type="checkbox"
            data-reciente-primero
            [checked]="recientePrimero()"
            (change)="recientePrimero.set($any($event.target).checked)"
          />
          Más recientes primero
        </label>
        <button uiBoton type="submit" data-aplicar>Aplicar</button>
      </form>
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          <button uiBoton type="button" (click)="cargar()">Reintentar</button>
        </ui-aviso>
      } @else if (cargando()) {
        <p class="texto" role="status">Cargando movimientos…</p>
      } @else if (movimientos().length === 0) {
        <p class="texto" data-vacio>Este producto todavía no tiene movimientos en el almacén.</p>
      } @else {
        <div class="tabla-desplazable">
          <table class="tabla-simple" aria-label="Movimientos" data-kardex>
            <thead>
              <tr>
                <th scope="col">Fecha</th>
                <th scope="col">Tipo</th>
                <th scope="col" class="cifra">Entrada</th>
                <th scope="col" class="cifra">Salida</th>
                @if (puedeCosto()) {
                  <th scope="col" class="cifra">Costo unitario</th>
                }
                <th scope="col" class="cifra">Existencia</th>
                <th scope="col">Origen</th>
                <th scope="col">Usuario</th>
              </tr>
            </thead>
            <tbody>
              @for (m of movimientos(); track m.id) {
                <tr data-movimiento>
                  <td>{{ fecha(m.creadoEn) }}</td>
                  <td>
                    {{ etiqueta(m.tipo) }}
                    @if (m.compensaAId) {
                      <span class="ayuda" data-compensa>Compensa otro movimiento</span>
                    }
                    @if (m.compensadoPorId) {
                      <span class="ayuda" data-compensado>Compensado</span>
                    }
                  </td>
                  <td class="cifra">{{ m.sentido === 1 ? cant(m.cantidad) : '' }}</td>
                  <td class="cifra">{{ m.sentido === -1 ? cant(m.cantidad) : '' }}</td>
                  @if (puedeCosto()) {
                    <td class="cifra">{{ costo(m.costoUnitario) }}</td>
                  }
                  <td class="cifra">{{ cant(m.existenciaResultante) }}</td>
                  <td>
                    <code>{{ m.origen.tipo }}</code>
                  </td>
                  <td>{{ nombre(m.usuario) }}</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
        <app-pie-paginacion
          [pagina]="pagina()"
          [total]="total()"
          [tamano]="tamano"
          [cargando]="cargando()"
          elementos="movimientos"
          (ir)="irA($event)"
        />
      }
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(undefined)">
          Cerrar
        </button>
      </div>
    </div>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Kardex {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  protected readonly almacenes = inject(AlmacenesDeInv);
  protected readonly ref = inject<RefSuperposicion<void>>(RefSuperposicion);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as { saldo: Saldo };

  protected readonly tamano = TAMANO;
  protected readonly puedeCosto = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.costo),
  );
  protected readonly tipos: OpcionSelector[] = [
    { valor: '', etiqueta: 'Todos' },
    ...TIPOS_PARA_FILTRAR.map((t) => ({ valor: t, etiqueta: etiquetaDeMovimiento(t) })),
  ];

  protected readonly desde = signal('');
  protected readonly hasta = signal('');
  protected readonly tipo = signal<string | null>('');
  protected readonly recientePrimero = signal(false);
  /** Diseño 2026-12: cada fecha real, «Hasta» no antes de «Desde» y ninguna después de hoy; se marca al escribir. */
  private readonly fechas = computed(() => validarPeriodo(this.desde(), this.hasta(), hoy()));
  /** Al pulsar «Aplicar» también se marca una fecha a medias, que mientras se escribe no se marca. */
  private readonly aplicado = signal(false);
  private readonly aMedias = (t: string) =>
    this.aplicado() && !!t.trim() && !esFecha(t) ? A_MEDIAS : null;
  protected readonly errorDesde = computed(() => this.fechas().desde ?? this.aMedias(this.desde()));
  protected readonly errorHasta = computed(() => this.fechas().hasta ?? this.aMedias(this.hasta()));

  protected readonly movimientos = signal<readonly Movimiento[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  private consulta = 0;

  protected fecha = mostrarFecha;
  protected cant = cantidad;
  protected costo = costoUnitario;
  protected etiqueta = etiquetaDeMovimiento;
  protected nombre = persona;

  constructor() {
    void this.almacenes.asegurar();
    void this.cargar();
  }

  protected aplicar(evento: Event): void {
    evento.preventDefault();
    this.aplicado.set(true);
    if (!this.fechas().valido) return;
    this.pagina.set(1);
    void this.cargar();
  }

  protected irA(p: number): void {
    if (p < 1 || p === this.pagina()) return;
    this.pagina.set(p);
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const hasta = this.hasta().trim();
    const r = await this.api.listarMovimientos({
      pagina: this.pagina(),
      tamano: TAMANO,
      conceptoId: this.datos.saldo.conceptoId,
      almacenId: this.datos.saldo.almacenId,
      desde: this.desde().trim() ? (aFechaIso(this.desde().trim()) ?? undefined) : undefined,
      hasta: hasta ? finDelDia(hasta) : undefined,
      tipo: this.tipo() || undefined,
      orden: this.recientePrimero() ? '-creadoEn' : undefined,
    });
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (r.ok) {
      this.movimientos.set(r.valor.datos);
      this.total.set(r.valor.total);
    } else {
      this.movimientos.set([]);
      this.error.set(r.error);
    }
  }
}
