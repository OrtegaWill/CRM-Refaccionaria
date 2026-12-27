import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { formatearFechaHora } from '@nucleo';
import { ControlServicio, RegistroDeBitacora } from '@nucleo/control';
import { Aviso, Boton, DATOS_SUPERPOSICION, RefSuperposicion } from '@ui';
import { PiePaginacion } from '../compartido/pie-paginacion';

/** Entidad de las PC en la bitácora (`ReglasDeBitacoraDeSincronizacion.cs`). */
export const ENTIDAD_PC = 'pc';
/** Por omisión, los últimos 31 días: el rango máximo que admite `/core/bitacora`. */
export const DIAS_DE_HISTORIAL = 31;
const TAMANO = 20;

export interface DatosDeHistorial {
  readonly id: string;
  readonly nombre: string;
}

/** Nombre de cada acción de la bitácora de una PC. */
const ACCION: Readonly<Record<string, string>> = {
  alta: 'Registro',
  activar: 'Activación',
  suspender: 'Suspensión',
  reactivar: 'Reactivación',
  revocar: 'Revocación',
  autorizar_de_nuevo: 'Autorizar de nuevo',
  baja: 'Baja',
};

/**
 * Primeros 8 caracteres hexadecimales de una huella (Q-011, coordinador 2026-12-25: hex en el cliente). La bitácora
 * guarda la huella como bytes, que llegan en base64; si ya llega en hexadecimal se usa tal cual. Si no es ninguna de
 * las dos, no se muestra nada de ella.
 */
export function huellaCorta(valor: unknown): string {
  if (typeof valor !== 'string') return '';
  const v = valor.trim();
  if (/^[0-9a-f]+$/i.test(v) && v.length >= 8) return v.slice(0, 8).toLowerCase();
  if (!/^[A-Za-z0-9+/]+={0,2}$/.test(v) || v.length % 4 !== 0) return '';
  try {
    const bytes = atob(v.slice(0, 8));
    return Array.from(bytes.slice(0, 4), (c) => c.charCodeAt(0).toString(16).padStart(2, '0')).join(
      '',
    );
  } catch {
    return '';
  }
}

/**
 * Lo que cambió, sin la huella completa: de una huella solo se ven sus primeros 8 caracteres en hexadecimal, como
 * `HuellaDeConexion.ToString()`. Los demás campos se muestran como vienen.
 */
export function detalleDeRegistro(r: RegistroDeBitacora): string {
  const anteriores = r.valoresAnteriores ?? {};
  const partes: string[] = [];
  for (const [campo, valor] of Object.entries(anteriores)) {
    if (campo.toLowerCase() === 'huella') {
      const corta = huellaCorta(valor);
      if (corta) partes.push(`huella anterior ${corta}…`);
    } else if (valor !== null && typeof valor !== 'object') {
      partes.push(`${campo} anterior: ${String(valor)}`);
    }
  }
  return partes.join(' · ');
}

/**
 * Historial de una PC (IT-851, tarea 7): su bitácora en los últimos 31 días, paginada, con fecha, usuario y acción
 * (incluida «Autorizar de nuevo»). Usa `GET /core/bitacora` con `entidad` y `entidadId`; no hay ruta nueva.
 */
@Component({
  selector: 'app-historial-pc',
  imports: [Aviso, Boton, PiePaginacion],
  template: `
    <div class="formulario">
      <p class="texto">Movimientos de los últimos {{ dias }} días.</p>
      @if (error(); as texto) {
        <ui-aviso tono="peligro" data-error>
          {{ texto }}
          <button uiBoton type="button" (click)="cargar()">Reintentar</button>
        </ui-aviso>
      } @else if (!cargando() && registros().length === 0) {
        <p class="texto" data-vacio>Sin movimientos en este periodo.</p>
      } @else {
        <ul
          class="lista"
          [attr.aria-label]="'Historial de ' + datos.nombre"
          [attr.aria-busy]="cargando()"
        >
          @for (r of registros(); track r.id) {
            <li data-registro>
              <strong>{{ accion(r.accion) }}</strong> · {{ fecha(r.creadoEn) }} ·
              {{ r.usuario.nombre }}
              @if (detalle(r); as d) {
                <span class="texto"> · {{ d }}</span>
              }
            </li>
          }
        </ul>
      }
      <app-pie-paginacion
        [pagina]="pagina()"
        [total]="total()"
        [tamano]="tamano"
        [cargando]="cargando()"
        elementos="movimientos"
        (ir)="irA($event)"
      />
      <div class="acciones">
        <button uiBoton type="button" variante="primario" (click)="ref.cerrar()">Cerrar</button>
      </div>
    </div>
  `,
  styleUrl: '../compartido/estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class HistorialPc {
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeHistorial;
  protected readonly ref = inject(RefSuperposicion);
  private readonly api = inject(ControlServicio);

  protected readonly dias = DIAS_DE_HISTORIAL;
  protected readonly tamano = TAMANO;
  protected readonly registros = signal<readonly RegistroDeBitacora[]>([]);
  protected readonly total = signal(0);
  protected readonly pagina = signal(1);
  protected readonly cargando = signal(false);
  protected readonly error = signal<string | null>(null);
  private consulta = 0;
  private readonly hasta = new Date();
  private readonly desde = new Date(this.hasta.getTime() - DIAS_DE_HISTORIAL * 86_400_000);

  protected readonly fecha = formatearFechaHora;
  protected readonly detalle = detalleDeRegistro;
  protected accion(a: string): string {
    return ACCION[a] ?? a;
  }

  constructor() {
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.consultarBitacora({
      desde: this.desde.toISOString(),
      hasta: this.hasta.toISOString(),
      entidad: ENTIDAD_PC,
      entidadId: this.datos.id,
      pagina: this.pagina(),
      tamano: TAMANO,
    });
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (r.ok) {
      this.registros.set(r.valor.datos);
      this.total.set(r.valor.total);
    } else {
      this.registros.set([]);
      this.error.set(r.error.mensaje);
    }
  }

  protected irA(p: number): void {
    if (p === this.pagina()) return;
    this.pagina.set(p);
    void this.cargar();
  }
}
