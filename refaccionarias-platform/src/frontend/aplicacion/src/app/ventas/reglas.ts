import {
  ChangeDetectionStrategy,
  Component,
  TemplateRef,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { SesionServicio, tienePermiso } from '@nucleo';
import { formatearCantidad } from '@nucleo/comun/decimal';
import { VentasServicio } from '@nucleo/ventas';
import type { ReglaDeDescuento, TipoDeRegla } from '@nucleo/ventas';
import { Boton, Insignia, SuperposicionServicio } from '@ui';
import { Selector } from '@ui/pesados';
import { ListaInv } from '../inventarios/lista-inv';
import { mostrarFecha } from '../ter-cat/comun';
import { PERMISOS_VEN } from './permisos';
import { ReglaFormulario } from './regla-formulario';

type Filtro = '' | TipoDeRegla;
const TIPOS: readonly { valor: Filtro; etiqueta: string }[] = [
  { valor: '', etiqueta: 'Todas' },
  { valor: 'producto', etiqueta: 'Producto' },
  { valor: 'categoria', etiqueta: 'Categoría' },
  { valor: 'volumen', etiqueta: 'Volumen' },
  { valor: 'promocion', etiqueta: 'Promoción' },
];
const ETIQUETA: Readonly<Record<TipoDeRegla, string>> = {
  producto: 'Producto',
  categoria: 'Categoría',
  volumen: 'Volumen',
  promocion: 'Promoción',
};

/**
 * Reglas de descuento (IT-033; SPEC-VEN-001 §6.1; `cat.precio.administrar`). No se borran: se desactivan, y una regla ya
 * usada no se edita hacia atrás (lo vendido tiene su copia). Los porcentajes y los tipos que se usan los decide el negocio.
 */
@Component({
  selector: 'app-reglas',
  imports: [Boton, Insignia, ListaInv, Selector],
  template: `
    <app-lista-inv
      titulo="Reglas de descuento"
      etiquetaTabla="Reglas de descuento"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeAdministrar()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para administrar las reglas de descuento"
      [revision]="tipo()"
      tituloVacio="No hay reglas de descuento"
      descripcionVacio="Mientras no haya reglas, solo se aplican el descuento del cliente y el que se da a mano."
      elementos="reglas"
      (activar)="editar($event)"
    >
      <div encabezado>
        <button uiBoton type="button" variante="primario" data-nueva-regla (click)="crear()">
          Nueva regla
        </button>
      </div>
      <div filtros class="herramientas">
        <ui-selector
          etiqueta="Tipo de regla"
          [opciones]="tipos"
          [valor]="tipo()"
          (valorChange)="cambiarTipo($event)"
        />
      </div>
    </app-lista-inv>
    <ng-template #celdaAcciones let-r>
      <button
        tamano="compacto"
        uiBoton
        type="button"
        variante="fantasma"
        [attr.aria-label]="'Editar regla ' + r.nombre"
        (click)="editar(r)"
      >
        Editar
      </button>
    </ng-template>
    <ng-template #celdaEstado let-r>
      <ui-insignia
        [tono]="r.activa ? 'correcto' : 'neutra'"
        [texto]="r.activa ? 'Activa' : 'Inactiva'"
      />
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Reglas {
  private readonly api = inject(VentasServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly lista = viewChild(ListaInv);
  private readonly celdaAcciones =
    viewChild<TemplateRef<{ $implicit: ReglaDeDescuento }>>('celdaAcciones');
  private readonly celdaEstado =
    viewChild<TemplateRef<{ $implicit: ReglaDeDescuento }>>('celdaEstado');
  protected readonly tipos = TIPOS;
  protected readonly tipo = signal<Filtro>('');
  protected readonly puedeAdministrar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_VEN.reglas),
  );
  protected readonly sinPermiso = computed(
    () => this.sesion.permisosListos() && !this.puedeAdministrar(),
  );

  protected readonly columnas = computed(() => [
    { clave: 'nombre', encabezado: 'Nombre', peso: 2, valor: (r: ReglaDeDescuento) => r.nombre },
    { clave: 'tipo', encabezado: 'Tipo', valor: (r: ReglaDeDescuento) => ETIQUETA[r.tipo] },
    {
      clave: 'porcentaje',
      encabezado: 'Porcentaje',
      tipo: 'cifra' as const,
      valor: (r: ReglaDeDescuento) => `${formatearCantidad(r.porcentaje)} %`,
    },
    {
      clave: 'minima',
      encabezado: 'Cantidad mínima',
      tipo: 'cifra' as const,
      valor: (r: ReglaDeDescuento) =>
        r.cantidadMinima == null ? '' : formatearCantidad(r.cantidadMinima),
    },
    {
      clave: 'vigencia',
      encabezado: 'Vigencia',
      valor: (r: ReglaDeDescuento) =>
        `${mostrarFecha(r.vigenteDesde).slice(0, 10)} a ${r.vigenteHasta ? mostrarFecha(r.vigenteHasta).slice(0, 10) : 'sin fin'}`,
    },
    { clave: 'estado', encabezado: 'Estado', plantilla: this.celdaEstado() },
    { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaAcciones() },
  ]);
  protected readonly claveFila = (r: ReglaDeDescuento) => r.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarReglas({ ...p, tipo: this.tipo() || null });

  protected cambiarTipo(t: Filtro | null): void {
    if (t !== null) this.tipo.set(t);
  }

  protected async crear(): Promise<void> {
    const ref = this.superposicion.abrirPanel<boolean>(ReglaFormulario, {
      titulo: 'Nueva regla de descuento',
      ancho: 'amplio',
    });
    if (await firstValueFrom(ref.cerrado)) this.lista()?.recargar();
  }

  protected async editar(r: ReglaDeDescuento): Promise<void> {
    const ref = this.superposicion.abrirPanel<boolean, { regla: ReglaDeDescuento }>(
      ReglaFormulario,
      {
        titulo: `Regla ${r.nombre}`,
        datos: { regla: r },
        ancho: 'amplio',
      },
    );
    if (await firstValueFrom(ref.cerrado)) this.lista()?.recargar();
  }
}
