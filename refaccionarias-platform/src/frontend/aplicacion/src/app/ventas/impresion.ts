import { DOCUMENT } from '@angular/common';
import { Injectable, inject } from '@angular/core';
import { formatearCantidad } from '@nucleo/comun/decimal';
import { formatearImporte } from '@nucleo/comun/importe';
import type { Comprobante, FormatoDeComprobante } from '@nucleo/pos';
import { mostrarFecha } from '../ter-cat/comun';
import {
  ESTILO_CARTA,
  PAGINA_CARTA,
  cuerpoDeCarta,
  descripcionConUnidad,
  escaparHtml,
  rotuloDeDescuentoDeAbono,
} from './comprobante-carta';

export { descripcionConUnidad, escaparHtml };

/** Formatos que el diálogo ofrece: los dos tickets y la hoja carta (DEC-294). Carta no viaja al servidor. */
export type FormatoDeImpresion = FormatoDeComprobante | 'carta';

/** Caracteres por renglón de una impresora térmica de 58 y de 80 mm con la letra común. */
export const ANCHO_EN_CARACTERES: Readonly<Record<FormatoDeComprobante, number>> = {
  '58': 32,
  '80': 48,
};

const cortar = (t: string, n: number) => (t.length > n ? t.slice(0, Math.max(0, n - 1)) + '…' : t);
const centrar = (t: string, n: number) =>
  ' '.repeat(Math.max(0, Math.floor((n - t.length) / 2))) + t;
const derecha = (izq: string, der: string, n: number) =>
  cortar(izq, Math.max(0, n - der.length - 1)).padEnd(Math.max(0, n - der.length)) + der;

/** Parte un texto largo en renglones de a lo más `n` caracteres: por palabras y, si una palabra no cabe, a la fuerza. */
const ajustar = (t: string, n: number): string[] => {
  const filas: string[] = [];
  let actual = '';
  for (const palabra of t.split(' ')) {
    let w = palabra;
    while (w.length > n) {
      if (actual) {
        filas.push(actual);
        actual = '';
      }
      filas.push(w.slice(0, n));
      w = w.slice(n);
    }
    if (!actual) actual = w;
    else if (actual.length + 1 + w.length <= n) actual += ' ' + w;
    else {
      filas.push(actual);
      actual = w;
    }
  }
  if (actual) filas.push(actual);
  return filas;
};

/** Las leyendas del negocio (nombre comercial, aviso, pie) que el servidor mande: si no mandó nada, no hay ninguna. */
export function leyendasDe(c: Comprobante): { arriba: string[]; abajo: string[] } {
  const l = c.leyendas;
  if (!l) return { arriba: [], abajo: [] };
  if (Array.isArray(l))
    return { arriba: [], abajo: l.filter((x): x is string => typeof x === 'string') };
  const o = l as Readonly<Record<string, string | undefined>>;
  const v = (k: string) => (o[k] ? [o[k] as string] : []);
  return { arriba: v('nombreComercial'), abajo: [...v('aviso'), ...v('pie')] };
}

/**
 * El comprobante como texto de ancho fijo (SPEC-POS-001 §5.1, «Comprobante»): todo sale de lo que el servidor guardó con la
 * venta (BR-VEN-007), nunca del catálogo vivo, y no lleva costo ni margen. La plantilla de 58 y de 80 mm es de la interfaz;
 * la marca de copia es de la reimpresión.
 */
export function textoDeComprobante(
  c: Comprobante,
  formato: FormatoDeComprobante,
  deReembolso = false,
): string {
  const n = ANCHO_EN_CARACTERES[formato];
  // El abono no trae moneda: el cobro de abonos de la pantalla es siempre en la moneda de la empresa (MXN, como el diálogo de cobro).
  const m = c.documento?.moneda ?? c.anticipo?.moneda ?? 'MXN';
  const importe = (x: number) => formatearImporte(x, m);
  const { arriba, abajo } = leyendasDe(c);
  const filas: string[] = [];
  for (const t of arriba) filas.push(centrar(cortar(t, n), n));
  const empresa = c.empresa?.nombre;
  if (typeof empresa === 'string' && empresa) filas.push(centrar(cortar(empresa, n), n));
  const sucursal = c.sucursal?.nombre;
  if (typeof sucursal === 'string' && sucursal) filas.push(centrar(cortar(sucursal, n), n));
  if (c.esCopia) filas.push(centrar('*** COPIA ***', n));
  filas.push('-'.repeat(n));
  if (c.anticipo) return textoDeAnticipo(c, n, filas, importe, abajo, deReembolso);
  if (!c.documento) return textoDeAbono(c, n, filas, importe, abajo);
  filas.push(`Folio: ${c.documento.folio}`);
  filas.push(`Fecha: ${mostrarFecha(c.documento.creadoEn)}`);
  filas.push(cortar(`Cliente: ${c.documento.cliente.nombre}`, n));
  if (c.cajero?.nombre) filas.push(cortar(`Atendió: ${c.cajero.nombre}`, n));
  if (c.caja?.nombre ?? c.caja?.clave)
    filas.push(cortar(`Caja: ${c.caja?.nombre ?? c.caja?.clave}`, n));
  filas.push('-'.repeat(n));
  for (const l of c.documento.lineas) {
    if (c.documento.unidad)
      filas.push(...ajustar(descripcionConUnidad(l.descripcion, c.documento.unidad), n));
    else filas.push(cortar(l.descripcion, n));
    const detalle = `${formatearCantidad(l.cantidad)}${l.precioAplicado !== undefined ? ' x ' + importe(l.precioAplicado) : ''}`;
    filas.push(derecha(detalle, importe(l.importe), n));
  }
  filas.push('-'.repeat(n));
  filas.push(derecha('Subtotal', importe(c.documento.subtotal), n));
  filas.push(derecha('Impuestos', importe(c.documento.impuestos), n));
  filas.push(derecha('TOTAL', importe(c.documento.total), n));
  pagosDe(c, n, filas, importe);
  reembolsosDe(c, n, filas, importe);
  if (c.saldoPorPagar) filas.push(derecha('Saldo por pagar', importe(c.saldoPorPagar), n));
  for (const t of abajo) filas.push(centrar(cortar(t, n), n));
  return filas.join('\n');
}

/** El resto del comprobante de un abono: cliente, a qué se aplicó, lo cobrado y lo que aún debe. Todo viene del servidor. */
function textoDeAbono(
  c: Comprobante,
  n: number,
  filas: string[],
  importe: (x: number) => string,
  abajo: string[],
): string {
  const a = c.abono;
  if (a) {
    filas.push(centrar('COMPROBANTE DE ABONO', n));
    filas.push(`Folio: ${a.folio}`);
    filas.push(`Fecha: ${mostrarFecha(a.creadoEn)}`);
    filas.push(cortar(`Cliente: ${a.terceroNombre}`, n));
  }
  if (c.cajero?.nombre) filas.push(cortar(`Atendió: ${c.cajero.nombre}`, n));
  if (c.caja?.nombre ?? c.caja?.clave)
    filas.push(cortar(`Caja: ${c.caja?.nombre ?? c.caja?.clave}`, n));
  filas.push('-'.repeat(n));
  for (const x of a?.aplicaciones ?? []) {
    filas.push(derecha(`Abono a ${x.folio}`, importe(x.importe), n));
    filas.push(derecha('  Saldo del documento', importe(x.saldoDespues), n));
  }
  if (a) filas.push(derecha('ABONO', importe(a.importe), n));
  // Descuento por liquidación (SPEC-FIN-001 §15.6; texto de P-DL-2): aparte del dinero, nunca sumado al abono.
  if (a?.descuento && a.descuento.importe > 0) {
    const etiqueta = rotuloDeDescuentoDeAbono(a.descuento);
    const cifra = importe(a.descuento.importe);
    if (etiqueta.length + 1 + cifra.length <= n) filas.push(derecha(etiqueta, cifra, n));
    // En 58 mm no cabe junto a la cifra: la etiqueta completa en su renglón y la cifra debajo, a la derecha.
    else if (etiqueta.length <= n) filas.push(etiqueta, derecha('', cifra, n));
    else {
      // Ni sola cabe (un porcentaje con decimales en 58 mm): el porcentaje baja al renglón de la cifra, sin partirse.
      const k = etiqueta.indexOf(' (');
      if (k < 0) filas.push(...ajustar(etiqueta, n), derecha('', cifra, n));
      else filas.push(etiqueta.slice(0, k), derecha(etiqueta.slice(k + 1), cifra, n));
    }
  }
  pagosDe(c, n, filas, importe);
  if (a) filas.push(derecha('Saldo del cliente', importe(a.saldoRestanteDelCliente), n));
  for (const t of abajo) filas.push(centrar(cortar(t, n), n));
  return filas.join('\n');
}

function pagosDe(c: Comprobante, n: number, filas: string[], importe: (x: number) => string): void {
  if (c.pagos.length === 0) return;
  filas.push('-'.repeat(n));
  for (const p of c.pagos) {
    filas.push(derecha(p.descripcion, importe(p.importe), n));
    if (p.referencia) filas.push(cortar(`  Ref: ${p.referencia}`, n));
    if (p.cambio) filas.push(derecha('  Cambio', importe(p.cambio), n));
  }
}

/**
 * El dinero devuelto, un renglón por reembolso y con el signo que mandó el servidor: la pantalla no suma. Si el servidor
 * marcó cuáles son de la operación, van primero y los demás aparte, bajo la marca de copia: no son una entrega nueva.
 */
function reembolsosDe(
  c: Comprobante,
  n: number,
  filas: string[],
  importe: (x: number) => string,
): void {
  const todos = c.reembolsos;
  if (!todos?.length) return;
  const renglones = (lista: typeof todos) => {
    for (const r of lista) {
      filas.push(derecha(r.descripcion, importe(r.importe), n));
      if (r.referencia) filas.push(cortar(`  Ref: ${r.referencia}`, n));
    }
  };
  filas.push('-'.repeat(n));
  if (todos.every((r) => r.deEstaOperacion === undefined)) {
    filas.push('Reembolsos en caja');
    renglones(todos);
    return;
  }
  filas.push('Reembolsos de esta operación');
  renglones(todos.filter((r) => r.deEstaOperacion === true));
  const otros = todos.filter((r) => r.deEstaOperacion !== true);
  if (otros.length === 0) return;
  filas.push(centrar('*** COPIA ***', n));
  filas.push('Otros reembolsos (COPIA)');
  renglones(otros);
}

/**
 * Comprobante de un anticipo y, con `deReembolso`, el de lo que se devolvió de él. El origen no se imprime: su id es opaco.
 * El cajero y la caja que manda el servidor son los del cobro, y así se rotulan.
 */
function textoDeAnticipo(
  c: Comprobante,
  n: number,
  filas: string[],
  importe: (x: number) => string,
  abajo: string[],
  deReembolso: boolean,
): string {
  const a = c.anticipo!;
  filas.push(centrar(deReembolso ? 'COMPROBANTE DE REEMBOLSO' : 'COMPROBANTE DE ANTICIPO', n));
  filas.push(`Folio: ${a.folio}`);
  filas.push(`Recibido: ${mostrarFecha(a.creadoEn)}`);
  filas.push(cortar(`Cliente: ${a.clienteNombre}`, n));
  if (c.cajero?.nombre) filas.push(cortar(`Cobró: ${c.cajero.nombre}`, n));
  if (c.caja?.nombre ?? c.caja?.clave)
    filas.push(cortar(`Caja del cobro: ${c.caja?.nombre ?? c.caja?.clave}`, n));
  filas.push('-'.repeat(n));
  filas.push(derecha('ANTICIPO', importe(a.importe), n));
  pagosDe(c, n, filas, importe);
  reembolsosDe(c, n, filas, importe);
  for (const t of abajo) filas.push(centrar(cortar(t, n), n));
  return filas.join('\n');
}

/**
 * Tamaño de la letra impresa. La térmica imprime 72 mm en papel de 80 y 48 mm en el de 58: 1.5 mm por columna en ambos.
 * Con un avance de 0.6 del tamaño, 2.4 mm dan 1.45 mm por columna.
 */
const LETRA_IMPRESA_MM = 2.4;

/**
 * La página que se imprime: ancho del papel, sin márgenes y el texto escapado. La caja mide en `ch` las columnas del texto y
 * va centrada, sin relleno a los lados: un renglón completo nunca se parte.
 */
export function htmlDeImpresion(texto: string, formato: FormatoDeComprobante): string {
  return `<!doctype html><html lang="es-MX"><head><meta charset="utf-8"><title>Comprobante</title><style>@page{size:${formato}mm auto;margin:0}html,body{margin:0}body{width:${formato}mm}pre{width:${ANCHO_EN_CARACTERES[formato]}ch;margin:0 auto;padding:2mm 0;font:${LETRA_IMPRESA_MM}mm/1.3 monospace;white-space:pre-wrap;overflow-wrap:anywhere}</style></head><body><pre>${escaparHtml(texto)}</pre></body></html>`;
}

/**
 * Único punto que decide plantilla y `@page` según el formato (DEC-294): 80 y 58 mm usan el texto de ancho fijo; carta, su hoja
 * propia. La vista previa de carta muestra exactamente esta página.
 */
export function paginaDeComprobante(
  c: Comprobante,
  formato: FormatoDeImpresion,
  deReembolso = false,
): string {
  if (formato === 'carta')
    return `<!doctype html><html lang="es-MX"><head><meta charset="utf-8"><title>Comprobante</title><style>${PAGINA_CARTA}${ESTILO_CARTA}</style></head><body>${cuerpoDeCarta(c, deReembolso, leyendasDe(c))}</body></html>`;
  return htmlDeImpresion(textoDeComprobante(c, formato, deReembolso), formato);
}

/**
 * Imprime desde el navegador, en un marco oculto: el cajón y la impresora directa quedan fuera hasta conocer el equipo
 * (SPEC-POS-001, N13). Una falla al imprimir nunca afecta a la venta: ya está registrada.
 */
@Injectable({ providedIn: 'root' })
export class ImpresionServicio {
  private readonly documento = inject(DOCUMENT);

  imprimir(html: string): boolean {
    try {
      const marco = this.documento.createElement('iframe');
      marco.setAttribute('aria-hidden', 'true');
      marco.setAttribute('tabindex', '-1');
      marco.hidden = true;
      this.documento.body.appendChild(marco);
      const ventana = marco.contentWindow;
      const doc = marco.contentDocument;
      if (!ventana || !doc) {
        marco.remove();
        return false;
      }
      doc.open();
      doc.write(html);
      doc.close();
      ventana.addEventListener('afterprint', () => marco.remove());
      ventana.focus();
      ventana.print();
      return true;
    } catch {
      return false;
    }
  }
}
