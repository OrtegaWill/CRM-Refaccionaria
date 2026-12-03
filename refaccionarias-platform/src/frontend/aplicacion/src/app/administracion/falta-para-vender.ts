import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { SesionServicio, tienePermiso } from '@nucleo';
import { ControlServicio } from '@nucleo/control';
import { PosServicio } from '@nucleo/pos';
import { Aviso } from '@ui';
import { PERMISO_PARAMETROS } from './compartido/permisos';

interface Faltante {
  readonly clave: string;
  readonly texto: string;
  readonly enlace: string;
  readonly destino: string;
}

/**
 * Qué falta para vender (IT-062, punto 5): lo ve quien administra, con un enlace a cada cosa. Mira el almacén y la lista de precios
 * de los parámetros de ventas, las formas de pago activas y las cajas activas. Lo que la persona no tiene permiso de ver no se
 * avisa: no se adivina. Nunca muestra el nombre interno de un parámetro.
 */
@Component({
  selector: 'app-falta-para-vender',
  imports: [Aviso, RouterLink],
  template: `
    @if (faltantes().length > 0) {
      <ui-aviso tono="advertencia" titulo="Falta para poder vender" data-falta-para-vender>
        <ul class="lista-faltantes">
          @for (f of faltantes(); track f.clave) {
            <li [attr.data-falta]="f.clave">
              {{ f.texto }} <a [routerLink]="f.enlace">{{ f.destino }}</a>
            </li>
          }
        </ul>
      </ui-aviso>
    }
  `,
  styles: `
    .lista-faltantes {
      margin: 0;
      padding-left: var(--space-4);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FaltaParaVender {
  private readonly control = inject(ControlServicio);
  private readonly pos = inject(PosServicio);
  private readonly sesion = inject(SesionServicio);
  protected readonly faltantes = signal<readonly Faltante[]>([]);

  constructor() {
    void this.revisar();
  }

  private async revisar(): Promise<void> {
    if (!tienePermiso(this.sesion.permisos(), PERMISO_PARAMETROS)) return;
    const [parametros, formas, cajas] = await Promise.all([
      this.control.listarParametros({ pagina: 1, tamano: 200, modulo: 'ven' }),
      this.control.listarCatalogo('formas-pago', { pagina: 1, tamano: 1, activo: true }),
      this.pos.listarCajas({ pagina: 1, tamano: 1, activa: true }),
    ]);
    const falta: Faltante[] = [];
    if (parametros.ok) {
      const vacio = (codigo: string) =>
        parametros.valor.datos.find((p) => p.codigo === codigo)?.valorEfectivo === '';
      if (vacio('ven.almacen_venta'))
        falta.push({
          clave: 'almacen',
          texto: 'Falta elegir el almacén del que sale la venta.',
          enlace: '/administracion/parametros',
          destino: 'Elegirlo en Parámetros',
        });
      if (vacio('ven.lista_precio_por_omision'))
        falta.push({
          clave: 'lista',
          texto: 'Falta elegir la lista de precios de quien no tiene una propia.',
          enlace: '/administracion/parametros',
          destino: 'Elegirla en Parámetros',
        });
    }
    if (formas.ok && formas.valor.total === 0)
      falta.push({
        clave: 'formas-pago',
        texto: 'No hay ninguna forma de pago activa.',
        enlace: '/administracion/catalogos',
        destino: 'Crearla en Catálogos',
      });
    if (cajas.ok && cajas.valor.total === 0)
      falta.push({
        clave: 'caja',
        texto: 'No hay ninguna caja activa.',
        enlace: '/caja/cajas',
        destino: 'Crearla en Caja',
      });
    this.faltantes.set(falta);
  }
}
