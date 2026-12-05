import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { ComprasServicio } from '@nucleo/compras';
import type { CostoHistorial } from '@nucleo/compras';
import { Campo } from '@ui';
import { ColumnaTabla } from '@ui/pesados';
import { SelectorConcepto } from '../catalogo/selector-concepto';
import { costoUnitario, esFecha } from '../inventarios/comun-inv';
import { ListaInv } from '../inventarios/lista-inv';
import { aFechaIso, mostrarFecha } from '../ter-cat/comun';
import { PERMISOS_COM } from './permisos';
import { SelectorTercero } from './selector-tercero';

/** «Desde D» y «Hasta D» son días completos del equipo, al milisegundo que filtra el servidor (como el kardex, DEC-218). */
function finDelDia(dia: string): string | null {
  const inicio = aFechaIso(dia);
  return inicio ? new Date(new Date(inicio).setHours(23, 59, 59, 999)).toISOString() : null;
}

/**
 * Historial de costo por proveedor (IT-038; SPEC-COM-001 §5.1, FR-COM-010). Cada recepción deja una fila por línea, de lo más
 * reciente a lo más antiguo; una corrección la marca sin borrarla. Es costo: sin `cat.costo.consultar` la pantalla no se
 * ofrece, no pide nada y dice por qué.
 */
@Component({
  selector: 'app-costos-historial',
  imports: [Campo, ListaInv, SelectorConcepto, SelectorTercero],
  template: `
    <app-lista-inv
      titulo="Historial de costos"
      etiquetaTabla="Historial de costos"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para consultar costos"
      [revision]="revision()"
      [habilitada]="fechasValidas()"
      mensajeSinFiltro="Escribe las fechas como AAAA-MM-DD."
      tituloVacio="No hay costos con ese filtro"
      descripcionVacio="Cada recepción registra el costo al que entró cada producto, por proveedor."
      varianteVacio="sin-resultados"
      elementos="costos"
    >
      <div filtros class="herramientas">
        <app-selector-tercero etiqueta="Proveedor" rol="proveedor" [(valor)]="proveedorId" />
        <app-selector-concepto etiqueta="Producto" [(valor)]="conceptoId" />
        <ui-campo etiqueta="Desde (AAAA-MM-DD)" [(valor)]="desde" />
        <ui-campo etiqueta="Hasta (AAAA-MM-DD)" [(valor)]="hasta" />
      </div>
    </app-lista-inv>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CostosHistorial {
  private readonly api = inject(ComprasServicio);
  private readonly sesion = inject(SesionServicio);

  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_COM.costo),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly proveedorId = signal<string | null>(null);
  protected readonly conceptoId = signal<string | null>(null);
  protected readonly desde = signal('');
  protected readonly hasta = signal('');
  protected readonly fechasValidas = computed(
    () =>
      (!this.desde().trim() || esFecha(this.desde())) &&
      (!this.hasta().trim() || esFecha(this.hasta())),
  );
  protected readonly revision = computed(
    () =>
      `${this.proveedorId() ?? ''}|${this.conceptoId() ?? ''}|${this.desde().trim()}|${this.hasta().trim()}`,
  );

  protected readonly columnas = computed<ColumnaTabla<CostoHistorial>[]>(() => [
    { clave: 'fecha', encabezado: 'Fecha', valor: (c) => mostrarFecha(c.fecha) },
    { clave: 'proveedor', encabezado: 'Proveedor', peso: 2, valor: (c) => c.proveedor.nombre },
    {
      clave: 'producto',
      encabezado: 'Producto',
      peso: 3,
      valor: (c) => `${c.codigo} · ${c.nombre}`,
    },
    {
      clave: 'costo',
      encabezado: 'Costo unitario',
      tipo: 'cifra',
      valor: (c) => costoUnitario(c.costoUnitario),
    },
    { clave: 'recepcion', encabezado: 'Recepción', valor: (c) => c.recepcion?.folio ?? '' },
    { clave: 'corregido', encabezado: 'Corregido', valor: (c) => (c.corregido ? 'Sí' : '') },
  ]);
  protected readonly claveFila = (c: CostoHistorial) => c.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarCostos({
      ...p,
      proveedorId: this.proveedorId() || null,
      conceptoId: this.conceptoId() || null,
      desde: aFechaIso(this.desde()),
      hasta: finDelDia(this.hasta()),
    });
}
