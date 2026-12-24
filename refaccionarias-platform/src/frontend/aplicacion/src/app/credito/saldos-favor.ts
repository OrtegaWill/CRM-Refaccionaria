import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { FinanzasServicio } from '@nucleo/finanzas';
import type { ListaDeSaldosFavor, SaldoFavor } from '@nucleo/finanzas';
import { mostrarFecha } from '../ter-cat/comun';
import { ColumnaTabla, Segmentado } from '@ui/pesados';
import { SelectorTercero } from '../compras/selector-tercero';
import { ListaInv } from '../inventarios/lista-inv';
import { ResumenVigente } from '../inventarios/lista-inv-resumen';
import { MARCA_DE_SALDO_INICIAL, ORIGEN_SALDO_INICIAL, importeFin } from './comun-fin';
import { PERMISOS_FIN } from './permisos';

type Vista = 'con' | 'todos';
const VISTAS = [
  { valor: 'con' as Vista, etiqueta: 'Con saldo' },
  { valor: 'todos' as Vista, etiqueta: 'Todos' },
];

/**
 * Saldos a favor de un cliente (IT-038; SPEC-FIN-001 §5.1, FR-FIN-012). Nacen de una devolución con saldo a favor, de un
 * excedente de abono o de la cancelación de una venta a crédito; **no hay ruta de escritura**: se aplican a una venta nueva
 * desde la venta. El total lo calcula el servidor. El cliente es obligatorio.
 */
@Component({
  selector: 'app-saldos-favor',
  imports: [ListaInv, Segmentado, SelectorTercero],
  template: `
    <app-lista-inv
      titulo="Saldos a favor"
      etiquetaTabla="Saldos a favor"
      [columnas]="columnas"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para ver saldos a favor"
      [revision]="revision()"
      [habilitada]="!!clienteId()"
      mensajeSinFiltro="Elige al cliente para ver sus saldos a favor."
      tituloVacio="El cliente no tiene saldos a favor"
      descripcionVacio="Un saldo a favor se usa en una venta nueva; no caduca ni se devuelve en dinero."
      elementos="saldos"
    >
      <div filtros class="herramientas">
        <app-selector-tercero
          combo
          todos="Todos los clientes"
          etiqueta="Cliente"
          rol="cliente"
          [(valor)]="clienteId"
        />
        <ui-segmentado etiqueta="Qué ver" [opciones]="vistas" [(valor)]="vistaElegida" />
      </div>
      @if (total.dato() !== null) {
        <p class="texto" data-saldo-total>
          Saldo a favor total: <strong>{{ importe(total.dato() ?? 0) }}</strong>
        </p>
      }
    </app-lista-inv>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SaldosFavor {
  private readonly api = inject(FinanzasServicio);
  private readonly sesion = inject(SesionServicio);

  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_FIN.abono),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly vistas = VISTAS;
  protected readonly clienteId = signal<string | null>(null);
  protected readonly vistaElegida = signal<Vista | null>('con');
  protected readonly revision = computed(
    () => `${this.clienteId() ?? ''}|${this.vistaElegida() ?? ''}`,
  );
  protected readonly total = new ResumenVigente<number>(() => this.revision());
  protected importe = importeFin;

  protected readonly columnas: ColumnaTabla<SaldoFavor>[] = [
    {
      clave: 'origen',
      encabezado: 'Origen',
      peso: 2,
      valor: (s) => origenDeSaldo(s),
    },
    { clave: 'creado', encabezado: 'Desde', valor: (s) => mostrarFecha(s.creadoEn) },
    { clave: 'importe', encabezado: 'Importe', tipo: 'cifra', valor: (s) => importeFin(s.importe) },
    {
      clave: 'aplicado',
      encabezado: 'Aplicado',
      tipo: 'cifra',
      valor: (s) => importeFin(s.aplicado),
    },
    { clave: 'saldo', encabezado: 'Saldo', tipo: 'cifra', valor: (s) => importeFin(s.saldo) },
    {
      clave: 'estado',
      encabezado: 'Estado',
      valor: (s) => (s.estado === 'vigente' ? 'Vigente' : 'Agotado'),
    },
  ];
  protected readonly claveFila = (s: SaldoFavor) => s.id;
  protected readonly consulta = async (p: { pagina: number; tamano: number }) => {
    const id = this.clienteId();
    if (!id)
      return { ok: true as const, valor: { datos: [], pagina: 1, tamano: p.tamano, total: 0 } };
    return this.total.pedir(
      () =>
        this.api.listarSaldosFavor({
          ...p,
          terceroId: id,
          conSaldo: this.vistaElegida() === 'con' ? true : null,
        }),
      (v) => (v as ListaDeSaldosFavor).saldoTotal,
    );
  };
}

/** Un saldo a favor inicial lleva su marca y la referencia del sistema anterior (SPEC-FIN-001 §14.4). */
function origenDeSaldo(s: SaldoFavor): string {
  if (s.origen.tipo !== ORIGEN_SALDO_INICIAL) return ORIGENES[s.origen.tipo] ?? s.origen.tipo;
  const r = s.referenciaAnterior;
  return r ? `${MARCA_DE_SALDO_INICIAL} · ${r}` : MARCA_DE_SALDO_INICIAL;
}

/** Cómo se dice de dónde viene un saldo; un origen que otro módulo agregue se muestra tal cual, sin inventarle nombre. */
const ORIGENES: Readonly<Record<string, string>> = {
  'ven.devolucion': 'Devolución de una venta',
  'fin.abono': 'Sobrante de un abono',
  'fin.documento_cobrar': 'Cancelación de una venta a crédito',
};
