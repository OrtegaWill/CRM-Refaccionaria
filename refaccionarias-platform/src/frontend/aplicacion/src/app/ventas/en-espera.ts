import {
  ChangeDetectionStrategy,
  Component,
  TemplateRef,
  computed,
  inject,
  viewChild,
} from '@angular/core';
import { Router } from '@angular/router';
import { SesionServicio, tienePermiso } from '@nucleo';
import { PosServicio } from '@nucleo/pos';
import type { VentaEnEspera } from '@nucleo/pos';
import { Boton } from '@ui';
import { ListaInv } from '../inventarios/lista-inv';
import { mostrarFecha } from '../ter-cat/comun';
import { PERMISOS_VEN } from './permisos';

/**
 * Ventas en espera (IT-033; SPEC-POS-001 §5.1): solo se consultan aquí. Recuperar es una sola operación del servidor que
 * responde con el carrito y lo elimina, así que se hace en la pantalla de venta, donde el carrito se carga en el acto: «Recuperar»
 * lleva allá. Una venta en espera no trae precios, folio ni efecto en el inventario.
 */
@Component({
  selector: 'app-en-espera',
  imports: [Boton, ListaInv],
  template: `
    <app-lista-inv
      titulo="Ventas en espera"
      etiquetaTabla="Ventas en espera"
      [columnas]="columnas()"
      [claveFila]="claveFila"
      [consulta]="consulta"
      [puedeVer]="puedeVer()"
      [sinPermiso]="sinPermiso()"
      tituloSinPermiso="No tienes permiso para vender"
      tituloVacio="No hay ventas en espera"
      descripcionVacio="Con F8, en la venta de mostrador, se deja una venta en espera."
      elementos="ventas en espera"
    />
    <ng-template #celdaAcciones let-v>
      @if (puedeVer()) {
        <button
          tamano="compacto"
          uiBoton
          type="button"
          variante="fantasma"
          [attr.aria-label]="
            'Recuperar ' + (v.etiqueta || 'venta sin etiqueta') + ' en el mostrador'
          "
          (click)="recuperar(v)"
        >
          Recuperar
        </button>
      }
    </ng-template>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class EnEspera {
  private readonly api = inject(PosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly router = inject(Router);
  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_VEN.vender),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  private readonly celdaAcciones =
    viewChild<TemplateRef<{ $implicit: VentaEnEspera }>>('celdaAcciones');

  protected readonly columnas = computed(() => [
    {
      clave: 'etiqueta',
      encabezado: 'Etiqueta',
      valor: (v: VentaEnEspera) => v.etiqueta ?? 'Sin etiqueta',
    },
    {
      clave: 'cliente',
      encabezado: 'Cliente',
      peso: 2,
      valor: (v: VentaEnEspera) => v.cliente?.nombre ?? 'Público en general',
    },
    {
      clave: 'lineas',
      encabezado: 'Líneas',
      tipo: 'cifra' as const,
      valor: (v: VentaEnEspera) => String(v.lineas.length),
    },
    { clave: 'por', encabezado: 'Dejada por', valor: (v: VentaEnEspera) => v.creadaPor.nombre },
    { clave: 'cuando', encabezado: 'Desde', valor: (v: VentaEnEspera) => mostrarFecha(v.creadaEn) },
    { clave: 'acciones', encabezado: 'Acciones', plantilla: this.celdaAcciones() },
  ]);
  protected readonly claveFila = (v: VentaEnEspera) => v.id;
  protected readonly consulta = (p: { pagina: number; tamano: number }) =>
    this.api.listarEnEspera(p);

  protected recuperar(v: VentaEnEspera): void {
    void this.router.navigate(['/venta'], { queryParams: { recuperar: v.id } });
  }
}
