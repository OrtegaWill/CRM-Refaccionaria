import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { Comprobante } from '@nucleo/pos';
import { DATOS_SUPERPOSICION, RefSuperposicion, SuperposicionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, boton, capa, conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { FORMAS_URL, MOTIVOS_URL, POS, VEN } from '../../pruebas/ven';
import { AnticipoDetalle } from './anticipo-detalle';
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

describe('CP_POS_57: qué reembolsos pide cada impresión desde el anticipo', () => {
  beforeEach(() => localStorage.clear());
  afterEach(() => {
    limpiar();
    localStorage.clear();
  });

  async function montar(antes?: (ctl: ReturnType<typeof configurar>) => Promise<void>) {
    const ctl = configurar([], { banderas: { venPos: true, anticipos: true } }, [
      { provide: DATOS_SUPERPOSICION, useValue: { anticipoId: 'an-1' } },
      { provide: RefSuperposicion, useValue: { cerrar: () => undefined } },
    ]);
    await conSesion(ctl, permisos('ven.anticipo.recibir', 'pos.cobro.registrar'));
    const f = TestBed.createComponent(AnticipoDetalle);
    await asentar(f);
    ctl
      .expectOne((r) => r.url === MOTIVOS_URL)
      .flush(pagina([{ id: 'mo-1', clave: 'M1', descripcion: 'Motivo de prueba' }]));
    await antes?.(ctl);
    const leer = async () => {
      await asentar(f);
      ctl.expectOne(`${VEN}/anticipos/an-1`).flush({
        id: 'an-1',
        folio: 'AN-000001',
        cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
        importe: 500,
        aplicado: 0,
        devuelto: 150.5,
        saldo: 349.5,
        estado: 'vigente',
        moneda: 'MXN',
        version: 3,
        creadoEn: '2026-12-03T10:00:00-06:00',
        aplicaciones: [{ aplicacionId: 'dv-1', reembolsado: 150.5 }],
      });
      await asentar(f);
      ctl
        .expectOne((r) => r.url === `${POS}/reembolsos/pagos-reembolsables`)
        .flush({
          pagos: [{ pagoId: 'pg-1', formaPagoId: 'f-1', importe: 500, reembolsable: 349.5 }],
          turnoActual: { abierto: true, deDiaAnterior: false },
        });
      ctl.expectOne((r) => r.url === FORMAS_URL).flush(pagina([{ id: 'f-1', clave: 'EFE' }]));
      await asentar(f);
    };
    await leer();
    const imprimir = async (selector: string) => {
      (f.nativeElement.querySelector(selector) as HTMLButtonElement).click();
      await asentar(f);
      const q = ctl.expectOne((r) => r.url === `${POS}/comprobantes/an-1`);
      return [q.request.params.get('copia'), q.request.params.getAll('reembolso')];
    };
    return { ctl, f, leer, imprimir };
  }

  it('de un reembolso anterior no se conocen los pagos: se pide entero y como copia', async () => {
    const m = await montar();
    expect(await m.imprimir('[data-reimprimir-reembolso]')).toEqual(['true', null]);
  });

  it('el recién registrado pide los pagos de su envío', async () => {
    const m = await montar();
    const c = m.f.componentInstance as unknown as {
      texto: { set(v: string): void };
      motivoId: { set(v: string): void };
    };
    c.texto.set('20.25');
    c.motivoId.set('mo-1');
    await asentar(m.f);
    (m.f.nativeElement.querySelector('[data-devolver]') as HTMLButtonElement).click();
    await asentar(m.f);
    const envio = m.ctl.expectOne(`${POS}/reembolsos`);
    const ids = (envio.request.body as { reembolsos: { pagoId: string }[] }).reembolsos.map(
      (r) => r.pagoId,
    );
    envio.flush({ resultado: { reembolsado: 20.25, saldoFavorGenerado: 0 } });
    await m.leer();
    expect(await m.imprimir('[data-imprimir-reembolso]')).toEqual(['false', ids]);
    expect(await m.imprimir('[data-imprimir-reembolso]')).toEqual(['true', ids]);
  });

  it('el recuperado tras recargar pide todos los pagos anotados en el diario', async () => {
    localStorage.setItem(
      'ven.diario-de-dinero',
      JSON.stringify([
        {
          usuarioId: 'ana',
          tipo: 'devolucionAnticipo',
          clave: 'k-1',
          operacionId: 'dv-perdida',
          documentoId: 'an-1',
          pagoIds: ['pg-a', 'pg-b'],
          dueno: 'cerrada',
          latido: 0,
        },
      ]),
    );
    const m = await montar(async (ctl) => {
      await new Promise((r) => setTimeout(r, 20));
      ctl.expectOne(`${POS}/pagos/pg-a`).flush({ pagoId: 'pg-a' });
    });
    expect(await m.imprimir('[data-imprimir-recuperado]')).toEqual(['false', ['pg-a', 'pg-b']]);
  });
});
