import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  TemplateRef,
  computed,
  effect,
  inject,
  input,
  output,
  untracked,
  viewChild,
} from '@angular/core';
import type { Resultado } from '@nucleo/automotriz';
import { Boton, Insignia } from '@ui';
import {
  ALTO_FILA_BASE,
  AjusteFilas,
  ColumnaTabla,
  FILAS_EN_PAGINA,
  FilasServicio,
  InterruptorFilas,
  Tabla,
} from '@ui/pesados';
import {
  ETIQUETA_DE_OPCION,
  accionDeResultado,
  etiquetaDeValor,
  importe,
  precioVisible,
  razonDeBusqueda,
  presentarCompatibilidad,
  textoDeExistencia,
} from './comun-aut';

/** Alto de una fila de partes: dos renglones, más que la fila base de 36 px (DEC-255). */
export const ALTO_FILA_PARTES = 76;

/**
 * Tamaño de página de una pantalla de partes (DEC-255; IT-491): 50 con «Ver 50 filas» encendido; apagado, las filas de
 * 76 px que caben donde cabrían las de 36 (nunca más), al menos 1. Al cambiar el tamaño llama a `recargar` (la pantalla
 * vuelve a la página 1 y pide de nuevo). Se llama al crear la pantalla.
 */
export function tamanoDePartes(recargar: () => void) {
  const filas = inject(FilasServicio);
  const tamano = computed(() =>
    // Sin ResizeObserver (pruebas) no hay medida: 50, igual que el servicio de filas.
    filas.ver50() || typeof ResizeObserver === 'undefined'
      ? FILAS_EN_PAGINA
      : Math.max(1, Math.floor((filas.ajustadas() * ALTO_FILA_BASE) / ALTO_FILA_PARTES)),
  );
  let anterior = tamano();
  effect(() => {
    const t = tamano();
    if (t === anterior) return;
    anterior = t;
    untracked(recargar);
  });
  return tamano;
}

/**
 * Los renglones de una búsqueda o de «partes por vehículo» (SPEC-AUT-001 §5.1). **No calcula ni reordena nada**
 * (criterio 4): pinta lo que dijo el servidor, en su orden. «Verificar» y «sin aplicación» se dicen con palabras, nunca
 * solo con color (criterio 1). Una pieza reemplazada lleva su aviso con el sustituto (criterio 5; DEC-127). El precio
 * solo se muestra con existencia; sin ella la acción es cotizar (criterio 3; BR-AUT-006). Enter o doble clic en un
 * renglón abre la ficha.
 */
@Component({
  selector: 'app-resultados-de-partes',
  imports: [AjusteFilas, Boton, InterruptorFilas, Insignia, Tabla],
  host: { '[class.ajustada]': 'ajuste.ajustar()' },
  template: `
    <div class="fila-controles" data-controles-partes>
      <span></span>
      <ui-interruptor-filas />
    </div>
    <div class="contenedor-tabla" uiAjusteFilas [class.ajustada]="ajuste.ajustar()">
      <ui-tabla
        [ajustar]="ajuste.ajustar()"
        [etiqueta]="etiqueta()"
        [columnas]="columnas()"
        [filas]="filas()"
        [claveFila]="clave"
        [cargando]="cargando()"
        [altoFila]="76"
        [tituloVacio]="tituloVacio()"
        [descripcionVacio]="descripcionVacio()"
        varianteVacio="sin-resultados"
        accionVacio="Actualizar"
        (accionVacioElegida)="actualizar.emit()"
        (activar)="alActivar($event)"
      />
    </div>
    <ng-template #celdaNombre let-r>
      <span class="nombre-parte">
        <span>
          {{ r.nombre }}
          @if (r.marca) {
            <span class="ayuda"> · {{ r.marca }}</span>
          }
        </span>
        @if (r.sustituto; as s) {
          <span class="ayuda renglon-reemplazo" data-reemplazada>
            Reemplazada por {{ s.codigo }}
            <button
              uiBoton
              type="button"
              variante="fantasma"
              tamano="compacto"
              [attr.aria-label]="'Ver la ficha del sustituto ' + s.codigo"
              (click)="abrirConcepto.emit(s.conceptoId)"
            >
              Ver sustituto
            </button>
          </span>
        } @else if (r.via; as v) {
          <span class="ayuda" data-via
            >Por el número {{ v.numero }} ({{ etiquetaVia(v.relacion) }})</span
          >
        } @else if (razon(r); as z) {
          <span class="ayuda" data-coincidencia>{{ z }}</span>
        }
      </span>
    </ng-template>
    <ng-template #celdaCompat let-r>
      <span class="nombre-parte">
        @if (compat(r); as c) {
          <ui-insignia [tono]="c.tono" [texto]="c.texto" [attr.title]="c.ayuda" />
        }
        @if (ubicacion(r); as u) {
          <span class="ayuda" data-ubicacion>{{ u }}</span>
        }
      </span>
    </ng-template>
    <ng-template #celdaExistencia let-r>{{ existencia(r) }}</ng-template>
    <ng-template #celdaPrecio let-r>
      @if (precio(r) !== null) {
        <span data-precio>{{ dinero(precio(r)) }}</span>
      }
    </ng-template>
    <ng-template #celdaAccion let-r>
      <span class="acciones-parte">
        @if (accion(r) === 'vender') {
          <ui-insignia tono="correcto" texto="Disponible para vender" />
        } @else {
          <ui-insignia tono="neutra" texto="Cotizar" />
        }
        <button
          uiBoton
          type="button"
          variante="fantasma"
          tamano="compacto"
          [attr.aria-label]="'Ver la ficha de ' + r.nombre"
          (click)="abrir.emit(r)"
        >
          Ficha
        </button>
        @if (conPase()) {
          <button
            uiBoton
            type="button"
            variante="fantasma"
            tamano="compacto"
            data-agregar-a-cotizacion
            [attr.aria-label]="'Agregar ' + r.nombre + ' a la cotización'"
            (click)="agregar.emit(r)"
          >
            Agregar a la cotización
          </button>
        }
      </span>
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  // IT-054: la razón («Por su número alterno»…) va en su propio renglón y se lee completa; antes se cortaba con puntos suspensivos.
  styles: `
    :host {
      display: block;
    }
    :host(.ajustada) {
      display: flex;
      flex: 1 1 0;
      flex-direction: column;
      /* No encogerse bajo su contenido: con 0, la tabla se salía y la paginación se pintaba encima (IT-500). */
      min-height: auto;
    }
    .nombre-parte {
      display: flex;
      flex-direction: column;
      gap: var(--space-1);
      min-width: 0;
      white-space: normal;
    }
    /* A 1280 px las tres cosas no caben en un renglón y la celda recortaba «Agregar a la cotización»: bajan al segundo (IT-561). */
    .acciones-parte {
      display: flex;
      flex-wrap: wrap;
      gap: var(--space-1);
      align-items: center;
    }
    .renglon-reemplazo {
      display: flex;
      align-items: center;
      gap: var(--space-2);
    }
    .nombre-parte .ayuda {
      white-space: normal;
      line-height: 1.25;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ResultadosDePartes {
  protected readonly ajuste = inject(FilasServicio);
  readonly filas = input.required<readonly Resultado[]>();
  readonly etiqueta = input('Partes');
  readonly cargando = input(false);
  /** Con el permiso de precios la columna existe; sin él, ni la columna. */
  readonly conPrecio = input(false);
  readonly conVehiculo = input(false);
  /** Con las banderas y el permiso de cotizar, cada renglón se puede juntar para la cotización (D-13). */
  readonly conPase = input(false);
  readonly tituloVacio = input('No hay partes que mostrar');
  readonly descripcionVacio = input<string | null>(null);

  readonly abrir = output<Resultado>();
  readonly actualizar = output<void>();
  readonly agregar = output<Resultado>();
  /** La ficha de otro concepto (el sustituto de una pieza reemplazada). */
  readonly abrirConcepto = output<string>();

  private readonly celdaNombre = viewChild<TemplateRef<{ $implicit: Resultado }>>('celdaNombre');
  private readonly celdaCompat = viewChild<TemplateRef<{ $implicit: Resultado }>>('celdaCompat');
  private readonly celdaExistencia =
    viewChild<TemplateRef<{ $implicit: Resultado }>>('celdaExistencia');
  private readonly celdaPrecio = viewChild<TemplateRef<{ $implicit: Resultado }>>('celdaPrecio');
  private readonly celdaAccion = viewChild<TemplateRef<{ $implicit: Resultado }>>('celdaAccion');

  protected readonly clave = (r: Resultado) => r.conceptoId;
  protected readonly compat = (r: Resultado) => presentarCompatibilidad(r.compatibilidad);
  protected readonly existencia = (r: Resultado) => textoDeExistencia(r.existencia);
  protected readonly precio = precioVisible;
  protected readonly accion = accionDeResultado;
  /** «Delantera · Ambos»: la ubicación va bajo la compatibilidad, en la misma celda (antes era una columna que no cabía a 1280 px). */
  protected readonly ubicacion = (r: Resultado): string => {
    const a = r.aplicacion ?? r.aplicaciones?.[0];
    return a ? `${etiquetaDeValor(a.posicion)} · ${etiquetaDeValor(a.lado)}` : '';
  };
  protected readonly razon = razonDeBusqueda;
  protected readonly dinero = (n: number | null) => (n === null ? '' : importe(n));

  /** IT-748: el doble clic en la fila agrega (mismo camino que el botón); Enter sigue abriendo la ficha. */
  private dobleClic = false;

  constructor() {
    const el = inject(ElementRef<HTMLElement>).nativeElement as HTMLElement;
    // En captura, antes de que la tabla emita `activar`; se apaga al terminar el evento para que un Enter posterior no cuente.
    el.addEventListener(
      'dblclick',
      () => {
        this.dobleClic = true;
        setTimeout(() => (this.dobleClic = false));
      },
      true,
    );
  }

  protected alActivar(r: Resultado): void {
    if (this.dobleClic && this.conPase()) this.agregar.emit(r);
    else this.abrir.emit(r);
  }

  protected etiquetaVia(relacion: string): string {
    return relacion === 'equivalente'
      ? 'equivalente'
      : relacion === 'sustituyeA'
        ? 'sustituye a'
        : 'sustituido por';
  }

  protected readonly columnas = computed<ColumnaTabla<Resultado>[]>(() => [
    { clave: 'codigo', encabezado: 'Código', tipo: 'codigo', peso: 2 },
    { clave: 'nombre', encabezado: 'Producto', peso: 4, plantilla: this.celdaNombre() },
    {
      clave: 'tipoOpcion',
      encabezado: 'Opción',
      peso: 2,
      valor: (r) => ETIQUETA_DE_OPCION[r.tipoOpcion] ?? etiquetaDeValor(r.tipoOpcion),
    },
    ...(this.conVehiculo()
      ? [
          {
            clave: 'compatibilidad',
            encabezado: 'Compatibilidad',
            peso: 3,
            plantilla: this.celdaCompat(),
          },
        ]
      : []),
    {
      clave: 'existencia',
      encabezado: 'Disponible',
      tipo: 'cifra',
      peso: 3,
      plantilla: this.celdaExistencia(),
    },
    ...(this.conPrecio()
      ? [
          {
            clave: 'precio',
            encabezado: 'Precio',
            tipo: 'cifra' as const,
            peso: 2,
            plantilla: this.celdaPrecio(),
          },
        ]
      : []),
    {
      clave: 'accion',
      encabezado: 'Acción',
      peso: this.conPase() ? 8 : 5,
      plantilla: this.celdaAccion(),
    },
  ]);
}
