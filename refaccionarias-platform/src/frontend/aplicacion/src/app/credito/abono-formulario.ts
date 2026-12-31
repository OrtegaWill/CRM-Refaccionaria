import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  inject,
  signal,
} from '@angular/core';
import { SesionServicio, tienePermiso } from '@nucleo';
import { guardarFormato, leerFormatoGuardado } from '@nucleo/tema/preferencia-comprobante';
import { esMayor, sumar } from '@nucleo/comun/decimal';
import { uuidV7 } from '@nucleo/comun/identificadores';
import { MENSAJE_COMA, leerImporte } from '@nucleo/comun/importe';
import { FinanzasServicio } from '@nucleo/finanzas';
import type {
  Abono,
  AplicacionDeAbono,
  AplicacionSolicitada,
  CobroDeAbonoPeticion,
  DatosDeDescuentoNoLiquida,
  DatosDeExcedeAdeudo,
  DatosDeExcedeSaldo,
  DescuentoSolicitado,
  DocumentoPorCobrar,
  ErrorDeApi,
  Excedente,
  TipoDeDescuento,
} from '@nucleo/finanzas';
import { ETIQUETA_DESCUENTO_POR_LIQUIDACION } from '@nucleo/finanzas/finanzas.mensajes';
import {
  PosServicio,
  cobrosDeOtraPestana,
  cobrosPendientesDe,
  cobrosSinResolver,
  duenoDeEstaPestana,
  pestanaViva,
} from '@nucleo/pos';
import type { EntradaDeDiario } from '@nucleo/pos';
import { crearDiario, esTexto } from '@nucleo/comun/diario-de-envios';
import type { EntradaBase } from '@nucleo/comun/diario-de-envios';
import { AVISO_SIN_PESTANA, pestanaDisponible } from '@nucleo/comun/operacion-con-diario';
import type { PagoPeticion } from '@nucleo/pos';
import { VentasServicio } from '@nucleo/ventas';
import {
  Aviso,
  Boton,
  Campo,
  NotificacionServicio,
  RefSuperposicion,
  SuperposicionServicio,
} from '@ui';
import { Segmentado } from '@ui/pesados';
import { SelectorTercero } from '../compras/selector-tercero';
import { capturaDeLaSesion, guardarCierreDelPanel } from '../inventarios/captura-sesion';
import { ControladorDeCobro } from '../ventas/cobro';
import { CobroDialogo, DatosDelDialogoDeCobro } from '../ventas/cobro-dialogo';
import { EnvioSinRespuesta } from '../ventas/envio-sin-respuesta';
import {
  ImpresionServicio,
  paginaDeComprobante,
  type FormatoDeImpresion,
} from '../ventas/impresion';
import { adaptadorDePos } from './adaptador-de-pos';
import { MONEDA_DE_LA_EMPRESA, diasVencidos, importeFin, marcaDeSaldoInicial } from './comun-fin';
import { PERMISOS_FIN } from './permisos';

type Modo = 'antiguedad' | 'elegir';
/** Lo que se pide al servidor, ya revisado. */
interface Preparado {
  readonly importe: number;
  readonly aplicaciones?: AplicacionSolicitada[];
  readonly excedente?: Excedente;
  readonly descuento?: DescuentoSolicitado;
}
type Sobrante = 'ninguno' | Excedente;
const MODOS = [
  { valor: 'antiguedad' as Modo, etiqueta: 'Del más antiguo al más reciente' },
  { valor: 'elegir' as Modo, etiqueta: 'Elegir documentos' },
];
const SOBRANTES = [
  { valor: 'ninguno' as Sobrante, etiqueta: 'Sin sobrante' },
  { valor: 'saldoFavor' as Sobrante, etiqueta: 'Saldo a favor' },
  { valor: 'cambio' as Sobrante, etiqueta: 'Cambio' },
];

// Mismas etiquetas y orden que el comprobante de venta (`ventas/comprobante.ts`): 80 mm por omisión (DEC-136), carta (DEC-294) y 58 mm.
const FORMATOS_DE_COMPROBANTE = [
  { valor: '80' as FormatoDeImpresion, etiqueta: 'Ticket 80 mm' },
  { valor: 'carta' as FormatoDeImpresion, etiqueta: 'Tamaño Carta' },
  { valor: '58' as FormatoDeImpresion, etiqueta: '58 mm' },
];

const TIPOS_DE_DESCUENTO = [
  { valor: 'porcentaje' as TipoDeDescuento, etiqueta: 'Porcentaje' },
  { valor: 'monto' as TipoDeDescuento, etiqueta: 'Monto' },
];
export const AVISO_AUTORIZACION_DEL_DESCUENTO =
  'Este descuento requiere autorización de un gerente o del administrador.';
export const AVISO_DESCUENTO_SIN_AUTORIZAR =
  'No se cobró nada: el descuento no quedó autorizado. Los datos siguen capturados; cuando tenga la autorización, vuelva a cobrar.';

/** Un documento que se liquida, con lo que el reparto necesita para ordenarlo por antigüedad. */
export interface DocumentoALiquidar {
  readonly id: string;
  readonly saldo: number;
  readonly vence: string;
  readonly fechaDocumento: string;
}

/** La vista previa de la liquidación, en pesos. El servidor la vuelve a calcular con los saldos bloqueados y manda él. */
export type VistaDeLiquidacion =
  | {
      readonly ok: true;
      readonly saldo: number;
      readonly descuento: number;
      readonly aCobrar: number;
      readonly valor: number;
      /** R-DL-6: lo descontado a cada documento. */
      readonly reparto: ReadonlyMap<string, number>;
    }
  | { readonly ok: false; readonly saldo: number; readonly error: string | null };

const centavos = (n: number): bigint => BigInt(Math.round(n * 100));
const pesos = (c: bigint): number => Number(c) / 100;

/** El valor escrito, en centésimos (de peso o de punto porcentual); `null` si está vacío, o el texto del problema. */
export function leerValorDeDescuento(texto: string): bigint | null | { error: string } {
  const t = texto.trim();
  if (t === '') return null;
  if (t.includes(','))
    return { error: 'Escriba el valor con punto decimal y sin separador de miles.' };
  const m = /^(\d+)(?:\.(\d+))?$/.exec(t);
  if (!m) return { error: 'Escriba un número mayor que cero, con punto decimal.' };
  if ((m[2] ?? '').length > 2) return { error: 'Escriba el valor con dos decimales como máximo.' };
  return BigInt(m[1]) * 100n + BigInt((m[2] ?? '').padEnd(2, '0'));
}

/** R-DL-6: del más antiguo al más reciente: `vence`, luego fecha del documento, luego identificador. */
function porAntiguedad(a: DocumentoALiquidar, b: DocumentoALiquidar): number {
  const v = a.vence.slice(0, 10).localeCompare(b.vence.slice(0, 10));
  if (v !== 0) return v;
  const fa = Date.parse(a.fechaDocumento);
  const fb = Date.parse(b.fechaDocumento);
  const f =
    Number.isNaN(fa) || Number.isNaN(fb)
      ? a.fechaDocumento.localeCompare(b.fechaDocumento)
      : fa - fb;
  if (f !== 0) return f;
  const ia = a.id.toLowerCase();
  const ib = b.id.toLowerCase();
  return ia < ib ? -1 : ia > ib ? 1 : 0;
}

/**
 * La liquidación con descuento (SPEC-FIN-001 §15.2), en centavos enteros. R-DL-3: el descuento se calcula sobre el saldo
 * total, nunca por documento; en porcentaje, solo el resultado se lleva a centavos, mitad hacia arriba. R-DL-4: debe quedar
 * algo por cobrar. R-DL-6, como lo programa el servidor (`ReglasDeFinanzas.RepartirDescuento`): a cada documento su parte
 * proporcional truncada a centavos, y los centavos que sobran al más antiguo que todavía los admita.
 */
export function calcularLiquidacion(
  documentos: readonly DocumentoALiquidar[],
  tipo: TipoDeDescuento,
  texto: string,
): VistaDeLiquidacion {
  const saldos = documentos.map((d) => centavos(d.saldo));
  const total = saldos.reduce((a, b) => a + b, 0n);
  const falla = (error: string | null): VistaDeLiquidacion => ({
    ok: false,
    saldo: pesos(total),
    error,
  });
  const leido = leerValorDeDescuento(texto);
  if (leido === null) return falla(null);
  if (typeof leido === 'object') return falla(leido.error);
  if (total <= 0n) return falla('No hay saldo que liquidar.');
  let descuento: bigint;
  if (tipo === 'porcentaje') {
    if (leido <= 0n || leido >= 10000n)
      return falla('El porcentaje debe ser mayor que 0 y menor que 100.');
    descuento = (total * leido + 5000n) / 10000n;
  } else {
    if (leido <= 0n || leido >= total)
      return falla(
        `El monto debe ser mayor que 0 y menor que el saldo (${importeFin(pesos(total))}).`,
      );
    descuento = leido;
  }
  if (descuento <= 0n)
    return falla('Con ese valor el descuento queda en $0.00: escriba un valor mayor.');
  const aCobrar = total - descuento;
  if (aCobrar <= 0n)
    return falla(
      'Con ese valor no queda nada por cobrar: el descuento debe dejar un importe a cobrar.',
    );
  const ordenados = [...documentos].sort(porAntiguedad);
  const saldosOrdenados = ordenados.map((d) => centavos(d.saldo));
  const partes = saldosOrdenados.map((s) => (s * descuento) / total);
  let sobrante = descuento - partes.reduce((a, b) => a + b, 0n);
  for (let i = 0; i < partes.length && sobrante > 0n; i++) {
    const cabe = saldosOrdenados[i] - partes[i];
    const admite = sobrante < cabe ? sobrante : cabe;
    partes[i] += admite;
    sobrante -= admite;
  }
  return {
    ok: true,
    saldo: pesos(total),
    descuento: pesos(descuento),
    aCobrar: pesos(aCobrar),
    valor: pesos(leido),
    reparto: new Map(ordenados.map((d, i) => [d.id, pesos(partes[i])])),
  };
}

/** Una fila por documento de lo que dejó el abono: el dinero, lo descontado y el saldo final, sin sumar uno con otro. */
export interface AplicacionPorDocumento {
  readonly documentoPorCobrarId: string;
  readonly folio?: string;
  readonly cobrado: number;
  readonly descuento: number;
  readonly saldoFinal?: number;
}

/**
 * `GET /fin/abonos/{id}` manda una fila del libro por aplicación (`tipo` `abono` o `descuento`): un documento liquidado con
 * descuento sale dos veces. Aquí se juntan por documento, en el orden en que llegan; el saldo final es el más bajo.
 */
export function aplicacionesPorDocumento(
  aplicaciones: readonly AplicacionDeAbono[],
): AplicacionPorDocumento[] {
  const filas = new Map<
    string,
    { folio?: string; cobrado: bigint; descuento: bigint; saldoFinal?: number }
  >();
  for (const x of aplicaciones) {
    const f = filas.get(x.documentoPorCobrarId) ?? { cobrado: 0n, descuento: 0n };
    if (x.folio !== undefined) f.folio ??= x.folio;
    if (x.tipo === 'descuento') f.descuento += centavos(x.importe);
    else {
      f.cobrado += centavos(x.importe);
      f.descuento += centavos(x.descuento ?? 0);
    }
    if (x.saldoDespues !== undefined)
      f.saldoFinal =
        f.saldoFinal === undefined ? x.saldoDespues : Math.min(f.saldoFinal, x.saldoDespues);
    filas.set(x.documentoPorCobrarId, f);
  }
  return [...filas].map(([id, f]) => ({
    documentoPorCobrarId: id,
    ...(f.folio !== undefined ? { folio: f.folio } : {}),
    cobrado: pesos(f.cobrado),
    descuento: pesos(f.descuento),
    ...(f.saldoFinal !== undefined ? { saldoFinal: f.saldoFinal } : {}),
  }));
}

const COMO_RESOLVERLO =
  'Si esa pestaña sigue abierta, resuélvalo allá con «Consultar si ya se registró» o «Reintentar con los mismos datos» (si allá usted cerró el formulario, vuelva a abrir «Registrar abono»). Si usted ya la cerró, use «Consultar si quedó registrado»: puede tardar hasta 3 minutos en dejar consultarlo.';
export const AVISO_ABONO_DEL_CLIENTE = `Este cliente tiene un abono del que todavía no se sabe si quedó registrado: no se cobra otro suyo hasta saberlo, porque se podría cobrar dos veces. ${COMO_RESOLVERLO}`;
export const AVISO_ABONO_SIN_CLIENTE = `Hay un abono del que todavía no se sabe si quedó registrado y no se sabe de qué cliente es: no se cobra ningún abono hasta saberlo. ${COMO_RESOLVERLO}`;
export const AVISO_ABONO_EN_OTRA_PESTANA =
  'Hay un abono sin confirmar en otra pestaña. No se podrá cobrar otro abono de ese cliente hasta saber si quedó registrado.';
export const AVISO_NO_SE_COBRO =
  'No se cobró nada: hay un abono anterior que todavía no se sabe si quedó registrado.';
export const AVISO_SIGUE_ABIERTA =
  'Todavía no se puede consultar desde aquí: el navegador da por abierta la otra pestaña. Resuélvalo allá o vuelva a intentarlo en unos minutos.';
/** Código de esta pantalla (no del servidor) para el envío que ella misma no dejó salir. */
const NO_SALIO_POR_PENDIENTE = 'pantalla.abono.pendiente';

/**
 * De qué cliente es cada abono enviado (SPEC-FIN-001 §5.1, «Un solo abono sin respuesta por cliente», b; DEC-224). El diario
 * de cobros no guarda el cliente: aquí queda, aparte, el `abonoId` y un resumen del identificador del cliente. Que el abono
 * siga sin respuesta lo dice solo el diario de cobros; una nota sin su entrada no hace nada y caduca con el diario común.
 */
interface NotaDeAbono extends EntradaBase {
  readonly documentoId: string;
  readonly resumen: string;
}
const notasDeAbonos = crearDiario<NotaDeAbono>({
  claveDeAlmacen: 'fin.abonos-por-cliente',
  idDe: (e) => e.documentoId,
  validar: (x) => esTexto(x['documentoId'], 64) && esTexto(x['resumen'], 8),
});

/** FNV-1a de 32 bits: si dos clientes coincidieran, solo se bloquearía de más. */
function resumenDe(clienteId: string): string {
  let h = 0x811c9dc5;
  for (const c of clienteId.toLowerCase()) {
    h ^= c.charCodeAt(0);
    h = Math.imul(h, 0x01000193) >>> 0;
  }
  return h.toString(16).padStart(8, '0');
}

interface AbonoSinRespuesta {
  readonly documentoId: string;
  readonly dueno: string;
  /** `null`: no se sabe de qué cliente es. */
  readonly resumen: string | null;
}

/** Los abonos sin respuesta de quien atiende, de cualquier pestaña, salvo el de la captura (`propio`). */
function abonosSinRespuesta(usuario: string, propio: string): readonly AbonoSinRespuesta[] {
  const notas = new Map(notasDeAbonos.pendientesDe(usuario).map((n) => [n.documentoId, n.resumen]));
  return cobrosPendientesDe(usuario)
    .filter((e) => e.tipo === 'abono' && e.documentoId !== propio)
    .map((e) => ({
      documentoId: e.documentoId,
      dueno: e.dueno,
      resumen: notas.get(e.documentoId) ?? null,
    }));
}

/** ¿Alguno impide abonar a ese cliente? El de cliente desconocido impide a cualquiera. */
function impedimentoDe(
  pendientes: readonly AbonoSinRespuesta[],
  clienteId: string | null,
): 'sin-cliente' | 'del-cliente' | null {
  if (pendientes.some((p) => p.resumen === null)) return 'sin-cliente';
  const mio = clienteId === null ? null : resumenDe(clienteId);
  return pendientes.some((p) => p.resumen === mio) ? 'del-cliente' : null;
}

/**
 * Abono de un cliente (IT-038; SPEC-FIN-001 §5.1, BR-FIN-003, AC-FIN-03; DEC-132, punto 1). Aquí **se prepara**: el cliente, el
 * importe, a qué documentos se aplica y qué hacer con un sobrante. **El dinero entra por caja** (`POST /pos/cobros` con
 * `fin.abono`, en el turno de quien atiende): el cobro es el diálogo de cobro del mostrador, con su diario y su envío congelado.
 * Por antigüedad es lo normal; «Elegir documentos» aplica exactamente lo indicado. La pantalla no decide saldos: el servidor
 * aplica sobre los saldos ya bloqueados y dice cómo quedó. Un cliente con crédito cancelado sí puede abonar.
 */
@Component({
  selector: 'app-abono-formulario',
  imports: [Aviso, Boton, Campo, EnvioSinRespuesta, Segmentado, SelectorTercero],
  template: `
    @if (registrados().length > 0) {
      <div class="formulario" data-abono-registrado>
        @if (aviso(); as t) {
          <ui-aviso tono="advertencia" data-aviso>{{ t }}</ui-aviso>
        }
        <app-envio-sin-respuesta
          [controlador]="controlador"
          (resuelta)="alResolverAnterior($event)"
        />
        @for (a of registrados(); track a.id) {
          <div class="formulario" data-abono>
            <ui-aviso tono="correcto" titulo="Abono registrado">
              Folio <code>{{ a.folio }}</code>.
              @if (a.descuento; as d) {
                <span data-cobrado>Cobrado {{ importe(a.importe, a.moneda) }}.</span>
                <span data-descontado
                  >{{ etiquetaDescuento }} {{ importe(d.importe, a.moneda) }}.</span
                >
              } @else {
                Importe {{ importe(a.importe, a.moneda) }}.
              }
            </ui-aviso>
            <table
              class="tabla-simple"
              [attr.aria-label]="'Aplicación del abono ' + a.folio"
              data-aplicaciones
            >
              <thead>
                <tr>
                  <th scope="col">Documento</th>
                  @if (a.descuento) {
                    <th scope="col" class="cifra">Cobrado</th>
                    <th scope="col" class="cifra">Descuento</th>
                    <th scope="col" class="cifra">Saldo final</th>
                  } @else {
                    <th scope="col" class="cifra">Aplicado</th>
                    <th scope="col" class="cifra">Saldo después</th>
                  }
                </tr>
              </thead>
              <tbody>
                @for (x of porDocumento(a); track x.documentoPorCobrarId) {
                  <tr data-aplicacion>
                    <td>{{ x.folio ?? x.documentoPorCobrarId }}</td>
                    <td class="cifra">{{ importe(x.cobrado, a.moneda) }}</td>
                    @if (a.descuento) {
                      <td class="cifra" data-descuento-documento>
                        {{ importe(x.descuento, a.moneda) }}
                      </td>
                    }
                    <td class="cifra">
                      {{ x.saldoFinal === undefined ? '' : importe(x.saldoFinal, a.moneda) }}
                    </td>
                  </tr>
                }
              </tbody>
            </table>
            @if (a.saldoFavor) {
              <p class="texto" data-saldo-favor>
                El sobrante quedó como saldo a favor: {{ importe(a.saldoFavor.importe, a.moneda) }}.
              </p>
            }
            <div class="acciones">
              <ui-segmentado
                etiqueta="Formato"
                [attr.data-formato-abono]="a.id"
                [opciones]="formatos"
                [valor]="formato()"
                (valorChange)="cambiarFormato($event)"
              />
              <button
                uiBoton
                type="button"
                [attr.data-imprimir-abono]="a.id"
                [attr.aria-label]="'Imprimir abono ' + a.folio"
                (click)="imprimirComprobante(a.id)"
              >
                Imprimir
              </button>
              @if (errorComprobante() === a.id) {
                <span class="texto" role="alert" data-error-comprobante>
                  No se pudo imprimir el comprobante. El abono ya está registrado: vuelva a
                  intentarlo.
                </span>
              }
            </div>
          </div>
        }
        <div class="acciones">
          <button uiBoton type="button" variante="primario" data-listo (click)="ref.cerrar(true)">
            Listo
          </button>
        </div>
      </div>
    } @else {
      <form class="formulario" novalidate (submit)="cobrar($event)">
        @if (!puedeCobrar()) {
          <ui-aviso tono="advertencia" data-sin-permiso-cobro>
            Para registrar un abono necesita el permiso de cobrar en caja: el dinero entra a su
            turno.
          </ui-aviso>
        }
        @if (aviso(); as t) {
          <ui-aviso tono="advertencia" data-aviso>{{ t }}</ui-aviso>
        }
        @if (lecturas() > 0) {
          <ui-aviso tono="informacion" data-leyendo>
            El abono quedó registrado. Leyendo cómo se aplicó…
          </ui-aviso>
        }
        @if (avisoDeImpedimento(); as t) {
          <ui-aviso tono="advertencia" titulo="Hay un abono sin respuesta" data-cliente-bloqueado>
            {{ t }}
            @if (envioPropioResuelto()) {
              <span class="acciones">
                <button
                  uiBoton
                  type="button"
                  data-consultar-pendiente
                  (click)="consultarPendientes()"
                >
                  Consultar si quedó registrado
                </button>
              </span>
            }
            @if (sigueAbierta()) {
              <span data-sigue-abierta>{{ avisoSigueAbierta }}</span>
            }
          </ui-aviso>
        } @else if (hayEnOtraPestana()) {
          <ui-aviso tono="advertencia" data-otra-pestana>{{ avisoOtraPestana }}</ui-aviso>
        }
        <app-envio-sin-respuesta
          [controlador]="controlador"
          (resuelta)="alResolverAnterior($event)"
        />
        @if (error(); as e) {
          <ui-aviso tono="peligro" data-error>{{ e.mensaje }}</ui-aviso>
        }
        <app-selector-tercero
          etiqueta="Cliente"
          rol="cliente"
          [error]="errorCliente()"
          [(valor)]="clienteId"
          (elegido)="alElegirCliente()"
        />
        @if (errorDocumentos(); as e) {
          <ui-aviso tono="peligro" data-error-documentos>
            {{ e.mensaje }}
            <button uiBoton type="button" (click)="cargarDocumentos()">Reintentar</button>
          </ui-aviso>
        } @else if (clienteId() && documentosCargados()) {
          @if (documentos().length === 0) {
            <ui-aviso tono="informacion" data-sin-adeudo>
              El cliente no tiene documentos abiertos. Un abono solo puede quedar como saldo a
              favor.
            </ui-aviso>
          } @else {
            <table
              class="tabla-simple"
              aria-label="Documentos abiertos del cliente"
              data-documentos
            >
              <thead>
                <tr>
                  <th scope="col">Folio</th>
                  <th scope="col">Vence</th>
                  <th scope="col" class="cifra">Saldo</th>
                  <th scope="col" class="cifra">Vencido hace</th>
                  @if (modo() === 'elegir') {
                    <th scope="col" class="cifra">
                      {{ descuentoActivo() ? 'Liquidar' : 'Aplicar' }}
                    </th>
                  }
                  @if (descuentoActivo()) {
                    <th scope="col" class="cifra">Descuento</th>
                  }
                </tr>
              </thead>
              <tbody>
                @for (d of documentos(); track d.id) {
                  <tr data-documento>
                    <td>
                      {{ d.folio }}
                      @if (marca(d); as m) {
                        <span class="ayuda" data-marca-saldo-inicial>{{ m }}</span>
                      }
                    </td>
                    <td>{{ d.vence.slice(0, 10) }}</td>
                    <td class="cifra">{{ importe(d.saldo) }}</td>
                    <td class="cifra">{{ dias(d.diasVencido) }}</td>
                    @if (modo() === 'elegir') {
                      <td class="cifra">
                        @if (descuentoActivo()) {
                          <input
                            class="casilla"
                            type="checkbox"
                            data-incluir
                            [attr.aria-label]="'Liquidar el documento ' + d.folio"
                            [checked]="incluidos().has(d.id)"
                            (change)="incluir(d.id, $any($event.target).checked)"
                          />
                        } @else {
                          <input
                            class="entrada-cantidad"
                            type="text"
                            inputmode="decimal"
                            data-aplicar
                            [attr.aria-label]="'Importe a aplicar al documento ' + d.folio"
                            [value]="aplicar()[d.id] ?? ''"
                            (input)="poner(d.id, $any($event.target).value)"
                          />
                        }
                      </td>
                    }
                    @if (descuentoActivo()) {
                      <td class="cifra" data-reparto>{{ repartoDe(d.id) }}</td>
                    }
                  </tr>
                }
              </tbody>
            </table>
          }
        }
        @if (puedeLiquidar()) {
          <label class="casilla-fila">
            <input
              class="casilla"
              type="checkbox"
              data-liquidar-con-descuento
              [checked]="conDescuento()"
              (change)="cambiarConDescuento($any($event.target).checked)"
            />
            Liquidar con descuento
          </label>
        }
        @if (descuentoActivo()) {
          <div class="formulario" data-descuento>
            <ui-segmentado
              etiqueta="Tipo de descuento"
              [opciones]="tiposDeDescuento"
              [valor]="tipoDescuento()"
              (valorChange)="cambiarTipoDescuento($event)"
            />
            <ui-campo
              [etiqueta]="etiquetaValor()"
              [valor]="valorDescuento()"
              [error]="errorDescuento()"
              (valorChange)="cambiarValorDescuento($event)"
            />
            <dl class="datos" aria-label="Resumen de la liquidación" data-resumen>
              <dt>Saldo</dt>
              <dd data-saldo-total>{{ importe(resumen().saldo) }}</dd>
              <dt>Descuento</dt>
              <dd data-descuento-total>{{ cifraDelResumen(resumen().descuento) }}</dd>
              <dt>A cobrar</dt>
              <dd aria-live="polite" data-a-cobrar>{{ cifraDelResumen(resumen().aCobrar) }}</dd>
            </dl>
            @if (delServidor()) {
              <p class="ayuda" data-del-servidor>
                Importes que calculó el servidor con los saldos actuales.
              </p>
            }
            @if (errorIncluidos(); as t) {
              <p class="ayuda" role="alert" data-error-incluidos>{{ t }}</p>
            }
            <ui-aviso tono="informacion" data-aviso-autorizacion>{{ avisoAutorizacion }}</ui-aviso>
            <p class="ayuda" data-sin-saldo-a-favor>
              Con descuento se liquida el saldo completo de los documentos. Si el cliente entrega
              más efectivo, se le da cambio; no queda saldo a favor.
            </p>
          </div>
        } @else {
          <ui-campo
            etiqueta="Importe del abono (pesos, con punto decimal)"
            [(valor)]="importeTexto"
            [error]="errorImporte()"
          />
        }
        <ui-segmentado
          etiqueta="A qué documentos se aplica"
          [opciones]="modos"
          [valor]="modoElegido()"
          (valorChange)="cambiarModo($event)"
        />
        @if (errorAplicar()) {
          <p class="ayuda" role="alert" data-error-aplicar>{{ errorAplicar() }}</p>
        }
        @if (!descuentoActivo()) {
          <ui-segmentado
            etiqueta="Si sobra sobre lo que debe, lo decide quien cobra con el cliente"
            [opciones]="sobrantes"
            [(valor)]="sobranteElegido"
          />
        }
        <ui-campo etiqueta="Observaciones (opcional)" [(valor)]="observaciones" />
        <div class="acciones">
          <button
            uiBoton
            type="button"
            variante="fantasma"
            data-cancelar
            (click)="ref.intentarCerrar(false)"
          >
            Cancelar
          </button>
          <button
            uiBoton
            type="submit"
            variante="primario"
            data-cobrar
            [disabled]="
              !puedeCobrar() ||
              bloqueado() ||
              impedimento() !== null ||
              (descuentoActivo() && !descuentoListo())
            "
          >
            Cobrar abono
          </button>
        </div>
      </form>
    }
  `,
  styleUrls: [
    '../administracion/compartido/estilos.css',
    '../ter-cat/estilos.css',
    '../compras/estilos.css',
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  // El navegador lo dispara cuando OTRA pestaña escribe el diario: con el formulario ya abierto también se bloquea.
  host: { '(window:storage)': 'revisarDiario()' },
})
export class AbonoFormulario {
  private readonly api = inject(FinanzasServicio);
  private readonly pos = inject(PosServicio);
  private readonly sesion = inject(SesionServicio);
  private readonly superposicion = inject(SuperposicionServicio);
  private readonly notificaciones = inject(NotificacionServicio);
  private readonly impresion = inject(ImpresionServicio);
  protected readonly ref = inject<RefSuperposicion<boolean>>(RefSuperposicion);
  private readonly elemento = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly inyector = inject(Injector);

  /** El cobro de un abono es un cobro de caja: envío congelado, diario y consulta de «¿ya se registró el dinero?». */
  protected readonly controlador = new ControladorDeCobro(
    adaptadorDePos(
      this.pos,
      (c, k) => this.enviarAbono(c as CobroDeAbonoPeticion, k),
      // H8 (DEC-214, C4): `cobrarAbono` sale a `POST /pos/cobros`; la sonda va a esa misma ruta.
      { tipo: 'cobro' },
    ),
    inject(VentasServicio),
    () => this.sesion.usuario(),
  );
  /** El identificador del abono y los de sus pagos los pone la terminal, una vez por captura. */
  private abonoId = uuidV7();

  protected readonly modos = MODOS;
  protected readonly sobrantes = SOBRANTES;
  protected readonly tiposDeDescuento = TIPOS_DE_DESCUENTO;
  protected readonly avisoAutorizacion = AVISO_AUTORIZACION_DEL_DESCUENTO;
  protected readonly etiquetaDescuento = ETIQUETA_DESCUENTO_POR_LIQUIDACION;
  protected readonly puedeCobrar = computed(
    () =>
      tienePermiso(this.sesion.permisos(), PERMISOS_FIN.cobrar) &&
      tienePermiso(this.sesion.permisos(), PERMISOS_FIN.abono),
  );
  protected readonly clienteId = signal<string | null>(null);
  protected readonly documentos = signal<readonly DocumentoPorCobrar[]>([]);
  protected readonly documentosCargados = signal(false);
  protected readonly errorDocumentos = signal<ErrorDeApi | null>(null);
  protected readonly importeTexto = signal('');
  protected readonly modoElegido = signal<Modo | null>('antiguedad');
  protected readonly modo = computed<Modo>(() => this.modoElegido() ?? 'antiguedad');
  protected readonly sobranteElegido = signal<Sobrante | null>('ninguno');
  protected readonly aplicar = signal<Record<string, string>>({});
  protected readonly observaciones = signal('');
  /**
   * Liquidar con descuento (SPEC-FIN-001 §15, IT-1246): solo con cliente y documentos abiertos. Se liquida el saldo completo de
   * todos (por antigüedad) o de los marcados; no hay importe parcial. Lo que se ve aquí es una vista previa: manda el servidor.
   */
  protected readonly conDescuento = signal(false);
  protected readonly tipoDescuento = signal<TipoDeDescuento | null>('porcentaje');
  protected readonly valorDescuento = signal('');
  /** Los documentos marcados en «Elegir documentos» con descuento: se liquidan con su saldo completo. */
  protected readonly incluidos = signal<ReadonlySet<string>>(new Set());
  /** Lo que respondió el servidor con `fin.abono.descuento_no_liquida`: sustituye a la vista previa hasta que algo cambie. */
  protected readonly delServidor = signal<{
    saldoTotal: number;
    descuento: number;
    aCobrar: number;
  } | null>(null);
  /** Se intentó cobrar: un valor vacío ya se señala. */
  private readonly intentoConDescuento = signal(false);
  /** La lista trae menos documentos abiertos que los del cliente: sin elegirlos, el servidor liquidaría también los que no se ven. */
  protected readonly hayMasDocumentos = signal(false);
  protected readonly puedeLiquidar = computed(
    () => this.clienteId() !== null && this.documentosCargados() && this.documentos().length > 0,
  );
  protected readonly descuentoActivo = computed(() => this.conDescuento() && this.puedeLiquidar());
  private readonly aLiquidar = computed<readonly DocumentoPorCobrar[]>(() =>
    this.modo() === 'elegir'
      ? this.documentos().filter((d) => this.incluidos().has(d.id))
      : this.documentos(),
  );
  protected readonly liquidacion = computed(() =>
    calcularLiquidacion(
      this.aLiquidar(),
      this.tipoDescuento() ?? 'porcentaje',
      this.valorDescuento(),
    ),
  );
  protected readonly etiquetaValor = computed(() =>
    this.tipoDescuento() === 'monto'
      ? 'Monto del descuento (pesos, con punto decimal)'
      : 'Porcentaje de descuento (con punto decimal)',
  );
  protected readonly errorDescuento = computed(() => {
    if (!this.descuentoActivo()) return null;
    const l = this.liquidacion();
    if (l.ok) return null;
    if (l.error !== null) return l.error;
    return this.intentoConDescuento() ? 'Escriba el valor del descuento.' : null;
  });
  protected readonly errorIncluidos = computed(() => {
    if (!this.descuentoActivo()) return null;
    if (this.modo() === 'elegir')
      return this.incluidos().size === 0 ? 'Marque los documentos que se liquidan.' : null;
    return this.hayMasDocumentos()
      ? 'El cliente tiene más documentos abiertos de los que se muestran: elija los documentos que se liquidan.'
      : null;
  });
  protected readonly descuentoListo = computed(
    () => this.descuentoActivo() && this.liquidacion().ok && this.errorIncluidos() === null,
  );
  /** El resumen: lo del servidor si respondió con otros importes; si no, la vista previa. */
  protected readonly resumen = computed(() => {
    const s = this.delServidor();
    if (s) return { saldo: s.saldoTotal, descuento: s.descuento, aCobrar: s.aCobrar };
    const l = this.liquidacion();
    return l.ok
      ? { saldo: l.saldo, descuento: l.descuento, aCobrar: l.aCobrar }
      : { saldo: l.saldo, descuento: null, aCobrar: null };
  });
  protected readonly cifraDelResumen = (n: number | null) => (n === null ? '—' : this.importe(n));
  protected repartoDe(id: string): string {
    const l = this.liquidacion();
    if (this.delServidor() || !l.ok) return '';
    const d = l.reparto.get(id);
    return d === undefined ? '' : this.importe(d);
  }
  protected readonly porDocumento = (a: Abono) => aplicacionesPorDocumento(a.aplicaciones);
  protected readonly errorCliente = signal<string | null>(null);
  protected readonly errorImporte = signal<string | null>(null);
  protected readonly errorAplicar = signal<string | null>(null);
  protected readonly error = signal<ErrorDeApi | null>(null);
  protected readonly aviso = signal<string | null>(null);
  /** Todos los abonos que se sabe que quedaron registrados en este panel (IT-230): ninguno se queda sin enseñar. */
  protected readonly registrados = signal<readonly Abono[]>([]);
  protected readonly avisoOtraPestana = AVISO_ABONO_EN_OTRA_PESTANA;
  protected readonly avisoSigueAbierta = AVISO_SIGUE_ABIERTA;
  /** Lo último leído del diario: abonos sin respuesta de quien atiende, de cualquier pestaña. */
  private readonly enElDiario = signal<readonly AbonoSinRespuesta[]>([]);
  /** Sin los que el controlador ya tiene apartados: esos bloquean todo y se consultan desde su propio aviso. */
  private readonly pendientes = computed(() =>
    this.enElDiario().filter(
      (p) => !this.controlador.sinConfirmar().some((x) => x.documentoId === p.documentoId),
    ),
  );
  /** DEC-224: con uno del cliente elegido (o de no se sabe quién) no se cobra otro. */
  protected readonly impedimento = computed(() =>
    impedimentoDe(this.pendientes(), this.clienteId()),
  );
  protected readonly hayEnOtraPestana = computed(() =>
    this.pendientes().some((p) => p.dueno !== duenoDeEstaPestana()),
  );
  protected readonly avisoDeImpedimento = computed(() => {
    const i = this.impedimento();
    if (i === null) return null;
    return i === 'sin-cliente' ? AVISO_ABONO_SIN_CLIENTE : AVISO_ABONO_DEL_CLIENTE;
  });
  /** Con el envío de este formulario sin resolver, primero ese (tiene sus propios botones): consultar otro lo pisaría. */
  protected envioPropioResuelto(): boolean {
    return !this.controlador.sinRespuesta && !this.controlador.hayEnvio;
  }
  /** Se pidió consultar y la otra pestaña sigue a cargo. */
  protected readonly sigueAbierta = signal(false);
  private consultandoPendientes = false;
  /** Claves que ya salieron: repetirlas es el mismo abono y no se vuelve a comprobar. */
  private readonly clavesSalidas = new Set<string>();
  /** Hasta saber cuál es el dueño de esta pestaña no se distingue lo propio de lo ajeno. */
  private pestanaConocida = false;
  /** IT-109: sin la marca de la pestaña no se cobra ni se toca el diario. */
  private readonly sinPestana = signal(false);
  /** Lecturas en curso de abonos que ya se sabe que quedaron registrados. */
  protected readonly lecturas = signal(0);
  /**
   * «Cobrar abono» se bloquea con un abono anterior sin confirmar, hasta saber si quedó registrado, y mientras se lee uno
   * que sí quedó: un cobro capturado en ese lapso sería un segundo abono (sin cobrar dos veces).
   */
  protected readonly bloqueado = computed(
    () =>
      this.sinPestana() ||
      this.lecturas() > 0 ||
      this.controlador.sinConfirmar().some((x) => x.abono),
  );
  protected readonly importe = (n: number | null | undefined, moneda?: string) =>
    importeFin(n, moneda ?? MONEDA_DE_LA_EMPRESA);
  protected dias = diasVencidos;
  /** Un saldo inicial se paga como cualquier documento, pero se dice que no viene de una venta de este sistema (§14.4). */
  protected readonly marca = (d: DocumentoPorCobrar) => marcaDeSaldoInicial(d, d.folio);
  private numero = 0;
  /** Cambia al salir la sesión y al destruirse: lo que venga de antes ya no sigue (IT-185). */
  private vigencia = 0;

  private readonly hayCaptura = () =>
    this.controlador.sinRespuesta ||
    // Leyendo un abono ya registrado, lo capturado no está pendiente (IT-340).
    (this.lecturas() === 0 &&
      this.registrados().length === 0 &&
      (this.importeTexto().trim() !== '' || this.clienteId() !== null));

  constructor() {
    capturaDeLaSesion(this.hayCaptura, () => this.olvidar());
    guardarCierreDelPanel(this.ref, this.hayCaptura);
    inject(DestroyRef).onDestroy(() => this.cortar());
    void this.recuperar();
  }

  private cortar(): void {
    this.vigencia++;
    this.numero++;
    this.controlador.descartar();
  }

  /**
   * La sesión salió o entró otra persona: nada de la captura ni del envío anterior pasa a la siguiente. El `abonoId` es
   * nuevo: con el anterior, dos abonos distintos serían el mismo documento. La entrada del diario se queda con quien envió.
   */
  private olvidar(): void {
    this.cortar();
    this.abonoId = uuidV7();
    this.clienteId.set(null);
    this.documentos.set([]);
    this.documentosCargados.set(false);
    this.importeTexto.set('');
    this.modoElegido.set('antiguedad');
    this.sobranteElegido.set('ninguno');
    this.aplicar.set({});
    this.observaciones.set('');
    this.olvidarDescuento();
    this.errorDocumentos.set(null);
    this.errorCliente.set(null);
    this.errorImporte.set(null);
    this.errorAplicar.set(null);
    this.error.set(null);
    this.aviso.set(this.sinPestana() ? AVISO_SIN_PESTANA : null);
    this.registrados.set([]);
    this.enElDiario.set([]);
    this.sigueAbierta.set(false);
    this.consultandoPendientes = false;
    this.clavesSalidas.clear();
    this.lecturas.set(0);
    this.errorComprobante.set(null);
    this.yaImpresos.clear();
    this.alResponder = async () => undefined;
  }

  private async recuperar(): Promise<void> {
    const vigencia = this.vigencia;
    const disponible = await pestanaDisponible();
    if (!disponible) {
      this.sinPestana.set(true);
      this.aviso.set(AVISO_SIN_PESTANA);
    }
    // Destruida o con otra sesión: ya no se toma nada del diario ni se arrancan latidos.
    if (!disponible || vigencia !== this.vigencia) return;
    this.pestanaConocida = true;
    this.revisarDiario();
    await this.resolverPendientes();
  }

  /** Lo que esta pestaña puede consultar ya: lo suyo, lo de latido vencido y, con Web Locks, lo de una pestaña cerrada. */
  private async consultables(usuario: string): Promise<readonly EntradaDeDiario[]> {
    // Ni el de la captura ni los ya apartados: esos los lleva el controlador.
    const pedible = (x: EntradaDeDiario) =>
      x.tipo === 'abono' &&
      x.documentoId !== this.abonoId &&
      !this.controlador.sinConfirmar().some((y) => y.documentoId === x.documentoId);
    const mias = cobrosSinResolver(usuario).filter(pedible);
    const cerradas: EntradaDeDiario[] = [];
    for (const e of cobrosDeOtraPestana(usuario).filter(pedible))
      if ((await pestanaViva(e.dueno)) === false) cerradas.push(e);
    return [...mias, ...cerradas];
  }

  /**
   * Con abonos en duda (al abrir, o al pedirlo): se consultan **todos** los que se pueda, uno por uno, por su identificador (y
   * su pago y su clave, que están en el diario). Mientras alguno no se sepa, no se captura otro del cliente.
   */
  private async resolverPendientes(): Promise<void> {
    if (this.consultandoPendientes) return;
    const vigencia = this.vigencia;
    this.consultandoPendientes = true;
    const usuario = this.sesion.usuario();
    const enDuda = usuario ? await this.consultables(usuario) : [];
    const hechos: string[] = [];
    let noQuedaron = 0;
    for (const e of enDuda) {
      if (vigencia !== this.vigencia) return;
      this.aviso.set('Había un abono sin confirmar. Consultando si quedó registrado…');
      await this.controlador.recuperar(e);
      // Sin este corte, las entradas siguientes se apartarían con latidos que ya nadie detiene.
      if (vigencia !== this.vigencia) return;
      const f = this.controlador.fase();
      if (f !== 'registrado' && f !== 'no-registrado') continue;
      if (f === 'registrado') hechos.push(e.documentoId);
      else noQuedaron++;
      this.controlador.cancelarEnvio();
    }
    if (vigencia !== this.vigencia) return;
    this.consultandoPendientes = false;
    this.revisarDiario();
    if (enDuda.length === 0) return;
    if (hechos.length === 0) {
      this.aviso.set(noQuedaron > 0 ? this.avisoDeNoRegistrado() : null);
      return;
    }
    this.aviso.set(null);
    // La vista de lo registrado no es la captura: que otro no quedó se notifica.
    if (noQuedaron > 0) this.notificaciones.mostrar('Otro abono sin confirmar no quedó registrado');
    await this.terminar(...hechos);
  }

  /** «Consultar si quedó registrado»: si el aviso desaparece, el foco no se pierde. */
  protected async consultarPendientes(): Promise<void> {
    if (this.consultandoPendientes || !this.envioPropioResuelto()) return;
    const vigencia = this.vigencia;
    this.sigueAbierta.set(false);
    await this.resolverPendientes();
    if (vigencia !== this.vigencia) return;
    if (this.impedimento() !== null) return this.sigueAbierta.set(true);
    afterNextRender(
      () => {
        const raiz = this.elemento.nativeElement;
        const destino = ['[data-listo]', '[data-consultar-anterior]', '[data-cobrar]:enabled']
          .map((s) => raiz.querySelector<HTMLElement>(s))
          .find((x) => x !== null);
        destino?.focus();
      },
      { injector: this.inyector },
    );
  }

  /**
   * Relee el diario. Una entrada sigue contando aunque su pestaña deje de latir: eso no dice si quedó registrado.
   */
  protected revisarDiario(): void {
    const usuario = this.sesion.usuario();
    this.enElDiario.set(
      this.pestanaConocida && usuario ? abonosSinRespuesta(usuario, this.abonoId) : [],
    );
    if (this.pendientes().length === 0) this.sigueAbierta.set(false);
  }

  /**
   * La salida del abono, con el envío ya anotado en el diario de cobros. La primera vez de cada clave anota de qué cliente es
   * y vuelve a comprobar: primero escribir y luego mirar, para que de dos pestañas a la vez al menos una vea a la otra.
   */
  private enviarAbono(c: CobroDeAbonoPeticion, clave: string) {
    const usuario = this.sesion.usuario();
    if (usuario && !this.clavesSalidas.has(clave)) {
      const cliente = c.abono.terceroId;
      notasDeAbonos.anotar({
        usuarioId: usuario,
        clave,
        documentoId: c.documentoId,
        resumen: resumenDe(cliente),
      });
      if (impedimentoDe(abonosSinRespuesta(usuario, c.documentoId), cliente) !== null) {
        const error: ErrorDeApi = {
          clase: 'regla',
          codigo: NO_SALIO_POR_PENDIENTE,
          mensaje: AVISO_NO_SE_COBRO,
          recargar: false,
        };
        return Promise.resolve({ ok: false as const, error });
      }
    }
    this.clavesSalidas.add(clave);
    return this.api.cobrarAbono(c, clave);
  }

  private avisoDeNoRegistrado(): string {
    return this.bloqueado()
      ? 'Un abono anterior no quedó registrado. Falta confirmar otro.'
      : 'El abono anterior no quedó registrado. Captúrelo de nuevo.';
  }

  protected async alResolverAnterior(x: {
    documentoId: string;
    existe: 'si' | 'no';
  }): Promise<void> {
    if (x.existe === 'si') {
      await this.terminar(x.documentoId);
    } else {
      this.abonoId = uuidV7();
      this.aviso.set(this.avisoDeNoRegistrado());
    }
    this.revisarDiario();
  }

  protected poner(id: string, v: string): void {
    this.aplicar.update((m) => ({ ...m, [id]: v }));
  }

  private olvidarDescuento(): void {
    this.conDescuento.set(false);
    this.tipoDescuento.set('porcentaje');
    this.valorDescuento.set('');
    this.incluidos.set(new Set());
    this.delServidor.set(null);
    this.intentoConDescuento.set(false);
    this.hayMasDocumentos.set(false);
  }

  /** Cualquier cambio de lo que se liquida deja atrás los importes que había dado el servidor. */
  protected cambiarConDescuento(v: boolean): void {
    this.conDescuento.set(v);
    this.delServidor.set(null);
    this.intentoConDescuento.set(false);
  }
  protected cambiarTipoDescuento(t: TipoDeDescuento | null): void {
    this.tipoDescuento.set(t);
    this.delServidor.set(null);
  }
  protected cambiarValorDescuento(v: string): void {
    this.valorDescuento.set(v);
    this.delServidor.set(null);
  }
  protected cambiarModo(m: Modo | null): void {
    this.modoElegido.set(m);
    this.delServidor.set(null);
  }
  protected incluir(id: string, si: boolean): void {
    this.incluidos.update((x) => {
      const n = new Set(x);
      if (si) n.add(id);
      else n.delete(id);
      return n;
    });
    this.delServidor.set(null);
  }

  protected alElegirCliente(): void {
    this.revisarDiario();
    // Otro cliente: nada de la liquidación anterior se le aplica.
    this.olvidarDescuento();
    void this.cargarDocumentos();
  }

  protected async cargarDocumentos(): Promise<void> {
    const id = this.clienteId();
    const mia = ++this.numero;
    this.documentos.set([]);
    this.documentosCargados.set(false);
    this.errorDocumentos.set(null);
    this.aplicar.set({});
    if (!id) return;
    const r = await this.api.listarPorCobrar({
      pagina: 1,
      tamano: 200,
      terceroId: id,
      estado: 'abierto',
    });
    if (mia !== this.numero) return;
    if (r.ok) {
      this.documentos.set(r.valor.datos);
      this.documentosCargados.set(true);
      this.hayMasDocumentos.set(r.valor.total > r.valor.datos.length);
      // Al volver a leer, los marcados que ya no están abiertos dejan de liquidarse.
      const abiertos = new Set(r.valor.datos.map((d) => d.id));
      this.incluidos.update((x) => new Set([...x].filter((id) => abiertos.has(id))));
    } else this.errorDocumentos.set(r.error);
  }

  /** Arma lo que se pide al servidor. Devuelve el texto del problema si algo no cuadra: no se envía incompleto. */
  private preparar(): Preparado | { campo: 'importe' | 'aplicar'; texto: string } {
    const falla = (campo: 'importe' | 'aplicar', texto: string) => ({ campo, texto });
    const importe = leerImporte(this.importeTexto());
    if (importe === null || !esMayor(importe, 0))
      return falla(
        'importe',
        this.importeTexto().includes(',')
          ? MENSAJE_COMA
          : 'Escriba el importe del abono, mayor que cero y con punto decimal.',
      );
    let aplicaciones: AplicacionSolicitada[] | undefined;
    if (this.modo() === 'elegir') {
      aplicaciones = [];
      let total = 0;
      for (const d of this.documentos()) {
        const t = (this.aplicar()[d.id] ?? '').trim();
        if (t === '') continue;
        const n = leerImporte(t);
        if (n === null || !esMayor(n, 0))
          return falla(
            'aplicar',
            t.includes(',') ? MENSAJE_COMA : `Revise el importe que aplica a ${d.folio}.`,
          );
        if (esMayor(n, d.saldo))
          return falla(
            'aplicar',
            `Lo que aplica a ${d.folio} no puede ser mayor que su saldo (${importeFin(d.saldo)}).`,
          );
        total = sumar(total, n);
        aplicaciones.push({ documentoPorCobrarId: d.id, importe: n });
      }
      if (aplicaciones.length === 0)
        return falla('aplicar', 'Escriba cuánto aplica a al menos un documento.');
      if (esMayor(total, importe))
        return falla('aplicar', 'Lo que aplica a los documentos no puede ser mayor que el abono.');
    }
    const s = this.sobranteElegido() ?? 'ninguno';
    return {
      importe,
      ...(aplicaciones ? { aplicaciones } : {}),
      ...(s !== 'ninguno' ? { excedente: s } : {}),
    };
  }

  /**
   * El cobro de una liquidación con descuento (SPEC-FIN-001 §15.3). Se cobra «A cobrar»: el del servidor si respondió con
   * otros importes, o la vista previa. Con «Elegir documentos» cada aplicación es el saldo completo del documento; si no,
   * no se mandan y el servidor liquida todos los abiertos. Con descuento el excedente solo puede ser cambio.
   */
  private prepararLiquidacion(): Preparado | { campo: 'descuento' | 'aplicar'; texto: string } {
    this.intentoConDescuento.set(true);
    const l = this.liquidacion();
    if (!l.ok) return { campo: 'descuento', texto: l.error ?? 'Escriba el valor del descuento.' };
    const incluidos = this.errorIncluidos();
    if (incluidos) return { campo: 'aplicar', texto: incluidos };
    const s = this.delServidor();
    const importe = s && esMayor(s.aCobrar, 0) ? s.aCobrar : l.aCobrar;
    return {
      importe,
      ...(this.modo() === 'elegir'
        ? {
            aplicaciones: this.aLiquidar().map((d) => ({
              documentoPorCobrarId: d.id,
              importe: d.saldo,
            })),
          }
        : {}),
      excedente: 'cambio',
      descuento: { tipo: this.tipoDescuento() ?? 'porcentaje', valor: l.valor },
    };
  }

  /** El foco va al primer campo con error (Design System, teclado completo). */
  private enfocarPrimerError(): void {
    afterNextRender(
      () => {
        const raiz = this.elemento.nativeElement;
        const destino =
          raiz.querySelector<HTMLElement>('[aria-invalid="true"]') ??
          (this.errorAplicar() || this.errorIncluidos()
            ? raiz.querySelector<HTMLElement>('[data-incluir], [data-aplicar]')
            : null);
        destino?.focus();
      },
      { injector: this.inyector },
    );
  }

  protected cobrar(evento: Event): void {
    evento.preventDefault();
    if (!this.puedeCobrar() || this.controlador.sinRespuesta || this.bloqueado()) return;
    // Se relee al cobrar: el aviso de otra pestaña puede no haber llegado.
    this.revisarDiario();
    if (this.impedimento() !== null) return;
    this.error.set(null);
    this.aviso.set(null);
    this.errorCliente.set(this.clienteId() ? null : 'Elija al cliente.');
    const p = this.descuentoActivo() ? this.prepararLiquidacion() : this.preparar();
    const falla = 'campo' in p ? p : null;
    this.errorImporte.set(falla?.campo === 'importe' ? falla.texto : null);
    this.errorAplicar.set(falla?.campo === 'aplicar' ? falla.texto : null);
    const cliente = this.clienteId();
    if ('campo' in p || !cliente) return this.enfocarPrimerError();
    const descuento = p.descuento;
    const observaciones = this.observaciones().trim();
    const abono = {
      terceroId: cliente,
      ...(p.aplicaciones ? { aplicaciones: p.aplicaciones } : {}),
      ...(p.excedente ? { excedente: p.excedente } : {}),
      ...(observaciones ? { observaciones } : {}),
      ...(descuento ? { descuento } : {}),
    };
    this.controlador.nuevaVenta();
    const vigencia = this.vigencia;
    const datos: DatosDelDialogoDeCobro = {
      controlador: this.controlador,
      total: p.importe,
      moneda: MONEDA_DE_LA_EMPRESA,
      // Con descuento se cobra exactamente «A cobrar» (R-DL-5): ni menos ni saldo a favor; con efectivo, cambio.
      etiquetaTotal: descuento ? 'A cobrar' : 'Abono',
      parcial: !descuento,
      ...(descuento ? { textoDeCierre: 'Listo' } : {}),
      enviar: async (pagos: readonly PagoPeticion[]) => {
        // Un diálogo que sobrevivió a su sesión no envía la captura de otra persona.
        if (vigencia !== this.vigencia) return ref.cerrar();
        const cuerpo: CobroDeAbonoPeticion = {
          documentoTipo: 'fin.abono',
          documentoId: this.abonoId,
          pagos,
          abono,
        };
        await this.controlador.cobrarDocumento(cuerpo as never, true);
        await this.alResponder();
        if (cerrarDialogo) ref.cerrar();
      },
      imprimir: () => {
        void this.imprimirComprobante(this.abonoId);
      },
    };
    let cerrarDialogo = false;
    const ref = this.superposicion.abrirDialogo<'nueva', DatosDelDialogoDeCobro>(CobroDialogo, {
      titulo: 'Cobrar abono',
      datos,
      ancho: 'amplio',
    });
    this.alResponder = async () => {
      const e = this.controlador.error();
      const c = (e?.cuerpo ?? {}) as DatosDeExcedeAdeudo & DatosDeExcedeSaldo;
      switch (e?.codigo) {
        case NO_SALIO_POR_PENDIENTE:
          this.aviso.set(AVISO_NO_SE_COBRO);
          this.revisarDiario();
          cerrarDialogo = true;
          break;
        case 'fin.abono.excede_saldo':
          // Otra caja abonó a ese documento: se vuelve a leer y se dice cuánto debe ahora. No se guardó nada.
          this.controlador.cancelarEnvio();
          this.aviso.set(
            `Otra caja abonó a ese documento y su saldo bajó${typeof c.saldo === 'number' ? ` a ${importeFin(c.saldo)}` : ''}. Revise los saldos y vuelva a capturar el abono.`,
          );
          await this.cargarDocumentos();
          cerrarDialogo = true;
          break;
        case 'fin.abono.excede_adeudo':
          this.controlador.cancelarEnvio();
          this.errorAplicar.set(
            `El abono es mayor que lo que debe el cliente${typeof c.adeudo === 'number' ? ` (${importeFin(c.adeudo)})` : ''}${typeof c.sobrante === 'number' ? ` y sobran ${importeFin(c.sobrante)}` : ''}. Elija con él si el sobrante queda como saldo a favor o se le da como cambio.`,
          );
          cerrarDialogo = true;
          break;
        case 'fin.abono.ya_registrado':
          // Un envío anterior sí llegó: es un éxito, nunca un segundo cobro.
          this.controlador.cancelarEnvio();
          cerrarDialogo = true;
          await this.terminar();
          break;
        case 'fin.abono.descuento_no_liquida': {
          // Otra caja pudo haber abonado: se muestran los importes del servidor y se vuelven a leer los saldos. No se reenvía.
          const d = (e?.cuerpo ?? {}) as DatosDeDescuentoNoLiquida;
          this.controlador.cancelarEnvio();
          if (
            typeof d.saldoTotal === 'number' &&
            typeof d.descuento === 'number' &&
            typeof d.aCobrar === 'number'
          )
            this.delServidor.set({
              saldoTotal: d.saldoTotal,
              descuento: d.descuento,
              aCobrar: d.aCobrar,
            });
          this.aviso.set(e?.mensaje ?? null);
          cerrarDialogo = true;
          await this.cargarDocumentos();
          break;
        }
        default:
          // 428 del descuento que no se autorizó (Cancelar o «Esperar a otra persona»): no salió nada y la captura se
          // conserva. Sin descuento, la autorización fallida se queda en el diálogo de cobro, como antes de IT-1246.
          if (e?.clase === 'autorizacion' && descuento) {
            this.controlador.cancelarEnvio();
            this.aviso.set(AVISO_DESCUENTO_SIN_AUTORIZAR);
            cerrarDialogo = true;
          }
      }
    };
    ref.cerrado.subscribe(() => {
      if (this.controlador.fase() === 'registrado') void this.terminar();
    });
  }

  /** Se reasigna en cada cobro: mira el error del cobro recién enviado. */
  private alResponder: () => Promise<void> = async () => undefined;

  /**
   * El dinero ya está registrado: se lee cada abono para mostrar cómo se aplicó, con lo que dice el servidor. Sin
   * identificadores, el de la captura. El panel solo se cierra si no hay ninguno que enseñar.
   */
  private async terminar(...ids: string[]): Promise<void> {
    const vigencia = this.vigencia;
    const falta = (id: string) => !this.registrados().some((a) => a.id === id);
    this.lecturas.update((n) => n + 1);
    for (const id of ids.length > 0 ? ids : [this.abonoId]) {
      if (!falta(id)) continue;
      const r = await this.api.obtenerAbono(id);
      if (vigencia !== this.vigencia) return;
      if (!r.ok) this.notificaciones.mostrar('El abono quedó registrado');
      else if (falta(id)) {
        this.registrados.update((l) => [...l, r.valor]);
        this.notificaciones.mostrar(`Abono ${r.valor.folio} registrado`);
      }
    }
    this.controlador.nuevaVenta();
    // Nada que enseñar y ninguna otra lectura: se cierra sin soltar el bloqueo, el dinero ya está registrado.
    if (this.registrados().length === 0 && this.lecturas() === 1) this.ref.cerrar(true);
    else this.lecturas.update((n) => n - 1);
  }

  /** El comprobante sale del servidor (`GET /pos/comprobantes/{abonoId}`, DEC-145): nunca se arma con datos locales. */
  protected readonly errorComprobante = signal<string | null>(null);
  private readonly yaImpresos = new Set<string>();

  /** Formatos del comprobante, iguales que en el de venta (DEC-294): ticket de 80 mm, carta y 58 mm. */
  protected readonly formatos = FORMATOS_DE_COMPROBANTE;
  /** La misma preferencia del equipo que el comprobante de venta (`plataforma.comprobante.formato`; IT-1248). */
  protected readonly formato = signal<FormatoDeImpresion>(leerFormatoGuardado());

  protected cambiarFormato(f: FormatoDeImpresion | null): void {
    if (!f) return;
    this.formato.set(f);
    guardarFormato(f);
  }

  protected async imprimirComprobante(abonoId: string): Promise<void> {
    const vigencia = this.vigencia;
    const formato = this.formato();
    // La primera impresión no es copia; toda reimpresión sí y queda en bitácora (`pos.comprobante.reimpreso`).
    // Carta usa los datos estructurados: al servidor se le pide el de 80 mm, igual que en el comprobante de venta.
    const r = await this.pos.comprobante(
      abonoId,
      this.yaImpresos.has(abonoId),
      formato === 'carta' ? '80' : formato,
    );
    // Destruida o con otra sesión mientras se leía: el comprobante de antes no se imprime ni se anuncia.
    if (vigencia !== this.vigencia) return;
    if (!r.ok) {
      this.errorComprobante.set(abonoId);
      return;
    }
    const salio = this.impresion.imprimir(paginaDeComprobante(r.valor, formato));
    this.errorComprobante.set(salio ? null : abonoId);
    if (salio) this.yaImpresos.add(abonoId);
  }
}
