import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { Comprobante } from '@nucleo/pos';
import { SuperposicionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, boton, capa, conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { POS } from '../../pruebas/ven';
import { abrirComprobante } from './comprobante';
import { textoDeComprobante } from './impresion';

/** Literal propio con la forma de `GET /pos/comprobantes/{anticipoId}` (IT-100): sin `documento` ni `abono`. */
const ANTICIPO = {
  esCopia: false,
  formato: '80',
  empresa: { nombre: 'Empresa de prueba' },
  sucursal: { nombre: 'Sucursal de prueba' },
  pagos: [{ formaPagoId: 'EFE', descripcion: 'Efectivo', importe: 600, cambio: 100 }],
  saldoPorPagar: 0,
  cajero: { id: 'u-1', nombre: 'Cajera de prueba' },
  caja: { clave: 'C1', nombre: 'Caja de prueba' },
  leyendas: [],
  anticipo: {
    id: 'an-1',
    folio: 'AN-000001',
    creadoEn: '2026-12-03T10:00:00-06:00',
    clienteId: 'cl-1',
    clienteNombre: 'Cliente de prueba',
    moneda: 'MXN',
    importe: 500,
    cambio: 100,
    origen: { tipo: 'x.origen', id: 'id-opaco-123' },
  },
} satisfies Comprobante & { formato: '80' };

@Component({ selector: 'app-anfitrion', template: '' })
class Anfitrion {}

const CON_REEMBOLSO = {
  ...ANTICIPO,
  reembolsos: [
    { formaPagoId: 'EFE', descripcion: 'Efectivo', importe: -150.5, cambio: 0, referencia: null },
  ],
};

describe('Comprobante del anticipo y de su reembolso (IT-101; SPEC-POS-001 §5.1)', () => {
  it('lleva folio, cliente, importe, pago y cambio en 58 y 80 mm; nunca el id del origen', () => {
    for (const [formato, ancho] of [
      ['58', 32],
      ['80', 48],
    ] as const) {
      const t = textoDeComprobante(ANTICIPO, formato);
      expect(t).toContain('COMPROBANTE DE ANTICIPO');
      expect(t).toContain('Folio: AN-000001');
      expect(t).toContain('Cliente: Cliente de prueba');
      expect(t).toContain('$500.00');
      expect(t).toContain('$600.00');
      expect(t).toContain('$100.00');
      expect(t).not.toMatch(/id-opaco|x\.origen|Reembolsos|Saldo por pagar/);
      expect(Math.max(...t.split('\n').map((l) => l.length))).toBeLessThanOrEqual(ancho);
    }
  });

  it('el de reembolso muestra cada importe negativo tal como llega', () => {
    const t = textoDeComprobante(CON_REEMBOLSO, '80', true);
    expect(t).toContain('COMPROBANTE DE REEMBOLSO');
    expect(t).toMatch(/Efectivo\s+-\$150\.50/);
  });

  it('CP_POS_57: en el de un anticipo, lo devuelto antes va aparte y marcado como copia', () => {
    const [r] = CON_REEMBOLSO.reembolsos;
    const t = textoDeComprobante(
      {
        ...CON_REEMBOLSO,
        reembolsos: [
          { ...r, importe: -33.33, deEstaOperacion: false },
          { ...r, deEstaOperacion: true },
        ],
      },
      '58',
      true,
    );
    const marca = t.indexOf('*** COPIA ***');
    expect(t.indexOf('-$150.50')).toBeGreaterThan(t.indexOf('Reembolsos de esta operación'));
    expect(t.indexOf('-$150.50')).toBeLessThan(marca);
    expect(t.indexOf('-$33.33')).toBeGreaterThan(marca);
  });

  describe('en el diálogo', () => {
    afterEach(limpiar);

    async function abrir(copia: boolean, clase: 'anticipo' | 'reembolso') {
      const ctl = configurar([], { banderas: { venPos: true, anticipos: true } });
      await conSesion(ctl, permisos('pos.cobro.registrar'));
      const ref = abrirComprobante(TestBed.inject(SuperposicionServicio), 'an-1', copia, clase);
      const f = TestBed.createComponent(Anfitrion);
      await asentar(f);
      const q = ctl.expectOne((r) => r.url === `${POS}/comprobantes/an-1`);
      expect(q.request.params.get('copia')).toBe(String(copia));
      return { q, ref, f };
    }

    it('un 404 se dice sin inventar la causa ni hablar de una venta', async () => {
      const m = await abrir(true, 'anticipo');
      m.q.flush({ codigo: 'pos.no_existe' }, { status: 404, statusText: 'Not Found' });
      await asentar(m.f);
      const aviso = capa().querySelector('[data-error-comprobante]')?.textContent ?? '';
      expect(aviso).toContain('No hay comprobante disponible para este anticipo');
      expect(aviso).not.toMatch(/venta/i);
      expect((boton(capa(), 'Imprimir') as HTMLButtonElement).disabled).toBe(true);
      expect(await violacionesAxe(capa())).toEqual([]);
      m.ref.cerrar();
    });

    it('sin reembolsos no se imprime un comprobante de reembolso', async () => {
      const m = await abrir(false, 'reembolso');
      m.q.flush(ANTICIPO);
      await asentar(m.f);
      expect(capa().querySelector('[data-sin-reembolso]')).toBeTruthy();
      expect(capa().querySelector('[data-papel]')).toBeNull();
      m.ref.cerrar();
    });
  });
});
