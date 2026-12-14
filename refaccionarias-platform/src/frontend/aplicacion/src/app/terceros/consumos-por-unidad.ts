import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { formatearImporte } from '@nucleo/comun/importe';
import { TercerosServicio } from '@nucleo/terceros';
import type { Tercero, Unidad } from '@nucleo/terceros';
import { VentasServicio } from '@nucleo/ventas';
import type { ConsumoPorUnidad, TotalesDeConsumos } from '@nucleo/ventas';
import { Aviso, Campo } from '@ui';
import { Busqueda, OpcionSelector, Selector } from '@ui/pesados';
import { ListaInv } from '../inventarios/lista-inv';
import { esFecha } from '../inventarios/comun-inv';
import { PERMISO_CONSUMOS, PERMISOS_TER } from '../ter-cat/permisos';

/** Cuántas unidades del cliente se ofrecen en el selector; si tiene más, se dice. */
export const TAMANO_DE_UNIDADES = 50;
const TAMANO_DE_CLIENTES = 20;

const FORMATO_DE_FECHA = 'Escribe la fecha como AAAA-MM-DD.';
const HASTA_ANTES_DE_DESDE = 'No puede ser anterior a «Desde».';

const etiquetaDeUnidad = (u: { identificador: string; descripcion?: string | null }): string =>
  u.descripcion ? `${u.identificador} · ${u.descripcion}` : u.identificador;

/**
 * Consumos por unidad del cliente (IT-620; SPEC-VEN-004 §5, FR-VEN-017): los documentos confirmados que guardaron unidad,
 * por cliente, unidad opcional y días locales. Solo consulta. La unidad de cada fila es la copia del documento; el selector
 * ofrece las unidades actuales del cliente, también las dadas de baja (D2). Una unidad que cambió de dueño no sale en el
 * selector, pero sus documentos sí salen sin filtro de unidad (D3). Los totales son los del servidor, de todo el filtro.
 */
@Component({
  selector: 'app-consumos-por-unidad',
  imports: [Aviso, Busqueda, Campo, ListaInv, Selector],
  template: `
    <app-lista-inv
      titulo="Consumos por unidad"
      etiquetaTabla="Consumos por unidad"
      [columnas]="columnas"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para consultar las ventas"
      [revision]="revision()"
      [habilitada]="habilitada()"
      [mensajeSinFiltro]="faltante()"
      tituloVacio="No hay consumos con esos filtros"
      descripcionVacio="Solo salen los documentos confirmados que guardaron una unidad."
      elementos="documentos"
    >
      <div filtros class="herramientas" data-filtros-consumos>
        @if (puedeElegirCliente()) {
          <ui-busqueda
            etiqueta="Buscar cliente"
            marcador="Nombre, teléfono o identificador"
            (buscar)="buscarClientes($event)"
            (accion)="buscarClientes($event)"
          />
          <ui-selector
            etiqueta="Cliente"
            marcador="Busca y elige"
            [opciones]="opcionesDeCliente()"
            [valor]="clienteId()"
            (valorChange)="elegirCliente($event)"
          />
          @if (fallaDeClientes(); as f) {
            <p class="ayuda" role="alert" data-error-clientes>{{ f }}</p>
          }
        } @else {
          <ui-aviso tono="advertencia" data-sin-permiso-clientes>
            Para elegir un cliente necesitas además el permiso {{ permisoDeClientes }}.
          </ui-aviso>
        }
        <ui-selector
          etiqueta="Unidad (opcional)"
          marcador="Todas las unidades"
          [opciones]="opcionesDeUnidad()"
          [valor]="unidadId() ?? ''"
          [deshabilitado]="!clienteId()"
          (valorChange)="unidadId.set($event || null)"
        />
        @if (fallaDeUnidades(); as f) {
          <p class="ayuda" role="alert" data-error-unidades>{{ f }}</p>
        }
        @if (hayMasUnidades()) {
          <p class="ayuda" data-mas-unidades>
            No se ofrecen todas las unidades del cliente; para las demás consulta todas.
          </p>
        }
        <ui-campo
          etiqueta="Desde (AAAA-MM-DD)"
          [valor]="desde()"
          [error]="errorDesde()"
          (valorChange)="desde.set($event)"
        />
        <ui-campo
          etiqueta="Hasta (AAAA-MM-DD)"
          [valor]="hasta()"
          [error]="errorHasta()"
          (valorChange)="hasta.set($event)"
        />
      </div>
      @if (habilitada() && totales(); as t) {
        <dl class="resumen" data-totales aria-live="polite">
          <dt>Documentos</dt>
          <dd data-total-documentos>{{ t.documentos }}</dd>
          <dt>Importe</dt>
          <dd data-total-importe>{{ importe(t.importe) }}</dd>
        </dl>
      }
    </app-lista-inv>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ConsumosPorUnidad {
  private readonly ventas = inject(VentasServicio);
  private readonly terceros = inject(TercerosServicio);
  private readonly sesion = inject(SesionServicio);

  protected readonly permisoDeClientes = PERMISOS_TER.consultar;
  protected readonly tamanoDeUnidades = TAMANO_DE_UNIDADES;
  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISO_CONSUMOS),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  /** D4: sin consultar terceros no hay cómo elegir cliente; se dice qué permiso falta. */
  protected readonly puedeElegirCliente = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_TER.consultar),
  );

  private readonly clientes = signal<readonly Tercero[]>([]);
  /** El cliente elegido se conserva aunque una búsqueda nueva ya no lo traiga. */
  private readonly clienteElegido = signal<Tercero | null>(null);
  protected readonly fallaDeClientes = signal<string | null>(null);
  protected readonly clienteId = signal<string | null>(null);

  private readonly unidades = signal<readonly Unidad[]>([]);
  private readonly totalDeUnidades = signal(0);
  protected readonly fallaDeUnidades = signal<string | null>(null);
  readonly unidadId = signal<string | null>(null);

  readonly desde = signal('');
  readonly hasta = signal('');
  protected readonly totales = signal<TotalesDeConsumos | null>(null);

  private numeroDeClientes = 0;
  private numeroDeUnidades = 0;
  private numeroDeConsulta = 0;

  protected readonly opcionesDeCliente = computed<OpcionSelector[]>(() => {
    const elegido = this.clienteElegido();
    const lista = this.clientes();
    const extra = elegido && !lista.some((t) => t.id === elegido.id) ? [elegido] : [];
    return [...extra, ...lista].map((t) => ({ valor: t.id, etiqueta: t.nombre }));
  });

  protected readonly opcionesDeUnidad = computed<OpcionSelector[]>(() => [
    { valor: '', etiqueta: 'Todas las unidades' },
    ...this.unidades().map((u) => ({
      valor: u.id,
      etiqueta:
        u.estado === 'activa' ? etiquetaDeUnidad(u) : `${etiquetaDeUnidad(u)} (dada de baja)`,
    })),
  ]);
  protected readonly hayMasUnidades = computed(
    () => this.totalDeUnidades() > this.unidades().length,
  );

  protected readonly errorDesde = computed(() =>
    this.desde().trim() && !esFecha(this.desde()) ? FORMATO_DE_FECHA : null,
  );
  protected readonly errorHasta = computed(() => {
    const h = this.hasta().trim();
    if (!h) return null;
    if (!esFecha(h)) return FORMATO_DE_FECHA;
    const d = this.desde().trim();
    // Con el formato AAAA-MM-DD el orden del texto es el de los días.
    return esFecha(d) && h < d ? HASTA_ANTES_DE_DESDE : null;
  });
  /** Cliente, desde y hasta son obligatorios, y `hasta` no va antes de `desde`: sin eso no se consulta. */
  readonly habilitada = computed(
    () =>
      this.clienteId() !== null &&
      esFecha(this.desde()) &&
      esFecha(this.hasta()) &&
      this.errorHasta() === null,
  );
  protected readonly faltante = computed(() => {
    if (this.clienteId() === null) return 'Elige un cliente para consultar sus consumos.';
    if (!esFecha(this.desde()) || !esFecha(this.hasta()))
      return 'Escribe las fechas «Desde» y «Hasta» como AAAA-MM-DD.';
    return 'La fecha «Hasta» no puede ser anterior a «Desde».';
  });
  protected readonly revision = computed(
    () => `${this.clienteId()}|${this.unidadId()}|${this.desde().trim()}|${this.hasta().trim()}`,
  );

  protected readonly columnas = [
    { clave: 'folio', encabezado: 'Folio', valor: (c: ConsumoPorUnidad) => c.folio },
    { clave: 'fecha', encabezado: 'Fecha', valor: (c: ConsumoPorUnidad) => c.fecha },
    {
      clave: 'unidad',
      encabezado: 'Unidad',
      peso: 2,
      valor: (c: ConsumoPorUnidad) => etiquetaDeUnidad(c.unidad),
    },
    cifra('total', 'Total', (c) => c.total),
    cifra('devuelto', 'Devuelto', (c) => c.importeDevuelto),
    cifra('importe', 'Importe', (c) => c.importe),
    cifra('saldo', 'Por pagar', (c) => c.saldoPorPagar),
    cifra('credito', 'Saldo a crédito', (c) => c.saldoACredito),
  ];
  protected readonly claveFila = (c: ConsumoPorUnidad) => c.documentoId;
  protected readonly importe = (n: number) => formatearImporte(n);

  /** Pide la página con los filtros vigentes; los totales solo los toma de la respuesta más reciente. */
  protected readonly consulta = async (p: { pagina: number; tamano: number }) => {
    const mia = ++this.numeroDeConsulta;
    const unidad = this.unidadId();
    const r = await this.ventas.consultarConsumosPorUnidad({
      ...p,
      clienteId: this.clienteId() as string,
      ...(unidad ? { unidadId: unidad } : {}),
      desde: this.desde().trim(),
      hasta: this.hasta().trim(),
    });
    if (mia === this.numeroDeConsulta) this.totales.set(r.ok ? r.valor.totales : null);
    return r;
  };

  constructor() {
    // Otros filtros: los totales anteriores ya no valen hasta que llegue la respuesta nueva.
    effect(() => {
      this.revision();
      untracked(() => this.totales.set(null));
    });
  }

  protected async buscarClientes(q: string): Promise<void> {
    const texto = q.trim();
    if (!texto) return;
    const mio = ++this.numeroDeClientes;
    const r = await this.terceros.listarTerceros({
      pagina: 1,
      tamano: TAMANO_DE_CLIENTES,
      q: texto,
      rol: 'cliente',
    });
    if (mio !== this.numeroDeClientes) return;
    if (r.ok) {
      this.fallaDeClientes.set(null);
      this.clientes.set(r.valor.datos);
    } else {
      this.fallaDeClientes.set(r.error.mensaje);
    }
  }

  /** Cambiar de cliente vacía la unidad, los resultados y los totales, y trae sus unidades. */
  protected elegirCliente(id: string | null): void {
    if (id === this.clienteId()) return;
    this.clienteElegido.set(this.clientes().find((t) => t.id === id) ?? null);
    this.clienteId.set(id);
    this.unidadId.set(null);
    this.unidades.set([]);
    this.totalDeUnidades.set(0);
    this.fallaDeUnidades.set(null);
    this.totales.set(null);
    void this.cargarUnidades(id);
  }

  /**
   * Todas las unidades del cliente, también las dadas de baja (D2). `GET /ter/unidades` sin estado solo trae las activas
   * (el servidor toma «activa» por omisión): se piden las activas y las dadas de baja por separado y se unen. Una
   * respuesta vieja no pisa a la nueva.
   */
  private async cargarUnidades(clienteId: string | null): Promise<void> {
    const mio = ++this.numeroDeUnidades;
    if (clienteId === null) return;
    const pedir = (estado: 'activa' | 'baja') =>
      this.terceros.listarUnidades({ pagina: 1, tamano: TAMANO_DE_UNIDADES, clienteId, estado });
    const [activas, bajas] = await Promise.all([pedir('activa'), pedir('baja')]);
    if (mio !== this.numeroDeUnidades) return;
    if (activas.ok && bajas.ok) {
      this.unidades.set([...activas.valor.datos, ...bajas.valor.datos]);
      this.totalDeUnidades.set(activas.valor.total + bajas.valor.total);
    } else {
      const e = !activas.ok ? activas.error : !bajas.ok ? bajas.error : null;
      this.fallaDeUnidades.set(`No se pudieron consultar las unidades. ${e?.mensaje ?? ''}`.trim());
    }
  }
}

function cifra(clave: string, encabezado: string, valor: (c: ConsumoPorUnidad) => number | null) {
  return {
    clave,
    encabezado,
    tipo: 'cifra' as const,
    // Un saldo nulo (sin crédito o sin FIN) se deja vacío: no es cero.
    valor: (c: ConsumoPorUnidad) => {
      const n = valor(c);
      return n === null ? '' : formatearImporte(n);
    },
  };
}
