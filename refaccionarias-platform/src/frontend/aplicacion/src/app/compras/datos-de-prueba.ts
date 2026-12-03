/**
 * Datos inventados de las pruebas de COM (IT-038): ningún dato del negocio ni del cliente. No los importa ninguna pantalla.
 */
export const COM = '/api/v1/com';

export const LINEA_1 = {
  id: 'cl-1',
  conceptoId: 'c-1',
  codigo: 'COD-001',
  nombre: 'Concepto de prueba uno',
  unidad: { clave: 'PZA', nombre: 'Pieza' },
  cantidad: 10,
  recibida: 0,
  danada: 0,
  pendiente: 10,
  costoUnitario: 12.5,
  importe: 125,
};
export const LINEA_2 = {
  ...LINEA_1,
  id: 'cl-2',
  conceptoId: 'c-2',
  codigo: 'COD-002',
  nombre: 'Concepto de prueba dos',
  cantidad: 4,
  pendiente: 4,
  costoUnitario: 30,
  importe: 120,
};

export const COMPRA = {
  id: 'cp-1',
  folio: 'CP-0001',
  estado: 'registrada',
  proveedor: { id: 'pv-1', nombre: 'Proveedor de prueba' },
  documentoProveedor: 'F-100',
  fechaDocumento: '2026-12-01',
  almacenId: null,
  observaciones: null,
  moneda: 'MXN',
  lineas: [LINEA_1, LINEA_2],
  importeTotal: 245,
  version: 2,
  creadoPor: { id: 'u-1', nombre: 'Usuaria de prueba' },
  creadoEn: '2026-12-01T10:00:00-06:00',
};

/** Lo que el servidor manda sin `cat.costo.consultar`: ningún costo, ningún importe. */
export function sinCosto(c: typeof COMPRA) {
  const { importeTotal: _t, ...resto } = c;
  void _t;
  return {
    ...resto,
    lineas: c.lineas.map((l) => {
      const { costoUnitario: _c, importe: _i, ...sin } = l;
      void _c;
      void _i;
      return sin;
    }),
  };
}

export const RECEPCION = {
  id: 'rc-1',
  folio: 'RC-0001',
  compraId: 'cp-1',
  compraFolio: 'CP-0001',
  estadoCompra: 'parcial',
  tipo: 'recepcion',
  almacenId: 'al-1',
  lineas: [
    {
      recepcionLineaId: 'rl-1',
      compraLineaId: 'cl-1',
      conceptoId: 'c-1',
      cantidadRecibida: 6,
      cantidadDanada: 1,
      recibidaAcumulada: 6,
      pendiente: 4,
      exceso: 0,
      movimientoId: 'mv-1',
      movimientoDanadosId: null,
    },
  ],
  correcciones: [],
  devoluciones: [],
  creadoPor: { id: 'u-1', nombre: 'Usuaria de prueba' },
  creadoEn: '2026-12-01T11:00:00-06:00',
  version: 3,
};

export const PARCIAL = {
  ...COMPRA,
  estado: 'parcial',
  version: 3,
  lineas: [{ ...LINEA_1, recibida: 6, danada: 1, pendiente: 4 }, LINEA_2],
};

export const PERMISOS_COM_TODOS = [
  'com.compra.registrar',
  'com.recepcion.registrar',
  'com.devolucion.registrar',
  'cat.costo.consultar',
  'cat.producto.consultar',
  'ter.tercero.consultar',
];
