import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { CatalogoServicio, type Concepto, type TipoDeConcepto } from '@nucleo/catalogo';
import { leerDecimal } from '@nucleo/comun/decimal';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { MENSAJE_COMA, leerPorcentaje, leerPrecio } from '@nucleo/comun/importe';
import { InventariosServicio, type Almacen } from '@nucleo/inventarios';
import { moduloAdmitido, tienePermiso } from '@nucleo/sesion/permisos';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { Aviso, Boton, Campo } from '@ui';
import { OpcionSegmentada, Segmentado } from '@ui/pesados';
import { PERMISOS_INV } from '../inventarios/permisos';
import { ActividadesServicio } from './actividades.servicio';
import type { Tecnico } from './actividades.tipos';
import { BusquedaPorVehiculo, type ParteElegida } from './busqueda-por-vehiculo';
import { GRAVEDAD_TEXTO } from './etiquetas';
import { PERMISOS_TAL } from './permisos';
import type { DatosDeLinea, Hallazgo, LineaDeOrden, TipoDeLinea } from './presupuesto.tipos';

export const LARGO_DE_DESCRIPCION_DE_LINEA = 200;
const TIPOS: OpcionSegmentada<TipoDeLinea>[] = [
  { valor: 'refaccion', etiqueta: 'Refacción' },
  { valor: 'manoObra', etiqueta: 'Mano de obra' },
  { valor: 'concepto', etiqueta: 'Concepto' },
];
const DE_CATALOGO: Readonly<Record<TipoDeLinea, TipoDeConcepto>> = {
  refaccion: 'producto',
  manoObra: 'servicio',
  concepto: 'concepto',
};

/**
 * Captura de una línea del borrador (SPEC-TAL-002 §6.1 punto 4, «Líneas»): concepto del catálogo por búsqueda, o mano de
 * obra libre con descripción y precio. No calcula importes: entrega la línea y el servidor recalcula todo (L27).
 * Técnico y almacén (IT-1121) se eligen solo con el permiso de leer su lista; sin él, o si la lectura falla, se reenvía
 * lo que la línea ya tenía, porque el servidor reemplaza la línea completa. Sin elegir, el almacén lo pone el servidor.
 */
@Component({
  selector: 'app-taller-linea-formulario',
  imports: [Aviso, Boton, BusquedaPorVehiculo, Campo, Segmentado],
  template: `
    <form class="paso tarjeta" data-formulario-linea (submit)="enviar($event)" novalidate>
      <h3>{{ linea() ? 'Editar la línea ' + linea()!.numero : 'Agregar línea' }}</h3>
      @if (!linea()) {
        <ui-segmentado
          etiqueta="Tipo de línea"
          [opciones]="tipos"
          [valor]="tipo()"
          (valorChange)="elegirTipo($event)"
        />
      }
      @if (tipo() === 'manoObra' && !linea()) {
        <label class="opcion">
          <input type="checkbox" data-libre [checked]="libre()" (change)="ponerLibre($event)" />
          Mano de obra libre (sin concepto del catálogo)
        </label>
      }
      @if (!libre()) {
        @if (concepto(); as c) {
          <p data-concepto-elegido>
            {{ c.codigo }} · {{ c.nombre }}
            @if (!linea()) {
              <button uiBoton type="button" data-cambiar-concepto (click)="concepto.set(null)">
                Cambiar
              </button>
            }
          </p>
        } @else {
          <div class="campo-nativo">
            <label for="buscar-concepto">Buscar en el catálogo</label>
            <input
              id="buscar-concepto"
              type="search"
              data-buscar
              [value]="q()"
              (input)="q.set($any($event.target).value)"
              (keydown.enter)="buscar($event)"
            />
          </div>
          <button uiBoton type="button" data-buscar-boton (click)="buscar()">Buscar</button>
          @if (tipo() === 'refaccion' && unidadId()) {
            <app-taller-busqueda-por-vehiculo
              [unidadId]="unidadId()!"
              (elegido)="elegirDeVehiculo($event)"
            />
          }
          @if (errorBusqueda(); as e) {
            <ui-aviso tono="peligro">{{ e }}</ui-aviso>
          }
          @if (resultados(); as rs) {
            <ul class="lista" aria-label="Resultados del catálogo">
              @for (r of rs; track r.id) {
                <li>
                  <button uiBoton type="button" [attr.data-resultado]="r.id" (click)="elegir(r)">
                    {{ r.codigo }} · {{ r.nombre }}
                  </button>
                </li>
              } @empty {
                <li>No hay coincidencias. Pruebe con otro texto o código.</li>
              }
            </ul>
          }
        }
        @if (intentado() && !concepto()) {
          <p class="error-campo" role="alert">Elija un concepto del catálogo.</p>
        }
      }
      @if (tipo() === 'manoObra') {
        <ui-campo
          etiqueta="Descripción"
          [(valor)]="descripcion"
          [error]="errorDe('descripcion', faltaDescripcion())"
        />
      }
      <ui-campo
        etiqueta="Cantidad"
        [(valor)]="cantidad"
        [error]="errorDe('cantidad', errorCantidad())"
      />
      @if (tipo() === 'manoObra') {
        <ui-campo
          [etiqueta]="libre() ? 'Precio por unidad' : 'Precio convenido (vacío: el de lista)'"
          [(valor)]="precio"
          [error]="errorDe('precioConvenido', errorPrecio())"
        />
        <ui-campo
          etiqueta="Tiempo estimado en minutos (opcional)"
          [(valor)]="minutos"
          [error]="errorDe('tiempoEstimadoMin', errorMinutos())"
        />
      }
      @if (admiteDescuento()) {
        <ui-campo
          etiqueta="Descuento a mano en % (opcional)"
          [(valor)]="descuento"
          [error]="errorDe('descuentoManual', errorDescuento())"
        />
      }
      @if (tecnicos(); as ts) {
        <div class="campo-nativo">
          <label for="tecnico-linea">Técnico (opcional)</label>
          <select
            id="tecnico-linea"
            data-tecnico
            [attr.aria-invalid]="errores()['tecnicoId'] ? 'true' : null"
            [attr.aria-describedby]="errores()['tecnicoId'] ? 'error-tecnico-linea' : null"
            (change)="tecnicoId.set($any($event.target).value)"
          >
            <option value="" [selected]="!tecnicoId()">Sin técnico</option>
            @if (tecnicoFueraDeLista()) {
              <option [value]="tecnicoId()" selected>Técnico actual (ya no está activo)</option>
            }
            @for (t of ts; track t.id) {
              <option [value]="t.id" [selected]="t.id === tecnicoId()">
                {{ t.usuario.nombre }}
              </option>
            }
          </select>
          @if (errores()['tecnicoId']; as e) {
            <p id="error-tecnico-linea" class="error-campo" role="alert">{{ e }}</p>
          }
        </div>
      }
      @if (almacenesVisibles(); as opciones) {
        <div class="campo-nativo">
          <label for="almacen-linea">Almacén</label>
          <select
            id="almacen-linea"
            data-almacen
            [attr.aria-invalid]="errores()['almacenId'] ? 'true' : null"
            [attr.aria-describedby]="errores()['almacenId'] ? 'error-almacen-linea' : null"
            (change)="almacenId.set($any($event.target).value)"
          >
            <option value="" [selected]="!almacenId()">Almacén por omisión</option>
            @if (almacenFueraDeLista()) {
              <option [value]="almacenId()" selected>Almacén actual (ya no está activo)</option>
            }
            @for (a of opciones; track a.id) {
              <option [value]="a.id" [selected]="a.id === almacenId()">
                {{ a.clave }} · {{ a.nombre }}
              </option>
            }
          </select>
          @if (errores()['almacenId']; as e) {
            <p id="error-almacen-linea" class="error-campo" role="alert">{{ e }}</p>
          }
        </div>
      }
      @if (errorListas(); as e) {
        <ui-aviso tono="peligro">{{ e }}</ui-aviso>
      }
      @if (hallazgos().length) {
        <div class="campo-nativo">
          <label for="hallazgo-linea">Hallazgo que atiende (opcional)</label>
          <select
            id="hallazgo-linea"
            data-hallazgo
            (change)="hallazgoId.set($any($event.target).value)"
          >
            <option value="" [selected]="!hallazgoId()">Ninguno</option>
            @for (h of hallazgos(); track h.id) {
              <option [value]="h.id" [selected]="h.id === hallazgoId()">
                {{ h.numero }}. {{ h.descripcion }} ({{ gravedad(h.gravedad) }})
              </option>
            }
          </select>
        </div>
      }
      <div class="acciones">
        <button
          uiBoton
          type="submit"
          variante="primario"
          class="grande"
          data-guardar-linea
          [disabled]="ocupado()"
        >
          {{ linea() ? 'Guardar línea' : 'Agregar al presupuesto' }}
        </button>
        <button uiBoton type="button" class="grande" data-cancelar-linea (click)="cancelar.emit()">
          Cancelar
        </button>
      </div>
    </form>
  `,
  styleUrls: ['./estilos.css', './ficha.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LineaFormulario implements OnInit {
  readonly linea = input<LineaDeOrden | null>(null);
  readonly hallazgos = input<readonly Hallazgo[]>([]);
  readonly ocupado = input(false);
  /** La unidad de la orden: con ella (y AUT) se ofrece «Buscar por vehículo». */
  readonly unidadId = input<string | null>(null);
  /** Errores por campo que mandó el servidor en `detalle`. */
  readonly errores = input<Readonly<Record<string, string>>>({});
  readonly guardar = output<Omit<DatosDeLinea, 'version'>>();
  readonly cancelar = output<void>();

  private readonly catalogo = inject(CatalogoServicio);
  private readonly actividades = inject(ActividadesServicio);
  private readonly inventarios = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);

  protected readonly tipos = TIPOS;
  protected readonly tipo = signal<TipoDeLinea>('refaccion');
  protected readonly libre = signal(false);
  protected readonly concepto = signal<{ id: string; codigo: string; nombre: string } | null>(null);
  protected readonly q = signal('');
  protected readonly resultados = signal<readonly Concepto[] | null>(null);
  protected readonly errorBusqueda = signal<string | null>(null);
  protected readonly descripcion = signal('');
  protected readonly cantidad = signal('1');
  protected readonly precio = signal('');
  protected readonly descuento = signal('');
  protected readonly minutos = signal('');
  protected readonly hallazgoId = signal('');
  protected readonly intentado = signal(false);
  protected readonly tecnicoId = signal('');
  protected readonly almacenId = signal('');
  protected readonly tecnicos = signal<readonly Tecnico[] | null>(null);
  private readonly almacenes = signal<readonly Almacen[] | null>(null);
  protected readonly errorListas = signal<string | null>(null);
  /** El concepto elegido lleva existencias; en una línea ya guardada se sabe porque tiene almacén. */
  private readonly conExistencias = signal(false);
  /** Nulo: no hay selector (sin permiso, sin lista, o no es una refacción con existencias). */
  protected readonly almacenesVisibles = computed(() =>
    this.tipo() === 'refaccion' && this.concepto() && this.conExistencias()
      ? this.almacenes()
      : null,
  );
  protected readonly tecnicoFueraDeLista = computed(
    () => !!this.tecnicoId() && !this.tecnicos()?.some((t) => t.id === this.tecnicoId()),
  );
  protected readonly almacenFueraDeLista = computed(
    () => !!this.almacenId() && !this.almacenes()?.some((a) => a.id === this.almacenId()),
  );
  private readonly idNuevo = uuidV7();
  private consulta = 0;

  protected readonly gravedad = (g: string | null) =>
    g ? (GRAVEDAD_TEXTO[g] ?? g) : 'sin gravedad';

  /** Solo lo que sale del precio de lista admite descuento a mano. */
  protected readonly admiteDescuento = computed(
    () => !this.libre() && (this.tipo() !== 'manoObra' || !this.precio().trim()),
  );

  protected readonly faltaDescripcion = computed(() =>
    this.libre() && !this.descripcion().trim() ? 'Describa la mano de obra.' : null,
  );
  protected readonly errorCantidad = computed(() => {
    const t = this.cantidad().trim();
    if (t.includes(',')) return MENSAJE_COMA;
    const n = leerDecimal(t);
    return n === null || n <= 0 ? 'Escriba una cantidad mayor que cero.' : null;
  });
  protected readonly errorPrecio = computed(() => {
    const t = this.precio().trim();
    if (!t) return this.libre() ? 'La mano de obra libre necesita su precio.' : null;
    if (t.includes(',')) return MENSAJE_COMA;
    return leerPrecio(t) === null ? 'Escriba un precio mayor que cero.' : null;
  });
  protected readonly errorDescuento = computed(() => {
    const t = this.descuento().trim();
    if (!t || !this.admiteDescuento()) return null;
    if (t.includes(',')) return MENSAJE_COMA;
    return leerPorcentaje(t) === null ? 'Escriba un porcentaje mayor que 0 y hasta 100.' : null;
  });
  protected readonly errorMinutos = computed(() => {
    const t = this.minutos().trim();
    return t && !/^[1-9]\d{0,5}$/.test(t) ? 'Escriba minutos enteros.' : null;
  });

  ngOnInit(): void {
    if (this.puedeVerTecnicos()) void this.leerTecnicos();
    if (this.puedeVerAlmacenes()) void this.leerAlmacenes();
    const l = this.linea();
    if (!l) return;
    this.tecnicoId.set(l.tecnicoId ?? '');
    this.almacenId.set(l.almacenId ?? '');
    this.conExistencias.set(!!l.almacenId);
    this.tipo.set(l.tipo);
    this.libre.set(l.libre);
    if (!l.libre) this.concepto.set({ id: l.conceptoId, codigo: l.codigo, nombre: l.descripcion });
    this.descripcion.set(l.tipo === 'manoObra' ? l.descripcion : '');
    this.cantidad.set(String(l.cantidades.presupuestada));
    this.precio.set(l.precioConvenido == null ? '' : String(l.precioConvenido));
    this.descuento.set(l.descuentoManual ? String(l.descuentoManual) : '');
    this.minutos.set(l.tiempoEstimadoMin == null ? '' : String(l.tiempoEstimadoMin));
    this.hallazgoId.set(l.hallazgoId ?? '');
  }

  private puedeVerTecnicos(): boolean {
    return tienePermiso(this.sesion.permisos(), PERMISOS_TAL.configurar);
  }

  private puedeVerAlmacenes(): boolean {
    return (
      moduloAdmitido(this.sesion.modulosDeLaPc(), 'inv') &&
      tienePermiso(this.sesion.permisos(), PERMISOS_INV.consultar)
    );
  }

  private async leerTecnicos(): Promise<void> {
    const r = await this.actividades.tecnicos(true);
    if (r.ok) this.tecnicos.set(r.valor.datos);
    else this.errorListas.set(r.error.mensaje);
  }

  private async leerAlmacenes(): Promise<void> {
    const r = await this.inventarios.listarAlmacenes({ pagina: 1, tamano: 200, activo: true });
    if (r.ok) this.almacenes.set(r.valor.datos);
    else this.errorListas.set(r.error.mensaje);
  }

  /** El error del cliente solo se enseña tras intentar guardar; el del servidor, siempre. */
  protected errorDe(campo: string, propio: string | null): string | null {
    return (this.intentado() ? propio : null) ?? this.errores()[campo] ?? null;
  }

  protected elegirTipo(t: TipoDeLinea | null): void {
    if (!t || t === this.tipo()) return;
    this.tipo.set(t);
    this.libre.set(false);
    this.concepto.set(null);
    this.resultados.set(null);
    this.precio.set('');
    this.consulta++;
  }

  protected ponerLibre(e: Event): void {
    this.libre.set((e.target as HTMLInputElement).checked);
    this.concepto.set(null);
  }

  protected async buscar(e?: Event): Promise<void> {
    e?.preventDefault();
    const q = this.q().trim();
    if (!q) return;
    const mia = ++this.consulta;
    this.errorBusqueda.set(null);
    const r = await this.catalogo.listarConceptos({
      pagina: 1,
      tamano: 20,
      q,
      tipo: DE_CATALOGO[this.tipo()],
      estado: 'activo',
    });
    if (mia !== this.consulta) return;
    if (r.ok) this.resultados.set(r.valor.datos);
    else this.errorBusqueda.set(r.error.mensaje);
  }

  protected elegir(c: Concepto): void {
    this.concepto.set({ id: c.id, codigo: c.codigo, nombre: c.nombre });
    this.conExistencias.set(c.manejaExistencias);
    this.resultados.set(null);
    if (this.tipo() === 'manoObra' && !this.descripcion().trim()) this.descripcion.set(c.nombre);
  }

  protected elegirDeVehiculo(p: ParteElegida): void {
    this.concepto.set(p);
    this.conExistencias.set(false);
    this.resultados.set(null);
    if (this.puedeVerAlmacenes()) void this.leerExistenciasDe(p.id);
  }

  /** AUT no dice si la parte maneja existencias: lo dice CAT. */
  private async leerExistenciasDe(conceptoId: string): Promise<void> {
    const r = await this.catalogo.obtenerConcepto(conceptoId);
    if (r.ok && this.concepto()?.id === conceptoId)
      this.conExistencias.set(r.valor.manejaExistencias);
  }

  protected enviar(evento: Event): void {
    evento.preventDefault();
    this.intentado.set(true);
    const concepto = this.concepto();
    if (this.ocupado() || (!this.libre() && !concepto)) return;
    if (
      this.faltaDescripcion() ||
      this.errorCantidad() ||
      this.errorPrecio() ||
      this.errorDescuento() ||
      this.errorMinutos()
    )
      return;
    const l = this.linea();
    const manoObra = this.tipo() === 'manoObra';
    const precio = manoObra ? leerPrecio(this.precio().trim()) : null;
    const descuento =
      this.admiteDescuento() && this.descuento().trim()
        ? leerPorcentaje(this.descuento().trim())
        : null;
    const descripcion = manoObra ? this.descripcion().trim() : '';
    const minutos = manoObra ? this.minutos().trim() : '';
    // Con selector manda lo elegido (vacío: el del servidor). Sin él, lo que la línea ya tenía, solo si el almacén
    // todavía aplica (refacción con existencias); si no, no se reenvía.
    const aplicaAlmacen = this.tipo() === 'refaccion' && !!concepto && this.conExistencias();
    const almacenId = this.almacenesVisibles()
      ? this.almacenId()
      : aplicaAlmacen
        ? l?.almacenId
        : undefined;
    this.guardar.emit({
      lineaId: l?.id ?? this.idNuevo,
      tipo: this.tipo(),
      ...(this.libre() ? {} : { conceptoId: concepto!.id }),
      ...(descripcion ? { descripcion: descripcion.slice(0, LARGO_DE_DESCRIPCION_DE_LINEA) } : {}),
      cantidad: leerDecimal(this.cantidad().trim())!,
      ...(precio !== null ? { precioConvenido: precio } : {}),
      ...(descuento !== null ? { descuentoManual: descuento } : {}),
      ...(minutos ? { tiempoEstimadoMin: Number(minutos) } : {}),
      ...(this.hallazgoId() ? { hallazgoId: this.hallazgoId() } : {}),
      ...(almacenId ? { almacenId } : {}),
      ...(this.tecnicoId() ? { tecnicoId: this.tecnicoId() } : {}),
    });
  }
}
