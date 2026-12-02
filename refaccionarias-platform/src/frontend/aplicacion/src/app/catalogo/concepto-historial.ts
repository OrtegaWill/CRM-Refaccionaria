import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import type { ErrorDeApi, RenglonDeHistorialDeConcepto } from '@nucleo/catalogo';
import { CatalogoServicio } from '@nucleo/catalogo';
import { Aviso, Boton, DATOS_SUPERPOSICION } from '@ui';
import { mostrarFecha } from '../ter-cat/comun';
import { PERMISOS_CAT } from '../ter-cat/permisos';

/** Nombre en palabras de cada campo que el servidor registra en la bitácora del concepto. */
const CAMPOS: Readonly<Record<string, string>> = {
  nombre: 'Nombre',
  descripcion: 'Descripción',
  categoriaId: 'Categoría',
  marcaId: 'Marca',
  unidadMedidaId: 'Unidad de medida',
  sustitutoId: 'Sustituto',
  impuestoIds: 'Impuestos',
  manejaExistencias: 'Maneja existencias',
  costoReferencia: 'Costo de referencia',
  estado: 'Estado',
  importe: 'Importe',
  tipo: 'Tipo',
  codigo: 'Código interno',
  codigos: 'Códigos',
  servicio: 'Servicio',
  vigenteDesde: 'Vigente desde',
  vigenteHasta: 'Vigente hasta',
  impuestoIncluido: 'Impuesto incluido',
};
/** Lo que se dice de un campo que el servidor registra y esta lista aún no nombra: nunca su nombre interno. */
const CAMPO_DESCONOCIDO = 'Otro dato';
const TIPOS_DE_CODIGO: Readonly<Record<string, string>> = {
  barras: 'Código de barras',
  secundario: 'Código secundario',
};
const VALORES: Readonly<Record<string, string>> = {
  true: 'Sí',
  false: 'No',
  producto: 'Producto',
  servicio: 'Servicio',
  concepto: 'Concepto',
  activo: 'Activo',
  descontinuado: 'Descontinuado',
  sustituido: 'Sustituido',
  inactivo: 'Inactivo',
};
const FECHA_ISO = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}/;
const ES_ID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/**
 * Historial de un concepto (FR-CAT-014): cambios del concepto, del costo y de los precios, del más reciente al
 * más antiguo. Los renglones de costo solo llegan con `cat.costo.consultar`: aquí no se filtra nada. Muestra
 * nombres, nunca identificadores (IT-029): la categoría, la marca, la unidad, el impuesto o la lista de precios se
 * buscan en sus catálogos.
 */
@Component({
  selector: 'app-concepto-historial',
  imports: [Aviso, Boton],
  template: `
    @if (error(); as e) {
      <ui-aviso tono="peligro" data-error>
        {{ e.mensaje }}
        <button uiBoton type="button" (click)="cargar()">Reintentar</button>
      </ui-aviso>
    }
    @if (renglones().length === 0 && !error()) {
      <p class="texto" data-vacio>Todavía no hay cambios registrados.</p>
    }
    <ul class="lista" aria-label="Historial del concepto">
      @for (r of renglones(); track r.id) {
        <li>
          <span>
            <strong>{{ fecha(r.creadoEn) }}</strong> · {{ r.usuario.nombre }} · {{ campo(r) }}:
            {{ valor(r, r.valorAnterior) }} → {{ valor(r, r.valorNuevo) }}
            @if (r.listaPrecioId) {
              · en {{ nombre(r.listaPrecioId) }}
            }
            @if (r.motivo) {
              · {{ r.motivo }}
            }
          </span>
        </li>
      }
    </ul>
  `,
  styleUrl: '../administracion/compartido/estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ConceptoHistorial {
  private readonly api = inject(CatalogoServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly conceptoId = inject(DATOS_SUPERPOSICION) as string;
  protected readonly renglones = signal<readonly RenglonDeHistorialDeConcepto[]>([]);
  protected readonly error = signal<ErrorDeApi | null>(null);
  /** Identificador → nombre de lo que el historial menciona. */
  private readonly nombres = signal<ReadonlyMap<string, string>>(new Map());
  protected fecha = mostrarFecha;

  constructor() {
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    this.error.set(null);
    const r = await this.api.historialDeConcepto(this.conceptoId, { pagina: 1, tamano: 50 });
    if (r.ok) {
      this.renglones.set(r.valor.datos);
      void this.leerNombres();
    } else this.error.set(r.error);
  }

  /** Lee los catálogos que dan nombre a los identificadores; lo que no se pueda leer se dice con palabras. */
  private async leerNombres(): Promise<void> {
    const p = { pagina: 1, tamano: 200 };
    const puedePrecios = tienePermiso(this.sesion.permisos(), PERMISOS_CAT.consultarPrecios);
    const [c, m, u, i, l] = await Promise.all([
      this.api.listarClasificacion('categorias', p),
      this.api.listarClasificacion('marcas', p),
      this.api.listarClasificacion('unidades', p),
      this.api.listarImpuestos(p),
      puedePrecios ? this.api.listarListas(p) : Promise.resolve(null),
    ]);
    const mapa = new Map<string, string>();
    for (const r of [c, m, u, i, l]) {
      if (r?.ok) for (const x of r.valor.datos) mapa.set(x.id, x.nombre);
    }
    this.nombres.set(mapa);
  }

  protected nombre(id: string): string {
    return this.nombres().get(id) ?? 'otro registro';
  }

  protected campo(r: RenglonDeHistorialDeConcepto): string {
    return CAMPOS[r.campo] ?? CAMPO_DESCONOCIDO;
  }

  /** El valor tal como se lee: los identificadores (uno o varios) por su nombre; lo vacío, con guion. */
  protected valor(r: RenglonDeHistorialDeConcepto, v: string | null): string {
    if (v === null || v === '') return '—';
    if (r.campo === 'codigos') return this.codigos(v);
    if (r.campo === 'servicio') return this.servicio(v);
    if (FECHA_ISO.test(v)) return mostrarFecha(v);
    if (VALORES[v] !== undefined) return VALORES[v];
    const ids = v.match(/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}/gi);
    if (!ids) return v;
    if (ES_ID.test(v.trim())) return this.nombre(v.trim());
    return ids.map((id) => this.nombre(id)).join(', ');
  }

  /** `barras:111;secundario:222` → «Código de barras 111, Código secundario 222». */
  private codigos(v: string): string {
    return v
      .split(';')
      .filter(Boolean)
      .map((x) => {
        const [tipo, ...resto] = x.split(':');
        return `${TIPOS_DE_CODIGO[tipo] ?? 'Código'} ${resto.join(':')}`;
      })
      .join(', ');
  }

  /** `100|30` (precio mínimo y duración en minutos) → «precio mínimo 100, 30 min». */
  private servicio(v: string): string {
    const [precio, duracion] = v.split('|');
    const partes = [
      precio ? `precio mínimo ${precio}` : '',
      duracion ? `${duracion} min` : '',
    ].filter(Boolean);
    return partes.length ? partes.join(', ') : '—';
  }
}
