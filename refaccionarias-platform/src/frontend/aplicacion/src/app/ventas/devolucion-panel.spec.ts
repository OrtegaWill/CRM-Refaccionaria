import type { TestRequest } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import type { ComponentFixture } from '@angular/core/testing';
import { SesionServicio } from '@nucleo';
import {
  asentar,
  boton,
  capa,
  configurar,
  conSesion,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { FORMAS_URL, MOTIVOS_URL, POS, VEN } from '../../pruebas/ven';
import { DevolucionPanel } from './devolucion-panel';
import { Documentos } from './documentos';
import { ReembolsosPorVer } from './reembolsos-por-ver';

const porVer = () => TestBed.runInInjectionContext(() => new ReembolsosPorVer());

const PAGOS = `${POS}/reembolsos/pagos-reembolsables`;
const REEMBOLSOS = `${POS}/reembolsos`;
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
const SIN_RED = { status: 0, statusText: 'x' };
const clic = async (f: ComponentFixture<unknown>, selector: string, raiz: Element) => {
  (raiz.querySelector(selector) as HTMLButtonElement).click();
  await asentar(f);
};
const anotado = () => porVer().de('doc-1');
const POR_VER = { documentoId: 'doc-1', abierto: false, pagoIds: expect.any(Array) };
/** Los `pagoId` que salieron en el envío: su comprobante tiene que pedir exactamente esos (CP_POS_57). */
let enviados: string[] = [];
const anotarEnvio = (q: TestRequest) => {
  enviados = (q.request.body as { reembolsos: { pagoId: string }[] }).reembolsos.map(
    (r) => r.pagoId,
  );
  return q;
};

/** El detalle del mismo documento en Ventas: ofrece el comprobante, como original, sin cobrar ni reembolsar. */
async function ofreceElComprobante(ctl: ReturnType<typeof configurar>) {
  const f = TestBed.createComponent(Documentos);
  f.detectChanges();
  const fila = {
    ...DOC,
    saldoPorPagar: 0,
    aCredito: false,
    creadoEn: '2026-12-02T09:30:00-06:00',
  };
  ctl.expectOne(`${VEN}/documentos?pagina=1&tamano=50`).flush(pagina([fila]));
  await asentar(f);
  boton(f.nativeElement as HTMLElement, 'Ver documento A-000123')?.click();
  await asentar(f);
  const detalle = {
    ...fila,
    subtotal: 264,
    descuentoTotal: 0,
    impuestos: 42.24,
    importeACredito: 0,
    preciosConImpuesto: false,
    lineas: [],
  };
  ctl.expectOne(`${VEN}/documentos/doc-1`).flush(detalle);
  await asentar(f);
  await clic(f, '[data-ver-comprobante-reembolso]', capa());
  const q = ctl.expectOne((r) => r.url === `${POS}/comprobantes/doc-1`);
  expect(q.request.method).toBe('GET');
  expect(q.request.params.get('copia')).toBe('false');
  expect(enviados.length).toBeGreaterThan(0);
  expect(q.request.params.getAll('reembolso')).toEqual(enviados);
  ctl.expectNone((r) => r.method !== 'GET');
  q.flush({}, { status: 404, statusText: 'x' });
  await asentar(f);
}

/** Sin espacio para anotar en el diario de dinero. */
function sinEspacioEnElDiario() {
  const original = Storage.prototype.setItem;
  return vi.spyOn(Storage.prototype, 'setItem').mockImplementation(function (
    this: Storage,
    clave: string,
    valor: string,
  ) {
    if (clave === 'ven.diario-de-dinero') throw new DOMException('lleno', 'QuotaExceededError');
    original.call(this, clave, valor);
  });
}

describe('IT-166 BR-VEN-009 (C7): devolver con reembolso y cerrar sin imprimir', () => {
  let restaurar: () => void;
  beforeEach(() => {
    localStorage.clear();
    restaurar = simularMedidasDeTabla();
  });
  afterEach(() => {
    vi.restoreAllMocks();
    limpiar();
    restaurar();
    localStorage.clear();
  });

  async function montar(resolucion: 'reembolso' | 'saldoFavor' = 'reembolso') {
    const ctl = configurar([], BANDERAS);
    await conSesion(
      ctl,
      permisos('ven.venta.crear', 'ven.devolucion.registrar', 'pos.cobro.registrar'),
    );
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
      resolucion: { set(v: string): void };
    };
    c.resolucion.set(resolucion);
    c.destinos.set({ 'l-1': 'vendible' });
    escribir(el.querySelector('[data-devolver]'), '1');
    await asentar(f);
    await esperarMs(300);
    ctl.expectOne(CALCULAR).flush(CALCULO);
    await asentar(f);
    if (resolucion === 'reembolso') {
      ctl
        .expectOne((r) => r.url === PAGOS)
        .flush({ pagos: [{ ...EFECTIVO, reembolsable: 306.24 }], turnoActual: TURNO });
      ctl.expectOne((r) => r.url === FORMAS_URL).flush(pagina([{ id: 'f-1', clave: 'f-1' }]));
      await asentar(f);
    }
    c.motivoId.set('mo-1');
    await asentar(f);
    const enviar = () => clic(f, '[data-registrar]', el);
    return { f, el, ctl, enviar };
  }
  const responder = async (m: Awaited<ReturnType<typeof montar>>, cuerpo: object, status = 200) => {
    anotarEnvio(m.ctl.expectOne(REEMBOLSOS)).flush(cuerpo, { status, statusText: 'x' });
    await asentar(m.f);
  };
  const perder = async (m: Awaited<ReturnType<typeof montar>>) => {
    anotarEnvio(m.ctl.expectOne(REEMBOLSOS)).error(new ProgressEvent('error'), SIN_RED);
    await asentar(m.f);
  };
  const REGISTRADA = {
    id: 'de-1',
    folio: 'D-000001',
    importeDevolucion: 117.5,
    reembolso: 117.5,
    desglose: CALCULO.desglose,
    devueltoTotal: false,
    version: 4,
  };
  const EXITO = { resultado: REGISTRADA };
  const CODIGOS = ['pos.pago.ya_registrado', 'ven.devolucion.ya_registrada'];
  const detalle = (m: Awaited<ReturnType<typeof montar>>) =>
    m.ctl.expectOne((r) => r.url.startsWith(`${VEN}/devoluciones/`));

  it('IT-348 U3 (diseno-interfaz §9): «Se devuelve» se anuncia en una región fija que cambia con cada cálculo', async () => {
    const { ctl, f, el } = await montar('saldoFavor');
    const region = el.querySelector('[data-anuncio-devolucion]')!;
    expect(region.getAttribute('aria-live')).toBe('polite');
    expect(region.textContent).toMatch(/Se devuelve .*117\.50/);
    escribir(el.querySelector('[data-devolver]'), '');
    await asentar(f);
    expect(el.querySelector('[data-anuncio-devolucion]')).toBe(region);
    expect(region.textContent?.trim()).toBe('');
    escribir(el.querySelector('[data-devolver]'), '0.5');
    await asentar(f);
    await esperarMs(300);
    ctl.expectOne(CALCULAR).flush({ ...CALCULO, importeDevolucion: 58.75 });
    await asentar(f);
    expect(el.querySelector('[data-anuncio-devolucion]')).toBe(region);
    expect(region.textContent).toMatch(/Se devuelve .*58\.75/);
  });

  it('primer envío con éxito: al cerrar sin imprimir, Ventas ofrece el comprobante', async () => {
    const m = await montar();
    await m.enviar();
    await responder(m, EXITO);
    expect(anotado()).toEqual(POR_VER);
    m.f.destroy();
    await ofreceElComprobante(m.ctl);
  });

  for (const codigo of CODIGOS)
    it(`primer envío con ${codigo}: queda por ver aunque se cierre antes de leer el detalle`, async () => {
      const m = await montar();
      await m.enviar();
      await responder(m, { codigo }, 409);
      detalle(m);
      expect(anotado()).toEqual(POR_VER);
      m.f.destroy();
      await ofreceElComprobante(m.ctl);
    });

  it('sin respuesta no se anota nada; si la consulta dice que no existe, tampoco', async () => {
    const m = await montar();
    await m.enviar();
    await perder(m);
    expect(anotado()).toBeUndefined();
    await clic(m.f, '[data-consultar]', m.el);
    m.ctl
      .expectOne((r) => r.url.startsWith(`${POS}/pagos/`))
      .flush({}, { status: 404, statusText: 'x' });
    await asentar(m.f);
    expect(anotado()).toBeUndefined();
  });

  for (const [nombre, cuerpo, status] of [
    ['éxito', EXITO, 200],
    ...CODIGOS.map((codigo) => [codigo, { codigo }, 409] as const),
  ] as const)
    it(`reintento que contesta ${nombre}: queda por ver`, async () => {
      const m = await montar();
      await m.enviar();
      await perder(m);
      await clic(m.f, '[data-reintentar]', m.el);
      await responder(m, cuerpo, status);
      expect(anotado()).toEqual(POR_VER);
    });

  it('rechazo definitivo: no se anota', async () => {
    const m = await montar();
    await m.enviar();
    await responder(m, { codigo: 'BR-POS-001' }, 422);
    expect(anotado()).toBeUndefined();
  });

  it('sin dinero de caja (saldo a favor) no hay reembolso que anotar', async () => {
    const m = await montar('saldoFavor');
    await m.enviar();
    m.ctl
      .expectOne((r) => r.method === 'POST' && r.url === `${VEN}/devoluciones`)
      .flush({ ...REGISTRADA, reembolso: 0 });
    await asentar(m.f);
    expect(anotado()).toBeUndefined();
  });

  it('sin diario no sale el envío y no se anota', async () => {
    const m = await montar();
    sinEspacioEnElDiario();
    await m.enviar();
    m.ctl.expectNone(REEMBOLSOS);
    expect(anotado()).toBeUndefined();
  });

  it('sin sesión no sale el envío y no se anota', async () => {
    const m = await montar();
    vi.spyOn(TestBed.inject(SesionServicio), 'usuario').mockReturnValue(null);
    await m.enviar();
    m.ctl.expectNone(REEMBOLSOS);
    expect(anotado()).toBeUndefined();
  });

  it('cerrado mientras envía: se anota solo cuando llega la confirmación', async () => {
    const m = await montar();
    await m.enviar();
    const envio = anotarEnvio(m.ctl.expectOne(REEMBOLSOS));
    m.f.destroy();
    expect(anotado()).toBeUndefined();
    envio.flush(EXITO);
    await new Promise((r) => setTimeout(r));
    expect(anotado()).toEqual(POR_VER);
    await ofreceElComprobante(m.ctl);
  });
});
