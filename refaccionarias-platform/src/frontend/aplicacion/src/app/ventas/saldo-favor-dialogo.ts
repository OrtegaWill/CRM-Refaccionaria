import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { esMayor } from '@nucleo/comun/decimal';
import { EnvioCongelado } from '@nucleo/comun/envio-congelado';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { MENSAJE_COMA, formatearImporte, leerImporte } from '@nucleo/comun/importe';
import { FinanzasServicio } from '@nucleo/finanzas';
import { DevolucionesServicio, VentasServicio } from '@nucleo/ventas';
import type {
  DocumentoDetalle,
  ErrorDeApi,
  ResultadoApi,
  SaldoFavorAplicado,
} from '@nucleo/ventas';
import {
  Aviso,
  Boton,
  Campo,
  DATOS_SUPERPOSICION,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { confirmar } from '../administracion/compartido/confirmacion';
import { guardarCierreDelPanel } from '../inventarios/captura-sesion';
import { PERMISOS_VEN } from './permisos';

export interface DatosDelSaldoFavor {
  readonly documentoId: string;
  readonly folio: string;
  readonly clienteId: string;
}

/** Códigos con los que el servidor dice que lo que la pantalla tenía ya no vale: se vuelve a leer, no se reenvía a ciegas. */
const SE_RELEE = new Set(['core.version_obsoleta', 'ven.documento.sin_saldo']);

const PREGUNTA_SIN_RESPUESTA = {
  titulo: 'Cerrar sin saber si se aplicó',
  mensaje:
    'No se sabe si el saldo a favor quedó aplicado. Antes de repetirlo, revisa lo que falta por cobrar del documento y el saldo a favor del cliente. ¿Cerrar de todos modos?',
  textoConfirmar: 'Cerrar sin saberlo',
  destructiva: true,
} as const;

/**
 * Aplicar el saldo a favor de un cliente a un documento por cobrar (IT-042; SPEC-VEN-003 §5.1 `aplicar-saldo-favor`,
 * SPEC-FIN-001 §5.1). **Lo disponible y lo aplicado los dice el servidor**; la pantalla solo impide pedir más de lo que el
 * servidor dijo que hay o que falta por cobrar, y nunca genera cambio. No es un pago: no pasa por la caja.
 *
 * Respuesta perdida: el envío queda congelado y solo se repite ese mismo (misma clave, mismo `aplicacionId`, misma
 * versión). Al volver a abrir el diálogo el documento se lee de nuevo, con su `saldoPorPagar` y su versión actuales: una
 * aplicación que sí se hizo se ve ahí, y una nueva no puede repetirla porque la versión vieja ya no vale. Con el envío en
 * vuelo o sin respuesta solo se cierra tras confirmar. Quien puede consultar el saldo no aplica sin haberlo leído.
 */
@Component({
  selector: 'app-saldo-favor-dialogo',
  imports: [Aviso, Boton, Campo],
  template: `
    <div class="formulario">
      @if (error(); as e) {
        <ui-aviso tono="peligro" data-error-saldo>{{ e.mensaje }}</ui-aviso>
      }
      @if (resultado(); as r) {
        <ui-aviso tono="correcto" titulo="Saldo a favor aplicado" data-aplicado>
          Se aplicó {{ importe(r.aplicado) }} al documento <code>{{ r.folio }}</code>. Falta por
          cobrar {{ importe(r.saldoPorPagar) }}. Al cliente le quedan
          {{ importe(r.saldoFavorRestante) }} a favor.
          @if (r.pagado) {
            El documento quedó pagado.
          }
        </ui-aviso>
        <div class="acciones">
          <button uiBoton type="button" variante="primario" data-listo (click)="ref.cerrar(true)">
            Listo
          </button>
        </div>
      } @else if (doc(); as d) {
        @if (fase() === 'por-confirmar') {
          <ui-aviso tono="advertencia" titulo="No sabemos si se aplicó" data-por-confirmar>
            No se recibió respuesta. No lo captures de nuevo: repite con los mismos datos.
            <button
              uiBoton
              type="button"
              variante="primario"
              data-reintentar
              (click)="reintentar()"
            >
              Reintentar con los mismos datos
            </button>
          </ui-aviso>
        }
        <dl class="resumen">
          <dt>Documento</dt>
          <dd data-folio>{{ d.folio }}</dd>
          <dt>Por cobrar</dt>
          <dd data-por-cobrar>{{ importe(d.saldoPorPagar) }}</dd>
          <dt>Saldo a favor del cliente</dt>
          <dd data-disponible>
            @if (disponible() !== null) {
              {{ importe(disponible() ?? 0) }}
            } @else {
              {{ sinConsulta() }}
            }
          </dd>
        </dl>
        @if (saldoSinLeer()) {
          <ui-aviso tono="advertencia" data-saldo-sin-leer>
            No se pudo leer el saldo a favor del cliente: no se puede aplicar sin verlo.
            <button uiBoton type="button" data-releer (click)="releer()">Volver a leer</button>
          </ui-aviso>
        }
        <form class="formulario" novalidate (submit)="alEnviar($event)">
          <ui-campo
            etiqueta="Importe a aplicar"
            [valor]="texto()"
            [error]="errorDeImporte()"
            [deshabilitado]="fase() !== 'libre'"
            (valorChange)="cambiar($event)"
          />
          <p class="texto">
            No se genera cambio: solo se aplica hasta lo que falta por cobrar. El resto se cobra
            después en caja.
          </p>
          <div class="acciones">
            <button uiBoton type="button" variante="fantasma" (click)="ref.intentarCerrar(false)">
              Cancelar
            </button>
            <button
              uiBoton
              type="submit"
              variante="primario"
              data-aplicar
              [disabled]="fase() !== 'libre' || importeValido() === null"
            >
              Aplicar saldo a favor
            </button>
          </div>
        </form>
      } @else if (!error()) {
        <p class="texto" role="status">Leyendo el documento…</p>
      }
    </div>
  `,
  styleUrls: ['../ter-cat/estilos.css', './estilos.css'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SaldoFavorDialogo {
  protected readonly datos = inject(DATOS_SUPERPOSICION) as DatosDelSaldoFavor;
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly ventas = inject(VentasServicio);
  private readonly finanzas = inject(FinanzasServicio);
  private readonly dev = inject(DevolucionesServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly envio = new EnvioCongelado<number, ResultadoApi<SaldoFavorAplicado>>();
  /** Estable mientras el diálogo viva: un reintento nunca estrena identificador. */
  private readonly aplicacionId = uuidV7();

  protected readonly doc = signal<DocumentoDetalle | null>(null);
  protected readonly disponible = signal<number | null>(null);
  protected readonly saldoSinLeer = signal(false);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly resultado = signal<SaldoFavorAplicado | null>(null);
  protected readonly fase = signal<'libre' | 'enviando' | 'por-confirmar'>('libre');
  protected readonly texto = signal('');
  /** El texto con el que salió el último envío: ese importe ya no es una captura a medias (lo resolvió el servidor). */
  private enviadoCon: string | null = null;
  private readonly puedeVerSaldo = computed(() =>
    tienePermiso(this.sesion.permisos(), PERMISOS_VEN.saldoFavor),
  );
  protected readonly sinConsulta = computed(() =>
    this.puedeVerSaldo()
      ? 'No se pudo consultar'
      : 'No tienes permiso para consultarlo: el servidor dirá si alcanza',
  );

  /** El importe escrito si es válido; `null` si no (vacío, con coma, cero, más de lo que falta o de lo que hay). */
  protected readonly importeValido = computed<number | null>(() => {
    const d = this.doc();
    const n = leerImporte(this.texto());
    if (!d || this.saldoSinLeer() || n === null || !esMayor(n, 0)) return null;
    if (esMayor(n, d.saldoPorPagar)) return null;
    const disp = this.disponible();
    if (disp !== null && esMayor(n, disp)) return null;
    return n;
  });
  protected readonly errorDeImporte = computed<string | null>(() => {
    const d = this.doc();
    const t = this.texto().trim();
    if (!d || t === '') return null;
    if (t.includes(',')) return MENSAJE_COMA;
    const n = leerImporte(t);
    if (n === null || !esMayor(n, 0))
      return 'Escribe un importe mayor que cero, con punto decimal.';
    if (esMayor(n, d.saldoPorPagar)) return 'No puede ser mayor que lo que falta por cobrar.';
    const disp = this.disponible();
    if (disp !== null && esMayor(n, disp)) return 'El cliente no tiene tanto saldo a favor.';
    return null;
  });

  constructor() {
    // Un importe escrito y aún no enviado no se pierde sin preguntar (IT-1055, como la cancelación y el retiro).
    guardarCierreDelPanel(this.ref, () => {
      const t = this.texto().trim();
      return t !== '' && t !== this.enviadoCon;
    });
    // En vuelo o sin respuesta, la clave y `aplicacionId` viven aquí: no se pierden sin avisar (regla dura 11). Fuera de
    // `libre` sale solo esa pregunta, nunca las dos seguidas.
    const superposicion = inject(SuperposicionServicio);
    const descarte = this.ref.guardia;
    this.ref.guardia = () =>
      this.fase() === 'libre'
        ? descarte
          ? descarte()
          : true
        : confirmar(superposicion, PREGUNTA_SIN_RESPUESTA);
    void this.leer();
  }

  protected importe(n: number): string {
    return formatearImporte(n, this.doc()?.moneda ?? 'MXN');
  }

  protected cambiar(t: string): void {
    if (this.fase() === 'libre') this.texto.set(t);
  }

  protected releer(): void {
    this.error.set(null);
    void this.leer();
  }

  private async leer(): Promise<void> {
    const [d, s] = await Promise.all([
      this.ventas.obtenerDocumento(this.datos.documentoId),
      this.puedeVerSaldo()
        ? this.finanzas.listarSaldosFavor({
            pagina: 1,
            tamano: 1,
            terceroId: this.datos.clienteId,
            conSaldo: true,
          })
        : Promise.resolve(null),
    ]);
    if (!d.ok) {
      this.error.set(d.error);
      return;
    }
    this.doc.set(d.valor);
    this.disponible.set(s?.ok ? s.valor.saldoTotal : null);
    this.saldoSinLeer.set(s !== null && !s.ok);
    if (d.valor.estado !== 'confirmado' || d.valor.saldoPorPagar <= 0)
      this.error.set({
        clase: 'regla',
        mensaje: 'El documento ya no tiene saldo por cobrar.',
        recargar: false,
      });
  }

  protected alEnviar(evento: Event): void {
    evento.preventDefault();
    void this.aplicar();
  }

  protected async aplicar(): Promise<void> {
    const d = this.doc();
    const n = this.importeValido();
    if (!d || n === null || this.fase() !== 'libre') return;
    this.error.set(null);
    this.fase.set('enviando');
    this.enviadoCon = this.texto().trim();
    const cuerpo = { aplicacionId: this.aplicacionId, importe: n, version: d.version };
    const r = await this.envio.enviar(n, (k) =>
      this.dev.aplicarSaldoFavor(this.datos.documentoId, cuerpo, k),
    );
    if (r) await this.resolver(r.destino, r.resultado);
  }

  protected async reintentar(): Promise<void> {
    if (this.fase() === 'enviando') return;
    this.fase.set('enviando');
    const r = await this.envio.reintentar();
    if (r) await this.resolver(r.destino, r.resultado);
    else this.fase.set('libre');
  }

  private async resolver(
    destino: 'aplicado' | 'no-aplicado' | 'por-confirmar',
    r: ResultadoApi<SaldoFavorAplicado>,
  ): Promise<void> {
    if (destino === 'por-confirmar') {
      this.fase.set('por-confirmar');
      return;
    }
    this.fase.set('libre');
    if (r.ok) {
      this.resultado.set(r.valor);
      return;
    }
    // Rechazada, el dinero no se aplicó: el importe vuelve a contar como captura sin guardar y Esc pregunta (IT-1055,
    // retoque del revisor). «Ya estaba aplicada» sí es dinero aplicado: no se pregunta.
    if (destino === 'no-aplicado' && r.error.codigo !== 'ven.aplicacion.ya_registrada')
      this.enviadoCon = null;
    // «Ya estaba aplicada» no es un fallo: lo aplicado lo dice el documento, que se vuelve a leer.
    this.error.set(r.error);
    const disp = r.error.cuerpo?.['disponible'];
    if (typeof disp === 'number') this.disponible.set(disp);
    if (SE_RELEE.has(r.error.codigo ?? '') || r.error.codigo === 'ven.aplicacion.ya_registrada')
      await this.leer();
  }
}
