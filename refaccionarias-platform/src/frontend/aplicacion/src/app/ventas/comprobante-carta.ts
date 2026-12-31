import { formatearCantidad } from '@nucleo/comun/decimal';
import { formatearImporte } from '@nucleo/comun/importe';
import type { Comprobante } from '@nucleo/pos';
import { mostrarFecha } from '../ter-cat/comun';

const ESCAPES: Readonly<Record<string, string>> = {
  '&': '&amp;',
  '<': '&lt;',
  '>': '&gt;',
  '"': '&quot;',
  "'": '&#39;',
};
export const escaparHtml = (t: string): string => t.replace(/[&<>"']/g, (c) => ESCAPES[c]);

/** `@page` de la hoja carta (DEC-294): 12 mm de margen. */
export const PAGINA_CARTA = '@page{size:letter;margin:12mm}';

/** Estilo propio de la hoja carta; el mismo texto va en la página impresa y en la vista previa. */
export const ESTILO_CARTA =
  'html,body{margin:0}body{font:11pt/1.4 Arial,Helvetica,sans-serif;color:black}' +
  '.carta h1{font-size:16pt;margin:0}.carta h2{font-size:13pt;margin:0 0 4mm}' +
  '.carta .centro{text-align:center}.carta .copia{font-weight:bold;letter-spacing:.1em}' +
  '.carta header{border-bottom:1px solid black;padding-bottom:3mm;margin-bottom:4mm}' +
  '.carta dl{display:grid;grid-template-columns:max-content 1fr;gap:1mm 4mm;margin:0 0 4mm}' +
  '.carta dt{font-weight:bold}.carta dd{margin:0}' +
  '.carta table{width:100%;border-collapse:collapse;margin-bottom:4mm}' +
  '.carta th,.carta td{padding:1.5mm 2mm;border-bottom:1px solid gray;text-align:left;vertical-align:top}' +
  '.carta .num{text-align:right;white-space:nowrap}' +
  '.carta .totales{margin-left:auto;width:70mm}.carta .totales td{border:0}' +
  '.carta .total td{font-weight:bold;border-top:2px solid black}' +
  '.carta footer{margin-top:8mm;text-align:center;font-size:10pt}';

/**
 * DEC-297 / DEC-296 punto 1: la descripción de una línea con la unidad del documento (copia guardada, BR-VEN-007), igual que en la factura.
 * Único punto del formato: 80 mm, 58 mm y Carta lo usan. Sin unidad, la descripción queda idéntica; sin descripción de la unidad, no hay coma.
 */
export function descripcionConUnidad(
  descripcion: string,
  unidad?: { readonly identificador: string; readonly descripcion: string },
): string {
  if (!unidad) return descripcion;
  const detalle = unidad.descripcion
    ? `${unidad.identificador}, ${unidad.descripcion}`
    : unidad.identificador;
  return `${descripcion} \u2014 Unidad: ${detalle}`;
}

/**
 * El rótulo del descuento por liquidación de un abono (SPEC-FIN-001 §15.6; texto de P-DL-2, confirmado por Ortega): si se
 * pidió por porcentaje, el porcentaje va entre paréntesis; si fue por monto, solo el rótulo. Lo usan el ticket y la carta;
 * el importe va aparte del dinero cobrado, nunca sumado a «ABONO».
 */
export function rotuloDeDescuentoDeAbono(d: {
  readonly tipo: string;
  readonly valor: number;
}): string {
  return d.tipo === 'porcentaje'
    ? `Descuento por liquidación (${formatearCantidad(d.valor)} %)`
    : 'Descuento por liquidación';
}

const e = escaparHtml;

function dato(rotulo: string, valor: string | undefined | null): string {
  return valor ? `<dt>${e(rotulo)}</dt><dd>${e(valor)}</dd>` : '';
}

function renglones(filas: readonly (readonly [string, string])[]): string {
  return filas.map(([t, v]) => `<tr><td>${e(t)}</td><td class="num">${e(v)}</td></tr>`).join('');
}

/**
 * Cuerpo HTML de la hoja carta (SPEC-POS-001 §5.1, DEC-294): encabezado del negocio y de la venta, tabla de partidas, totales a la
 * derecha y pie. Usa los mismos datos del comprobante que el ticket y nunca trae costo ni margen. Todo texto va escapado.
 */
export function cuerpoDeCarta(
  c: Comprobante,
  deReembolso: boolean,
  leyendas: { arriba: string[]; abajo: string[] },
): string {
  const m = c.documento?.moneda ?? c.anticipo?.moneda ?? 'MXN';
  const importe = (x: number) => formatearImporte(x, m);
  const empresa = typeof c.empresa?.nombre === 'string' ? c.empresa.nombre : '';
  const sucursal = typeof c.sucursal?.nombre === 'string' ? c.sucursal.nombre : '';
  const caja = c.caja?.nombre ?? c.caja?.clave;
  const titulo = c.anticipo
    ? deReembolso
      ? 'Comprobante de reembolso'
      : 'Comprobante de anticipo'
    : c.documento
      ? 'Comprobante de venta'
      : 'Comprobante de abono';
  const enc: string[] = [];
  for (const t of leyendas.arriba) enc.push(`<p class="centro">${e(t)}</p>`);
  if (empresa) enc.push(`<h1>${e(empresa)}</h1>`);
  if (sucursal) enc.push(`<p>${e(sucursal)}</p>`);
  if (c.esCopia) enc.push('<p class="copia">*** COPIA ***</p>');
  const o: string[] = [`<header>${enc.join('')}</header>`, `<h2>${e(titulo)}</h2>`];

  if (c.documento) {
    const d = c.documento;
    o.push(
      `<dl>${dato('Folio', d.folio)}${dato('Fecha', mostrarFecha(d.creadoEn))}${dato('Cliente', d.cliente.nombre)}${dato('Atendió', c.cajero?.nombre)}${dato('Caja', caja)}</dl>`,
    );
    const filas = d.lineas
      .map(
        (l) =>
          `<tr><td class="num">${e(formatearCantidad(l.cantidad))}</td><td>${e(descripcionConUnidad(l.descripcion, d.unidad))}</td><td class="num">${l.precioAplicado !== undefined ? e(importe(l.precioAplicado)) : ''}</td><td class="num">${e(importe(l.importe))}</td></tr>`,
      )
      .join('');
    o.push(
      `<table aria-label="Partidas"><thead><tr><th scope="col" class="num">Cantidad</th><th scope="col">Descripción</th><th scope="col" class="num">Precio</th><th scope="col" class="num">Importe</th></tr></thead><tbody>${filas}</tbody></table>`,
      `<table class="totales" aria-label="Totales"><tbody>${renglones([
        ['Subtotal', importe(d.subtotal)],
        ['Impuestos', importe(d.impuestos)],
      ])}<tr class="total"><td>TOTAL</td><td class="num">${e(importe(d.total))}</td></tr></tbody></table>`,
    );
  } else if (c.anticipo) {
    const a = c.anticipo;
    o.push(
      `<dl>${dato('Folio', a.folio)}${dato('Recibido', mostrarFecha(a.creadoEn))}${dato('Cliente', a.clienteNombre)}${dato('Cobró', c.cajero?.nombre)}${dato('Caja del cobro', caja)}</dl>`,
      `<table class="totales" aria-label="Anticipo"><tbody><tr class="total"><td>ANTICIPO</td><td class="num">${e(importe(a.importe))}</td></tr></tbody></table>`,
    );
  } else if (c.abono) {
    const a = c.abono;
    // Descuento por liquidación: su renglón, aparte del dinero; sin descuento la hoja queda igual que antes (IT-1246).
    const descuentoDe = (x: typeof a): (readonly [string, string])[] =>
      x.descuento && x.descuento.importe > 0
        ? [[rotuloDeDescuentoDeAbono(x.descuento), importe(x.descuento.importe)]]
        : [];
    o.push(
      `<dl>${dato('Folio', a.folio)}${dato('Fecha', mostrarFecha(a.creadoEn))}${dato('Cliente', a.terceroNombre)}${dato('Atendió', c.cajero?.nombre)}${dato('Caja', caja)}</dl>`,
    );
    const filas = a.aplicaciones
      .map(
        (x) =>
          `<tr><td>${e(x.folio)}</td><td class="num">${e(importe(x.importe))}</td><td class="num">${e(importe(x.saldoDespues))}</td></tr>`,
      )
      .join('');
    o.push(
      `<table aria-label="Aplicaciones del abono"><thead><tr><th scope="col">Aplicado a</th><th scope="col" class="num">Importe</th><th scope="col" class="num">Saldo del documento</th></tr></thead><tbody>${filas}</tbody></table>`,
      `<table class="totales" aria-label="Total del abono"><tbody><tr class="total"><td>ABONO</td><td class="num">${e(importe(a.importe))}</td></tr>${renglones([...descuentoDe(a), ['Saldo del cliente', importe(a.saldoRestanteDelCliente)]])}</tbody></table>`,
    );
  }

  if (c.pagos.length > 0) {
    const f = c.pagos
      .map(
        (p) =>
          `<tr><td>${e(p.descripcion)}${p.referencia ? ` <small>Ref: ${e(p.referencia)}</small>` : ''}</td><td class="num">${e(importe(p.importe))}${p.cambio ? `<br><small>Cambio ${e(importe(p.cambio))}</small>` : ''}</td></tr>`,
      )
      .join('');
    o.push(
      `<table class="totales" aria-label="Pagos"><thead><tr><th scope="col" colspan="2">Pagos</th></tr></thead><tbody>${f}</tbody></table>`,
    );
  }
  const reem = c.reembolsos;
  if (reem?.length) {
    const f = reem
      .map(
        (r) =>
          `<tr><td>${e(r.descripcion)}${r.deEstaOperacion === false ? ' <small>(COPIA)</small>' : ''}${r.referencia ? ` <small>Ref: ${e(r.referencia)}</small>` : ''}</td><td class="num">${e(importe(r.importe))}</td></tr>`,
      )
      .join('');
    o.push(
      `<table class="totales" aria-label="Reembolsos en caja"><thead><tr><th scope="col" colspan="2">Reembolsos en caja</th></tr></thead><tbody>${f}</tbody></table>`,
    );
  }
  if (c.documento && c.saldoPorPagar)
    o.push(
      `<table class="totales" aria-label="Saldo por pagar"><tbody>${renglones([['Saldo por pagar', importe(c.saldoPorPagar)]])}</tbody></table>`,
    );
  if (leyendas.abajo.length)
    o.push(`<footer>${leyendas.abajo.map((t) => `<p>${e(t)}</p>`).join('')}</footer>`);
  return `<main class="carta">${o.join('')}</main>`;
}
