import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { Router } from '@angular/router';
import { SesionServicio, tienePermiso } from '@nucleo';
import type { ErrorUi } from '@nucleo/administracion';
import { ControlServicio, IntentoLogico, ModuloDeCore } from '@nucleo/control';
import {
  Aviso,
  Boton,
  EstadoVacio,
  Insignia,
  NotificacionServicio,
  SuperposicionServicio,
} from '@ui';
import { confirmar } from '../compartido/confirmacion';
import { PERMISO_MODULOS } from '../compartido/permisos';

type Accion = 'habilitar' | 'deshabilitar';

/**
 * Módulos (IT-020, alcance 8; SPEC-CORE-002 §5.1 y §6.4): la lista con sus dependencias y el botón de
 * habilitar o deshabilitar, con confirmación. Los 422 de dependencia faltante, módulo requerido por
 * otros, procesos abiertos y módulo obligatorio se muestran con su `detalle`. CORE y SYN son
 * obligatorios: su botón no se ofrece. El servidor es la autoridad de las dependencias.
 */
@Component({
  selector: 'app-modulos',
  imports: [Aviso, Boton, EstadoVacio, Insignia],
  template: `
    <section class="pagina" aria-labelledby="titulo-modulos">
      <header class="encabezado">
        <h2 id="titulo-modulos">Módulos</h2>
      </header>

      @if (sinPermiso()) {
        <ui-estado-vacio variante="error" titulo="No tienes permiso para habilitar módulos">
          <button uiBoton accion type="button" (click)="irAlInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            @if (e.detalle?.length) {
              <ul class="lista-detalle" data-detalle>
                @for (d of e.detalle; track d.modulo) {
                  <li>
                    <strong>{{ nombreDe(d.modulo) }}</strong>
                    @if (d.mensaje) {
                      <span data-detalle-mensaje>: {{ d.mensaje }}</span>
                    }
                  </li>
                }
              </ul>
            }
            <button uiBoton type="button" (click)="cargar()">Actualizar</button>
          </ui-aviso>
        }
        @if (cargando() && modulos().length === 0) {
          <p class="texto" role="status">Cargando módulos…</p>
        }
        <ul class="lista" aria-label="Módulos">
          @for (m of modulos(); track m.codigo) {
            <li [attr.data-modulo]="m.codigo">
              <span class="fila-datos">
                <strong>{{ m.nombre }}</strong>
                <span class="codigo">{{ m.codigo }}</span>
                <ui-insignia
                  [tono]="m.habilitado ? 'correcto' : 'neutra'"
                  [texto]="m.habilitado ? 'Habilitado' : 'Deshabilitado'"
                />
                @if (m.obligatorio) {
                  <ui-insignia tono="informacion" texto="Obligatorio" />
                }
              </span>
              <span class="texto" data-requiere>
                @if (m.requiere.length) {
                  Requiere: {{ requiere(m) }}
                } @else {
                  Sin dependencias
                }
              </span>
              @if (!m.obligatorio) {
                <button
                  uiBoton
                  type="button"
                  [variante]="m.habilitado ? 'destructivo' : 'primario'"
                  [attr.data-accion]="m.habilitado ? 'deshabilitar' : 'habilitar'"
                  [attr.aria-label]="(m.habilitado ? 'Deshabilitar ' : 'Habilitar ') + m.nombre"
                  [disabled]="ocupado()"
                  (click)="cambiar(m, m.habilitado ? 'deshabilitar' : 'habilitar')"
                >
                  {{ m.habilitado ? 'Deshabilitar' : 'Habilitar' }}
                </button>
              }
            </li>
          }
        </ul>
      }
    </section>
  `,
  styleUrls: ['../compartido/estilos.css', '../compartido/estilos-control.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class Modulos {
  private readonly api = inject(ControlServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly sesion = inject(SesionServicio);
  /** Un intento por módulo y acción: el reintento reutiliza la clave. */
  private readonly intentos = new Map<string, IntentoLogico>();

  protected readonly puedeVer = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISO_MODULOS),
  );
  protected readonly sinPermiso = computed(() => this.sesion.permisosListos() && !this.puedeVer());
  protected readonly modulos = signal<readonly ModuloDeCore[]>([]);
  protected readonly cargando = signal(false);
  protected readonly ocupado = signal(false);
  protected readonly error = signal<ErrorUi | null>(null);

  constructor() {
    effect(() => {
      if (this.puedeVer()) untracked(() => void this.cargar());
    });
  }

  protected nombreDe(codigo: string): string {
    return this.modulos().find((m) => m.codigo === codigo)?.nombre ?? codigo;
  }

  protected requiere(m: ModuloDeCore): string {
    return m.requiere.map((c) => this.nombreDe(c)).join(', ');
  }

  protected async cargar(): Promise<void> {
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.listarModulos();
    this.cargando.set(false);
    if (r.ok) this.modulos.set(r.valor);
    else this.error.set(r.error);
  }

  protected async cambiar(m: ModuloDeCore, accion: Accion): Promise<void> {
    if (this.ocupado()) return;
    const habilitar = accion === 'habilitar';
    const acepta = await confirmar(this.superposicion, {
      titulo: habilitar ? `Habilitar ${m.nombre}` : `Deshabilitar ${m.nombre}`,
      mensaje: habilitar
        ? `${m.nombre} quedará disponible en esta empresa. Antes deben estar habilitados los módulos de los que depende.`
        : `${m.nombre} dejará de estar disponible: sus pantallas y operaciones responderán que está deshabilitado. Si otro módulo lo necesita o tiene procesos abiertos, no se podrá.`,
      textoConfirmar: habilitar ? 'Habilitar' : 'Deshabilitar',
      destructiva: !habilitar,
    });
    if (!acepta) return;
    this.error.set(null);
    this.ocupado.set(true);
    const llave = `${m.codigo}:${accion}`;
    let intento = this.intentos.get(llave);
    if (!intento) {
      intento = new IntentoLogico();
      this.intentos.set(llave, intento);
    }
    const r = await intento.ejecutar({ codigo: m.codigo, accion }, (k) =>
      this.api.cambiarModulo(m.codigo, accion, k),
    );
    this.ocupado.set(false);
    if (!r.ok) {
      this.error.set(r.error);
      return;
    }
    this.modulos.update((lista) => lista.map((x) => (x.codigo === m.codigo ? r.valor : x)));
    this.notificaciones.mostrar(habilitar ? `${m.nombre} habilitado` : `${m.nombre} deshabilitado`);
  }

  protected irAlInicio(): void {
    void this.router.navigateByUrl('/');
  }
}
