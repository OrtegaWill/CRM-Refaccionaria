import { Dialog } from '@angular/cdk/dialog';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  effect,
  inject,
  input,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { AtajosServicio, ENTORNO, SesionServicio, tienePermiso } from '@nucleo';
import { FiscalServicio } from '@nucleo/fiscal';
import type { ErrorDeApi, EstadoFiscalDeDocumento } from '@nucleo/fiscal';
import { Boton, Insignia, SuperposicionServicio, Tecla } from '@ui';
import { estadoEnLaVenta } from './comprobante-comun';
import { abrirComprobanteFiscal } from './comprobante-panel';
import { DatosDeFacturar, FacturarDialogo } from './facturar-dialogo';
import { PERMISOS_FIS } from './permisos';

/**
 * El estado fiscal de una venta y su botón de facturar (IT-091; SPEC-FIS-001 §6.1 punto 17). Con la bandera `fis`
 * apagada o sin permisos de FIS no pinta nada ni pide nada. Una falla aquí no detiene la venta.
 *
 * `Alt+U` hace lo mismo que el botón (IT-166, DEC-201): la tecla existe solo mientras el botón está a la vista y solo
 * atiende cuando su panel o diálogo es el de arriba, así que con otro encima (también el de facturar) no hace nada.
 */
@Component({
  selector: 'app-estado-fiscal',
  imports: [Boton, Insignia, Tecla],
  template: `
    @if (visible()) {
      <div class="fila-acciones" data-estado-fiscal #contenedor tabindex="-1">
        @if (insignia(); as i) {
          <span role="status"><ui-insignia [tono]="i.tono" [texto]="i.texto" /></span>
        }
        @if (error(); as e) {
          <span role="status" data-error-estado>No se supo el estado fiscal: {{ e.mensaje }}</span>
          <button uiBoton type="button" variante="fantasma" (click)="consultar()">
            Reintentar
          </button>
        }
        @if (puedeFacturar()) {
          <button uiBoton type="button" data-facturar-venta (click)="facturar()">
            Facturar <kbd uiTecla>Alt+U</kbd>
          </button>
        }
        @if (comprobanteVisible(); as id) {
          <button uiBoton type="button" data-ver-factura (click)="ver(id)">Ver factura</button>
        }
      </div>
    }
  `,
  styleUrls: ['../ter-cat/estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class EstadoFiscal {
  private readonly encendida = inject(ENTORNO).banderas?.fis === true;
  private readonly api = inject(FiscalServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly dialogos = inject(Dialog);
  private readonly atajos = inject(AtajosServicio);
  private readonly inyector = inject(Injector);
  private readonly contenedor = viewChild<ElementRef<HTMLElement>>('contenedor');

  readonly documentoId = input.required<string>();
  /** Falso cuando la venta aún no admite factura (cancelada, devuelta por completo o sin cobrar). */
  readonly facturable = input(true);

  private readonly estado = signal<EstadoFiscalDeDocumento | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  private numero = 0;

  private readonly puedeEmitir = computed(
    () => this.encendida && tienePermiso(this.sesion.permisos(), PERMISOS_FIS.emitir),
  );
  private readonly puedeConsultar = computed(
    () => this.encendida && tienePermiso(this.sesion.permisos(), PERMISOS_FIS.consultar),
  );
  protected readonly visible = computed(() => this.puedeEmitir() || this.puedeConsultar());
  protected readonly insignia = computed(() => {
    const e = this.estado();
    return e ? estadoEnLaVenta(e) : null;
  });
  protected readonly puedeFacturar = computed(() => {
    if (!this.puedeEmitir() || !this.facturable()) return false;
    // Sin permiso de consulta no hay estado: el servidor responde si ya estaba facturada.
    return !this.puedeConsultar() || this.estado()?.amparado === false;
  });
  protected readonly comprobanteVisible = computed(() => {
    const e = this.estado();
    return this.puedeConsultar() && e?.amparado ? (e.comprobanteId ?? null) : null;
  });

  constructor() {
    effect(() => {
      this.documentoId();
      if (this.puedeConsultar()) untracked(() => void this.consultar());
    });
    effect((alLimpiar) => {
      if (!this.puedeFacturar()) return;
      alLimpiar(
        untracked(() =>
          this.atajos.registrar({
            tecla: 'Alt+U',
            alcance: 'dialogo',
            descripcion: 'Facturar',
            accion: () => this.facturarPorTecla(),
          }),
        ),
      );
    });
  }

  protected async consultar(): Promise<void> {
    const mia = ++this.numero;
    const id = this.documentoId();
    this.error.set(null);
    if (this.estado()?.documentoId !== id) this.estado.set(null);
    const r = await this.api.estadoDeDocumento(id);
    if (mia !== this.numero) return;
    if (r.ok) this.estado.set(r.valor);
    else this.error.set(r.error);
  }

  protected facturar(): void {
    const ref = this.superposicion.abrirDialogo<void, DatosDeFacturar>(FacturarDialogo, {
      titulo: 'Facturar',
      datos: { documentoId: this.documentoId() },
      ancho: 'amplio',
    });
    ref.cerrado.subscribe(() => this.releer());
  }

  /** `false` deja pasar la tecla: sin botón, o con otro panel o diálogo encima de este. */
  private facturarPorTecla(): boolean {
    const propio = this.contenedor()?.nativeElement;
    const arriba = this.dialogos.openDialogs.at(-1);
    if (!this.puedeFacturar() || !propio || !arriba?.overlayRef.overlayElement.contains(propio))
      return false;
    this.facturar();
    return true;
  }

  protected ver(id: string): void {
    abrirComprobanteFiscal(this.superposicion, id).cerrado.subscribe(() => this.releer());
  }

  private releer(): void {
    if (this.puedeConsultar()) void this.consultar().then(() => this.enfocarTrasRelectura());
  }

  /**
   * Tras facturar, el botón «Facturar» desaparece y el foco se pierde con él. Se pasa al «Ver factura» si existe; si no,
   * al contenedor del estado. Solo se mueve si el foco ya no está dentro del estado (no se roba el de otro lugar).
   */
  private enfocarTrasRelectura(): void {
    afterNextRender(
      () => {
        const el = this.contenedor()?.nativeElement;
        if (!el) return;
        const activo = document.activeElement;
        if (activo !== null && activo !== document.body && el.contains(activo)) return;
        const ver = el.querySelector<HTMLButtonElement>('[data-ver-factura]');
        (ver ?? el).focus();
      },
      { injector: this.inyector },
    );
  }
}
