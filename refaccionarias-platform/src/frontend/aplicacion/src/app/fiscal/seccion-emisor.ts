import { ChangeDetectionStrategy, Component, inject, output, signal } from '@angular/core';
import { IntentoLogico } from '@nucleo';
import type { AmbienteFiscal, Emisor, ErrorDeApi, SucursalFiscal } from '@nucleo/fiscal';
import { FiscalServicio, errorDeCampo } from '@nucleo/fiscal';
import { Aviso, Boton, Campo, EstadoVacio, Esqueleto, NotificacionServicio } from '@ui';
import { OpcionSegmentada, Segmentado } from '@ui/pesados';
import { CampoDeClave } from './campo-de-clave';

// Sin «simulado»: el servidor lo rechaza (SPEC-FIS-001 §6.1 punto 8, Emisor.cs).
const AMBIENTES: OpcionSegmentada<AmbienteFiscal>[] = [
  { valor: 'pruebas', etiqueta: 'Pruebas' },
  { valor: 'produccion', etiqueta: 'Producción' },
];

/**
 * Emisor (de la empresa) y lugar de expedición (de la sucursal) (SPEC-FIS-001 §6.1 puntos 5 y 6). Nada se precarga: sin
 * registro, los campos van vacíos. Si otra persona guardó antes, no se reenvía: se ofrece cargar lo vigente.
 */
@Component({
  selector: 'app-seccion-emisor',
  imports: [Aviso, Boton, Campo, CampoDeClave, EstadoVacio, Esqueleto, Segmentado],
  template: `
    @if (cargando()) {
      <ui-esqueleto />
    } @else if (errorDeCarga(); as e) {
      <ui-estado-vacio variante="error" [titulo]="e.mensaje">
        <button uiBoton accion type="button" (click)="cargar()">Reintentar</button>
      </ui-estado-vacio>
    } @else {
      <form class="formulario seccion" novalidate data-emisor (submit)="guardarEmisor($event)">
        <h3>Emisor</h3>
        @if (!emisor()) {
          <p class="ayuda" role="status">Todavía no se ha capturado el emisor.</p>
        }
        @if (errorEmisor(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            @if (e.recargar) {
              <button uiBoton type="button" (click)="cargar()">Cargar lo vigente</button>
            }
          </ui-aviso>
        }
        <ui-campo etiqueta="RFC" [(valor)]="rfc" [error]="errores()['rfc'] ?? null" />
        <ui-campo
          etiqueta="Nombre o razón social"
          [(valor)]="nombre"
          [error]="errores()['nombre'] ?? null"
        />
        <app-campo-de-clave
          etiqueta="Régimen fiscal"
          catalogo="c_RegimenFiscal"
          [(valor)]="regimen"
          [error]="errores()['regimenFiscal'] ?? null"
        />
        <ui-segmentado
          etiqueta="Ambiente"
          [opciones]="ambientes"
          [valor]="ambiente()"
          (valorChange)="ambiente.set($event)"
        />
        @if (errores()['ambiente']; as m) {
          <p class="ayuda" role="alert">{{ m }}</p>
        }
        <p class="ayuda" data-proveedor>
          Proveedor de timbrado: {{ emisor()?.proveedor || 'sin configurar' }}.
        </p>
        <div class="acciones">
          <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
            Guardar emisor
          </button>
        </div>
      </form>

      <form class="formulario seccion" novalidate data-sucursal (submit)="guardarSucursal($event)">
        <h3>Lugar de expedición de esta sucursal</h3>
        @if (errorSucursal(); as e) {
          <ui-aviso tono="peligro" data-error>
            {{ e.mensaje }}
            @if (e.recargar) {
              <button uiBoton type="button" (click)="cargar()">Cargar lo vigente</button>
            }
          </ui-aviso>
        }
        <app-campo-de-clave
          etiqueta="Código postal"
          catalogo="c_CodigoPostal"
          [(valor)]="codigoPostal"
          [error]="errores()['codigoPostal'] ?? null"
        />
        <ui-campo
          etiqueta="Zona horaria"
          marcador="Nombre de la zona, como la da el sistema"
          [(valor)]="zonaHoraria"
          [error]="errores()['zonaHoraria'] ?? null"
        />
        <div class="acciones">
          <button uiBoton type="submit" variante="primario" [disabled]="ocupado()">
            Guardar lugar de expedición
          </button>
        </div>
      </form>
    }
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    './estilos.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SeccionEmisor {
  private readonly api = inject(FiscalServicio);
  private readonly notificaciones = inject(NotificacionServicio);

  /** Algo se guardó: la lista de preparación cambia. */
  readonly cambio = output<void>();

  protected readonly ambientes = AMBIENTES;
  protected readonly cargando = signal(true);
  protected readonly ocupado = signal(false);
  protected readonly errorDeCarga = signal<ErrorDeApi | null>(null);
  protected readonly errorEmisor = signal<ErrorDeApi | null>(null);
  protected readonly errorSucursal = signal<ErrorDeApi | null>(null);
  protected readonly errores = signal<Readonly<Record<string, string | null>>>({});

  protected readonly emisor = signal<Emisor | null>(null);
  private readonly sucursal = signal<SucursalFiscal | null>(null);
  protected readonly rfc = signal('');
  protected readonly nombre = signal('');
  protected readonly regimen = signal('');
  protected readonly ambiente = signal<AmbienteFiscal | null>(null);
  protected readonly codigoPostal = signal('');
  protected readonly zonaHoraria = signal('');

  private readonly intentoEmisor = new IntentoLogico();
  private readonly intentoSucursal = new IntentoLogico();

  constructor() {
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    this.cargando.set(true);
    this.errorDeCarga.set(null);
    this.errorEmisor.set(null);
    this.errorSucursal.set(null);
    this.errores.set({});
    const [e, s] = await Promise.all([this.api.obtenerEmisor(), this.api.obtenerSucursal()]);
    this.cargando.set(false);
    // 404 es «todavía no se captura», no un error.
    const fallo = [e, s].find((r) => !r.ok && r.error.clase !== 'no-existe');
    if (fallo && !fallo.ok) {
      this.errorDeCarga.set(fallo.error);
      return;
    }
    this.fijarEmisor(e.ok ? e.valor : null);
    this.fijarSucursal(s.ok ? s.valor : null);
  }

  private fijarEmisor(e: Emisor | null): void {
    this.emisor.set(e);
    this.rfc.set(e?.rfc ?? '');
    this.nombre.set(e?.nombre ?? '');
    this.regimen.set(e?.regimenFiscal ?? '');
    this.ambiente.set(e?.ambiente ?? null);
  }

  private fijarSucursal(s: SucursalFiscal | null): void {
    this.sucursal.set(s);
    this.codigoPostal.set(s?.codigoPostal ?? '');
    this.zonaHoraria.set(s?.zonaHoraria ?? '');
  }

  protected async guardarEmisor(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.errorEmisor.set(null);
    const rfc = this.rfc().trim().toUpperCase();
    const nombre = this.nombre().trim();
    const regimenFiscal = this.regimen().trim();
    const ambiente = this.ambiente();
    this.errores.set({
      rfc: rfc ? null : 'Escribe el RFC.',
      nombre: nombre ? null : 'Escribe el nombre o la razón social.',
      regimenFiscal: regimenFiscal ? null : 'Elige el régimen fiscal.',
      ambiente: ambiente ? null : 'Elige el ambiente.',
    });
    if (!rfc || !nombre || !regimenFiscal || !ambiente) return;
    const actual = this.emisor();
    const cuerpo = {
      rfc,
      nombre,
      regimenFiscal,
      ambiente,
      ...(actual ? { version: actual.version } : {}),
    };
    this.ocupado.set(true);
    const r = await this.intentoEmisor.ejecutar(cuerpo, (k) => this.api.guardarEmisor(cuerpo, k));
    this.ocupado.set(false);
    if (!r.ok) {
      this.errorEmisor.set(r.error);
      this.mostrarDeCampo(r.error, ['rfc', 'nombre', 'regimenFiscal', 'ambiente']);
      return;
    }
    this.fijarEmisor(r.valor);
    this.notificaciones.mostrar('Emisor guardado');
    this.cambio.emit();
  }

  protected async guardarSucursal(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.ocupado()) return;
    this.errorSucursal.set(null);
    const codigoPostal = this.codigoPostal().trim();
    const zonaHoraria = this.zonaHoraria().trim();
    this.errores.set({
      codigoPostal: codigoPostal ? null : 'Escribe el código postal.',
      zonaHoraria: zonaHoraria ? null : 'Escribe la zona horaria.',
    });
    if (!codigoPostal || !zonaHoraria) return;
    const actual = this.sucursal();
    const cuerpo = { codigoPostal, zonaHoraria, ...(actual ? { version: actual.version } : {}) };
    this.ocupado.set(true);
    const r = await this.intentoSucursal.ejecutar(cuerpo, (k) =>
      this.api.guardarSucursal(cuerpo, k),
    );
    this.ocupado.set(false);
    if (!r.ok) {
      this.errorSucursal.set(r.error);
      this.mostrarDeCampo(r.error, ['codigoPostal', 'zonaHoraria']);
      return;
    }
    this.fijarSucursal(r.valor);
    this.notificaciones.mostrar('Lugar de expedición guardado');
    this.cambio.emit();
  }

  private mostrarDeCampo(error: ErrorDeApi, campos: readonly string[]): void {
    this.errores.set(Object.fromEntries(campos.map((c) => [c, errorDeCampo(error, c)])));
  }
}
