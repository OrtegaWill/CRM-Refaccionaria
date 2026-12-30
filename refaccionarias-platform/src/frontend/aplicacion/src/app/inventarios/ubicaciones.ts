import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { IntentoLogico, SesionServicio, tienePermiso } from '@nucleo';
import { InventariosServicio, NIVELES_DE_UBICACION } from '@nucleo/inventarios';
import type { Almacen, ErrorDeApi, NivelDeUbicacion, Ubicacion } from '@nucleo/inventarios';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  NotificacionServicio,
  RefSuperposicion,
} from '@ui';
import { OpcionSelector, Selector } from '@ui/pesados';
import { PERMISOS_INV } from './permisos';

const ETIQUETA_DE_NIVEL: Record<NivelDeUbicacion, string> = {
  zona: 'Zona',
  pasillo: 'Pasillo',
  anaquel: 'Anaquel',
  nivel: 'Nivel',
  posicion: 'Posición',
};

/**
 * Ubicaciones de un almacén (IT-030; SPEC-INV-001 §5.1, FR-INV-001): zona, pasillo, anaquel, nivel y posición,
 * armadas con `padreId`. Se lista el almacén completo y se agrega una ubicación debajo de otra (el nivel debe ser el
 * siguiente al del padre; el servidor lo vigila). No se borran: se activan o desactivan. Alta y cambio piden
 * `core.sucursal.administrar`.
 */
@Component({
  selector: 'app-ubicaciones',
  imports: [Aviso, Boton, Campo, Selector],
  template: `
    <div class="formulario">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
      }
      @if (cargando()) {
        <p class="texto" role="status">Cargando ubicaciones…</p>
      } @else if (ubicaciones().length === 0) {
        <p class="texto" data-vacio>Este almacén todavía no tiene ubicaciones.</p>
      } @else {
        <!-- IT-1315: la tabla se desplaza de lado dentro de su marco; el cuerpo del panel ya no se sale (IT-054). -->
        <div class="tabla-desplazable">
          <table class="tabla-simple" aria-label="Ubicaciones del almacén" data-ubicaciones>
            <thead>
              <tr>
                <th scope="col">Clave</th>
                <th scope="col">Nombre</th>
                <th scope="col">Nivel</th>
                <th scope="col">Estado</th>
                @if (puedeAdministrar()) {
                  <th scope="col">Acciones</th>
                }
              </tr>
            </thead>
            <tbody>
              @for (u of ubicaciones(); track u.id) {
                <tr>
                  <td>
                    <code>{{ u.clave }}</code>
                  </td>
                  <td>{{ u.nombre }}</td>
                  <td>{{ etiquetaNivel(u.nivel) }}</td>
                  <td>{{ u.activo ? 'Activa' : 'Inactiva' }}</td>
                  @if (puedeAdministrar()) {
                    <td>
                      <button
                        uiBoton
                        type="button"
                        variante="fantasma"
                        [attr.aria-label]="(u.activo ? 'Desactivar ' : 'Activar ') + u.nombre"
                        [disabled]="ocupado()"
                        (click)="alternar(u)"
                      >
                        {{ u.activo ? 'Desactivar' : 'Activar' }}
                      </button>
                    </td>
                  }
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
      @if (puedeAdministrar()) {
        <form class="formulario" novalidate (submit)="agregar($event)" aria-label="Nueva ubicación">
          <h3 class="titulo-seccion">Nueva ubicación</h3>
          <ui-selector
            etiqueta="Ubicación superior"
            marcador="Ninguna (primer nivel)"
            [opciones]="padres()"
            [(valor)]="padreId"
          />
          <ui-selector
            etiqueta="Nivel"
            [opciones]="niveles"
            [error]="errorNivel()"
            [(valor)]="nivel"
          />
          <ui-campo etiqueta="Clave de la ubicación" [(valor)]="clave" [error]="errorClave()" />
          <ui-campo etiqueta="Nombre de la ubicación" [(valor)]="nombre" [error]="errorNombre()" />
          <div class="acciones">
            <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(undefined)">
              Cerrar
            </button>
            <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
              Agregar ubicación
            </button>
          </div>
        </form>
      } @else {
        <div class="acciones">
          <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(undefined)">
            Cerrar
          </button>
        </div>
      }
    </div>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Ubicaciones {
  private readonly api = inject(InventariosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  protected readonly ref = inject<RefSuperposicion<void>>(RefSuperposicion);
  protected readonly datos = inject(DATOS_SUPERPOSICION) as { almacen: Almacen };
  private readonly intento = new IntentoLogico();

  protected readonly puedeAdministrar = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_INV.administrarAlmacenes),
  );
  protected readonly ubicaciones = signal<readonly Ubicacion[]>([]);
  protected readonly cargando = signal(true);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly ocupado = signal(false);
  protected readonly niveles: OpcionSelector<NivelDeUbicacion>[] = NIVELES_DE_UBICACION.map(
    (n) => ({
      valor: n,
      etiqueta: ETIQUETA_DE_NIVEL[n],
    }),
  );
  protected readonly padres = computed<OpcionSelector[]>(() =>
    this.ubicaciones()
      .filter((u) => u.activo)
      .map((u) => ({ valor: u.id, etiqueta: `${u.clave} · ${u.nombre}` })),
  );

  protected readonly padreId = signal<string | null>(null);
  protected readonly nivel = signal<NivelDeUbicacion | null>('zona');
  protected readonly clave = signal('');
  protected readonly nombre = signal('');
  protected readonly errorNivel = signal<string | null>(null);
  protected readonly errorClave = signal<string | null>(null);
  protected readonly errorNombre = signal<string | null>(null);

  constructor() {
    void this.cargar();
  }

  protected etiquetaNivel = (n: NivelDeUbicacion) => ETIQUETA_DE_NIVEL[n];

  private async cargar(): Promise<void> {
    this.cargando.set(true);
    const r = await this.api.listarUbicaciones({
      pagina: 1,
      tamano: 200,
      almacenId: this.datos.almacen.id,
    });
    this.cargando.set(false);
    if (r.ok) this.ubicaciones.set(r.valor.datos);
    else this.error.set(r.error);
  }

  protected async agregar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.error.set(null);
    const nivel = this.nivel();
    this.errorNivel.set(nivel ? null : 'Elija el nivel.');
    this.errorClave.set(this.clave().trim() ? null : 'Escriba la clave.');
    this.errorNombre.set(this.nombre().trim() ? null : 'Escriba el nombre.');
    if (!nivel || this.errorClave() || this.errorNombre()) return;
    const padre = this.padreId();
    const cuerpo = {
      almacenId: this.datos.almacen.id,
      ...(padre ? { padreId: padre } : {}),
      nivel,
      clave: this.clave().trim(),
      nombre: this.nombre().trim(),
    };
    this.ocupado.set(true);
    const r = await this.intento.ejecutar(cuerpo, (k) => this.api.crearUbicacion(cuerpo, k));
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar('Ubicación creada');
    this.clave.set('');
    this.nombre.set('');
    await this.cargar();
  }

  protected async alternar(u: Ubicacion): Promise<void> {
    if (this.ocupado()) return;
    this.error.set(null);
    this.ocupado.set(true);
    const cuerpo = { activo: !u.activo, version: u.version };
    const r = await new IntentoLogico().ejecutar(cuerpo, (k) =>
      this.api.editarUbicacion(u.id, cuerpo, k),
    );
    this.ocupado.set(false);
    // También tras un error: perdida la respuesta o cambiada la versión, lo mostrado puede estar viejo (IT-162, H5).
    if (!r.ok) this.error.set(r.error);
    await this.cargar();
  }
}
