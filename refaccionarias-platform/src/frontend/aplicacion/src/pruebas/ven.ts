import { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import { Provider } from '@angular/core';
import { BUSCADOR_DE_MOSTRADOR } from '@nucleo/ventas';
import type { BuscadorDeMostrador } from '@nucleo/ventas';
import { API, configurar } from './aplicacion';
import { pagina } from './ter-cat';

/** Datos de prueba compartidos por las pantallas de venta y caja (IT-033). Son inventados: ningún dato del negocio. */
export const VEN = `${API}/ven`;
export const POS = `${API}/pos`;
export const FORMAS_URL = `${API}/core/catalogos/formas-pago`;
export const MOTIVOS_URL = `${API}/core/catalogos/motivos`;

export const PERMISOS_DE_VENTA = [
  'ven.venta.crear',
  'pos.cobro.registrar',
  'ven.descuento.manual',
  'ven.precio.modificar',
];
export const PERMISOS_DE_CAJA = [
  'pos.turno.abrir',
  'pos.cobro.registrar',
  'pos.movimiento.registrar',
  'pos.corte.realizar',
];

/** Cinco productos con precio de lista fijo (sin impuesto): el servidor simulado los usa para calcular. */
export const PRODUCTOS = [
  { conceptoId: 'c-1', codigo: 'COD-001', nombre: 'Concepto de prueba uno', precio: 100 },
  { conceptoId: 'c-2', codigo: 'COD-002', nombre: 'Concepto de prueba dos', precio: 50 },
  { conceptoId: 'c-3', codigo: 'COD-003', nombre: 'Concepto de prueba tres', precio: 25.5 },
  { conceptoId: 'c-4', codigo: 'COD-004', nombre: 'Concepto de prueba cuatro', precio: 10.25 },
  { conceptoId: 'c-5', codigo: 'COD-005', nombre: 'Concepto de prueba cinco', precio: 80 },
];

/** Buscador del mostrador de prueba: un código exacto o una parte del nombre. */
export function buscadorDePrueba(): BuscadorDeMostrador {
  return {
    async buscar(q) {
      const t = q.trim().toLowerCase();
      const datos = PRODUCTOS.filter(
        (p) => p.codigo.toLowerCase() === t || p.nombre.toLowerCase().includes(t),
      ).map(({ conceptoId, codigo, nombre }) => ({ conceptoId, codigo, nombre }));
      return { ok: true as const, valor: { datos, total: datos.length } };
    },
  };
}

export const conBuscador = (): Provider => ({
  provide: BUSCADOR_DE_MOSTRADOR,
  useValue: buscadorDePrueba(),
});

export const redondear2 = (n: number) => Math.round((n + Number.EPSILON) * 100) / 100;

interface LineaDePeticion {
  lineaId: string;
  conceptoId: string;
  cantidad: number;
  precioManual?: number;
  descuentoManual?: number;
}

/**
 * Lo que respondería el servidor (precios desglosados, IVA 16 %): el `importe` de cada línea es su base y el total del
 * documento es base más impuestos, así que **sumar los importes de las líneas NO da el total** (SPEC-VEN-001 §6.1). Es el
 * cálculo de este simulacro, no el de la pantalla.
 */
export function calculoDePrueba(
  lineas: readonly LineaDePeticion[],
  extra: Record<string, unknown> = {},
) {
  const calculadas = lineas.map((l) => {
    const p = PRODUCTOS.find((x) => x.conceptoId === l.conceptoId) ?? PRODUCTOS[0];
    const lista = l.precioManual ?? p.precio;
    const porcentaje = l.descuentoManual ?? 0;
    const bruto = redondear2(l.cantidad * lista);
    const base = redondear2(bruto * (1 - porcentaje / 100));
    const iva = redondear2(base * 0.16);
    return {
      lineaId: l.lineaId,
      conceptoId: l.conceptoId,
      tipo: 'producto',
      codigo: p.codigo,
      nombre: p.nombre,
      unidad: { clave: 'PZA', nombre: 'Pieza' },
      cantidad: l.cantidad,
      precioLista: p.precio,
      descuento: {
        tipo: porcentaje ? 'manual' : 'ninguno',
        porcentaje,
        monto: redondear2(bruto - base),
      },
      precioAplicado: lista,
      importeBruto: bruto,
      base,
      impuestos: [{ clave: 'IVA', nombre: 'IVA', tasa: 16, monto: iva }],
      importe: base,
      ...(l.precioManual !== undefined || l.descuentoManual !== undefined
        ? {
            requiereAutorizacion: [
              {
                accion: 'ven.descuento.autorizar',
                valorSolicitado: porcentaje,
                unidad: 'porcentaje',
                limiteUsuario: 0,
              },
            ],
          }
        : {}),
    };
  });
  const subtotal = redondear2(calculadas.reduce((s, l) => s + l.base, 0));
  const impuestos = redondear2(calculadas.reduce((s, l) => s + l.impuestos[0].monto, 0));
  const descuentoTotal = redondear2(calculadas.reduce((s, l) => s + l.descuento.monto, 0));
  return {
    fechaOperacion: '2026-12-02T10:00:00-06:00',
    moneda: 'MXN',
    preciosConImpuesto: false,
    lineas: calculadas,
    totales: { subtotal, descuentoTotal, impuestos, total: redondear2(subtotal + impuestos) },
    ...extra,
  };
}

/** Responde todas las peticiones de cálculo que haya en cola; devuelve cuántas eran. */
export function responderCalculos(ctl: HttpTestingController): TestRequest[] {
  const pendientes = ctl.match(`${VEN}/precios/calcular`);
  for (const q of pendientes) q.flush(calculoDePrueba(q.request.body.lineas));
  return pendientes;
}

export const FORMA_EFECTIVO = {
  id: 'fp-1',
  clave: 'EFE',
  descripcion: 'Efectivo',
  activo: true,
  tipo: 'efectivo',
  requiereReferencia: false,
};
export const FORMA_TARJETA = {
  id: 'fp-2',
  clave: 'TAR',
  descripcion: 'Tarjeta',
  activo: true,
  tipo: 'electronico',
  requiereReferencia: true,
};

export function responderFormas(
  ctl: HttpTestingController,
  formas: object[] = [FORMA_EFECTIVO, FORMA_TARJETA],
): void {
  ctl.expectOne((r) => r.url === FORMAS_URL).flush(pagina(formas, 200));
}

export const TURNO_ABIERTO = {
  id: 't-1',
  caja: { id: 'cj-1', clave: 'C1', nombre: 'Caja de prueba' },
  cajero: { id: 'u-1', nombre: 'Cajera de prueba' },
  estado: 'abierto',
  abiertoEn: '2026-12-02T09:00:00-06:00',
  fondoInicial: 500,
  reaperturas: 0,
  deDiaAnterior: false,
  resumen: { cobros: 3, pendientesCapturados: 1 },
  version: 2,
};

export const CON_VEN_POS = {
  banderas: { venPos: true, core002: true, cotizaciones: true, devoluciones: true },
};
/** VEN y POS encendidas, con cotizaciones y devoluciones apagadas (IT-049). */
export const CON_VEN_POS_SOLO = { banderas: { venPos: true, core002: true } };

export const configurarVen = (
  proveedores: Provider[] = [],
  banderas: { banderas: Record<string, boolean> } = CON_VEN_POS,
) => configurar([], banderas, [conBuscador(), ...proveedores]);

/** Dispara una tecla como lo hace el teclado: sobre el documento, con el atajo global. */
export function pulsar(
  tecla: string,
  destino: EventTarget = document,
  extra: KeyboardEventInit = {},
): void {
  destino.dispatchEvent(
    new KeyboardEvent('keydown', { key: tecla, bubbles: true, cancelable: true, ...extra }),
  );
}
