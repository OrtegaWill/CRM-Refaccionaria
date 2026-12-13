import { ChangeDetectionStrategy, Component, inject, input, model, signal } from '@angular/core';
import { SesionServicio } from '@nucleo';
import { hoyEnZona } from '@nucleo/comun/hoy-en-zona';
import type { CatalogoSat, ErrorDeApi, ValorDeCatalogo } from '@nucleo/fiscal';
import { FiscalServicio } from '@nucleo/fiscal';
import { Aviso, Boton, Campo } from '@ui';

const TAMANO = 20;

/**
 * El día de hoy de la sucursal, `AAAA-MM-DD` (IT-565). Sin zona se usa el del aparato: aquí solo filtra la búsqueda y el
 * servidor decide si la clave vale.
 */
export function hoy(zona: string | undefined, ahora = new Date()): string {
  const deLaSucursal = hoyEnZona(zona, ahora);
  if (deLaSucursal !== null) return deLaSucursal;
  const dos = (n: number) => String(n).padStart(2, '0');
  return `${ahora.getFullYear()}-${dos(ahora.getMonth() + 1)}-${dos(ahora.getDate())}`;
}

/**
 * Una clave del SAT: se escribe o se busca por texto en el catálogo cargado (SPEC-FIS-001 §6.1 punto 15). La pantalla no
 * trae ninguna clave: todas las que ofrece vienen del servidor, y es el servidor quien decide si vale.
 */
@Component({
  selector: 'app-campo-de-clave',
  imports: [Aviso, Boton, Campo],
  template: `
    <div class="conversion">
      <ui-campo [etiqueta]="etiqueta()" [(valor)]="valor" [error]="error()" />
      <button
        uiBoton
        type="button"
        variante="fantasma"
        [attr.aria-label]="'Buscar en el catálogo: ' + etiqueta()"
        [attr.aria-expanded]="abierto()"
        (click)="alternar()"
      >
        Buscar
      </button>
    </div>
    @if (abierto()) {
      <div class="seccion" role="group" [attr.aria-label]="'Catálogo: ' + etiqueta()">
        <div class="conversion">
          <ui-campo
            [etiqueta]="'Texto a buscar (' + etiqueta() + ')'"
            tipo="search"
            [(valor)]="texto"
            (keydown.enter)="buscarConEnter($event)"
          />
          <button uiBoton type="button" [disabled]="cargando()" (click)="buscar()">
            Consultar
          </button>
        </div>
        @if (fallo(); as f) {
          <ui-aviso tono="peligro" data-error-catalogo>{{ f.mensaje }}</ui-aviso>
        } @else if (cargando()) {
          <p class="ayuda" role="status">Buscando…</p>
        } @else if (resultados(); as lista) {
          @if (lista.length === 0) {
            <p class="ayuda" role="status">Sin resultados en el catálogo vigente.</p>
          } @else {
            <ul class="lista-simple">
              @for (v of lista; track v.clave) {
                <li>
                  <span
                    ><strong>{{ v.clave }}</strong> {{ v.descripcion }}</span
                  >
                  <button
                    uiBoton
                    type="button"
                    [attr.aria-label]="'Elegir ' + v.clave"
                    (click)="elegir(v)"
                  >
                    Elegir
                  </button>
                </li>
              }
            </ul>
            @if (total() > lista.length) {
              <p class="ayuda" role="status">
                Se muestran {{ lista.length }} de {{ total() }}: afina la búsqueda.
              </p>
            }
          }
        }
      </div>
    }
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './estilos.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CampoDeClave {
  private readonly api = inject(FiscalServicio);
  private readonly sesion = inject(SesionServicio);
  /** Zona de la sucursal, pedida una vez; si el contexto falla se vuelve a pedir en la próxima búsqueda (IT-571). */
  private zonaPendiente: Promise<string | undefined> | null = null;

  readonly etiqueta = input.required<string>();
  readonly catalogo = input.required<CatalogoSat>();
  readonly error = input<string | null>(null);
  readonly valor = model('');

  protected readonly abierto = signal(false);
  protected readonly texto = signal('');
  protected readonly cargando = signal(false);
  protected readonly fallo = signal<ErrorDeApi | null>(null);
  protected readonly resultados = signal<readonly ValorDeCatalogo[] | null>(null);
  protected readonly total = signal(0);
  private consulta = 0;

  protected alternar(): void {
    this.abierto.update((a) => !a);
    // Se adelanta la zona al abrir; la búsqueda la espera de todos modos.
    if (this.abierto()) void this.zonaDeLaSucursal();
  }

  private async zonaDeLaSucursal(): Promise<string | undefined> {
    this.zonaPendiente ??= this.sesion
      .contextoDeSesion()
      .then((c) => c?.sucursal.zonaHoraria)
      .catch(() => undefined);
    const zona = await this.zonaPendiente;
    if (zona === undefined) this.zonaPendiente = null;
    return zona;
  }

  protected buscarConEnter(evento: Event): void {
    evento.preventDefault();
    void this.buscar();
  }

  protected async buscar(): Promise<void> {
    const mia = ++this.consulta;
    this.cargando.set(true);
    this.fallo.set(null);
    // La fecha «vigente» es la de la sucursal: no se consulta antes de conocer su zona (IT-571).
    const zona = await this.zonaDeLaSucursal();
    if (mia !== this.consulta) return;
    const r = await this.api.buscarEnCatalogo(this.catalogo(), {
      q: this.texto().trim(),
      vigenteEn: hoy(zona),
      pagina: 1,
      tamano: TAMANO,
    });
    if (mia !== this.consulta) return;
    this.cargando.set(false);
    if (r.ok) {
      this.resultados.set(r.valor.datos);
      this.total.set(r.valor.total);
    } else {
      this.resultados.set(null);
      this.fallo.set(r.error);
    }
  }

  protected elegir(v: ValorDeCatalogo): void {
    this.valor.set(v.clave);
    this.abierto.set(false);
  }
}
