import {
  ChangeDetectionStrategy,
  Component,
  effect,
  inject,
  input,
  signal,
  untracked,
} from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { IntentoLogico } from '@nucleo';
import type { Contacto, ErrorDeApi } from '@nucleo/terceros';
import { TercerosServicio } from '@nucleo/terceros';
import { Aviso, Boton, Insignia, NotificacionServicio, SuperposicionServicio } from '@ui';
import { confirmar } from '../administracion/compartido/confirmacion';
import { ContactoFormulario, DatosDeFormularioDeContacto } from './contacto-formulario';

/**
 * Contactos del tercero (IT-024; SPEC-TER-001 §5.1): lista, alta, edición, baja lógica y el principal
 * reasignable. Marcar a otro contacto como principal deja de serlo al anterior (DEC-116, decisión 16): lo hace el
 * servidor, aquí solo se vuelve a leer la lista.
 */
@Component({
  selector: 'app-ficha-contactos',
  imports: [Aviso, Boton, Insignia],
  template: `
    <section class="seccion" aria-labelledby="titulo-contactos">
      <div class="fila-datos">
        <h3 id="titulo-contactos">Contactos</h3>
        <label class="casilla-fila">
          <input
            class="casilla"
            type="checkbox"
            data-inactivos
            [checked]="verInactivos()"
            (change)="alternarInactivos($any($event.target).checked)"
          />
          Ver inactivos
        </label>
        @if (puedeEditar()) {
          <button uiBoton type="button" variante="primario" data-nuevo (click)="abrir(null)">
            Nuevo contacto
          </button>
        }
      </div>
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          <button uiBoton type="button" (click)="cargar()">Reintentar</button>
        </ui-aviso>
      }
      @if (contactos().length === 0 && !cargando()) {
        <p class="texto" data-vacio>Este tercero todavía no tiene contactos.</p>
      }
      <ul class="lista" aria-label="Contactos">
        @for (c of contactos(); track c.id) {
          <li>
            <span>
              <strong>{{ c.nombre }}</strong>
              @if (c.puesto) {
                · {{ c.puesto }}
              }
              · {{ c.telefono || c.correo }}
              @if (c.esPrincipal) {
                <ui-insignia tono="informacion" texto="Principal" />
              }
              @if (!c.activo) {
                <ui-insignia tono="neutra" texto="Inactivo" />
              }
              @if (c.consentimientoComunicaciones) {
                <ui-insignia tono="correcto" texto="Acepta comunicaciones" />
              }
            </span>
            @if (puedeEditar() && c.activo) {
              <span class="acciones-fila">
                @if (!c.esPrincipal) {
                  <button
                    uiBoton
                    type="button"
                    variante="fantasma"
                    data-hacer-principal
                    [attr.aria-label]="'Hacer principal a ' + c.nombre"
                    [disabled]="ocupado()"
                    (click)="hacerPrincipal(c)"
                  >
                    Hacer principal
                  </button>
                }
                <button
                  uiBoton
                  type="button"
                  variante="fantasma"
                  [attr.aria-label]="'Editar a ' + c.nombre"
                  (click)="abrir(c)"
                >
                  Editar
                </button>
                <button
                  uiBoton
                  type="button"
                  variante="fantasma"
                  data-quitar
                  [attr.aria-label]="'Quitar a ' + c.nombre"
                  [disabled]="ocupado()"
                  (click)="quitar(c)"
                >
                  Quitar
                </button>
              </span>
            }
          </li>
        }
      </ul>
    </section>
  `,
  styleUrls: ['../administracion/compartido/estilos.css', '../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FichaContactos {
  readonly terceroId = input.required<string>();
  readonly puedeEditar = input(false);

  private readonly api = inject(TercerosServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);

  protected readonly contactos = signal<readonly Contacto[]>([]);
  protected readonly cargando = signal(false);
  protected readonly ocupado = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly verInactivos = signal(false);

  constructor() {
    effect(() => {
      this.terceroId();
      untracked(() => void this.cargar());
    });
  }

  protected alternarInactivos(v: boolean): void {
    this.verInactivos.set(v);
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.listarContactos(
      this.terceroId(),
      this.verInactivos() ? undefined : true,
    );
    this.cargando.set(false);
    if (r.ok) this.contactos.set(r.valor.datos);
    else this.error.set(r.error);
  }

  protected async abrir(contacto: Contacto | null): Promise<void> {
    const ref = this.superposicion.abrirPanel<boolean, DatosDeFormularioDeContacto>(
      ContactoFormulario,
      {
        titulo: contacto ? `Contacto ${contacto.nombre}` : 'Nuevo contacto',
        datos: { terceroId: this.terceroId(), contacto },
      },
    );
    if ((await firstValueFrom(ref.cerrado)) === true) void this.cargar();
  }

  protected async hacerPrincipal(c: Contacto): Promise<void> {
    this.ocupado.set(true);
    const cuerpo = {
      nombre: c.nombre,
      puesto: c.puesto,
      telefono: c.telefono,
      telefonoAlterno: c.telefonoAlterno,
      correo: c.correo,
      preferenciaContacto: c.preferenciaContacto,
      consentimientoComunicaciones: c.consentimientoComunicaciones,
      esPrincipal: true,
      version: c.version,
    };
    const r = await new IntentoLogico().ejecutar(cuerpo, (k) =>
      this.api.editarContacto(this.terceroId(), c.id, cuerpo, k),
    );
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar(`${c.nombre} es ahora el contacto principal`);
    void this.cargar();
  }

  protected async quitar(c: Contacto): Promise<void> {
    const si = await confirmar(this.superposicion, {
      titulo: 'Quitar contacto',
      mensaje: `¿Quitar a ${c.nombre}? Queda inactivo y se conserva su historial.`,
      textoConfirmar: 'Quitar',
      destructiva: true,
    });
    if (!si) return;
    this.ocupado.set(true);
    const r = await new IntentoLogico().ejecutar({ id: c.id, v: c.version }, (k) =>
      this.api.borrarContacto(this.terceroId(), c.id, c.version, k),
    );
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar('Contacto quitado');
    void this.cargar();
  }
}
