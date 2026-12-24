import {
  ChangeDetectionStrategy,
  Component,
  TemplateRef,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { SesionServicio, tienePermiso } from '@nucleo';
import { InventariosServicio } from '@nucleo/inventarios';
import type { Conteo, EstadoDeConteo } from '@nucleo/inventarios';
import { Boton, Insignia, SuperposicionServicio } from '@ui';
import { ColumnaTabla, OpcionSelector, Selector } from '@ui/pesados';
import { mostrarFecha } from '../ter-cat/comun';
import { AlmacenesDeInv } from './almacenes.servicio';
import { persona } from './comun-inv';
import { ConteoNuevo } from './conteo-nuevo';
import { ListaInv } from './lista-inv';
import { PERMISOS_INV } from './permisos';
import { SelectorAlmacen } from './selector-almacen';

export const ETIQUETA_DE_CONTEO: Readonly<Record<EstadoDeConteo, string>> = {
  abierto: 'Abierto',
  cerrado: 'Cerrado',
  autorizado: 'Autorizado',
  cancelado: 'Cancelado',
};
export const TONO_DE_CONTEO: Readonly<
  Record<EstadoDeConteo, 'informacion' | 'advertencia' | 'correcto' | 'neutra'>
> = { abierto: 'informacion', cerrado: 'advertencia', autorizado: 'correcto', cancelado: 'neutra' };

const ESTADOS: OpcionSelector[] = [
  { valor: '', etiqueta: 'Todos' },
  ...(Object.keys(ETIQUETA_DE_CONTEO) as EstadoDeConteo[]).map((e) => ({
    valor: e,
    etiqueta: ETIQUETA_DE_CONTEO[e],
  })),
];

/**
 * Conteos físicos (IT-030; SPEC-INV-002 §5.1, FR-INV-008 y 009). La lista abre la ficha de cada conteo, donde se captura a
 * ciegas, se cierra y se autoriza. Abrir y capturar piden `inv.conteo.ejecutar`; autorizar, `inv.ajuste.autorizar`. Nada
 * aquí edita una existencia: la diferencia autorizada genera un ajuste con sus movimientos nuevos (BR-INV-005).
 */
@Component({
  selector: 'app-conteos',
  imports: [Boton, Insignia, ListaInv, Selector, SelectorAlmacen],
  template: `
    <app-lista-inv
      titulo="Conteos"
      etiquetaTabla="Conteos"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para ver los conteos"
      [revision]="revision()"
      tituloVacio="Todavía no hay conteos"
      descripcionVacio="Abre un conteo para comparar el inventario físico contra el del sistema."
      elementos="conteos"
      (activar)="abrirFicha($event)"
    >
      @if (puedeContar()) {
        <button encabezado uiBoton type="button" variante="primario" data-nuevo (click)="nuevo()">
          Abrir conteo
        </button>
      }
      <div filtros class="herramientas">
        <app-selector-almacen
          etiqueta="Almacén"
          marcador="Todos los almacenes"
          [conTodos]="true"
          [(valor)]="almacen"
        />
        <ui-selector etiqueta="Estado" [opciones]="estados" [(valor)]="estado" />
      </div>
    </app-lista-inv>
    <ng-template #celdaFolio let-c>
      <button
        uiBoton
        type="button"
        variante="fantasma"
        tamano="compacto"
        [attr.aria-label]="'Abrir conteo ' + c.folio"
        (click)="abrirFicha(c)"
      >
        {{ c.folio }}
      </button>
    </ng-template>
    <ng-template #celdaAlmacen let-c>{{ almacenes.nombre(c.almacenId) }}</ng-template>
    <ng-template #celdaEstado let-c>
      <ui-insignia [tono]="tono(c.estado)" [texto]="etiqueta(c.estado)" />
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Conteos {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  protected readonly almacenes = inject(AlmacenesDeInv);

  protected readonly puedeContar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.contar),
  );
  protected readonly puedeVer = computed(
    () => this.puedeContar() || tienePermiso(this.sesion.permisos(), PERMISOS_INV.autorizarAjuste),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly estados = ESTADOS;
  protected readonly estado = signal<string | null>('');
  protected readonly almacen = signal<string | null>('');
  protected readonly revision = computed(() => `${this.estado() ?? ''}|${this.almacen() ?? ''}`);
  protected etiqueta = (e: EstadoDeConteo) => ETIQUETA_DE_CONTEO[e];
  protected tono = (e: EstadoDeConteo) => TONO_DE_CONTEO[e];

  private readonly celdaFolio = viewChild<TemplateRef<{ $implicit: Conteo }>>('celdaFolio');
  private readonly celdaAlmacen = viewChild<TemplateRef<{ $implicit: Conteo }>>('celdaAlmacen');
  private readonly celdaEstado = viewChild<TemplateRef<{ $implicit: Conteo }>>('celdaEstado');
  protected readonly columnas = computed<ColumnaTabla<Conteo>[]>(() => [
    { clave: 'folio', encabezado: 'Folio', tipo: 'codigo', plantilla: this.celdaFolio() },
    { clave: 'almacen', encabezado: 'Almacén', peso: 2, plantilla: this.celdaAlmacen() },
    {
      clave: 'tipo',
      encabezado: 'Tipo',
      valor: (c) => (c.tipo === 'completo' ? 'Completo' : 'Cíclico'),
    },
    { clave: 'estado', encabezado: 'Estado', plantilla: this.celdaEstado() },
    { clave: 'abierto', encabezado: 'Abierto por', valor: (c) => persona(c.abiertoPor) },
    { clave: 'abiertoEn', encabezado: 'Abierto el', valor: (c) => mostrarFecha(c.abiertoEn) },
  ]);
  protected readonly claveFila = (c: Conteo) => c.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarConteos({
      ...p,
      almacenId: this.almacen() || null,
      estado: (this.estado() as EstadoDeConteo) || null,
    });

  protected abrirFicha(c: Conteo): void {
    void this.router.navigate(['/existencias/conteos', c.id]);
  }

  protected async nuevo(): Promise<void> {
    if (!this.puedeContar()) return;
    const ref = this.superposicion.abrirPanel<Conteo>(ConteoNuevo, { titulo: 'Abrir conteo' });
    const abierto = await firstValueFrom(ref.cerrado);
    if (abierto) void this.router.navigate(['/existencias/conteos', abierto.id]);
  }
}
