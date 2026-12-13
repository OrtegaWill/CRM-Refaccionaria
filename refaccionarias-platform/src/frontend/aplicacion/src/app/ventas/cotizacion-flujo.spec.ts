import type { CotizacionesServicio, VentasServicio } from '@nucleo/ventas';
import { prepararConversion } from './cotizacion-flujo';

/** La cotización llega con el día como lo manda el servidor (`DateOnly`): sin hora ni zona. */
function preparar(vigenteHasta: string, hoy: string | null) {
  const cotizaciones = {
    obtener: async () => ({
      ok: true,
      valor: { folio: 'C-000001', estado: 'abierta', vigenteHasta },
    }),
    convertir: async () => ({ ok: false, error: { codigo: 'prueba.se_pregunto_al_servidor' } }),
  } as unknown as CotizacionesServicio;
  return prepararConversion(cotizaciones, {} as VentasServicio, 'cot-1', hoy);
}

describe('Vigencia de la cotización por día (IT-282; SPEC-VEN-002 §5.1, DEC-218)', () => {
  it('el último día todavía está vigente: se pregunta al servidor', async () => {
    expect((await preparar('2026-12-01', '2026-12-01')).tipo).toBe('error');
  });

  it('al día siguiente está vencida', async () => {
    expect((await preparar('2026-12-01', '2026-12-02')).tipo).toBe('vencida');
  });

  it('BR-CORE-007: sin el hoy de la sucursal no se juzga aquí: se pregunta al servidor', async () => {
    expect((await preparar('2020-01-31', null)).tipo).toBe('error');
  });
});
