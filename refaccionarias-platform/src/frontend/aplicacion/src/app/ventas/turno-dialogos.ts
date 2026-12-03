import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MENSAJE_COMA, formatearImporte, leerImporte } from '@nucleo/comun/importe';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { IntentoLogico } from '@nucleo/idempotencia/idempotencia';
import { PosServicio } from '@nucleo/pos';
import type { Corte, ErrorDeApi, RespuestaDeCorte, TipoDeMovimiento, Turno } from '@nucleo/pos';
import { Aviso, Boton, Campo, DATOS_SUPERPOSICION, RefSuperposicion } from '@ui';
import { Segmentado, Selector } from '@ui/pesados';
import { FormasDePago, MENSAJE_SIN_MOTIVOS_DE_CAJA, MotivosDeCaja } from './catalogos-pos';
import { Declaracion, declaradoDe } from './declaracion';
import { guardarCierreDelPanel } from '../inventarios/captura-sesion';

// ---------------------------------------------------------------------------------------------------------------------
// Movimiento de caja
// ---------------------------------------------------------------------------------------------------------------------

const TIPOS: readonly { valor: TipoDeMovimiento; etiqueta: string }[] = [
  { valor: 'entrada', etiqueta: 'Entrada' },
  { valor: 'salida', etiqueta: 'Salida' },
  { valor: 'retiro', etiqueta: 'Retiro' },
];

/**
 * Entrada, salida o retiro de efectivo del turno (SPEC-POS-001 §5.1). Lleva su identificador (`movimientoId`) y no se edita
 * ni se borra: un movimiento mal capturado se corrige con el contrario. Los motivos son del negocio: sin ninguno no se guarda.
 * Una salida mayor que el efectivo la rechaza el servidor sin revelar cuánto hay.
 */
@Component({
  selector: 'app-movimiento-dialogo',
  imports: [Aviso, Boton, Campo, Segmentado, Selector],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      @if (motivos.sinMotivos()) {
        <ui-aviso tono="advertencia" data-sin-motivos>{{ sinMotivos }}</ui-aviso>
      } @else if (motivos.error(); as e) {
        <ui-aviso tono="peligro">{{ e.mensaje }}</ui-aviso>
      }
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-movimiento>{{ e.mensaje }}</ui-aviso>
      }
      <ui-segmentado
        etiqueta="Tipo de movimiento"
        [opciones]="tipos"
        [valor]="tipo()"
        (valorChange)="cambiarTipo($event)"
      />
      <ui-campo etiqueta="Importe" [(valor)]="importe" [error]="errores()['importe'] ?? null" />
      <ui-selector
        etiqueta="Motivo"
        marcador="Elige un motivo"
        [opciones]="motivos.opciones()"
        [error]="errores()['motivo'] ?? null"
        [(valor)]="motivoId"
      />
      <ui-campo etiqueta="Observaciones (opcional)" [(valor)]="observaciones" />
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.intentarCerrar()">
          Cancelar
        </button>
        <button
          uiBoton
          type="submit"
          variante="primario"
          data-guardar-movimiento
          [disabled]="guardando() || motivos.sinMotivos()"
        >
          Registrar
        </button>
      </div>
    </form>
  `,
  styleUrl: './estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MovimientoDialogo {
  private readonly datos = inject(DATOS_SUPERPOSICION) as { turnoId: string };
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly api = inject(PosServicio);
  protected readonly motivos = inject(MotivosDeCaja);
  protected readonly sinMotivos = MENSAJE_SIN_MOTIVOS_DE_CAJA;
  protected readonly tipos = TIPOS;
  protected readonly tipo = signal<TipoDeMovimiento>('retiro');
  protected readonly importe = signal('');
  protected readonly motivoId = signal<string | null>(null);
  protected readonly observaciones = signal('');
  protected readonly errores = signal<Readonly<Record<string, string>>>({});
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly guardando = signal(false);
  private readonly movimientoId = uuidV7();
  private readonly intento = new IntentoLogico();

  constructor() {
    void this.motivos.asegurar();
    guardarCierreDelPanel(
      this.ref,
      () => this.importe().trim() !== '' || this.observaciones().trim() !== '',
    );
  }

  protected cambiarTipo(t: TipoDeMovimiento | null): void {
    if (t) this.tipo.set(t);
  }

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.guardando()) return;
    const n = leerImporte(this.importe());
    const e: Record<string, string> = {};
    if (n === null || n === 0)
      e['importe'] = this.importe().includes(',')
        ? MENSAJE_COMA
        : 'Escribe un importe mayor que cero, con punto decimal y dos decimales como máximo.';
    if (!this.motivoId()) e['motivo'] = 'Elige el motivo del movimiento.';
    this.errores.set(e);
    if (Object.keys(e).length) return;
    this.guardando.set(true);
    this.error.set(null);
    const cuerpo = {
      movimientoId: this.movimientoId,
      tipo: this.tipo(),
      importe: n as number,
      motivoId: this.motivoId() as string,
      ...(this.observaciones().trim() ? { observaciones: this.observaciones().trim() } : {}),
    };
    const r = await this.intento.ejecutar(cuerpo, (k) =>
      this.api.registrarMovimiento(this.datos.turnoId, cuerpo, k),
    );
    this.guardando.set(false);
    if (r.ok) this.ref.cerrar(true);
    else this.error.set(r.error);
  }
}

// ---------------------------------------------------------------------------------------------------------------------
// Arqueo
// ---------------------------------------------------------------------------------------------------------------------

/**
 * Arqueo a ciegas (FR-POS-007): se cuenta y se declara por forma de pago, sin ver cuánto debería haber, ni en la pantalla ni
 * en la respuesta. No cierra nada y se puede repetir; cada uno se guarda y queda en bitácora.
 */
@Component({
  selector: 'app-arqueo-dialogo',
  imports: [Aviso, Boton, Declaracion],
  template: `
    <form class="formulario" novalidate (submit)="guardar($event)">
      <ui-aviso tono="informacion">
        El arqueo es a ciegas: cuenta lo que hay y escríbelo. No verás cuánto debería haber hasta
        cerrar el turno.
      </ui-aviso>
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-arqueo>{{ e.mensaje }}</ui-aviso>
      }
      @if (listo()) {
        <ui-aviso tono="correcto" data-arqueo-registrado>Arqueo registrado.</ui-aviso>
      }
      <app-declaracion [(textos)]="textos" [mostrarErrores]="intentado()" />
      <div class="acciones">
        <button uiBoton type="button" variante="fantasma" (click)="ref.cerrar(listo())">
          {{ listo() ? 'Cerrar' : 'Cancelar' }}
        </button>
        <button
          uiBoton
          type="submit"
          variante="primario"
          data-guardar-arqueo
          [disabled]="guardando() || formas.lista().length === 0"
        >
          Registrar arqueo
        </button>
      </div>
    </form>
  `,
  styleUrl: './estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ArqueoDialogo {
  private readonly datos = inject(DATOS_SUPERPOSICION) as { turnoId: string };
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly api = inject(PosServicio);
  protected readonly formas = inject(FormasDePago);
  protected readonly textos = signal<Readonly<Record<string, string>>>({});
  protected readonly intentado = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly guardando = signal(false);
  protected readonly listo = signal(false);
  private arqueoId = uuidV7();
  private readonly intento = new IntentoLogico();

  protected async guardar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.guardando()) return;
    this.intentado.set(true);
    const declarado = declaradoDe(this.formas.lista(), this.textos());
    if (!declarado) return;
    this.guardando.set(true);
    this.error.set(null);
    const cuerpo = { arqueoId: this.arqueoId, declarado };
    const r = await this.intento.ejecutar(cuerpo, (k) =>
      this.api.hacerArqueo(this.datos.turnoId, cuerpo, k),
    );
    this.guardando.set(false);
    if (r.ok) {
      // Un arqueo nuevo es otro registro: otro identificador. El anterior ya quedó guardado.
      this.listo.set(true);
      this.arqueoId = uuidV7();
      this.textos.set({});
    } else this.error.set(r.error);
  }
}

// ---------------------------------------------------------------------------------------------------------------------
// Corte
// ---------------------------------------------------------------------------------------------------------------------

export interface DatosDeCorteDialogo {
  readonly turno: Turno;
  /** El corte lo hace un supervisor sobre el turno de otra persona: el motivo es obligatorio (DEC-149). */
  readonly ajeno?: boolean;
}

const CODIGO_MOTIVO_REQUERIDO = 'pos.turno.motivo_requerido';
const MAXIMO_DEL_MOTIVO = 300;

const CODIGO_CORTE_REGISTRADO = 'pos.corte.ya_registrado';

/**
 * Cierre del turno con corte a ciegas (BR-POS-003, FR-POS-007). Antes del cierre no hay esperado en ninguna parte; la
 * respuesta del cierre trae lo esperado y las diferencias, y recién entonces se muestran. Una diferencia sobre la tolerancia
 * pide la autorización de un supervisor: el diálogo de autorización la atiende y reenvía con la misma clave; si queda
 * pendiente, se dice y se repite con los mismos datos (mismo `corteId`).
 */
@Component({
  selector: 'app-corte-dialogo',
  imports: [Aviso, Boton, Campo, Declaracion],
  template: `
    @if (resultado(); as r) {
      <div class="formulario" data-corte-cerrado>
        <ui-aviso tono="correcto" titulo="Turno cerrado">
          El corte quedó registrado. Esto es lo que había que tener y lo que contaste.
        </ui-aviso>
        <table class="tabla-simple">
          <caption class="texto">
            Esperado, contado y diferencia por forma de pago
          </caption>
          <thead>
            <tr>
              <th scope="col">Forma de pago</th>
              <th scope="col" class="cifra">Esperado</th>
              <th scope="col" class="cifra">Contado</th>
              <th scope="col" class="cifra">Diferencia</th>
            </tr>
          </thead>
          <tbody>
            @for (f of filas(r.corte); track f.clave) {
              <tr>
                <th scope="row">{{ f.nombre }}</th>
                <td class="cifra">{{ importe(f.esperado) }}</td>
                <td class="cifra">{{ importe(f.declarado) }}</td>
                <td class="cifra" data-diferencia>{{ importe(f.diferencia) }}</td>
              </tr>
            }
          </tbody>
        </table>
        @if (r.corte.realizadoPor.id !== r.turno.cajero.id) {
          <p class="texto" data-corte-ajeno>
            Turno de {{ r.turno.cajero.nombre }}. Lo cerró {{ r.corte.realizadoPor.nombre }}
            @if (r.corte.motivo) {
              . Motivo: {{ r.corte.motivo }}
            }
          </p>
        }
        @for (a of r.advertencias ?? []; track a.codigo) {
          <ui-aviso tono="advertencia" data-advertencia-corte>
            @if (a.codigo === 'pos.corte.pendientes_de_cobro') {
              Dejaste {{ a.cantidad }} documentos pendientes de cobro. Cóbralos o cancélalos con
              autorización.
            } @else {
              {{ a.mensaje ?? a.codigo }}
            }
          </ui-aviso>
        }
        <div class="acciones">
          <button
            uiBoton
            type="button"
            variante="primario"
            data-cerrar-corte
            (click)="ref.cerrar(r)"
          >
            Listo
          </button>
        </div>
      </div>
    } @else {
      <form class="formulario" novalidate (submit)="cerrar($event)">
        <ui-aviso tono="advertencia">
          Al cerrar el turno ya no podrás cobrar con él. Cuenta lo que hay por forma de pago y
          escríbelo: no verás cuánto debería haber hasta que cierres.
        </ui-aviso>
        @if (datos.ajeno) {
          <ui-aviso tono="informacion" data-corte-de-otro>
            Vas a cerrar el turno de {{ datos.turno.cajero.nombre }}. Queda registrado que lo
            cerraste tú y el motivo que escribas.
          </ui-aviso>
          <ui-campo
            etiqueta="Motivo del corte (obligatorio)"
            [(valor)]="motivo"
            [error]="errorMotivo()"
          />
        }
        @if (pendienteDeAutorizar()) {
          <ui-aviso tono="advertencia" data-corte-pendiente>
            Otra persona debe autorizar este corte. Cuando lo autorice, vuelve a cerrar con los
            mismos datos.
          </ui-aviso>
        }
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error-corte>{{ e.mensaje }}</ui-aviso>
        }
        <app-declaracion [(textos)]="textos" [mostrarErrores]="intentado()" />
        <ui-campo etiqueta="Observaciones (opcional)" [(valor)]="observaciones" />
        <div class="acciones">
          <button
            uiBoton
            type="button"
            variante="fantasma"
            [disabled]="guardando()"
            (click)="ref.intentarCerrar()"
          >
            Cancelar
          </button>
          <button
            uiBoton
            type="submit"
            variante="destructivo"
            data-cerrar-turno
            [disabled]="guardando() || formas.lista().length === 0"
          >
            {{ guardando() ? 'Cerrando…' : 'Cerrar turno' }}
          </button>
        </div>
      </form>
    }
  `,
  styleUrl: './estilos.css',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CorteDialogo {
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDeCorteDialogo;
  protected readonly ref = inject<RefSuperposicion<RespuestaDeCorte>>(RefSuperposicion);
  private readonly api = inject(PosServicio);
  protected readonly formas = inject(FormasDePago);
  protected readonly textos = signal<Readonly<Record<string, string>>>({});
  protected readonly observaciones = signal('');
  protected readonly motivo = signal('');
  protected readonly errorMotivo = signal<string | null>(null);
  protected readonly intentado = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly guardando = signal(false);
  protected readonly pendienteDeAutorizar = signal(false);
  protected readonly resultado = signal<RespuestaDeCorte | null>(null);
  protected readonly importe = (n: number) => formatearImporte(n);
  private corteId = uuidV7();
  private readonly intento = new IntentoLogico();

  /** El esperado solo existe después del cierre: esta tabla se arma con la respuesta del cierre y de ninguna otra parte. */
  protected readonly filas = (c: Corte) =>
    c.declarado.map((d) => ({
      clave: d.formaPagoId,
      nombre:
        this.formas.lista().find((f) => f.clave === d.formaPagoId)?.descripcion ?? d.formaPagoId,
      declarado: d.importe,
      esperado: c.esperado.find((e) => e.formaPagoId === d.formaPagoId)?.importe ?? 0,
      diferencia: c.diferencia.find((x) => x.formaPagoId === d.formaPagoId)?.importe ?? 0,
    }));

  constructor() {
    guardarCierreDelPanel(this.ref, () =>
      Object.values(this.textos()).some((t) => t.trim() !== ''),
    );
    // Mientras se cierra no se cierra el diálogo: la respuesta del corte debe llegar aquí.
    const guardia = this.ref.guardia;
    this.ref.guardia = () => !this.guardando() && (guardia ? guardia() : true);
  }

  protected async cerrar(evento: Event): Promise<void> {
    evento.preventDefault();
    if (this.guardando()) return;
    this.intentado.set(true);
    const declarado = declaradoDe(this.formas.lista(), this.textos());
    const motivo = this.motivo().trim();
    this.errorMotivo.set(
      this.datos.ajeno && !motivo
        ? 'Escribe el motivo del corte.'
        : motivo.length > MAXIMO_DEL_MOTIVO
          ? `El motivo admite hasta ${MAXIMO_DEL_MOTIVO} caracteres.`
          : null,
    );
    if (!declarado || this.errorMotivo()) return;
    this.guardando.set(true);
    this.error.set(null);
    this.pendienteDeAutorizar.set(false);
    const cuerpo = {
      corteId: this.corteId,
      declarado,
      ...(this.observaciones().trim() ? { observaciones: this.observaciones().trim() } : {}),
      ...(this.datos.ajeno ? { motivo } : {}),
      version: this.datos.turno.version,
    };
    const r = await this.intento.ejecutar(cuerpo, (k) =>
      this.api.hacerCorte(this.datos.turno.id, cuerpo, k),
    );
    this.guardando.set(false);
    if (r.ok) {
      this.resultado.set(r.valor);
      return;
    }
    if (r.error.clase === 'autorizacion') this.pendienteDeAutorizar.set(true);
    else if (r.error.codigo === CODIGO_MOTIVO_REQUERIDO)
      this.error.set({ ...r.error, mensaje: 'Escribe el motivo del corte.' });
    else if (r.error.clase === 'no-existe' && this.datos.ajeno)
      this.error.set({
        ...r.error,
        mensaje:
          'No puedes cerrar ese turno: ya no existe o no está a tu alcance. Actualiza la lista.',
      });
    else if (r.error.codigo === CODIGO_CORTE_REGISTRADO)
      this.error.set({
        ...r.error,
        mensaje: 'Ese corte ya estaba registrado. Actualiza la pantalla.',
      });
    else this.error.set(r.error);
  }
}
