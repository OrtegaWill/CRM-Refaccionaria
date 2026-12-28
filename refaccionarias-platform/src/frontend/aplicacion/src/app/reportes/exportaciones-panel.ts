import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  OnInit,
  inject,
  signal,
} from '@angular/core';
import { Router } from '@angular/router';
import { ReportesServicio } from '@nucleo/reportes';
import type { Exportacion } from '@nucleo/reportes';
import { Aviso, Boton, EstadoVacio, Insignia, SuperposicionServicio } from '@ui';
import type { TonoInsignia } from '@ui';
import { descargarArchivo } from './descargar';
import { formatearValor } from './formato';

/** Cada cuántos milisegundos se pregunta mientras haya una exportación en curso (SPEC-REP-001 §6.1 punto 6). */
export const CADA_CUANTO_SE_PREGUNTA = 5000;

const ETIQUETA: Record<Exportacion['estado'], string> = {
  pendiente: 'En espera',
  procesando: 'Preparándose',
  lista: 'Lista',
  fallida: 'Falló',
  caducada: 'Caducó',
};
const TONO: Record<Exportacion['estado'], TonoInsignia> = {
  pendiente: 'neutra',
  procesando: 'informacion',
  lista: 'correcto',
  fallida: 'peligro',
  caducada: 'neutra',
};
const FORMATO: Record<string, string> = { xlsx: 'Hoja de cálculo', pdf: 'PDF' };

const EN_CURSO = (e: Exportacion) => e.estado === 'pendiente' || e.estado === 'procesando';

/**
 * Panel «Mis exportaciones» (SPEC-REP-001 §6.1 puntos 4 y 6): las del usuario, de la más reciente a la más antigua. Pregunta
 * cada 5 segundos mientras alguna esté en curso y avisa al terminar en una región `aria-live`. Una caducada se vuelve a pedir
 * desde el reporte: aquí no hay archivo que bajar.
 */
@Component({
  selector: 'app-exportaciones-panel',
  imports: [Aviso, Boton, EstadoVacio, Insignia],
  template: `
    <section aria-label="Mis exportaciones" class="lista-exportaciones-panel">
      <p class="solo-lectores" role="status" aria-live="polite" data-anuncio>{{ anuncio() }}</p>
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error>
          {{ e }}
          <button uiBoton type="button" (click)="cargar()">Reintentar</button>
        </ui-aviso>
      }
      @if (cargando() && lista().length === 0) {
        <p data-cargando>Cargando…</p>
      } @else if (lista().length === 0 && !error()) {
        <ui-estado-vacio
          titulo="Todavía no tienes exportaciones"
          descripcion="Pide una hoja de cálculo o un PDF desde cualquier reporte."
        >
          <button uiBoton accion type="button" data-ir-reportes (click)="irAReportes()">
            Ir a los reportes
          </button>
        </ui-estado-vacio>
      } @else {
        <ul class="lista-exportaciones">
          @for (e of lista(); track e.id) {
            <li class="exportacion" [attr.data-estado]="e.estado">
              <span class="detalle">
                <strong>{{ e.titulo }}</strong>
                <small>
                  {{ formato(e.formato) }} · pedida {{ fecha(e.solicitadoEn) }}
                  @if (e.filas !== null && e.filas !== undefined) {
                    · {{ e.filas }} filas
                  }
                  @if (e.estado === 'lista' && e.venceEn) {
                    · vence {{ fecha(e.venceEn) }}
                  }
                </small>
                @if (e.estado === 'fallida') {
                  <small data-motivo>{{
                    e.error?.mensaje ?? 'No se pudo preparar. Vuelve a pedirla.'
                  }}</small>
                }
                @if (e.estado === 'caducada') {
                  <small data-motivo>El archivo caducó. Vuelve a pedirlo desde el reporte.</small>
                }
              </span>
              <ui-insignia [tono]="tono(e.estado)" [texto]="etiqueta(e.estado)" />
              @if (e.estado === 'lista') {
                <button
                  uiBoton
                  type="button"
                  variante="primario"
                  data-descargar
                  [attr.aria-label]="'Descargar ' + e.titulo"
                  (click)="descargar(e)"
                >
                  Descargar
                </button>
              }
            </li>
          }
        </ul>
      }
    </section>
  `,
  styleUrl: './estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ExportacionesPanel implements OnInit {
  private readonly api = inject(ReportesServicio);
  private readonly router = inject(Router);
  private readonly superposicion = inject(SuperposicionServicio);
  private temporizador: ReturnType<typeof setTimeout> | null = null;
  private destruido = false;

  protected readonly lista = signal<readonly Exportacion[]>([]);
  protected readonly cargando = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly anuncio = signal('');

  protected formato = (f: string) => FORMATO[f] ?? f;
  protected etiqueta = (e: Exportacion['estado']) => ETIQUETA[e];
  protected tono = (e: Exportacion['estado']) => TONO[e];
  protected fecha = (iso: string) => formatearValor('fechaHora', iso);

  constructor() {
    inject(DestroyRef).onDestroy(() => {
      this.destruido = true;
      if (this.temporizador !== null) clearTimeout(this.temporizador);
    });
  }

  ngOnInit(): void {
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    if (this.temporizador !== null) clearTimeout(this.temporizador);
    this.temporizador = null;
    this.cargando.set(true);
    const r = await this.api.listarExportaciones(1, 20);
    if (this.destruido) return;
    this.cargando.set(false);
    if (!r.ok) {
      this.error.set(r.error.mensaje);
      return;
    }
    this.error.set(null);
    const antes = new Map(this.lista().map((e) => [e.id, e.estado]));
    const nuevas = r.valor.datos;
    for (const e of nuevas) {
      const previo = antes.get(e.id);
      if (previo && previo !== e.estado) {
        if (e.estado === 'lista')
          this.anuncio.set(`La exportación «${e.titulo}» está lista para descargar.`);
        if (e.estado === 'fallida') this.anuncio.set(`La exportación «${e.titulo}» falló.`);
      }
    }
    this.lista.set(nuevas);
    if (nuevas.some(EN_CURSO))
      this.temporizador = setTimeout(() => void this.cargar(), CADA_CUANTO_SE_PREGUNTA);
  }

  /** Siguiente paso real: pedir una exportación desde un reporte. Cierra el panel y va a la lista de reportes. */
  protected irAReportes(): void {
    this.superposicion.cerrarTodo();
    void this.router.navigateByUrl('/reportes');
  }

  protected async descargar(e: Exportacion): Promise<void> {
    const r = await this.api.descargarExportacion(e.id);
    if (!r.ok) {
      this.error.set(r.error.mensaje);
      // Caducó o ya no hay permiso mientras tanto: se vuelve a leer para ver su estado real.
      void this.cargar();
      return;
    }
    this.error.set(null);
    descargarArchivo(r.valor.archivo, r.valor.nombre);
  }
}
