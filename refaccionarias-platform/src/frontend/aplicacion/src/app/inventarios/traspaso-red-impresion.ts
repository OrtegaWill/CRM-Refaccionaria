import { DOCUMENT } from '@angular/common';
import { Injectable, inject } from '@angular/core';
import type { Traspaso } from '@nucleo/inventarios';
import { mostrarFecha } from '../ter-cat/comun';
import { ESTILO_CARTA, PAGINA_CARTA, escaparHtml } from '../ventas/comprobante-carta';
import { cantidad, persona } from './comun-inv';
import { ETIQUETA_DE_TRASPASO } from './traspaso-detalle';

const e = (t: string | null | undefined): string => escaparHtml(t ?? '');

function dato(rotulo: string, valor: string | null | undefined): string {
  return valor ? `<dt>${e(rotulo)}</dt><dd>${e(valor)}</dd>` : '';
}

/**
 * Hoja de envío del traspaso a otra sucursal (IT-1248, DEC-294): siempre en Tamaño Carta (`@page` explícito, sin selector).
 * Folio, estado, origen y destino, fecha, partidas (código, producto, cantidad enviada) y pie. Todo sale de lo que el
 * servidor mandó y va escapado; nunca lleva costo ni margen ni textos del negocio inventados.
 */
export function htmlDeHojaDeEnvio(t: Traspaso, origen: string, destino: string): string {
  const filas = t.lineas
    .map(
      (l) =>
        `<tr><td>${e(l.codigo)}</td><td>${e(l.nombre)}</td><td class="num">${e(cantidad(l.cantidadEnviada))}</td></tr>`,
    )
    .join('');
  const datos =
    dato('Folio', t.folio) +
    dato('Estado', ETIQUETA_DE_TRASPASO[t.estado]) +
    dato('Almacén de origen', origen) +
    dato('Sucursal de destino', destino) +
    dato('Fecha de envío', t.enviadoEn ? mostrarFecha(t.enviadoEn) : null) +
    dato('Solicitó', persona(t.solicitadoPor)) +
    dato('Envió', t.enviadoPor ? persona(t.enviadoPor) : null) +
    dato('Motivo', t.motivo);
  return (
    `<!doctype html><html lang="es-MX"><head><meta charset="utf-8"><title>Traspaso ${e(t.folio)}</title>` +
    `<style>${PAGINA_CARTA}${ESTILO_CARTA}</style></head><body><main class="carta">` +
    `<header><h1>Hoja de envío</h1><h2>Traspaso ${e(t.folio)}</h2></header>` +
    `<dl>${datos}</dl>` +
    `<table><thead><tr><th>Código</th><th>Producto</th><th class="num">Cantidad enviada</th></tr></thead><tbody>${filas}</tbody></table>` +
    `<footer>Entregue esta hoja con la mercancía.</footer>` +
    `</main></body></html>`
  );
}

/** Imprime la hoja de envío desde el navegador, en un marco oculto. Una falla al imprimir nunca afecta al traspaso. */
@Injectable({ providedIn: 'root' })
export class TraspasoRedImpresion {
  private readonly documento = inject(DOCUMENT);

  imprimir(t: Traspaso, origen: string, destino: string): boolean {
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
      doc.write(htmlDeHojaDeEnvio(t, origen, destino));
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
