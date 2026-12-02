import { TestBed } from '@angular/core/testing';
import { SuperposicionServicio } from '@ui';
import { asentar, boton, capa, conSesion, configurar, limpiar } from '../../pruebas/aplicacion';
import { permisos } from '../../pruebas/ter-cat';
import { POS } from '../../pruebas/ven';
import { abrirComprobante } from './comprobante';
import { ImpresionServicio, htmlDeImpresion, textoDeComprobante } from './impresion';
import { violacionesAxe } from '@ui/pruebas/axe';

const COMPROBANTE = {
  esCopia: false,
  empresa: { nombre: 'Empresa de prueba' },
  sucursal: { nombre: 'Sucursal de prueba' },
  documento: {
    folio: 'A-000123',
    creadoEn: '2026-12-02T10:15:00-06:00',
    cliente: { nombre: 'Público <en> general' },
    moneda: 'MXN',
    preciosConImpuesto: false,
    lineas: [
      {
        codigo: 'COD-001',
        descripcion: 'Concepto de prueba uno con un nombre bastante largo para cortar',
        cantidad: 3,
        precioAplicado: 88,
        importe: 264,
      },
    ],
    subtotal: 264,
    impuestos: 42.24,
    total: 306.24,
  },
  pagos: [
    { formaPagoId: 'EFE', descripcion: 'Efectivo', importe: 400, cambio: 93.76, referencia: null },
  ],
  saldoPorPagar: 0,
  cajero: { id: 'u', nombre: 'Cajera de prueba' },
  caja: { nombre: 'Caja de prueba' },
  leyendas: null,
};

describe('Texto del comprobante (IT-033; DEC-136: térmica de 80 mm, impresión desde el navegador)', () => {
  it('80 mm: folio, líneas, totales, pago y cambio con lo que mandó el servidor, sin costo ni margen', () => {
    const t = textoDeComprobante(COMPROBANTE as never, '80');
    expect(t).toContain('Folio: A-000123');
    expect(t).toContain('TOTAL');
    expect(t).toContain('$306.24');
    expect(t).toContain('Cambio');
    expect(t).toContain('$93.76');
    expect(t).not.toMatch(/costo|margen/i);
    expect(Math.max(...t.split('\n').map((l) => l.length))).toBeLessThanOrEqual(48);
  });

  it('58 mm es una opción: ningún renglón pasa de 32 caracteres', () => {
    const t = textoDeComprobante(COMPROBANTE as never, '58');
    expect(Math.max(...t.split('\n').map((l) => l.length))).toBeLessThanOrEqual(32);
  });

  it('una reimpresión lleva la marca de copia; sin leyendas del negocio no se inventa ninguna', () => {
    const t = textoDeComprobante({ ...COMPROBANTE, esCopia: true } as never, '80');
    expect(t).toContain('*** COPIA ***');
    expect(textoDeComprobante(COMPROBANTE as never, '80')).not.toContain('COPIA');
    expect(t.split('\n').at(-1)).toContain('$'); // termina en los totales y pagos, sin pie inventado
  });

  it('muestra los decimales que mande el servidor: la pantalla no redondea', () => {
    const c = {
      ...COMPROBANTE,
      documento: { ...COMPROBANTE.documento, impuestos: 42.2376, total: 306.2376 },
    };
    expect(textoDeComprobante(c as never, '80')).toContain('$306.2376');
  });

  it('el texto va escapado en la página que se imprime y trae el ancho del papel', () => {
    const html = htmlDeImpresion('<script>alert(1)</script> & más', '80');
    expect(html).not.toContain('<script>');
    expect(html).toContain('&lt;script&gt;');
    expect(html).toContain('size:80mm auto');
  });
});

describe('Diálogo del comprobante (IT-033; SPEC-POS-001 §5.1)', () => {
  afterEach(limpiar);

  it('el diálogo pide el comprobante una sola vez (copia=false la primera vez), imprime por el navegador y 80 mm es el ancho inicial', async () => {
    const impresas: string[] = [];
    const ctl = configurar([], { banderas: { venPos: true } }, [
      {
        provide: ImpresionServicio,
        useValue: { imprimir: (h: string) => (impresas.push(h), true) },
      },
    ]);
    await conSesion(ctl, permisos('pos.cobro.registrar'));
    abrirComprobante(TestBed.inject(SuperposicionServicio), 'doc-1', false);
    await asentar({ detectChanges: () => undefined, whenStable: async () => undefined } as never);
    const q = ctl.expectOne((r) => r.url === `${POS}/comprobantes/doc-1`);
    expect(q.request.params.get('copia')).toBe('false');
    expect(q.request.params.get('formato')).toBe('80');
    q.flush(COMPROBANTE);
    await new Promise((r) => setTimeout(r, 20));
    expect(capa().querySelector('[data-papel]')?.getAttribute('data-formato')).toBe('80');
    boton(capa(), '58 mm')?.click();
    await new Promise((r) => setTimeout(r, 20));
    expect(capa().querySelector('[data-papel]')?.getAttribute('data-formato')).toBe('58');
    ctl.expectNone((r) => r.url === `${POS}/comprobantes/doc-1`);
    (capa().querySelector('[data-imprimir-ticket]') as HTMLButtonElement).click();
    expect(impresas).toHaveLength(1);
    expect(impresas[0]).toContain('size:58mm auto');
    expect(await violacionesAxe(capa())).toEqual([]);
  });

  it('si no se puede imprimir lo dice y la venta sigue registrada', async () => {
    const ctl = configurar([], { banderas: { venPos: true } }, [
      { provide: ImpresionServicio, useValue: { imprimir: () => false } },
    ]);
    await conSesion(ctl, permisos('pos.cobro.registrar'));
    abrirComprobante(TestBed.inject(SuperposicionServicio), 'doc-1', true);
    await new Promise((r) => setTimeout(r, 20));
    const q = ctl.expectOne((r) => r.url === `${POS}/comprobantes/doc-1`);
    expect(q.request.params.get('copia')).toBe('true');
    q.flush(COMPROBANTE);
    await new Promise((r) => setTimeout(r, 20));
    (capa().querySelector('[data-imprimir-ticket]') as HTMLButtonElement).click();
    await new Promise((r) => setTimeout(r, 20));
    expect(capa().querySelector('[data-falla-impresion]')?.textContent).toContain(
      'La venta ya está registrada',
    );
  });

  it('un error al leerlo dice que la venta ya está registrada y permite reintentar', async () => {
    const ctl = configurar([], { banderas: { venPos: true } });
    await conSesion(ctl, permisos('pos.cobro.registrar'));
    abrirComprobante(TestBed.inject(SuperposicionServicio), 'doc-1', false);
    await new Promise((r) => setTimeout(r, 20));
    ctl
      .expectOne((r) => r.url === `${POS}/comprobantes/doc-1`)
      .flush({}, { status: 500, statusText: 'x' });
    await new Promise((r) => setTimeout(r, 20));
    expect(capa().querySelector('[data-error-comprobante]')?.textContent).toContain(
      'ya está registrada',
    );
  });
});
