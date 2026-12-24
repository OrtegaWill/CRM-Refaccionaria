import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { ReportesServicio } from '@nucleo/reportes';
import type { DefinicionDeReporte } from '@nucleo/reportes';
import { REPORTES_DE_MARGEN, PERMISO_DE_MARGEN } from '@nucleo/reportes';
import { ENTORNO, SesionServicio, tienePermiso } from '@nucleo';
import { Aviso, Boton, Campo, EstadoVacio, Esqueleto } from '@ui';
import { REPORTES_DE_COMPRAS } from './costos-compras';
import { PanelTaller } from './panel-taller';
import { PERMISOS_REP, REPORTES_DE_PAGAR } from './permisos';

/** Los grupos en el orden de SPEC-REP-001 §6.1 punto 6; uno nuevo del servidor va al final. */
const ORDEN_DE_GRUPOS = [
  'Ventas',
  'Inventario',
  'Compras',
  'Por pagar',
  'Caja y cartera',
  'Márgenes',
  'Control',
];

export const SIN_REPORTES = 'No tiene reportes asignados. Pídalos a quien administra los usuarios.';

/**
 * Lista de reportes (`/reportes`; SPEC-REP-001 §6.1 punto 6): tarjetas por grupo y un buscador, con lo que `GET /rep` dice
 * que el usuario puede abrir. Los de margen se vuelven a filtrar aquí por permiso: sin `rep.margen.consultar` no aparecen
 * aunque el servidor los mandara.
 */
@Component({
  selector: 'app-lista-reportes',
  imports: [Aviso, Boton, Campo, EstadoVacio, Esqueleto, PanelTaller, RouterLink],
  template: `
    <section class="pagina" aria-labelledby="titulo-reportes">
      <header class="encabezado">
        <h2 id="titulo-reportes">Reportes</h2>
      </header>
      @if (conTaller()) {
        <app-panel-taller (moduloApagado)="tallerApagado.set(true)" />
      }
      @if (cargando()) {
        <ui-esqueleto tipo="lineas" [cantidad]="4" texto="Cargando reportes" />
      } @else if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e }}
          <button uiBoton type="button" (click)="cargar()">Reintentar</button>
        </ui-aviso>
      } @else if (disponibles().length === 0 && !conTaller()) {
        <ui-estado-vacio titulo="Sin reportes" [descripcion]="sinReportes" data-sin-reportes>
          <button uiBoton accion type="button" (click)="alInicio()">Volver al inicio</button>
        </ui-estado-vacio>
      } @else {
        @if (disponibles().length > 0) {
          <ui-campo etiqueta="Buscar un reporte" tipo="search" [(valor)]="busqueda" />
        }
        <div class="panel-reportes">
          @for (g of grupos(); track g.grupo) {
            <section class="grupo" [attr.aria-label]="g.grupo">
              <h3>{{ g.grupo }}</h3>
              <div class="tarjetas">
                @for (r of g.reportes; track r.reporte) {
                  <a class="tarjeta" [routerLink]="['/reportes', r.reporte]" data-reporte>
                    <strong>{{ r.titulo }}</strong>
                    <span>{{ r.tiempo === 'periodo' ? 'Por periodo' : 'Al momento' }}</span>
                  </a>
                }
              </div>
            </section>
          } @empty {
            @if (disponibles().length > 0) {
              <ui-estado-vacio
                variante="sin-resultados"
                titulo="Ningún reporte coincide"
                descripcion="Cambie lo que escribió en el buscador."
              >
                <button uiBoton accion type="button" (click)="busqueda.set('')">
                  Quitar la búsqueda
                </button>
              </ui-estado-vacio>
            }
          }
        </div>
      }
    </section>
  `,
  styleUrl: './estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ListaReportes {
  private readonly api = inject(ReportesServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly router = inject(Router);
  private readonly banderas = inject(ENTORNO).banderas;

  private readonly tallerApagado = signal(false);

  /** El panel del taller (IT-581): bandera `taller` y permiso; el servidor decide además si el módulo `tal` está. */
  protected readonly conTaller = computed(
    () =>
      !this.tallerApagado() &&
      this.banderas?.taller === true &&
      tienePermiso(this.sesion.permisos(), PERMISOS_REP.taller),
  );

  protected readonly sinReportes = SIN_REPORTES;
  protected readonly cargando = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly todos = signal<readonly DefinicionDeReporte[]>([]);
  protected readonly busqueda = signal('');

  protected readonly disponibles = computed(() => {
    const margen = tienePermiso(this.sesion.permisos(), PERMISO_DE_MARGEN);
    const compras = tienePermiso(this.sesion.permisos(), PERMISOS_REP.compras);
    const pagar = tienePermiso(this.sesion.permisos(), PERMISOS_REP.pagar);
    return this.todos().filter(
      (r) =>
        (margen || !REPORTES_DE_MARGEN.has(r.reporte)) &&
        (compras || !REPORTES_DE_COMPRAS.has(r.reporte)) &&
        (pagar || !REPORTES_DE_PAGAR.has(r.reporte)),
    );
  });

  protected readonly grupos = computed(() => {
    const q = this.busqueda().trim().toLowerCase();
    const por = new Map<string, DefinicionDeReporte[]>();
    for (const r of this.disponibles()) {
      if (q && !r.titulo.toLowerCase().includes(q)) continue;
      por.set(r.grupo, [...(por.get(r.grupo) ?? []), r]);
    }
    const peso = (g: string) =>
      ORDEN_DE_GRUPOS.includes(g) ? ORDEN_DE_GRUPOS.indexOf(g) : ORDEN_DE_GRUPOS.length;
    return [...por.entries()]
      .sort(([a], [b]) => peso(a) - peso(b) || a.localeCompare(b, 'es'))
      .map(([grupo, reportes]) => ({ grupo, reportes }));
  });

  constructor() {
    void this.cargar();
  }

  protected alInicio(): void {
    void this.router.navigateByUrl('/');
  }

  protected async cargar(): Promise<void> {
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.listar();
    this.cargando.set(false);
    if (r.ok) this.todos.set(r.valor.datos);
    else this.error.set(r.error.mensaje);
  }
}
