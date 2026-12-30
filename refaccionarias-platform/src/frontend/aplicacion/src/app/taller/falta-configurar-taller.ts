import {
  ChangeDetectionStrategy,
  Component,
  effect,
  inject,
  input,
  signal,
  untracked,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { SesionServicio } from '@nucleo/sesion/sesion.servicio';
import { tienePermiso } from '@nucleo/sesion/permisos';
import { ControlServicio } from '@nucleo/control';
import { Aviso } from '@ui';
import { PERMISOS_TAL } from './permisos';

/** Permiso de Administración > Parámetros (el mismo que `PERMISO_PARAMETROS`; no se importa de Administración). */
const PERMISO_PARAMETROS = 'core.parametro.editar';

interface Faltante {
  readonly clave: string;
  readonly texto: string;
  readonly enlace: string;
  readonly destino: string;
}

/**
 * Qué falta configurar para operar el taller (IT-1361; SPEC-TAL-002 §«Parámetros»): sin la vigencia del presupuesto no se envía
 * y sin el concepto de mano de obra libre no se agrega. Copia el esquema de `FaltaParaVender`: lo ve solo quien ve el tablero y
 * puede editar parámetros; sin ese permiso no se pregunta ni se adivina. Si la lectura falla, no se avisa. No bloquea nada.
 * Se revisa al mostrarse y con cada relectura del tablero (`relectura`).
 */
@Component({
  selector: 'app-taller-falta-configurar',
  imports: [Aviso, RouterLink],
  template: `
    @if (faltantes().length > 0) {
      <ui-aviso
        tono="advertencia"
        titulo="Falta configurar para operar el taller"
        data-falta-configurar-taller
      >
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
export class FaltaConfigurarTaller {
  private readonly control = inject(ControlServicio);
  private readonly sesion = inject(SesionServicio);
  /** Cambia con cada relectura del tablero; cada cambio vuelve a revisar. */
  readonly relectura = input(0);
  protected readonly faltantes = signal<readonly Faltante[]>([]);

  private vuelta = 0;

  constructor() {
    effect(() => {
      this.relectura();
      untracked(() => void this.revisar());
    });
  }

  private async revisar(): Promise<void> {
    const permisos = this.sesion.permisos();
    if (
      !tienePermiso(permisos, PERMISOS_TAL.consultarTodas) ||
      !tienePermiso(permisos, PERMISO_PARAMETROS)
    )
      return;
    const vuelta = ++this.vuelta;
    const parametros = await this.control.listarParametros({
      pagina: 1,
      tamano: 200,
      modulo: 'tal',
    });
    if (vuelta !== this.vuelta) return; // llegó tarde: hay una revisión más nueva
    if (!parametros.ok) {
      this.faltantes.set([]); // no se avisa lo que no se sabe
      return;
    }
    const vacio = (codigo: string) =>
      parametros.valor.datos.find((p) => p.codigo === codigo)?.valorEfectivo === '';
    const falta: Faltante[] = [];
    if (vacio('tal.presupuesto_vigencia_dias'))
      falta.push({
        clave: 'vigencia',
        texto: 'Falta indicar cuántos días vale un presupuesto para el cliente.',
        enlace: '/administracion/parametros',
        destino: 'Indicarlo en Parámetros',
      });
    if (vacio('tal.concepto_mano_obra_libre'))
      falta.push({
        clave: 'mano-obra',
        texto: 'Falta elegir el concepto con el que se cobra la mano de obra libre.',
        enlace: '/administracion/parametros',
        destino: 'Elegirlo en Parámetros',
      });
    this.faltantes.set(falta);
  }
}
