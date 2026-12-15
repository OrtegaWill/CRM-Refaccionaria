import { ChangeDetectionStrategy, Component, ElementRef, inject, signal } from '@angular/core';
import { formatearFechaHora } from '@nucleo/formato/formato';
import { Boton } from '@ui/boton/boton';
import { EstadoVacio } from '@ui/estado-vacio/estado-vacio';
import { Esqueleto } from '@ui/esqueleto/esqueleto';
import { Insignia, type TonoInsignia } from '@ui/insignia/insignia';
import { OrganizacionServicio } from '../organizacion.servicio';
import type { EstadoInformado, Sucursal } from '../organizacion.tipos';
import { CODIGO_PERMISO_DENEGADO, MENSAJE_SIN_PERMISO_LISTA } from '../portal.mensajes';
import { ESTILOS_PORTAL } from './estilos';

const SIN_DATO = 'sin dato';
const AL_DIA = 'alDia';

/** Estados y sugerencias de SPEC-SYN-003 §7.5; «sin enlazar» no está en la tabla y no sugiere nada (IT-651, D1). */
const ESTADOS: Readonly<
  Record<string, { texto: string; tono: TonoInsignia; sugerencia: string | null }>
> = {
  alDia: { texto: 'Al día', tono: 'correcto', sugerencia: null },
  sinConexion: {
    texto: 'Sin conexión',
    tono: 'advertencia',
    sugerencia: 'Revisar internet o el servidor. La sucursal puede estar vendiendo con normalidad.',
  },
  atrasada: {
    texto: 'Atrasada',
    tono: 'advertencia',
    sugerencia: 'Esperar o revisar la velocidad.',
  },
  conError: { texto: 'Con error', tono: 'peligro', sugerencia: 'Abrir el detalle.' },
  actualizacionNecesaria: {
    texto: 'Actualización necesaria',
    tono: 'advertencia',
    sugerencia: 'Actualizar con el instalador.',
  },
  sinEnlace: { texto: 'Sin enlazar', tono: 'neutra', sugerencia: null },
};

interface Fila {
  readonly id: string;
  readonly nombre: string;
  readonly alDia: boolean;
  readonly texto: string;
  readonly tono: TonoInsignia;
  readonly sugerencia: string | null;
  readonly datos: readonly (readonly [string, string])[];
}

function informado(valor: unknown): string {
  if (valor === null || valor === undefined) return SIN_DATO;
  return typeof valor === 'object' ? JSON.stringify(valor) : String(valor);
}

function aFila(e: EstadoInformado, nombre: string): Fila {
  const estado = ESTADOS[e.estado] ?? { texto: e.estado, tono: 'neutra', sugerencia: null };
  const desfase =
    e.desfaseSegundos === null
      ? SIN_DATO
      : `${e.desfaseSegundos} s${e.desfaseMarcado ? ' (reloj mal)' : ''}`;
  return {
    id: e.sucursalId,
    nombre,
    alDia: e.estado === AL_DIA,
    ...estado,
    datos: [
      ['Última llamada', e.ultimaLlamada ? formatearFechaHora(e.ultimaLlamada) : SIN_DATO],
      ['Versión', informado(e.version)],
      ['Pendientes', informado(e.pendientes)],
      ['Disco', informado(e.disco)],
      ['Último respaldo', informado(e.respaldo)],
      ['Desfase del reloj', desfase],
      ['Alerta', e.alerta ?? 'ninguna'],
      ['Revisiones abiertas', String(e.revisionesAbiertas)],
    ],
  };
}

/**
 * Estado de las sucursales (SPEC-SYN-003 §6 y §7.5; FR-SYN-012; `syn.estado.consultar`). El estado sale de
 * `GET /sucursales/estado` y el nombre de `GET /sucursales`, unidos por identificador. Sin refresco automático.
 */
@Component({
  selector: 'app-portal-estado',
  imports: [Boton, EstadoVacio, Esqueleto, Insignia],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [
    ESTILOS_PORTAL,
    `
      .tarjeta {
        max-width: 48rem;
      }
      .fila {
        flex-direction: column;
      }
      h2,
      p,
      dd {
        margin: 0;
      }
      dl {
        display: grid;
        grid-template-columns: repeat(auto-fit, minmax(12rem, 1fr));
        gap: var(--space-3);
        margin: 0;
      }
      dd {
        overflow-wrap: anywhere;
      }
    `,
  ],
  template: `
    <section class="tarjeta" aria-labelledby="portal-estado">
      <h1 id="portal-estado">Estado de las sucursales</h1>
      <div class="acciones">
        <button
          data-actualizar
          uiBoton
          type="button"
          [attr.aria-disabled]="cargando()"
          (click)="cargar()"
        >
          Actualizar
        </button>
      </div>
      @if (cargando()) {
        <ui-esqueleto texto="Cargando el estado de las sucursales" />
      } @else if (error(); as texto) {
        <ui-estado-vacio
          variante="error"
          titulo="No se pudieron cargar los estados"
          [descripcion]="texto"
        >
          <button uiBoton accion type="button" (click)="consultarDeNuevo()">Reintentar</button>
        </ui-estado-vacio>
      } @else if (filas().length === 0) {
        <ui-estado-vacio titulo="No hay sucursales a tu alcance">
          <button uiBoton accion type="button" (click)="consultarDeNuevo()">
            Consultar de nuevo
          </button>
        </ui-estado-vacio>
      } @else {
        <ul class="lista">
          @for (f of filas(); track f.id) {
            <li class="fila" data-sucursal>
              <h2>{{ f.nombre }}</h2>
              <ui-insignia [tono]="f.tono" [texto]="f.texto" />
              @if (f.sugerencia) {
                <p data-sugerencia>{{ f.sugerencia }}</p>
              }
              <dl>
                @for (d of f.datos; track d[0]) {
                  <div>
                    <dt>{{ d[0] }}</dt>
                    <dd>{{ d[1] }}</dd>
                  </div>
                }
              </dl>
            </li>
          }
        </ul>
      }
    </section>
  `,
})
export class EstadoDeSucursalesDelPortal {
  private readonly org = inject(OrganizacionServicio);
  protected readonly filas = signal<readonly Fila[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<string | null>(null);

  private readonly anfitrion = inject<ElementRef<HTMLElement>>(ElementRef);

  constructor() {
    void this.cargar();
  }

  /** El botón del estado vacío desaparece al cargar: el foco pasa antes a «Actualizar». */
  protected consultarDeNuevo(): void {
    this.anfitrion.nativeElement.querySelector<HTMLElement>('[data-actualizar]')?.focus();
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    if (this.cargando()) return;
    this.cargando.set(true);
    this.error.set(null);
    const [sucursales, estados] = await Promise.all([
      this.org.sucursales(),
      this.org.estadosDeSucursales(),
    ]);
    this.cargando.set(false);
    const falla = !estados.ok ? estados.error : !sucursales.ok ? sucursales.error : null;
    if (falla) {
      this.filas.set([]);
      this.error.set(
        falla.codigo === CODIGO_PERMISO_DENEGADO ? MENSAJE_SIN_PERMISO_LISTA : falla.mensaje,
      );
      return;
    }
    if (estados.ok && sucursales.ok) this.filas.set(ordenar(estados.valor, sucursales.valor));
  }
}

/** Primero las que no están al día y después por nombre (IT-651, D2). */
function ordenar(
  estados: readonly EstadoInformado[],
  sucursales: readonly Sucursal[],
): readonly Fila[] {
  const nombres = new Map(sucursales.map((s) => [s.id, s.nombre]));
  return estados
    .map((e) => aFila(e, nombres.get(e.sucursalId) ?? `Sucursal ${e.sucursalId}`))
    .sort((a, b) => Number(a.alDia) - Number(b.alDia) || a.nombre.localeCompare(b.nombre, 'es'));
}
