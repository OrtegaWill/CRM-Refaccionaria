import { DOCUMENT } from '@angular/common';
import { Injectable, inject } from '@angular/core';
import { cantidad, costoUnitario, importe } from '../inventarios/comun-inv';
import { mostrarFecha } from '../ter-cat/comun';
import { PAGINA_CARTA } from '../ventas/comprobante-carta';
import { ETIQUETA_DE_ORDEN, ETIQUETA_DE_RECEPCION } from './orden-comun';
import type { Orden } from './orden.servicio';

const ESCAPES: Readonly<Record<string, string>> = {
  '&': '&amp;',
  '<': '&lt;',
  '>': '&gt;',
  '"': '&quot;',
  "'": '&#39;',
};
const e = (t: string | null | undefined): string =>
  (t ?? '').replace(/[&<>"']/g, (c) => ESCAPES[c]);

/**
 * La orden como página imprimible (SPEC-COM-002 §5.3, «Impresión»; formato definitivo pendiente de dato, DN-06). Todo sale de
 * lo que el servidor mandó; costos e importes solo si vienen (sin `cat.costo.consultar` el servidor los omite). No lleva datos
 * del cliente de validación ni textos del negocio inventados. Siempre en Tamaño Carta, con `@page` explícito (IT-1248, DEC-294).
 */
export function htmlDeOrden(o: Orden): string {
  const conCosto = o.importeTotal !== undefined;
  const filas = o.lineas
    .map(
      (l) =>
        `<tr><td>${e(l.codigo)}</td><td>${e(l.nombre)}</td><td class="n">${e(cantidad(l.cantidad))}</td>${
          conCosto
            ? `<td class="n">${e(costoUnitario(l.costoUnitario))}</td><td class="n">${e(importe(l.importe))}</td>`
            : ''
        }</tr>`,
    )
    .join('');
  return `<!doctype html><html lang="es-MX"><head><meta charset="utf-8"><title>Orden ${e(o.folio)}</title><style>${PAGINA_CARTA}body{font:12pt sans-serif;margin:0}table{width:100%;border-collapse:collapse}th,td{border-bottom:1px solid #999;padding:2mm;text-align:left}.n{text-align:right}</style></head><body><h1>Orden de compra ${e(o.folio)}</h1><p>Estado: ${e(ETIQUETA_DE_ORDEN[o.estado])}${o.estadoRecepcion ? ` · Recepción: ${e(ETIQUETA_DE_RECEPCION[o.estadoRecepcion])}` : ''}</p><p>Proveedor: ${e(o.proveedor.nombre)}</p><p>Fecha: ${e(mostrarFecha(o.creadoEn))}${o.fechaEntregaEsperada ? ` · Entrega esperada: ${e(o.fechaEntregaEsperada)}` : ''}</p>${o.observaciones ? `<p>Observaciones: ${e(o.observaciones)}</p>` : ''}<table><thead><tr><th>Código</th><th>Producto</th><th class="n">Cantidad</th>${conCosto ? '<th class="n">Costo unitario</th><th class="n">Importe</th>' : ''}</tr></thead><tbody>${filas}</tbody></table>${conCosto ? `<p><strong>Total sin impuestos: ${e(importe(o.importeTotal, o.moneda))}</strong></p>` : ''}</body></html>`;
}

/** Imprime desde el navegador, en un marco oculto. Una falla al imprimir nunca afecta a la orden. */
@Injectable({ providedIn: 'root' })
export class OrdenImpresion {
  private readonly documento = inject(DOCUMENT);

  imprimir(o: Orden): boolean {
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
      doc.write(htmlDeOrden(o));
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
