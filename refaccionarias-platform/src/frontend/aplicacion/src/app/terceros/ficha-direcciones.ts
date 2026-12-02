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
import type { Direccion, ErrorDeApi } from '@nucleo/terceros';
import { TercerosServicio } from '@nucleo/terceros';
import { Aviso, Boton, Insignia, NotificacionServicio, SuperposicionServicio } from '@ui';
import { confirmar } from '../administracion/compartido/confirmacion';
import { DatosDeFormularioDeDireccion, DireccionFormulario } from './direccion-formulario';

const ETIQUETA_TIPO = { fiscal: 'Fiscal', entrega: 'Entrega', cobranza: 'Cobranza' } as const;

/** Direcciones del tercero (IT-024; SPEC-TER-001 §5.1): varias por tipo, baja lógica. */
@Component({
  selector: 'app-ficha-direcciones',
  imports: [Aviso, Boton, Insignia],
  template: `
    <section class="seccion" aria-labelledby="titulo-direcciones">
      <div class="fila-datos">
        <h3 id="titulo-direcciones">Direcciones</h3>
        <label class="casilla-fila">
          <input
            class="casilla"
            type="checkbox"
            data-inactivos
            [checked]="verInactivas()"
            (change)="alternarInactivas($any($event.target).checked)"
          />
          Ver inactivas
        </label>
        @if (puedeEditar()) {
          <button uiBoton type="button" variante="primario" data-nueva (click)="abrir(null)">
            Nueva dirección
          </button>
        }
      </div>
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e.mensaje }}
          <button uiBoton type="button" (click)="cargar()">Reintentar</button>
        </ui-aviso>
      }
      @if (direcciones().length === 0 && !cargando()) {
        <p class="texto" data-vacio>Este tercero todavía no tiene direcciones.</p>
      }
      <ul class="lista" aria-label="Direcciones">
        @for (d of direcciones(); track d.id) {
          <li>
            <span>
              <ui-insignia tono="informacion" [texto]="etiqueta[d.tipo]" />
              {{ resumen(d) }}
              @if (!d.activo) {
                <ui-insignia tono="neutra" texto="Inactiva" />
              }
            </span>
            @if (puedeEditar() && d.activo) {
              <span class="acciones-fila">
                <button
                  uiBoton
                  type="button"
                  variante="fantasma"
                  [attr.aria-label]="'Editar la dirección de ' + etiqueta[d.tipo]"
                  (click)="abrir(d)"
                >
                  Editar
                </button>
                <button
                  uiBoton
                  type="button"
                  variante="fantasma"
                  data-quitar
                  [attr.aria-label]="'Quitar la dirección de ' + etiqueta[d.tipo]"
                  [disabled]="ocupado()"
                  (click)="quitar(d)"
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
export class FichaDirecciones {
  readonly terceroId = input.required<string>();
  readonly puedeEditar = input(false);

  private readonly api = inject(TercerosServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);

  protected readonly etiqueta = ETIQUETA_TIPO;
  protected readonly direcciones = signal<readonly Direccion[]>([]);
  protected readonly cargando = signal(false);
  protected readonly ocupado = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly verInactivas = signal(false);

  constructor() {
    effect(() => {
      this.terceroId();
      untracked(() => void this.cargar());
    });
  }

  protected resumen(d: Direccion): string {
    const calle = [d.calle, d.numeroExterior, d.numeroInterior ? `int. ${d.numeroInterior}` : null]
      .filter(Boolean)
      .join(' ');
    return [calle, d.colonia, d.municipio, d.estado, d.codigoPostal ? `CP ${d.codigoPostal}` : null]
      .filter(Boolean)
      .join(', ');
  }

  protected alternarInactivas(v: boolean): void {
    this.verInactivas.set(v);
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.listarDirecciones(
      this.terceroId(),
      this.verInactivas() ? undefined : true,
    );
    this.cargando.set(false);
    if (r.ok) this.direcciones.set(r.valor.datos);
    else this.error.set(r.error);
  }

  protected async abrir(direccion: Direccion | null): Promise<void> {
    const ref = this.superposicion.abrirPanel<boolean, DatosDeFormularioDeDireccion>(
      DireccionFormulario,
      {
        titulo: direccion ? 'Editar dirección' : 'Nueva dirección',
        datos: { terceroId: this.terceroId(), direccion },
      },
    );
    if ((await firstValueFrom(ref.cerrado)) === true) void this.cargar();
  }

  protected async quitar(d: Direccion): Promise<void> {
    const si = await confirmar(this.superposicion, {
      titulo: 'Quitar dirección',
      mensaje: 'Queda inactiva y se conserva su historial.',
      textoConfirmar: 'Quitar',
      destructiva: true,
    });
    if (!si) return;
    this.ocupado.set(true);
    const r = await new IntentoLogico().ejecutar({ id: d.id, v: d.version }, (k) =>
      this.api.borrarDireccion(this.terceroId(), d.id, d.version, k),
    );
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.notificaciones.mostrar('Dirección quitada');
    void this.cargar();
  }
}
