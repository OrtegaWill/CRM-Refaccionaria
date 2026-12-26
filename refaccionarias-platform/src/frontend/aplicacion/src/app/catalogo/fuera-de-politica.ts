import {
  ChangeDetectionStrategy,
  Component,
  TemplateRef,
  computed,
  effect,
  inject,
  input,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { IntentoLogico, SesionServicio, formatearMoneda, tienePermiso } from '@nucleo';
import type {
  ErrorDeApi,
  ListaDePrecios,
  MotivoFueraDePolitica,
  PrecioFueraDePolitica,
} from '@nucleo/catalogo';
import { CatalogoServicio } from '@nucleo/catalogo';
import { Aviso, Boton, NotificacionServicio, SuperposicionServicio } from '@ui';
import {
  AjusteFilas,
  ColumnaTabla,
  FilasServicio,
  InterruptorFilas,
  Tabla,
  recargarAlCambiarTamano,
} from '@ui/pesados';
import { PiePaginacion } from '../administracion/compartido/pie-paginacion';
import { mostrarFecha } from '../ter-cat/comun';
import { pedirMotivo } from '../ter-cat/motivo';
import { PERMISOS_CAT } from '../ter-cat/permisos';
import {
  DatosDeFormularioDePrecioDeSucursal,
  PrecioSucursalFormulario,
} from './precio-sucursal-formulario';

/** Un texto distinto por motivo; un código que no se conoce no se muestra crudo. */
export const TEXTO_MOTIVO: Readonly<Record<MotivoFueraDePolitica, string>> = {
  sinPolitica: 'Sin política de la empresa para esta lista',
  sinPrecioEmpresa: 'Sin precio de la empresa vigente',
  fueraDeRango: 'Fuera del rango de la política',
};

export function textoDeMotivo(m: string): string {
  return Object.hasOwn(TEXTO_MOTIVO, m)
    ? TEXTO_MOTIVO[m as MotivoFueraDePolitica]
    : 'Motivo no reconocido';
}

/** Un nulo se ve vacío, nunca como 0. */
export function importeONada(n: number | null | undefined): string {
  return typeof n === 'number' ? formatearMoneda(n) : '';
}

/**
 * Precios de sucursal fuera de política (IT-622; SPEC-CAT-002 §5, §6 DV2-12 y §9; AC-V2-06): los abiertos o
 * programados de la sucursal de la sesión que no se aplicarían. Solo con `cat.precio_sucursal.administrar`: sin él no
 * se pide la ruta. No se editan ni se borran: desde la fila se captura un precio nuevo (concepto y lista ya puestos) y
 * el programado se puede cancelar (D2). Sin costo.
 */
@Component({
  selector: 'app-fuera-de-politica',
  imports: [AjusteFilas, InterruptorFilas, Aviso, Boton, PiePaginacion, Tabla],
  template: `
    @if (puede()) {
      <ui-aviso tono="informacion" data-explicacion>
        Estos precios no se aplican: en la venta se usa el precio de la empresa. No se editan ni se
        borran; quedan en el historial. Si el importe sale del rango, captura un precio nuevo dentro
        de él. Si falta la política o el precio de la empresa, los fija la empresa: un precio nuevo
        de sucursal no lo resuelve.
      </ui-aviso>
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          <button uiBoton type="button" (click)="cargar()">Reintentar</button>
        </ui-aviso>
      }
      @if (!error()) {
        <div class="fila-controles"><ui-interruptor-filas /></div>
        <!-- Diseño 2026-12: la tabla llena el alto libre, se desplaza sola y su encabezado queda fijo. -->
        <div class="contenedor-tabla ajustada" uiAjusteFilas>
          <ui-tabla
            [ajustar]="filas.ajustar()"
            [desplazar]="!filas.ajustar()"
            etiqueta="Precios de sucursal fuera de política"
            [columnas]="columnas()"
            [filas]="datos()"
            [claveFila]="claveFila"
            [cargando]="cargando()"
            [conservarFilas]="conservarFilas()"
            tituloVacio="No hay precios de sucursal fuera de política"
            descripcionVacio="Todos los precios de esta sucursal están dentro de la política de la empresa."
            varianteVacio="sin-datos"
            accionVacio="Volver a consultar"
            (accionVacioElegida)="cargar()"
          />
        </div>
        <app-pie-paginacion
          [pagina]="pagina()"
          [total]="total()"
          [tamano]="filas.tamano()"
          [cargando]="cargando()"
          elementos="precios"
          (ir)="irA($event)"
        />
      }
    }
    <ng-template #celdaAcciones let-p>
      <span class="acciones">
        <button
          uiBoton
          type="button"
          variante="fantasma"
          tamano="compacto"
          data-precio-nuevo
          [attr.aria-label]="'Precio nuevo de ' + p.concepto.codigo + ' en ' + nombreLista(p)"
          [disabled]="ocupado()"
          (click)="precioNuevo(p)"
        >
          Precio nuevo
        </button>
        @if (programado(p)) {
          <button
            uiBoton
            type="button"
            variante="fantasma"
            tamano="compacto"
            data-cancelar
            [attr.aria-label]="'Cancelar el precio programado de ' + p.concepto.codigo"
            [disabled]="ocupado()"
            (click)="cancelar(p)"
          >
            Cancelar
          </button>
        }
      </span>
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FueraDePolitica {
  private readonly api = inject(CatalogoServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly filas = inject(FilasServicio);

  /** Las que ya cargó la pantalla: la respuesta solo trae el id (D3). */
  readonly listas = input<readonly ListaDePrecios[]>([]);

  protected readonly puede = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_CAT.administrarPrecioSucursal),
  );
  protected readonly datos = signal<readonly PrecioFueraDePolitica[]>([]);
  protected readonly cargando = signal(false);
  protected readonly ocupado = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly pagina = signal(1);
  protected readonly total = signal(0);
  /** Consulta (página y tamaño) de las filas que hay en `datos` (IT-810). */
  private readonly consultaMostrada = signal<string | null>(null);
  /** Releer la misma página conserva las filas y el foco (IT-810); cambiar página o tamaño las quita. */
  protected readonly conservarFilas = computed(
    () =>
      this.consultaMostrada() !== null &&
      this.consultaMostrada() === `${this.pagina()}|${this.filas.tamano()}`,
  );
  private readonly ahora = signal(new Date());
  private readonly cancelaciones = new Map<string, IntentoLogico>();
  private consulta = 0;

  private readonly celdaAcciones =
    viewChild<TemplateRef<{ $implicit: PrecioFueraDePolitica }>>('celdaAcciones');
  protected readonly columnas = computed<ColumnaTabla<PrecioFueraDePolitica>[]>(() => [
    {
      clave: 'codigo',
      encabezado: 'Código',
      tipo: 'codigo',
      peso: 2,
      valor: (p) => p.concepto.codigo,
    },
    { clave: 'producto', encabezado: 'Producto', peso: 3, valor: (p) => p.concepto.nombre },
    { clave: 'lista', encabezado: 'Lista', peso: 2, valor: (p) => this.nombreLista(p) },
    {
      clave: 'importe',
      encabezado: 'Importe',
      tipo: 'cifra',
      valor: (p) => formatearMoneda(p.importe),
    },
    { clave: 'desde', encabezado: 'Desde', peso: 2, valor: (p) => mostrarFecha(p.vigenteDesde) },
    { clave: 'hasta', encabezado: 'Hasta', peso: 2, valor: (p) => mostrarFecha(p.vigenteHasta) },
    {
      clave: 'empresa',
      encabezado: 'Precio de la empresa',
      tipo: 'cifra',
      valor: (p) => importeONada(p.precioEmpresa),
    },
    {
      clave: 'rango',
      encabezado: 'Rango',
      peso: 2,
      valor: (p) =>
        p.rango ? `${importeONada(p.rango.minimo)} a ${importeONada(p.rango.maximo)}` : '',
    },
    { clave: 'motivo', encabezado: 'Motivo', peso: 3, valor: (p) => textoDeMotivo(p.motivo) },
    { clave: 'acciones', encabezado: 'Acciones', peso: 2, plantilla: this.celdaAcciones() },
  ]);
  protected readonly claveFila = (p: PrecioFueraDePolitica) => p.id;

  constructor() {
    recargarAlCambiarTamano(() => {
      if (!this.puede()) return;
      this.pagina.set(1);
      void this.cargar();
    });
    effect(() => {
      if (!this.puede()) return;
      untracked(() => void this.cargar());
    });
  }

  protected nombreLista(p: PrecioFueraDePolitica): string {
    return this.listas().find((l) => l.id === p.listaPrecioId)?.nombre ?? 'Lista no disponible';
  }

  protected programado(p: PrecioFueraDePolitica): boolean {
    return new Date(p.vigenteDesde) > this.ahora();
  }

  protected irA(n: number): void {
    if (n < 1 || n === this.pagina()) return;
    this.pagina.set(n);
    void this.cargar();
  }

  /** También la llama la pantalla cuando el alta se abrió desde su encabezado. */
  async cargar(): Promise<void> {
    if (!this.puede()) return;
    const clave = `${this.pagina()}|${this.filas.tamano()}`;
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    this.ahora.set(new Date());
    const r = await this.api.listarPreciosFueraDePolitica({
      pagina: this.pagina(),
      tamano: this.filas.tamano(),
    });
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (r.ok) {
      this.datos.set(r.valor.datos);
      this.total.set(r.valor.total);
      this.consultaMostrada.set(clave);
    } else {
      this.datos.set([]);
      this.consultaMostrada.set(null);
      this.error.set(r.error);
    }
  }

  /** El formulario de alta ya existente, con concepto y lista puestos; al cerrarlo se relee la lista. */
  protected precioNuevo(p: PrecioFueraDePolitica): void {
    if (!this.puede()) return;
    const datos: DatosDeFormularioDePrecioDeSucursal = {
      listas: this.listas(),
      listaPrecioId: p.listaPrecioId,
      conceptoId: p.conceptoId,
      concepto: { valor: p.conceptoId, etiqueta: `${p.concepto.codigo} · ${p.concepto.nombre}` },
    };
    this.superposicion.abrirPanel<boolean, DatosDeFormularioDePrecioDeSucursal>(
      PrecioSucursalFormulario,
      { titulo: 'Nuevo precio de sucursal', datos, releer: () => void this.cargar() },
    );
  }

  /** Solo el programado (D2); queda en bitácora con el motivo. */
  protected async cancelar(p: PrecioFueraDePolitica): Promise<void> {
    if (!this.puede() || !this.programado(p)) return;
    const motivo = await pedirMotivo(this.superposicion, {
      titulo: 'Cancelar precio de sucursal programado',
      mensaje: `El precio de ${formatearMoneda(p.importe)} que entraría en vigor el ${mostrarFecha(p.vigenteDesde)} no se aplicará. Queda en bitácora.`,
      textoConfirmar: 'Cancelar precio',
      obligatorio: false,
      destructiva: true,
    });
    if (motivo === null) return;
    this.ocupado.set(true);
    this.error.set(null);
    let intento = this.cancelaciones.get(p.id);
    if (!intento) this.cancelaciones.set(p.id, (intento = new IntentoLogico()));
    const r = await intento.ejecutar({ id: p.id, motivo }, (k) =>
      this.api.cancelarPrecioDeSucursal(p.id, motivo || null, k),
    );
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar('Precio de sucursal programado cancelado');
    void this.cargar();
  }
}
