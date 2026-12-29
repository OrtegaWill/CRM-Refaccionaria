import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { formatearFechaHora } from '@nucleo/formato/formato';
import { RouterLink } from '@angular/router';
import { Aviso } from '@ui/aviso/aviso';
import { Boton } from '@ui/boton/boton';
import { EstadoVacio } from '@ui/estado-vacio/estado-vacio';
import { Esqueleto } from '@ui/esqueleto/esqueleto';
import { Insignia } from '@ui/insignia/insignia';
import { PortalServicio } from '../portal.servicio';
import type { SesionAbierta } from '../portal.tipos';
import { ESTILOS_PORTAL } from './estilos';

/** Mis sesiones abiertas (SPEC-SYN-003 §8.2): ver y cerrar las otras. Pide sesión reciente (`portal.sesion.confirmar`). */
@Component({
  selector: 'app-portal-mis-sesiones',
  imports: [Aviso, Boton, EstadoVacio, Esqueleto, Insignia, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: ESTILOS_PORTAL,
  template: `
    <section class="tarjeta" aria-labelledby="portal-sesiones">
      <h1 id="portal-sesiones">Mis sesiones</h1>
      <a routerLink="../factores" data-ir-factores>Administrar mis factores</a>
      @if (avisoCierre(); as texto) {
        <ui-aviso tono="peligro">{{ texto }}</ui-aviso>
      }
      @if (cargando()) {
        <ui-esqueleto texto="Cargando sesiones" />
      } @else if (error(); as texto) {
        <ui-estado-vacio
          variante="error"
          titulo="No se pudieron cargar las sesiones"
          [descripcion]="texto"
        >
          <button uiBoton accion type="button" (click)="cargar()">Reintentar</button>
        </ui-estado-vacio>
      } @else if (sesiones().length === 0) {
        <ui-estado-vacio titulo="No hay sesiones abiertas">
          <button uiBoton accion type="button" (click)="cargar()">Actualizar</button>
        </ui-estado-vacio>
      } @else {
        <ul class="lista" aria-label="Sesiones abiertas">
          @for (s of sesiones(); track s.id) {
            <li class="fila" data-sesion>
              <div>
                <p>
                  {{ s.navegador ?? 'Navegador desconocido' }} ·
                  {{ s.direccion ?? 'Dirección desconocida' }}
                </p>
                <p>Abierta {{ fecha(s.creadoEn) }} · último uso {{ fecha(s.ultimoUsoEn) }}</p>
              </div>
              @if (s.actual) {
                <ui-insignia tono="informacion" texto="Esta sesión" />
              } @else {
                <button
                  uiBoton
                  type="button"
                  variante="destructivo"
                  [disabled]="cerrando() === s.id"
                  [attr.aria-label]="'Cerrar la sesión abierta ' + fecha(s.creadoEn)"
                  (click)="cerrar(s)"
                >
                  Cerrar
                </button>
              }
            </li>
          }
        </ul>
      }
    </section>
  `,
})
export class MisSesionesDelPortal {
  private readonly portal = inject(PortalServicio);
  protected readonly sesiones = signal<readonly SesionAbierta[]>([]);
  protected readonly cargando = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly avisoCierre = signal<string | null>(null);
  protected readonly cerrando = signal<string | null>(null);
  protected readonly fecha = formatearFechaHora;

  constructor() {
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.portal.misSesiones();
    this.cargando.set(false);
    if (r.ok) this.sesiones.set(r.valor);
    else this.error.set(r.error.mensaje);
  }

  protected async cerrar(s: SesionAbierta): Promise<void> {
    if (this.cerrando()) return;
    this.cerrando.set(s.id);
    this.avisoCierre.set(null);
    const r = await this.portal.cerrarSesion(s.id);
    this.cerrando.set(null);
    if (!r.ok) this.avisoCierre.set(r.error.mensaje);
    await this.cargar();
  }
}
