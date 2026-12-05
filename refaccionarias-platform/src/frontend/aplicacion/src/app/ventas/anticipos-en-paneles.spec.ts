import { TestBed } from '@angular/core/testing';
import type { ComponentFixture } from '@angular/core/testing';
import {
  asentar,
  capa,
  configurar,
  conSesion,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { FORMAS_URL, MOTIVOS_URL, POS, VEN } from '../../pruebas/ven';
import { CancelacionPanel } from './cancelacion-panel';
import { DevolucionPanel } from './devolucion-panel';

const PAGOS = `${POS}/reembolsos/pagos-reembolsables`;
const REEMBOLSOS = `${POS}/reembolsos`;
const CANCELAR = `${VEN}/documentos/doc-1/cancelar`;
const CALCULAR = `${VEN}/devoluciones/calcular`;
const esperarMs = (ms: number) => new Promise((r) => setTimeout(r, ms));
const BANDERAS = { banderas: { venPos: true, devoluciones: true, anticipos: true } };
const MOTIVO = {
  id: 'mo-1',
  clave: 'M1',
  descripcion: 'Motivo de prueba',
  tipo: 'cancelacionVenta',
  activo: true,
};
const EFECTIVO = {
  pagoId: 'pg-1',
  formaPagoId: 'f-1',
  descripcion: 'Efectivo',
  importe: 306.24,
  cambio: 0,
  reembolsado: 100,
  reembolsable: 206.24,
};
const DOC = {
  id: 'doc-1',
  folio: 'A-000123',
  estado: 'confirmado',
  cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
  vendedor: { id: 'u-1', nombre: 'Vendedora de prueba' },
  moneda: 'MXN',
  total: 306.24,
  saldoPorPagar: 0,
  version: 3,
  lineas: [
    {
      id: 'l-1',
      codigo: 'COD-001',
      descripcion: 'Concepto de prueba uno',
      cantidad: 3,
      cantidadDevuelta: 2,
      importe: 306.24,
    },
  ],
};
const TURNO = { abierto: true, deDiaAnterior: false };

const CALCULO = {
  documentoId: 'doc-1',
  folio: 'A-000123',
  fechaDocumento: '2026-12-02',
  diasTranscurridos: 1,
  plazoDias: 14,
  fueraDePlazo: false,
  lineas: [
    {
      lineaId: 'l-1',
      vendida: 3,
      devueltaAntes: 2,
      devolvible: 1,
      cantidad: 1,
      importe: 117.5,
      base: 101.29,
      impuestos: [],
      destino: 'vendible',
    },
  ],
  importeDevolucion: 117.5,
  desglose: {
    absorbidoPorSaldoPendiente: 0,
    absorbidoPorCredito: 0,
    aResolver: 117.5,
    aPagosDeCaja: 117.5,
    aSaldoFavorAplicado: 0,
    aAnticipos: 0,
  },
  requiereAutorizacion: [],
  version: 3,
};

const clic = async (f: ComponentFixture<unknown>, selector: string, raiz: Element) => {
  (raiz.querySelector(selector) as HTMLButtonElement).click();
  await asentar(f);
};

describe('IT-102 SPEC-VEN-003 §5.1 T8: lo regresado a anticipos y el comprobante de reembolso', () => {
  let restaurar: () => void;
  beforeEach(() => {
    localStorage.clear();
    restaurar = simularMedidasDeTabla();
  });
  afterEach(() => {
    limpiar();
    restaurar();
    localStorage.clear();
  });

  async function cancelacion(pagos: object[]) {
    const ctl = configurar([], BANDERAS);
    await conSesion(ctl, permisos('ven.venta.cancelar', 'pos.cobro.registrar'));
    const montar = async () => {
      const f = TestBed.createComponent(CancelacionPanel);
      f.componentRef.setInput('doc', { ...DOC, lineas: [] });
      f.detectChanges();
      ctl.expectOne((r) => r.url === MOTIVOS_URL).flush(pagina([MOTIVO]));
      await asentar(f);
      ctl.expectOne((r) => r.url === PAGOS).flush({ pagos, turnoActual: TURNO });
      ctl
        .expectOne((r) => r.url === FORMAS_URL)
        .flush(pagina([{ id: 'f-1', clave: 'EFE', requiereReferencia: false }]));
      await asentar(f);
      return { f, el: f.nativeElement as HTMLElement };
    };
    const m = await montar();
    (m.f.componentInstance as unknown as { motivoId: { set(v: string): void } }).motivoId.set(
      'mo-1',
    );
    await asentar(m.f);
    await clic(m.f, '[data-cancelar-venta]', m.el);
    return { ...m, ctl, montar };
  }

  let enviados: string[] = [];
  const idsDe = (cuerpo: unknown) =>
    (cuerpo as { reembolsos: { pagoId: string }[] }).reembolsos.map((r) => r.pagoId);
  const envioDeReembolso = (ctl: ReturnType<typeof configurar>) => {
    const q = ctl.expectOne(REEMBOLSOS);
    enviados = idsDe(q.request.body);
    return q;
  };

  /** Imprime desde el resultado, comprueba que pide los pagos de su operación, dice si se pidió como copia y cierra. */
  async function imprimir(m: {
    f: ComponentFixture<unknown>;
    el: HTMLElement;
    ctl: ReturnType<typeof configurar>;
  }) {
    await clic(m.f, '[data-imprimir-reembolso]', m.el);
    const q = m.ctl.expectOne((r) => r.url === `${POS}/comprobantes/doc-1`);
    expect(q.request.params.getAll('reembolso')).toEqual(enviados);
    q.flush({}, { status: 404, statusText: 'x' });
    await asentar(m.f);
    await clic(m.f, '[data-cerrar]', capa());
    return q.request.params.get('copia');
  }

  const CANCELADA = {
    cancelacionId: 'ca-1',
    documentoId: 'doc-1',
    folio: 'A-000123',
    estado: 'cancelado',
    importeCancelado: 306.24,
    version: 4,
  };

  it('cancelar sin dinero de caja: muestra lo regresado a anticipos y no ofrece reembolso', async () => {
    const m = await cancelacion([]);
    m.ctl.expectOne(CANCELAR).flush({ ...CANCELADA, anticiposRegresados: 306.24 });
    await asentar(m.f);
    expect(m.el.querySelector('[data-anticipos-regresados]')?.textContent).toContain('$306.24');
    expect(m.el.querySelector('[data-imprimir-reembolso]')).toBeNull();
  });

  it('cancelar con reembolso: la primera impresión no es copia, la siguiente sí, y al reabrir no hay original', async () => {
    const m = await cancelacion([EFECTIVO]);
    envioDeReembolso(m.ctl).flush({
      resultado: { ...CANCELADA, reembolsado: 206.24, anticiposRegresados: 100 },
    });
    await asentar(m.f);
    expect(m.el.querySelector('[data-anticipos-regresados]')?.textContent).toContain('$100.00');
    expect(await imprimir(m)).toBe('false');
    expect(await imprimir(m)).toBe('true');
    // Un panel nuevo no conserva el resultado: solo queda reimprimir desde Ventas, que pide copia.
    m.f.destroy();
    const otro = await m.montar();
    expect(otro.el.querySelector('[data-imprimir-reembolso]')).toBeNull();
  });

  const sinRespuesta = { status: 0, statusText: 'x' };

  /** Se pierde la respuesta del reembolso y «Consultar» encuentra el pago: el dinero ya se devolvió. */
  async function consultarElPago(m: {
    f: ComponentFixture<unknown>;
    el: HTMLElement;
    ctl: ReturnType<typeof configurar>;
  }) {
    const envio = envioDeReembolso(m.ctl);
    const pagoId = (envio.request.body as { reembolsos: { pagoId: string }[] }).reembolsos[0]
      .pagoId;
    envio.error(new ProgressEvent('error'), sinRespuesta);
    await asentar(m.f);
    await clic(m.f, '[data-consultar]', m.el);
    m.ctl.expectOne(`${POS}/pagos/${pagoId}`).flush({ pagoId });
    await asentar(m.f);
  }

  it('IT-108: cancelación confirmada por «Consultar» ofrece imprimir el reembolso, sin repetirlo', async () => {
    const m = await cancelacion([EFECTIVO]);
    await consultarElPago(m);
    expect(m.el.querySelector('[data-cancelada]')).not.toBeNull();
    expect(await imprimir(m)).toBe('false');
    m.ctl.expectNone(REEMBOLSOS);
  });

  for (const codigo of ['pos.pago.ya_registrado', 'ven.cancelacion.ya_registrada'])
    it(`IT-110: cancelación con ${codigo} ofrece imprimir el reembolso, sin repetirlo`, async () => {
      const m = await cancelacion([EFECTIVO]);
      envioDeReembolso(m.ctl).flush({ codigo }, { status: 409, statusText: 'x' });
      await asentar(m.f);
      expect(await imprimir(m)).toBe('false');
      m.ctl.expectNone(REEMBOLSOS);
    });

  it('IT-110: la cancelación recuperada tras recargar ofrece el reembolso: original y después copia', async () => {
    const m = await cancelacion([EFECTIVO]);
    const envio = envioDeReembolso(m.ctl);
    const pagoId = (envio.request.body as { reembolsos: { pagoId: string }[] }).reembolsos[0]
      .pagoId;
    envio.error(new ProgressEvent('error'), sinRespuesta);
    await asentar(m.f);
    m.f.destroy();
    const otro = await m.montar();
    m.ctl.expectOne(`${POS}/pagos/${pagoId}`).flush({ pagoId });
    await asentar(otro.f);
    const nuevo = { ...otro, ctl: m.ctl };
    const imprimirRecuperado = async () => {
      await clic(otro.f, '[data-imprimir-recuperado]', otro.el);
      const q = m.ctl.expectOne((r) => r.url === `${POS}/comprobantes/doc-1`);
      expect(q.request.params.getAll('reembolso')).toEqual(enviados);
      q.flush({}, { status: 404, statusText: 'x' });
      await asentar(nuevo.f);
      await clic(otro.f, '[data-cerrar]', capa());
      return q.request.params.get('copia');
    };
    expect(await imprimirRecuperado()).toBe('false');
    expect(await imprimirRecuperado()).toBe('true');
    m.ctl.expectNone(REEMBOLSOS);
  });

  async function devolucion() {
    const ctl = configurar([], BANDERAS);
    await conSesion(ctl, permisos('ven.devolucion.registrar', 'pos.cobro.registrar'));
    const f = TestBed.createComponent(DevolucionPanel);
    f.componentRef.setInput('doc', DOC);
    f.detectChanges();
    ctl
      .expectOne((r) => r.url === MOTIVOS_URL)
      .flush(pagina([{ ...MOTIVO, tipo: 'devolucionVenta' }]));
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    const c = f.componentInstance as unknown as {
      motivoId: { set(v: string): void };
      destinos: { set(v: object): void };
    };
    c.destinos.set({ 'l-1': 'vendible' });
    escribir(el.querySelector('[data-devolver]'), '1');
    await asentar(f);
    await esperarMs(300);
    const desglose = { ...CALCULO.desglose, aPagosDeCaja: 77.5, aAnticipos: 40 };
    ctl.expectOne(CALCULAR).flush({ ...CALCULO, desglose });
    await asentar(f);
    expect(el.querySelector('[data-a-anticipos]')?.textContent).toContain('$40.00');
    ctl
      .expectOne((r) => r.url === PAGOS)
      .flush({ pagos: [{ ...EFECTIVO, reembolsable: 306.24 }], turnoActual: TURNO });
    ctl.expectOne((r) => r.url === FORMAS_URL).flush(pagina([{ id: 'f-1', clave: 'f-1' }]));
    await asentar(f);
    c.motivoId.set('mo-1');
    await asentar(f);
    await clic(f, '[data-registrar]', el);
    return { f, el, ctl };
  }

  for (const conDetalle of [true, false])
    it(`IT-108: devolución confirmada por «Consultar» ofrece imprimir el reembolso (detalle leído: ${conDetalle})`, async () => {
      const m = await devolucion();
      await consultarElPago(m);
      const q = m.ctl.expectOne((r) => r.url.startsWith(`${VEN}/devoluciones/`));
      const id = q.request.url.split('/').at(-1);
      // IT-110: mientras se lee el detalle no se puede capturar ni volver a registrar.
      expect((m.el.querySelector('[data-registrar]') as HTMLButtonElement).disabled).toBe(true);
      expect((m.el.querySelector('input[data-devolver]') as HTMLInputElement).disabled).toBe(true);
      expect(m.el.querySelector('[data-leyendo-detalle]')).not.toBeNull();
      if (conDetalle)
        q.flush({
          id,
          folio: 'D-000001',
          importeDevolucion: 117.5,
          desglose: CALCULO.desglose,
          devueltoTotal: false,
          version: 4,
        });
      else q.error(new ProgressEvent('error'), sinRespuesta);
      await asentar(m.f);
      expect(await imprimir(m)).toBe('false');
      m.ctl.expectNone(REEMBOLSOS);
    });

  it('devolver: anuncia y confirma lo que regresa a anticipos, e imprime el reembolso', async () => {
    const m = await devolucion();
    const { f, el, ctl } = m;
    const desglose = { ...CALCULO.desglose, aPagosDeCaja: 77.5, aAnticipos: 40 };
    envioDeReembolso(ctl).flush({
      resultado: {
        id: 'de-1',
        folio: 'D-000001',
        importe: 117.5,
        reembolso: 77.5,
        desglose,
        devueltoTotal: false,
        version: 4,
      },
    });
    await asentar(f);
    expect(el.querySelector('[data-anticipos-regresados]')?.textContent).toContain('$40.00');
    expect(await imprimir(m)).toBe('false');
    expect(await imprimir(m)).toBe('true');
  });
});
