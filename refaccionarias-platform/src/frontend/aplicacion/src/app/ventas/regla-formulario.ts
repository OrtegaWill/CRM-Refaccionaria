import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { esIgual } from '@nucleo/comun/decimal';
import { leerPorcentaje } from '@nucleo/comun/importe';
import { leerDecimal } from '@nucleo/comun/decimal';
import { CatalogoServicio } from '@nucleo/catalogo';
import type { Clasificacion, Concepto } from '@nucleo/catalogo';
import { IntentoLogico } from '@nucleo/idempotencia/idempotencia';
import { VentasServicio } from '@nucleo/ventas';
import type {
  CambioDeRegla,
  DatosDeReglaNueva,
  ErrorDeApi,
  ReglaDeDescuento,
  TipoDeRegla,
} from '@nucleo/ventas';
import { Aviso, Boton, Campo, DATOS_SUPERPOSICION, RefSuperposicion } from '@ui';
import { Busqueda, Segmentado, Selector } from '@ui/pesados';
import type { OpcionSelector } from '@ui/pesados';
import { esFecha } from '../inventarios/comun-inv';
import { guardarCierreDelPanel } from '../inventarios/captura-sesion';
import { mostrarFecha } from '../ter-cat/comun';

/** La vigencia se captura por día del equipo y viaja como instante (SPEC-VEN-001 §5, DEC-218): el día completo. */
const diaDelEquipo = (instante: string | null | undefined) => mostrarFecha(instante).slice(0, 10);

function instanteDelDia(dia: string, ...hora: [number, number, number, number]): string {
  const [a, m, d] = dia.split('-').map(Number);
  return new Date(a, m - 1, d, ...hora).toISOString();
}
const inicioDelDia = (dia: string) => instanteDelDia(dia, 0, 0, 0, 0);
const finDelDia = (dia: string) => instanteDelDia(dia, 23, 59, 59, 999);

export interface DatosDeReglaFormulario {
  readonly regla?: ReglaDeDescuento;
}

const TIPOS: readonly { valor: TipoDeRegla; etiqueta: string }[] = [
  { valor: 'producto', etiqueta: 'Por producto' },
  { valor: 'categoria', etiqueta: 'Por categoría' },
  { valor: 'volumen', etiqueta: 'Por volumen' },
  { valor: 'promocion', etiqueta: 'Promoción' },
];

/**
 * Alta y cambio de una regla de descuento (SPEC-VEN-001 §6.1, «Reglas de descuento»; `cat.precio.administrar`). Entre los
 * candidatos de una línea gana el de mayor porcentaje y nunca se suman (BR-VEN-004). Una regla no se borra: se desactiva. El
 * `PUT` manda solo lo que cambió y `version`; un 409 de versión recarga y explica. Los porcentajes de cada tipo los da el negocio.
 */
@Component({
  selector: 'app-regla-formulario',
  imports: [Aviso, Boton, Busqueda, Campo, Segmentado, Selector],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-regla>{{ e.mensaje }}</ui-aviso>
      }
      @if (!regla) {
        <ui-segmentado
          etiqueta="Tipo de regla"
          [opciones]="tipos"
          [valor]="tipo()"
          (valorChange)="cambiarTipo($event)"
        />
      }
      <ui-campo etiqueta="Nombre" [(valor)]="nombre" [error]="errores()['nombre'] ?? null" />
      @if (tipo() === 'producto') {
        <div class="formulario" data-producto>
          @if (concepto(); as c) {
            <p class="texto">
              Producto: <strong>{{ c.codigo }} · {{ c.nombre }}</strong>
            </p>
          }
          <ui-busqueda
            etiqueta="Buscar producto"
            marcador="Código o nombre"
            [(valor)]="textoProducto"
            (buscar)="buscarProducto($event)"
            (accion)="buscarProducto($event)"
          />
          @if (productos().length > 0) {
            <ul class="lista" data-productos>
              @for (p of productos(); track p.id) {
                <li>
                  <span>{{ p.codigo }} · {{ p.nombre }}</span>
                  <button
                    uiBoton
                    type="button"
                    [attr.aria-label]="'Elegir ' + p.nombre"
                    (click)="elegirProducto(p)"
                  >
                    Elegir
                  </button>
                </li>
              }
            </ul>
          }
          @if (errores()['concepto']; as e) {
            <p class="error-campo" role="alert">{{ e }}</p>
          }
        </div>
      }
      @if (tipo() === 'categoria') {
        <ui-selector
          etiqueta="Categoría"
          marcador="Elige una categoría"
          [opciones]="categorias()"
          [error]="errores()['categoria'] ?? null"
          [(valor)]="categoriaId"
        />
      }
      @if (tipo() === 'volumen') {
        <ui-campo
          etiqueta="Cantidad mínima"
          [(valor)]="cantidadMinima"
          [error]="errores()['cantidadMinima'] ?? null"
        />
      }
      <ui-campo
        etiqueta="Porcentaje (%)"
        [(valor)]="porcentaje"
        [error]="errores()['porcentaje'] ?? null"
      />
      <ui-campo
        etiqueta="Vigente desde (AAAA-MM-DD)"
        [(valor)]="desde"
        [error]="errores()['desde'] ?? null"
      />
      <ui-campo
        etiqueta="Vigente hasta (AAAA-MM-DD, vacío: sin fin)"
        [(valor)]="hasta"
        [error]="errores()['hasta'] ?? null"
      />
      @if (regla) {
        <label class="casilla-fila">
          <input
            class="casilla"
            type="checkbox"
            data-activa
            [checked]="activa()"
            (change)="activa.set($any($event.target).checked)"
          />
          Activa
        </label>
      }
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.intentarCerrar()">
          Cancelar
        </button>
        <button
          uiBoton
          type="submit"
          variante="primario"
          data-guardar-regla
          [disabled]="guardando()"
        >
          Guardar
        </button>
      </div>
    </form>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ReglaFormulario {
  private readonly datos =
    (inject(DATOS_SUPERPOSICION) as DatosDeReglaFormulario | undefined) ?? {};
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly api = inject(VentasServicio);
  private readonly catalogo = inject(CatalogoServicio);
  protected readonly regla = this.datos.regla;
  protected readonly tipos = TIPOS;

  protected readonly tipo = signal<TipoDeRegla>(this.regla?.tipo ?? 'promocion');
  protected readonly nombre = signal(this.regla?.nombre ?? '');
  protected readonly porcentaje = signal(this.regla ? String(this.regla.porcentaje) : '');
  protected readonly desde = signal(diaDelEquipo(this.regla?.vigenteDesde));
  protected readonly hasta = signal(diaDelEquipo(this.regla?.vigenteHasta));
  protected readonly cantidadMinima = signal(
    this.regla?.cantidadMinima != null ? String(this.regla.cantidadMinima) : '',
  );
  protected readonly categoriaId = signal<string | null>(this.regla?.categoriaId ?? null);
  protected readonly activa = signal(this.regla?.activa ?? true);
  protected readonly concepto = signal<{ id: string; codigo: string; nombre: string } | null>(
    this.regla?.conceptoId
      ? { id: this.regla.conceptoId, codigo: '', nombre: this.regla.conceptoId }
      : null,
  );
  protected readonly textoProducto = signal('');
  protected readonly productos = signal<readonly Concepto[]>([]);
  protected readonly categorias = signal<readonly OpcionSelector[]>([]);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly errores = signal<Readonly<Record<string, string>>>({});
  protected readonly guardando = signal(false);
  private readonly intento = new IntentoLogico();
  /** Solo la respuesta de la búsqueda más reciente se muestra (como en la venta de mostrador). */
  private numeroDeBusqueda = 0;

  constructor() {
    guardarCierreDelPanel(
      this.ref,
      () => !this.regla && (this.nombre().trim() !== '' || this.porcentaje() !== ''),
    );
    void this.cargarCategorias();
  }

  private async cargarCategorias(): Promise<void> {
    const r = await this.catalogo.listarClasificacion('categorias', {
      pagina: 1,
      tamano: 200,
      activo: true,
    });
    if (r.ok)
      this.categorias.set(
        r.valor.datos.map((c: Clasificacion) => ({ valor: c.id, etiqueta: c.nombre })),
      );
  }

  protected cambiarTipo(t: TipoDeRegla | null): void {
    if (t) this.tipo.set(t);
  }

  protected async buscarProducto(q: string): Promise<void> {
    const mio = ++this.numeroDeBusqueda;
    if (!q.trim()) {
      this.productos.set([]);
      return;
    }
    const r = await this.catalogo.listarConceptos({ pagina: 1, tamano: 8, q, estado: 'activo' });
    if (mio !== this.numeroDeBusqueda) return;
    if (r.ok) this.productos.set(r.valor.datos);
  }

  protected elegirProducto(p: Concepto): void {
    this.numeroDeBusqueda++;
    this.concepto.set({ id: p.id, codigo: p.codigo, nombre: p.nombre });
    this.productos.set([]);
  }

  private validar(): Record<string, string> | null {
    const e: Record<string, string> = {};
    if (!this.nombre().trim()) e['nombre'] = 'Escribe el nombre de la regla.';
    if (leerPorcentaje(this.porcentaje()) === null)
      e['porcentaje'] = 'Escribe un porcentaje mayor que 0 y hasta 100, con punto decimal.';
    if (!esFecha(this.desde())) e['desde'] = 'Escribe la fecha como AAAA-MM-DD.';
    if (this.hasta().trim() && !esFecha(this.hasta()))
      e['hasta'] = 'Escribe la fecha como AAAA-MM-DD.';
    else if (this.hasta().trim() && esFecha(this.desde()) && this.hasta() < this.desde())
      e['hasta'] = 'La fecha final no puede ser anterior a la inicial.';
    if (this.tipo() === 'producto' && !this.concepto()) e['concepto'] = 'Elige el producto.';
    if (this.tipo() === 'categoria' && !this.categoriaId()) e['categoria'] = 'Elige la categoría.';
    if (this.tipo() === 'volumen') {
      const n = leerDecimal(this.cantidadMinima());
      if (n === null || n <= 0)
        e['cantidadMinima'] = 'Escribe la cantidad mínima, mayor que cero, con punto decimal.';
    }
    return Object.keys(e).length ? e : null;
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    const e = this.validar();
    this.errores.set(e ?? {});
    if (e || this.guardando()) return;
    this.guardando.set(true);
    this.error.set(null);
    const porcentaje = leerPorcentaje(this.porcentaje()) as number;
    const hasta = this.hasta().trim();
    const r = this.regla
      ? await this.editar(this.regla, porcentaje, hasta)
      : await this.crear(porcentaje, hasta);
    this.guardando.set(false);
    if (r.ok) this.ref.cerrar(true);
    else this.error.set(r.error);
  }

  private crear(porcentaje: number, hasta: string) {
    const t = this.tipo();
    const cuerpo: DatosDeReglaNueva = {
      tipo: t,
      nombre: this.nombre().trim(),
      ...(t === 'producto' && this.concepto()
        ? { conceptoId: (this.concepto() as { id: string }).id }
        : {}),
      ...(t === 'categoria' && this.categoriaId()
        ? { categoriaId: this.categoriaId() as string }
        : {}),
      ...(t === 'volumen' ? { cantidadMinima: leerDecimal(this.cantidadMinima()) as number } : {}),
      porcentaje,
      vigenteDesde: inicioDelDia(this.desde().trim()),
      ...(hasta ? { vigenteHasta: finDelDia(hasta) } : {}),
    };
    return this.intento.ejecutar(cuerpo, (k) => this.api.crearRegla(cuerpo, k));
  }

  /** Solo lo que cambió, y `version`. Un 409 de versión se dice con su texto y se cierra el panel para releer. */
  private async editar(r: ReglaDeDescuento, porcentaje: number, hasta: string) {
    const c: Record<string, unknown> = {};
    if (this.nombre().trim() !== r.nombre) c['nombre'] = this.nombre().trim();
    if (!esIgual(porcentaje, r.porcentaje)) c['porcentaje'] = porcentaje;
    if (this.desde().trim() !== diaDelEquipo(r.vigenteDesde))
      c['vigenteDesde'] = inicioDelDia(this.desde().trim());
    if (hasta !== diaDelEquipo(r.vigenteHasta)) c['vigenteHasta'] = hasta ? finDelDia(hasta) : null;
    if (this.activa() !== r.activa) c['activa'] = this.activa();
    if (r.tipo === 'volumen') {
      const n = leerDecimal(this.cantidadMinima()) as number;
      if (r.cantidadMinima == null || !esIgual(n, r.cantidadMinima)) c['cantidadMinima'] = n;
    }
    if (r.tipo === 'producto' && this.concepto() && this.concepto()?.id !== r.conceptoId)
      c['conceptoId'] = this.concepto()?.id;
    if (r.tipo === 'categoria' && this.categoriaId() && this.categoriaId() !== r.categoriaId)
      c['categoriaId'] = this.categoriaId();
    const cuerpo = { ...c, version: r.version } as CambioDeRegla;
    return this.intento.ejecutar(cuerpo, (k) => this.api.editarRegla(r.id, cuerpo, k));
  }
}
