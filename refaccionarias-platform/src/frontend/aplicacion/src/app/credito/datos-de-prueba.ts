/** Datos inventados de las pruebas de crédito (IT-038): ningún dato del negocio ni del cliente. No los importa ninguna pantalla. */
import type { DocumentoPorCobrar } from '@nucleo/finanzas';

export const FIN = '/api/v1/fin';

export const CLIENTE = {
  id: 't-1',
  tipoPersona: 'fisica',
  nombre: 'Cliente de prueba',
  nombreComercial: null,
  identificadorFiscal: null,
  clasificacionId: null,
  estado: 'activo',
  bloqueadoVentas: false,
  bloqueadoCompras: false,
  esPublicoGeneral: false,
  incompleto: false,
  roles: ['cliente'],
  contactoPrincipal: null,
  version: 1,
  creadoEn: '2026-12-01T10:00:00-06:00',
};

/**
 * Una línea de crédito cuyo `disponible` NO es `límite − saldo` a propósito (1000 − 300 sería 700): la pantalla debe mostrar lo
 * que dice el servidor y no recalcularlo.
 */
export const LINEA = {
  terceroId: 't-1',
  tercero: { id: 't-1', nombre: 'Cliente de prueba' },
  limite: 1000,
  diasPlazo: 15,
  estado: 'activa',
  saldo: 300,
  disponible: 650,
  excedido: false,
  vencido: { bloqueado: false, documentos: 0, importe: 0, diasMaximo: 0 },
  version: 4,
  actualizadoEn: '2026-12-02T09:00:00-06:00',
};

export const DOC_1 = {
  id: 'dc-1',
  terceroId: 't-1',
  documentoVentaId: 'dv-1',
  folio: 'A-000101',
  fechaDocumento: '2026-11-10T10:00:00-06:00',
  importe: 500,
  saldo: 500,
  vence: '2026-11-25',
  vencido: true,
  diasVencido: 7,
  estado: 'abierto',
};
export const DOC_2 = {
  ...DOC_1,
  id: 'dc-2',
  documentoVentaId: 'dv-2',
  folio: 'A-000102',
  importe: 300,
  saldo: 300,
  vence: '2026-12-20',
  vencido: false,
  diasVencido: 0,
};

export const ABONO = {
  id: 'ab-1',
  folio: 'AB-0001',
  terceroId: 't-1',
  tercero: { id: 't-1', nombre: 'Cliente de prueba' },
  importe: 600,
  aplicaciones: [
    { documentoPorCobrarId: 'dc-1', folio: 'A-000101', importe: 500, saldoDespues: 0 },
    { documentoPorCobrarId: 'dc-2', folio: 'A-000102', importe: 100, saldoDespues: 200 },
  ],
  saldoFavor: null,
  estado: 'vigente',
  registradoPor: { id: 'u-1', nombre: 'Cajera de prueba' },
  creadoEn: '2026-12-02T10:00:00-06:00',
  version: 7,
};

/**
 * Un abono que liquidó DOC_1 y DOC_2 (500.00 y 300.00) con `monto` 100.00, como lo lee `GET /fin/abonos/{id}` del servidor de
 * IT-1245: una fila del libro por aplicación, con su `tipo`; `importe` es solo el dinero (SPEC-FIN-001 §15.3 y §15.6).
 */
export const ABONO_CON_DESCUENTO = {
  ...ABONO,
  id: 'ab-7',
  folio: 'AB-0007',
  importe: 700,
  aplicaciones: [
    {
      documentoPorCobrarId: 'dc-1',
      folio: 'A-000101',
      importe: 437.5,
      saldoDespues: 62.5,
      tipo: 'abono',
    },
    {
      documentoPorCobrarId: 'dc-1',
      folio: 'A-000101',
      importe: 62.5,
      saldoDespues: 0,
      tipo: 'descuento',
    },
    {
      documentoPorCobrarId: 'dc-2',
      folio: 'A-000102',
      importe: 262.5,
      saldoDespues: 37.5,
      tipo: 'abono',
    },
    {
      documentoPorCobrarId: 'dc-2',
      folio: 'A-000102',
      importe: 37.5,
      saldoDespues: 0,
      tipo: 'descuento',
    },
  ],
  descuento: { tipo: 'monto', valor: 100, importe: 100, saldoTotal: 800, autorizacionId: 'sol-1' },
};

/**
 * Revisión de IT-1246: tres saldos (0.03, 50.00 y 50.00, del más antiguo al más reciente) liquidados con `monto` 99.00. Con
 * `ReglasDeFinanzas.RepartirDescuento` de IT-1245 (truncado a centavos: 2, 4948 y 4948; los dos centavos que sobran, uno al
 * más antiguo, que ya no admite más, y otro al segundo) el descuento queda en 0.03, 49.49 y 49.48: el más antiguo se liquida
 * todo con descuento y no recibe dinero. Se cobran 1.03 (0.00, 0.51 y 0.52).
 */
export const DOCS_UNO_SIN_DINERO = [
  { id: 'dc-31', folio: 'A-000301', saldo: 0.03, vence: '2026-11-01' },
  { id: 'dc-32', folio: 'A-000302', saldo: 50, vence: '2026-11-02' },
  { id: 'dc-33', folio: 'A-000303', saldo: 50, vence: '2026-11-03' },
].map((d) => ({ ...DOC_1, ...d, documentoVentaId: `dv-${d.id}`, importe: d.saldo }));

/**
 * Ese abono como lo lee `GET /fin/abonos/{id}`: el servidor no escribe la fila `abono` de 0.00 (solo las de importe mayor
 * que 0), así que A-000301 trae únicamente la de `descuento`.
 */
export const ABONO_UNO_SIN_DINERO = {
  ...ABONO,
  id: 'ab-31',
  folio: 'AB-0031',
  importe: 1.03,
  aplicaciones: [
    {
      documentoPorCobrarId: 'dc-31',
      folio: 'A-000301',
      importe: 0.03,
      saldoDespues: 0,
      tipo: 'descuento',
    },
    {
      documentoPorCobrarId: 'dc-32',
      folio: 'A-000302',
      importe: 0.51,
      saldoDespues: 49.49,
      tipo: 'abono',
    },
    {
      documentoPorCobrarId: 'dc-32',
      folio: 'A-000302',
      importe: 49.49,
      saldoDespues: 0,
      tipo: 'descuento',
    },
    {
      documentoPorCobrarId: 'dc-33',
      folio: 'A-000303',
      importe: 0.52,
      saldoDespues: 49.48,
      tipo: 'abono',
    },
    {
      documentoPorCobrarId: 'dc-33',
      folio: 'A-000303',
      importe: 49.48,
      saldoDespues: 0,
      tipo: 'descuento',
    },
  ],
  descuento: { tipo: 'monto', valor: 99, importe: 99, saldoTotal: 100.03, autorizacionId: 'sol-1' },
};

/** Un documento por cobrar que viene de un saldo inicial (SPEC-FIN-001 §14.4): sin venta, con la referencia anterior. */
export const DOC_SI = {
  ...DOC_1,
  estado: 'abierto' as const,
  id: 'dc-9',
  documentoVentaId: null,
  folio: 'ANT-0001',
  origen: 'saldoInicial' as const,
  referenciaAnterior: 'ANT-0001',
  cargaId: 'ca-1',
  partidaId: 'pa-1',
} satisfies DocumentoPorCobrar;

export const CLIENTE_DE_CARGA = {
  terceroId: 't-1',
  nombre: 'Cliente de prueba',
  clave: 'EXT-1',
  partidasCargo: 2,
  porCobrar: 800.3,
  vencido: 500.1,
  aFavor: 50.2,
  limite: 100,
  excedido: true,
  advertencias: ['excede_limite', 'vencido'],
};

export const PARTIDA_CARGO = {
  id: 'pa-1',
  fila: 2,
  terceroId: 't-1',
  tipo: 'cargo',
  referencia: 'ANT-0001',
  importe: 500.1,
  saldoActual: 500.1,
  revertida: false,
  documentoPorCobrarId: 'dc-9',
  version: 11,
};
export const PARTIDA_FAVOR = {
  id: 'pa-2',
  fila: 3,
  terceroId: 't-1',
  tipo: 'favor',
  referencia: 'ANT-0002',
  importe: 50.2,
  saldoActual: 0,
  revertida: true,
  saldoFavorId: 'sf-9',
  version: 12,
};

/** Un saldo a favor que viene de un saldo inicial (§14.4). */
export const SALDO_FAVOR_SI = {
  id: 'sf-9',
  terceroId: 't-1',
  origen: { tipo: 'fin.saldo_inicial', id: 'pa-2' },
  referenciaAnterior: 'ANT-0002',
  importe: 50.2,
  aplicado: 0,
  saldo: 50.2,
  estado: 'vigente',
  creadoEn: '2026-12-02T10:00:00-06:00',
};

/** Una carga con importes inventados. */
export const CARGA = {
  id: 'ca-1',
  estado: 'simulada',
  nombreArchivo: 'saldos.csv',
  fechaCorte: '2026-11-30',
  huella: 'h-sim-1',
  totalFilas: 3,
  filasCorrectas: 3,
  filasConError: 0,
  filasConAdvertencia: 1,
  partidasCargo: 2,
  importePorCobrar: 800.3,
  partidasFavor: 1,
  importeAFavor: 50.2,
  clientes: 1,
  resumenPorCliente: [CLIENTE_DE_CARGA],
  partidas: [PARTIDA_CARGO, PARTIDA_FAVOR],
  errores: [] as object[],
  advertencias: [
    { fila: 2, columna: 'vence', codigo: 'vencido', mensaje: 'El documento ya venció.' },
  ],
  creadoPor: { id: 'u-1', nombre: 'Usuaria de prueba' },
  creadoEn: '2026-12-02T10:00:00-06:00',
  version: 3,
};

export const MOTIVO_DE_SALDO = {
  id: 'mo-1',
  clave: 'M1',
  descripcion: 'Motivo de prueba',
  activo: true,
  tipo: 'reversaSaldoInicial',
};

// ---- saldos a favor de proveedor (IT-631). Todo inventado. ----

export const PROVEEDOR_SFP = {
  id: 'pv-1',
  tipoPersona: 'moral',
  nombre: 'Proveedor de prueba',
  nombreComercial: null,
  identificadorFiscal: null,
  clasificacionId: null,
  estado: 'activo',
  bloqueadoVentas: false,
  bloqueadoCompras: false,
  esPublicoGeneral: false,
  incompleto: false,
  roles: ['proveedor'],
  contactoPrincipal: null,
  version: 1,
  creadoEn: '2026-12-01T10:00:00-06:00',
};

/** Una aplicación vigente, otra revertida y la fila de su reversa. Los saldos son los de ahora, del servidor. */
export const aplicacionSfp = (
  id: string,
  folio: string,
  importe: number,
  extra: Record<string, unknown> = {},
) => ({
  id,
  tipo: 'aplicacion',
  operacionId: `op-${id}`,
  saldoFavorId: 'sf-1',
  documentoPorPagarId: `d-${id}`,
  folioProveedor: folio,
  proveedorId: 'pv-1',
  importe,
  saldoFavor: 517.37,
  saldoDocumento: 82.63,
  creadoEn: '2026-12-03T10:00:00-06:00',
  estado: 'vigente',
  ...extra,
});

/** `aplicado` NO es `importe − saldo` a propósito: la pantalla muestra lo que dice el servidor. */
export const SALDO_FAVOR_PROVEEDOR = {
  id: 'sf-1',
  proveedorId: 'pv-1',
  proveedor: { id: 'pv-1', nombre: 'Proveedor de prueba' },
  origen: { tipo: 'com.documento_proveedor', id: 'nc-1' },
  importe: 900,
  aplicado: 382.63,
  saldo: 517.37,
  estado: 'vigente',
  sucursalId: 's-1',
  version: 3,
  creadoEn: '2026-12-02T10:00:00-06:00',
};

export const SALDO_FAVOR_PROVEEDOR_DETALLE = {
  ...SALDO_FAVOR_PROVEEDOR,
  aplicaciones: [
    aplicacionSfp('ap-1', 'FP-10', 300),
    aplicacionSfp('ap-2', 'FP-11', 82.63, { estado: 'revertida', reversaId: 'ap-3' }),
    aplicacionSfp('ap-3', 'FP-11', 82.63, {
      tipo: 'reversa',
      estado: undefined,
      compensaAId: 'ap-2',
    }),
  ],
};

export const documentoPorPagarSfp = (
  id: string,
  folio: string,
  saldo: number,
  extra: Record<string, unknown> = {},
) => ({
  id,
  proveedorId: 'pv-1',
  proveedor: { id: 'pv-1', nombre: 'Proveedor de prueba' },
  origen: { tipo: 'com.documento_proveedor', id: `o-${id}` },
  folioProveedor: folio,
  fechaDocumento: '2026-11-01',
  vence: '2026-11-30',
  fechaProgramada: null,
  importe: 1000,
  saldo,
  vencido: false,
  diasVencido: 0,
  estado: 'abierto',
  moneda: 'MXN',
  sucursalId: 's-1',
  version: 1,
  ...extra,
});

// ---- estado de cuenta del proveedor (IT-636). Todo inventado. ----

/**
 * El saldo corrido y el final NO cuadran con cargos y abonos a propósito: la pantalla enseña lo que dice el servidor. Un
 * movimiento con un tipo y una referencia que la pantalla no conoce se enseña tal cual.
 */
export const ESTADO_PROVEEDOR = {
  proveedor: { id: 'pv-1', nombre: 'Proveedor de prueba' },
  moneda: 'MXN',
  desde: null,
  hasta: null,
  saldoInicial: 111.11,
  movimientos: [
    {
      fecha: '2026-11-03T16:00:00Z',
      tipo: 'cargo',
      documento: { id: 'dp-1', folio: 'FP-301' },
      referencia: null,
      cargo: 1000,
      abono: 0,
      saldo: 1234.56,
    },
    {
      fecha: '2026-11-04T16:00:00Z',
      tipo: 'pago',
      documento: { id: 'dp-1', folio: 'FP-301' },
      referencia: 'PP-000017',
      cargo: 0,
      abono: 400,
      saldo: 777.77,
    },
    {
      fecha: '2026-11-05T16:00:00Z',
      tipo: 'cancelacion',
      documento: { id: 'dp-2', folio: 'FP-302' },
      referencia: 'com.documento_proveedor',
      cargo: 0,
      abono: 50,
      saldo: 700.01,
    },
    {
      fecha: '2026-11-06T16:00:00Z',
      tipo: 'ajusteRaro',
      documento: { id: 'dp-2', folio: 'FP-302' },
      referencia: 'fin.otro_origen',
      cargo: 0,
      abono: 10,
      saldo: 690.02,
    },
  ],
  saldoFinal: 654.32,
  documentosAbiertos: [
    {
      id: 'dp-1',
      folioProveedor: 'FP-301',
      fechaDocumento: '2026-11-03',
      importe: 1000,
      saldo: 600,
      vence: '2026-11-20',
      diasVencido: 4,
      fechaProgramada: '2026-11-28',
    },
    {
      id: 'dp-3',
      folioProveedor: 'FP-303',
      fechaDocumento: '2026-11-07',
      importe: 54.32,
      saldo: 54.32,
      vence: '2026-12-07',
      diasVencido: 0,
      fechaProgramada: null,
    },
  ],
  saldosFavor: { saldo: 88.8 },
};
