import {
  ChangeDetectionStrategy,
  Component,
  TemplateRef,
  computed,
  input,
  output,
  viewChild,
} from '@angular/core';
import type { Resultado } from '@nucleo/automotriz';
import { Boton, Insignia } from '@ui';
import { ColumnaTabla, Tabla } from '@ui/pesados';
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

/**
 * Los renglones de una búsqueda o de «partes por vehículo» (SPEC-AUT-001 §5.1). **No calcula ni reordena nada**
 * (criterio 4): pinta lo que dijo el servidor, en su orden. «Verificar» y «sin aplicación» se dicen con palabras, nunca
 * solo con color (criterio 1). Una pieza reemplazada lleva su aviso con el sustituto (criterio 5; DEC-127). El precio
 * solo se muestra con existencia; sin ella la acción es cotizar (criterio 3; BR-AUT-006). Enter o doble clic en un
 * renglón abre la ficha.
 */
@Component({
  selector: 'app-resultados-de-partes',
  imports: [Boton, Insignia, Tabla],
  template: `
    <div class="contenedor-tabla">
      <ui-tabla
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
        (activar)="abrir.emit($event)"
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
      @if (accion(r) === 'vender') {
        <ui-insignia tono="correcto" texto="Disponible para vender" />
      } @else {
        <ui-insignia tono="neutra" texto="Cotizar" />
      }
      <button
        uiBoton
        type="button"
        variante="fantasma"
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
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  // IT-054: la razón («Por su número alterno»…) va en su propio renglón y se lee completa; antes se cortaba con puntos suspensivos.
  styles: `
    .nombre-parte {
      display: flex;
      flex-direction: column;
      gap: var(--space-1);
      min-width: 0;
      white-space: normal;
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
