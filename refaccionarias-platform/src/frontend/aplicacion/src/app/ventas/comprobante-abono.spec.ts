import type { Comprobante } from '@nucleo/pos';
import { textoDeComprobante } from './impresion';

/**
 * Literal copiado de lo que devuelve `GET /pos/comprobantes/{abonoId}` (`ComprobanteDto` del servidor) para un abono: sin
 * `documento`, con `abono` y el nombre del cliente de ese momento (IT-049, SPEC-POS-001 §5.1, SPEC-FIN-001 §5.1).
 */
const DEL_SERVIDOR = {
  esCopia: false,
  formato: '58',
  empresa: { nombre: 'Empresa de prueba', identificadorFiscal: 'XXX010101XXX' },
  sucursal: { codigo: 'S1', nombre: 'Sucursal de prueba' },
  pagos: [
    { formaPagoId: 'EFE', descripcion: 'Efectivo', importe: 700, cambio: 100, referencia: null },
  ],
  saldoPorPagar: 0,
  cajero: { id: 'u-1', nombre: 'Cajera de prueba' },
  caja: { clave: 'C1', nombre: 'Caja de prueba' },
  leyendas: [],
  abono: {
    id: 'ab-1',
    folio: 'AB-000007',
    creadoEn: '2026-12-02T10:15:00-06:00',
    terceroId: 't-1',
    terceroNombre: 'Refaccionaria de prueba',
    importe: 600,
    cambio: 100,
    aplicaciones: [
      { documentoPorCobrarId: 'd-1', folio: 'A-000010', importe: 600, saldoDespues: 150.5 },
    ],
    saldoRestanteDelCliente: 150.5,
  },
} as unknown as Comprobante;

describe('Comprobante de un abono por caja (IT-049, SPEC-POS-001 §5.1)', () => {
  it('lleva el nombre del cliente, a qué se aplicó, el cambio y el saldo que le queda, sin documento de venta', () => {
    const t = textoDeComprobante(DEL_SERVIDOR, '58');
    expect(t).toContain('Cliente: Refaccionaria de prueba');
    expect(t).toContain('AB-000007');
    expect(t).toContain('Abono a A-000010');
    expect(t).toContain('$150.50');
    expect(t).toContain('Cambio');
    expect(t).not.toMatch(/Subtotal|Impuestos|TOTAL/);
  });

  it('no se cae si el servidor no manda documento ni abono', () => {
    const vacio = { ...DEL_SERVIDOR, abono: undefined } as Comprobante;
    expect(() => textoDeComprobante(vacio, '58')).not.toThrow();
  });
});
