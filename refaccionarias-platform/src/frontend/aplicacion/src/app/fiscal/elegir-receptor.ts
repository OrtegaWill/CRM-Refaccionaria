import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  afterNextRender,
  inject,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { TercerosServicio } from '@nucleo/terceros';
import type { ResultadoApi, Tercero } from '@nucleo/terceros';
import { Aviso, Boton, Campo } from '@ui';

const TAMANO = 20;

export interface ReceptorElegido {
  readonly id: string;
  readonly nombre: string;
}

/** Si el cliente de la venta es el «público en general»: solo entonces se factura a otro tercero (F15). */
export async function esPublicoEnGeneral(
  api: TercerosServicio,
  clienteId: string,
): Promise<ResultadoApi<boolean>> {
  const r = await api.obtenerTercero(clienteId);
  return r.ok ? { ok: true, valor: r.valor.esPublicoGeneral } : r;
}

/**
 * Elige a quién se factura una venta a «público en general» (IT-183; SPEC-FIS-001 F15): busca terceros en el servidor, sin
 * ofrecer el propio público. No decide nada más: qué datos fiscales tiene y si puede facturarse lo dice el servidor.
 */
@Component({
  selector: 'app-elegir-receptor',
  imports: [Aviso, Boton, Campo],
  template: `
    <div class="conversion">
      <ui-campo
        #campo
        etiqueta="Buscar a quien pide la factura"
        tipo="search"
        marcador="Nombre, teléfono o identificador"
        [(valor)]="texto"
        (keydown.enter)="buscarConEnter($event)"
      />
      <button uiBoton type="button" data-buscar-receptor [disabled]="cargando()" (click)="buscar()">
        Buscar
      </button>
    </div>
    @if (fallo(); as f) {
      <ui-aviso tono="peligro" data-error-receptores>{{ f }}</ui-aviso>
    } @else if (cargando()) {
      <p class="ayuda" role="status">Buscando…</p>
    } @else if (resultados(); as lista) {
      @if (lista.length === 0) {
        <p class="ayuda" role="status" data-sin-resultados>Sin resultados.</p>
      } @else {
        <ul class="lista-simple" data-receptores>
          @for (t of lista; track t.id) {
            <li>
              <span>
                <strong>{{ t.nombre }}</strong> {{ t.identificadorFiscal }}
                @if (t.estado === 'inactivo') {
                  (inactivo)
                }
              </span>
              <button
                uiBoton
                type="button"
                [attr.aria-label]="'Facturar a ' + t.nombre"
                (click)="elegir(t)"
              >
                Elegir
              </button>
            </li>
          }
        </ul>
        @if (total() > tamano) {
          <p class="ayuda" role="status">Hay más coincidencias: afina la búsqueda.</p>
        }
      }
    }
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './estilos.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ElegirReceptor {
  private readonly api = inject(TercerosServicio);
  private readonly campo = viewChild.required('campo', { read: ElementRef });

  readonly elegido = output<ReceptorElegido>();

  protected readonly tamano = TAMANO;
  protected readonly texto = signal('');
  protected readonly cargando = signal(false);
  protected readonly fallo = signal<string | null>(null);
  protected readonly resultados = signal<readonly Tercero[] | null>(null);
  protected readonly total = signal(0);
  private consulta = 0;

  constructor() {
    afterNextRender(() =>
      (this.campo().nativeElement as HTMLElement).querySelector('input')?.focus(),
    );
  }

  protected buscarConEnter(evento: Event): void {
    evento.preventDefault();
    void this.buscar();
  }

  protected async buscar(): Promise<void> {
    const q = this.texto().trim();
    if (!q) return;
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.fallo.set(null);
    const r = await this.api.listarTerceros({ pagina: 1, tamano: TAMANO, q });
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (r.ok) {
      this.resultados.set(r.valor.datos.filter((t) => !t.esPublicoGeneral));
      this.total.set(r.valor.total);
    } else {
      this.resultados.set(null);
      this.fallo.set(r.error.mensaje);
    }
  }

  protected elegir(t: Tercero): void {
    this.elegido.emit({ id: t.id, nombre: t.nombre });
  }
}
