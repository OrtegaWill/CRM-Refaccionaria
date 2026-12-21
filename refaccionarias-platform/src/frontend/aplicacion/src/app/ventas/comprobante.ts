import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { DomSanitizer } from '@angular/platform-browser';
import { PosServicio } from '@nucleo/pos';
import type { Comprobante, ErrorDeApi } from '@nucleo/pos';
import {
  Aviso,
  Boton,
  DATOS_SUPERPOSICION,
  Esqueleto,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { Segmentado } from '@ui/pesados';
import {
  ImpresionServicio,
  paginaDeComprobante,
  textoDeComprobante,
  type FormatoDeImpresion,
} from './impresion';

export interface DatosDeComprobante {
  readonly documentoId: string;
  /** `false` solo en la primera impresión; toda reimpresión es `true` y queda en bitácora (`pos.comprobante.reimpreso`). */
  readonly copia: boolean;
  /** Sin ella es el comprobante de una venta. */
  readonly clase?: ClaseDeComprobante;
  /** Los pagos de reembolso de la operación que se imprime; sin ellos el servidor no distingue los anteriores. */
  readonly reembolsoPagoIds?: readonly string[];
}

/** `reembolso` es el de un anticipo; `reembolsoVenta`, el de una devolución o cancelación (IT-244, H9). */
export type ClaseDeComprobante = 'abono' | 'anticipo' | 'reembolso' | 'reembolsoVenta';

const esReembolso = (c: ClaseDeComprobante | undefined) =>
  c === 'reembolso' || c === 'reembolsoVenta';

const SIN_COMPROBANTE_DE_ANTICIPO =
  'No hay comprobante disponible para este anticipo. El anticipo sigue registrado.';

// La impresora del negocio es térmica de 80 mm (DEC-136): es el ancho por omisión y 58 queda como opción. Se imprime por el
// controlador de Windows desde el navegador; no hay comandos directos a la impresora ni al cajón.
const FORMATOS = [
  { valor: '80' as FormatoDeImpresion, etiqueta: 'Ticket 80 mm' },
  { valor: 'carta' as FormatoDeImpresion, etiqueta: 'Tamaño Carta' },
  { valor: '58' as FormatoDeImpresion, etiqueta: '58 mm' },
];

/** Clave de la preferencia de formato, por equipo (DEC-294). */
export const CLAVE_FORMATO_COMPROBANTE = 'plataforma.comprobante.formato';

function formatoGuardado(): FormatoDeImpresion {
  try {
    const v = globalThis.localStorage?.getItem(CLAVE_FORMATO_COMPROBANTE);
    return v === 'carta' || v === '58' || v === '80' ? v : '80';
  } catch {
    return '80';
  }
}

/**
 * Comprobante (IT-033; SPEC-POS-001 §5.1): vista e impresión desde el navegador en ticket de 80 mm, carta y 58 mm (DEC-294). Pide los datos una sola vez
 * (cambiar el ancho no vuelve a pedirlos, porque cada pedido con `copia=true` queda en bitácora). La venta ya está
 * registrada: si la impresión falla se dice y se puede reimprimir.
 */
@Component({
  selector: 'app-comprobante',
  imports: [Aviso, Boton, Esqueleto, Segmentado],
  template: `
    <div class="formulario">
      @if (cargando()) {
        <ui-esqueleto tipo="lineas" [cantidad]="6" texto="Cargando el comprobante" />
      } @else if (error(); as e) {
        <ui-aviso tono="peligro" data-error-comprobante>
          @if (!datos.clase) {
            {{ e.mensaje }} La venta ya está registrada.
          } @else if (datos.clase === 'abono') {
            {{ e.mensaje }} El abono sigue registrado.
          } @else if (datos.clase === 'reembolsoVenta') {
            @if (e.clase === 'no-existe') {
              No hay comprobante disponible para este reembolso. El reembolso sigue registrado.
            } @else {
              {{ e.mensaje }} El reembolso ya está registrado.
            }
          } @else if (e.clase === 'no-existe') {
            {{ sinComprobante }}
          } @else {
            {{ e.mensaje }} El anticipo ya está registrado.
          }
          <button uiBoton type="button" (click)="cargar()">Reintentar</button>
        </ui-aviso>
      } @else if (sinReembolso()) {
        <ui-aviso tono="advertencia" data-sin-reembolso>
          El servidor no tiene ningún reembolso en caja para
          {{ datos.clase === 'reembolsoVenta' ? 'esta venta' : 'este anticipo' }}.
        </ui-aviso>
      } @else if (texto(); as t) {
        <ui-segmentado
          etiqueta="Ancho del papel"
          [opciones]="formatos"
          [valor]="formato()"
          (valorChange)="cambiarFormato($event)"
        />
        @if (formato() === 'carta') {
          <iframe
            class="hoja-carta"
            data-papel
            data-formato="carta"
            title="Vista previa del comprobante en tamaño carta"
            sandbox=""
            [srcdoc]="paginaCarta()"
          ></iframe>
        } @else {
          <pre class="papel" data-papel [attr.data-formato]="formato()">{{ t }}</pre>
        }
      }
      @if (fallaImpresion()) {
        <ui-aviso tono="advertencia" data-falla-impresion>
          @if (datos.clase === 'abono') {
            No se pudo imprimir. El abono sigue registrado: reintenta o reimprime desde Abonos.
          } @else if (datos.clase === 'reembolsoVenta') {
            No se pudo imprimir. El reembolso ya está registrado: reintenta o reimprime desde
            Ventas.
          } @else if (datos.clase) {
            No se pudo imprimir. El anticipo ya está registrado: reintenta o reimprime desde
            Anticipos.
          } @else {
            No se pudo imprimir. La venta ya está registrada: reintenta o reimprime desde Ventas.
          }
        </ui-aviso>
      }
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" data-cerrar (click)="ref.cerrar()">
          Cerrar
        </button>
        <button
          uiBoton
          type="button"
          variante="primario"
          data-imprimir-ticket
          [disabled]="!texto()"
          (click)="imprimir()"
        >
          Imprimir
        </button>
      </div>
    </div>
  `,
  styleUrl: './estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ComprobanteDialogo {
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeComprobante;
  protected readonly ref = inject<RefSuperposicion<void>>(RefSuperposicion);
  private readonly api = inject(PosServicio);
  private readonly impresion = inject(ImpresionServicio);
  private readonly saneador = inject(DomSanitizer);

  protected readonly formatos = FORMATOS;
  protected readonly sinComprobante = SIN_COMPROBANTE_DE_ANTICIPO;
  protected readonly formato = signal<FormatoDeImpresion>(formatoGuardado());
  protected readonly cargando = signal(true);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly fallaImpresion = signal(false);
  private readonly comprobante = signal<Comprobante | null>(null);
  protected readonly sinReembolso = computed(() => {
    const c = this.comprobante();
    return esReembolso(this.datos.clase) && c !== null && !c.reembolsos?.length;
  });
  protected readonly texto = computed(() => {
    const c = this.comprobante();
    if (!c || this.sinReembolso()) return null;
    const f = this.formato();
    return f === 'carta' ? 'carta' : textoDeComprobante(c, f, esReembolso(this.datos.clase));
  });
  /** La misma página que se imprime en carta (DEC-294), en un marco aislado. Todo texto ya va escapado. */
  protected readonly paginaCarta = computed(() => {
    const c = this.comprobante();
    return c && this.formato() === 'carta'
      ? this.saneador.bypassSecurityTrustHtml(
          paginaDeComprobante(c, 'carta', esReembolso(this.datos.clase)),
        )
      : '';
  });

  constructor() {
    void this.cargar();
  }

  protected async cargar(): Promise<void> {
    this.cargando.set(true);
    this.error.set(null);
    const r = await this.api.comprobante(
      this.datos.documentoId,
      this.datos.copia,
      this.formato() === 'carta' ? '80' : (this.formato() as '58' | '80'),
      this.datos.reembolsoPagoIds,
    );
    this.cargando.set(false);
    if (r.ok) this.comprobante.set(r.valor);
    else this.error.set(r.error);
  }

  protected cambiarFormato(f: FormatoDeImpresion | null): void {
    if (!f) return;
    this.formato.set(f);
    try {
      globalThis.localStorage?.setItem(CLAVE_FORMATO_COMPROBANTE, f);
    } catch {
      // Sin almacenamiento la preferencia no se guarda; el formato elegido sigue valiendo en esta vista.
    }
  }

  protected imprimir(): void {
    const c = this.comprobante();
    if (!c || !this.texto()) return;
    this.fallaImpresion.set(
      !this.impresion.imprimir(
        paginaDeComprobante(c, this.formato(), esReembolso(this.datos.clase)),
      ),
    );
  }
}

const DE_QUE: Readonly<Record<ClaseDeComprobante, string>> = {
  abono: ' del abono',
  anticipo: ' del anticipo',
  reembolso: ' de reembolso',
  reembolsoVenta: ' de reembolso',
};

/** Abre el comprobante de una venta o, con `clase`, el de un abono, un anticipo o su reembolso. */
export function abrirComprobante(
  superposicion: SuperposicionServicio,
  documentoId: string,
  copia: boolean,
  clase?: ClaseDeComprobante,
  reembolsoPagoIds?: readonly string[],
): RefSuperposicion<void> {
  return superposicion.abrirDialogo<void, DatosDeComprobante>(ComprobanteDialogo, {
    titulo: (copia ? 'Reimprimir comprobante' : 'Comprobante') + (clase ? DE_QUE[clase] : ''),
    datos: {
      documentoId,
      copia,
      ...(clase ? { clase } : {}),
      ...(reembolsoPagoIds?.length ? { reembolsoPagoIds } : {}),
    },
    ancho: 'amplio',
  });
}
