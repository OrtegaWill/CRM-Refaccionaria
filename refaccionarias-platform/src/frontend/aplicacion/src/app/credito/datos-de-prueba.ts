/** Datos inventados de las pruebas de crédito (IT-038): ningún dato del negocio ni del cliente. No los importa ninguna pantalla. */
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
